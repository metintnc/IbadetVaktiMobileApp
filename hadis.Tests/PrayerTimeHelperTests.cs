using hadis.Helpers;

namespace hadis.Tests
{
    public class PrayerTimeHelperTests
    {
        [Theory]
        [InlineData(3, 29, 1, 0)]  // Berlin'de yaz saati başlamadan önce
        [InlineData(3, 29, 3, 1)]
        [InlineData(10, 25, 3, 2)] // Kış saatine dönüş
        [InlineData(12, 15, 12, 11)]
        [InlineData(7, 15, 12, 10)]
        public void BerlinTimesUseTheOffsetAtPrayerTime(int month, int day, int hour, int utcHour)
        {
            var cityTime = new DateTime(2026, month, day, hour, 30, 0, DateTimeKind.Local);
            var expectedUtc = new DateTime(2026, month, day, utcHour, 30, 0, DateTimeKind.Utc);

            var local = PrayerTimeHelper.ToDeviceLocalTime(cityTime, "Europe/Berlin");

            Assert.Equal(DateTimeKind.Local, local.Kind);
            Assert.Equal(expectedUtc.ToLocalTime(), local);
            Assert.Equal(expectedUtc, local.ToUniversalTime());
        }

        [Fact]
        public void ConversionPreservesTheInstantAcrossMidnight()
        {
            var local = PrayerTimeHelper.ToDeviceLocalTime(new DateTime(2026, 1, 1, 0, 15, 0), "Europe/Istanbul");
            Assert.Equal(new DateTime(2025, 12, 31, 21, 15, 0, DateTimeKind.Utc), local.ToUniversalTime());
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Unknown/City")]
        [InlineData("Europe/Berlin")] // Bu gün Berlin'de 02:30 yok.
        public void UnknownZoneOrSkippedHourKeepsWallTime(string? zone)
        {
            var time = new DateTime(2026, 3, 29, 2, 30, 0);
            var result = PrayerTimeHelper.ToDeviceLocalTime(time, zone);
            Assert.Equal(time, result);
            Assert.Equal(DateTimeKind.Unspecified, result.Kind);
        }

        // ================================================================
        // GetNextPrayer Tests
        // ================================================================

        [Fact]
        public void GetNextPrayer_WhenBeforeImsak_ReturnsImsak()
        {
            // Arrange — tüm vakitler gelecekte (yarının vakitleri)
            var tomorrow = DateTime.Today.AddDays(1);
            var times = CreatePrayerTimes(tomorrow, 5, 7, 12, 15, 18, 20);

            // Act
            var result = PrayerTimeHelper.GetNextPrayer(times);

            // Assert
            Assert.Equal("İmsak Vaktine", result.DisplayName);
            Assert.Equal("Imsak", result.Key);
            Assert.Equal(0, result.Index);
        }

        [Fact]
        public void GetNextPrayer_WhenAfterImsak_ReturnsGunes()
        {
            // Arrange — İmsak geçmiş, diğerleri gelecekte
            var now = DateTime.Now;
            var times = new Dictionary<string, DateTime>
            {
                { "Imsak", now.AddMinutes(-30) },
                { "gunes", now.AddMinutes(30) },
                { "Ogle", now.AddHours(5) },
                { "Ikindi", now.AddHours(8) },
                { "Aksam", now.AddHours(11) },
                { "Yatsi", now.AddHours(13) }
            };

            // Act
            var result = PrayerTimeHelper.GetNextPrayer(times);

            // Assert
            Assert.Equal("Güneşin Doğmasına", result.DisplayName);
            Assert.Equal("gunes", result.Key);
            Assert.Equal(1, result.Index);
        }

        [Fact]
        public void GetNextPrayer_WhenAfterYatsi_ReturnsNextDayImsak()
        {
            // Arrange — tüm vakitler geçmiş
            var now = DateTime.Now;
            var times = new Dictionary<string, DateTime>
            {
                { "Imsak", now.AddHours(-14) },
                { "gunes", now.AddHours(-12) },
                { "Ogle", now.AddHours(-7) },
                { "Ikindi", now.AddHours(-4) },
                { "Aksam", now.AddHours(-2) },
                { "Yatsi", now.AddMinutes(-30) }
            };

            var nextImsak = now.AddHours(8).AddMinutes(7);
            times[PrayerTimeHelper.NextImsakKey] = nextImsak;

            var result = PrayerTimeHelper.GetNextPrayer(times);

            Assert.Equal("İmsak Vaktine", result.DisplayName);
            Assert.InRange(result.Remaining, nextImsak - DateTime.Now, nextImsak - now);
            Assert.Equal(now.AddHours(-14), times["Imsak"]);
        }

        [Fact]
        public void PersistentNotificationCountsDownToTheNextPrayer()
        {
            var now = DateTime.Now;
            var times = new Dictionary<string, DateTime>
            {
                { "Imsak", now.AddHours(-9) },
                { "gunes", now.AddHours(-7) },
                { "Ogle", now.AddHours(-2) },
                { "Ikindi", now.AddHours(1).AddMinutes(12) },
                { "Aksam", now.AddHours(4) },
                { "Yatsi", now.AddHours(5) }
            };

            var (title, message, target) = PrayerTimeHelper.BuildPersistentNotification(times);

            Assert.Equal("İkindi vaktine kalan süre", title);
            Assert.NotNull(target);
            Assert.InRange((target!.Value - times["Ikindi"]).TotalSeconds, -2, 2);
            Assert.Contains("İkindi", message);
        }

        [Fact]
        public void PersistentNotificationHasNoCountdownWhenNoPrayerIsLeft()
        {
            var times = CreatePrayerTimes(DateTime.Today.AddDays(-1), 5, 7, 12, 15, 18, 20);

            var (title, _, target) = PrayerTimeHelper.BuildPersistentNotification(times);

            Assert.Equal("Vakit bilgisi bekleniyor", title);
            Assert.Null(target);
        }

        [Fact]
        public void AfterYatsiWithoutTomorrowDoesNotInventAnImsak()
        {
            var times = CreatePrayerTimes(DateTime.Today.AddDays(-1), 5, 7, 12, 15, 18, 20);
            Assert.Equal(-1, PrayerTimeHelper.GetNextPrayer(times).Index);
        }

        [Theory]
        [InlineData("03-11-2026", 3)]
        [InlineData("19-11-2026", 19)]
        public void CalendarParsesDayBeforeMonth(string raw, int day)
        {
            Assert.True(PrayerCalendarDate.TryParse(raw, 2026, 11, out var date));
            Assert.Equal(new DateTime(2026, 11, day), date);
        }

        [Theory]
        [InlineData("03-12-2026")]
        [InlineData("31-11-2026")]
        public void CalendarRejectsInvalidDatesForRequestedMonth(string raw) =>
            Assert.False(PrayerCalendarDate.TryParse(raw, 2026, 11, out _));

        [Fact]
        public void LegacyReadableDateRecoversOriginalCalendarDay()
        {
            Assert.True(PrayerCalendarDate.TryReadOriginalDate("03 Nov 2026", out var date));
            Assert.Equal(new DateTime(2026, 11, 3), date);
        }

        [Fact]
        public void GetNextPrayer_WhenAfterOgle_ReturnsIkindi()
        {
            var now = DateTime.Now;
            var times = new Dictionary<string, DateTime>
            {
                { "Imsak", now.AddHours(-8) },
                { "gunes", now.AddHours(-6) },
                { "Ogle", now.AddMinutes(-30) },
                { "Ikindi", now.AddHours(2) },
                { "Aksam", now.AddHours(5) },
                { "Yatsi", now.AddHours(7) }
            };

            var result = PrayerTimeHelper.GetNextPrayer(times);

            Assert.Equal("İkindi Namazına", result.DisplayName);
            Assert.Equal("Ikindi", result.Key);
            Assert.Equal(3, result.Index);
        }

        // ================================================================
        // FormatTime Tests
        // ================================================================

        [Theory]
        [InlineData(5, 12, "05:12")]
        [InlineData(14, 5, "14:05")]
        [InlineData(0, 0, "00:00")]
        [InlineData(23, 59, "23:59")]
        public void FormatTime_ReturnsFormattedString(int hour, int minute, string expected)
        {
            var time = new DateTime(2025, 1, 1, hour, minute, 0);
            var result = PrayerTimeHelper.FormatTime(time);
            Assert.Equal(expected, result);
        }

        // ================================================================
        // FormatCountdown Tests
        // ================================================================

        [Fact]
        public void FormatCountdown_ReturnsFormattedString()
        {
            var remaining = new TimeSpan(2, 15, 30);
            var result = PrayerTimeHelper.FormatCountdown(remaining);
            Assert.Equal("02 : 15 : 30", result);
        }

        [Fact]
        public void FormatCountdown_ZeroTime_ReturnsZeroString()
        {
            var remaining = TimeSpan.Zero;
            var result = PrayerTimeHelper.FormatCountdown(remaining);
            Assert.Equal("00 : 00 : 00", result);
        }

        // ================================================================
        // GetHicriTarih Tests
        // ================================================================

        [Fact]
        public void GetHicriTarih_ReturnsNonEmptyString()
        {
            var result = PrayerTimeHelper.GetHicriTarih();
            Assert.NotEmpty(result);
            Assert.StartsWith("🌙", result);
        }

        [Fact]
        public void GetHicriTarih_2026July29_ReturnsValidSaferDate()
        {
            var testDate = new DateTime(2026, 7, 29);
            var (gun, ay, yil) = DiyanetHicriHelper.GetHicriTarih(testDate);
            Assert.Equal(15, gun);
            Assert.Equal(2, ay); // Safer
            Assert.Equal(1448, yil);
        }

        [Fact]
        public void HicriCalendar_ClampsUnsupportedDatesWithoutDisplayingThemAsRealDates()
        {
            var calendar = new System.Globalization.UmAlQuraCalendar();
            foreach (var (outside, boundary) in new[]
            {
                (DateTime.MinValue, calendar.MinSupportedDateTime),
                (DateTime.MaxValue, calendar.MaxSupportedDateTime)
            })
            {
                Assert.False(DiyanetHicriHelper.IsSupported(outside));
                Assert.Equal("🌙 —", DiyanetHicriHelper.GetHicriTarihFormatli(outside));
                var date = DiyanetHicriHelper.GetHicriTarih(outside);
                Assert.Equal(boundary.Date, DiyanetHicriHelper.HicriToMiladi(date.Yil, date.Ay, date.Gun));
            }
        }

        [Fact]
        public void HicriCalendar_RejectsInvalidMonthsAndDays()
        {
            var calendar = new System.Globalization.UmAlQuraCalendar();
            int first = calendar.GetYear(calendar.MinSupportedDateTime);
            int last = calendar.GetYear(calendar.MaxSupportedDateTime);
            Assert.Equal(0, DiyanetHicriHelper.GetDaysInMonth(first - 1, 12));
            Assert.Equal(0, DiyanetHicriHelper.GetDaysInMonth(last + 1, 1));
            Assert.Equal(DateTime.MinValue, DiyanetHicriHelper.HicriToMiladi(first, 0, 1));
            Assert.Equal(DateTime.MinValue, DiyanetHicriHelper.HicriToMiladi(last, 12, 31));
        }

        [Fact]
        public void GetHicriTarih_FutureDate_FallsBackToUmAlQura()
        {
            var testDate = new DateTime(2035, 1, 1);
            var (gun, ay, yil) = DiyanetHicriHelper.GetHicriTarih(testDate);
            Assert.True(gun >= 1 && gun <= 30);
            Assert.True(ay >= 1 && ay <= 12);
            Assert.True(yil > 1450);
        }

        // ================================================================
        // GetDailyAyet Tests
        // ================================================================

        [Fact]
        public void GetDailyAyet_ReturnsNonEmptyString()
        {
            var result = PrayerTimeHelper.GetDailyAyet();
            Assert.NotEmpty(result);
        }

        // ================================================================
        // Helper
        // ================================================================

        private Dictionary<string, DateTime> CreatePrayerTimes(DateTime baseDate, int imsakHour, int gunesHour, int ogleHour, int ikindiHour, int aksamHour, int yatsiHour)
        {
            return new Dictionary<string, DateTime>
            {
                { "Imsak", baseDate.AddHours(imsakHour) },
                { "gunes", baseDate.AddHours(gunesHour) },
                { "Ogle", baseDate.AddHours(ogleHour) },
                { "Ikindi", baseDate.AddHours(ikindiHour) },
                { "Aksam", baseDate.AddHours(aksamHour) },
                { "Yatsi", baseDate.AddHours(yatsiHour) }
            };
        }
    }
}
