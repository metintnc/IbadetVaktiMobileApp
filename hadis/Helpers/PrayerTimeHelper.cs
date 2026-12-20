using System.Globalization;

namespace hadis.Helpers
{
    /// <summary>
    /// Namaz vakitleriyle ilgili tekrar kullanılabilir yardımcı metotlar
    /// </summary>
    public static class PrayerTimeHelper
    {
        public const string NextImsakKey = "NextDayImsak";

        // Vakitlerin sıralı listesi (dictionary key'leri)
        private static readonly (string Key, string DisplayName, string ShortName)[] PrayerOrder = new[]
        {
            ("Imsak", "İmsak Vaktine", "İmsak"),
            ("gunes", "Güneşin Doğmasına", "Güneş"),
            ("Ogle", "Öğle Namazına", "Öğle"),
            ("Ikindi", "İkindi Namazına", "İkindi"),
            ("Aksam", "Akşam Namazına", "Akşam"),
            ("Yatsi", "Yatsı Namazına", "Yatsı")
        };

        // Takvim günü seçilen şehre aittir. Cihazın saat dilimini yalnızca
        // ilgili vakti UTC'ye çevirdikten sonra uygula.
        internal static DateTime ToDeviceLocalTime(DateTime cityTime, string? timeZoneId)
        {
            var wallTime = DateTime.SpecifyKind(cityTime, DateTimeKind.Unspecified);
            if (string.IsNullOrWhiteSpace(timeZoneId))
                return wallTime;

            try
            {
                var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
                return TimeZoneInfo.ConvertTimeToUtc(wallTime, zone).ToLocalTime();
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
            {
                // Bilinmeyen bölge veya yaz saatine geçişte bulunmayan saat.
                return wallTime;
            }
        }

        /// <summary>
        /// Sonraki namazı ve kalan süreyi bulur
        /// </summary>
        public static (string DisplayName, string Key, TimeSpan Remaining, int Index) GetNextPrayer(Dictionary<string, DateTime> times)
        {
            var details = GetNextPrayerDetails(times);
            return (details.DisplayName, details.Key, details.Remaining, details.Index);
        }

        /// <summary>
        /// Sonraki namazın kısa adını ve kalan süreyi döndürür (bildirimler için)
        /// </summary>
        public static (string ShortName, TimeSpan Remaining) GetNextPrayerShort(Dictionary<string, DateTime> times)
        {
            var details = GetNextPrayerDetails(times);
            return (details.ShortName, details.Remaining);
        }

        private static (string Key, string DisplayName, string ShortName, TimeSpan Remaining, int Index) GetNextPrayerDetails(Dictionary<string, DateTime> times)
        {
            // Cihazda saat ileri/geri alınsa bile gerçek kalan süreyi hesapla.
            var now = DateTime.UtcNow;
            TimeSpan RemainingUntil(string key) =>
                times.TryGetValue(key, out var time) ? time.ToUniversalTime() - now : TimeSpan.Zero;

            for (int i = 0; i < PrayerOrder.Length; i++)
            {
                var (key, displayName, shortName) = PrayerOrder[i];
                var remaining = RemainingUntil(key);
                if (remaining > TimeSpan.Zero)
                    return (key, displayName, shortName, remaining, i);
            }

            var untilImsak = RemainingUntil(NextImsakKey);
            if (untilImsak > TimeSpan.Zero)
                return ("Imsak", "İmsak Vaktine", "İmsak", untilImsak, 0);

            return ("", "Vakit bilgisi bekleniyor", "", TimeSpan.Zero, -1);
        }

        /// <summary>
        /// Sürekli bildirim için başlık, mesaj ve geri sayımın biteceği anı oluşturur.
        /// Kalan süre başlığa yazılmaz: bildirim sayaçla (sistem ekranı kendisi güncelleyerek) gösterir;
        /// uygulama kapalıyken de doğru kalır. Sonraki vakit yoksa hedef <c>null</c> olur.
        /// </summary>
        public static (string Title, string Message, DateTime? CountdownTarget) BuildPersistentNotification(Dictionary<string, DateTime> times)
        {
            var (shortName, remaining) = GetNextPrayerShort(times);

            string title = string.IsNullOrEmpty(shortName) ? "Vakit bilgisi bekleniyor" : $"{shortName} vaktine kalan süre";
            DateTime? target = string.IsNullOrEmpty(shortName) ? null : DateTime.Now + remaining;
            string message = $"İmsak {times["Imsak"]:HH:mm} | " +
                            $"Güneş {times["gunes"]:HH:mm} | " +
                            $"Öğle {times["Ogle"]:HH:mm} | " +
                            $"İkindi {times["Ikindi"]:HH:mm} | " +
                            $"Akşam {times["Aksam"]:HH:mm} | " +
                            $"Yatsı {times["Yatsi"]:HH:mm}";

            return (title, message, target);
        }

        /// <summary>
        /// Vakit saatini formatlı string olarak döndürür (HH:mm)
        /// </summary>
        public static string FormatTime(DateTime time) => $"{time.Hour:D2}:{time.Minute:D2}";

        /// <summary>
        /// Geri sayım süresini formatlı string olarak döndürür (HH : MM : SS)
        /// </summary>
        public static string FormatCountdown(TimeSpan remaining) =>
            $"{remaining.Hours:D2} : {remaining.Minutes:D2} : {remaining.Seconds:D2}";

        /// <summary>
        /// Diyanet'e uyumlu Hicri tarihi formatlı string olarak döndürür
        /// </summary>
        public static string GetHicriTarih()
        {
            return DiyanetHicriHelper.GetHicriTarihFormatli(DateTime.Now);
        }

        private static readonly string[] Ayetler = new string[]
        {
            "Hiç bilenlerle bilmeyenler bir olur mu? (Zümer, 9)",
            "Şüphesiz Allah sabredenlerle beraberdir. (Bakara, 153)",
            "Gerçekten güçlükle beraber bir kolaylık vardır. (İnşirah, 6)",
            "Allah, kullarına karşı çok şefkatlidir. (Şura, 19)",
            "Ey iman edenler! Sabır ve namazla Allah'tan yardım isteyin. (Bakara, 45)",
            "Göklerde ve yerde ne varsa hepsi Allah'ındır. (Bakara, 284)",
            "Zorlukla beraber bir kolaylık vardır. (İnşirah, 5)",
            "Kıyamet günü herkese amel defteri verilecektir. (İsra, 13)",
            "İyilik ve takva üzerine yardımlaşın. (Maide, 2)",
            "Şüphesiz dönüş ancak Allah'adır. (Bakara, 156)",
            "Allah'a güvenip dayanan kimseye O yeter. (Talak, 3)",
            "Rabbinizden mağfiret dileyin; O çok bağışlayıcıdır. (Nuh, 10)",
            "Kim bir iyilik yaparsa onun on katı vardır. (En'am, 160)",
            "Allah'ı çokça zikredin ki kurtuluşa eresiniz. (Cuma, 10)",
            "Rabbim! İlmimi artır. (Taha, 114)",
            "Sabret! Allah'ın vaadi gerçektir. (Rum, 60)",
            "İnsan için ancak çalıştığının karşılığı vardır. (Necm, 39)",
            "Allah güzel davrananları sever. (Ali İmran, 134)",
            "Namaz, kötülüklerden alıkoyar. (Ankebut, 45)",
            "De ki: Rabbim, beni doğru yola ilet. (Müminun, 93)",
            "Olabilir ki siz, bir şeyden hoşlanmazsınız; oysa ki o sizin için bir hayırdır. Yine olabilir ki, siz bir şeyi seversiniz, oysaki o sizin için bir kötülüktür. Allah bilir, siz bilmezsiniz. (Bakara, 216)",
            "Mallarını gece gündüz; gizli ve açık Allah yolunda harcayanlar var ya, onların Rableri katında mükâfatları vardır. Onlara korku yoktur, onlar üzüntü de çekmeyeceklerdir. (Bakara, 274)",
            "Sevdiğiniz şeylerden Allah yolunda harcamadıkça iyiliğe asla erişemezsiniz. Her ne harcarsanız Allah onu bilir. (Ali İmran, 92)"
        };

        private static readonly Random _random = new Random();

        /// <summary>
        /// Her girişte farklı rastgele ayet döndürür
        /// </summary>
        public static string GetDailyAyet()
        {
            return Ayetler[_random.Next(Ayetler.Length)];
        }

        /// <summary>
        /// Mevcut ayetten farklı rastgele bir ayet döndürür (dokunma ile değişim için)
        /// </summary>
        public static string GetRandomAyet(string currentAyet)
        {
            string newAyet;
            do
            {
                newAyet = Ayetler[_random.Next(Ayetler.Length)];
            } while (newAyet == currentAyet && Ayetler.Length > 1);

            return newAyet;
        }
    }
}
