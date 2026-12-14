using hadis.Data;
using hadis.Helpers;
using hadis.Models;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace hadis.Services
{
    /// <summary>
    /// Namaz vakitlerini konuma ve tarihe göre yükler ve çevrimdışı kullanım için saklar.
    /// </summary>
    public class PrayerTimesService
    {
        private readonly NamazVaktiApiService _namazVaktiApiService;
        private readonly string _cacheDir;
        private static readonly HttpClient _calendarHttpClient = new();
        // Ana sayfa ve bildirim planlaması aynı anda istek atınca aynı ay iki kez indirilmesin.
        private static readonly SemaphoreSlim _districtFetchLock = new(1, 1);
        private const int CACHE_TTL_DAYS = 45; // 45 gün sonra cache expire olur

        public PrayerTimesService(NamazVaktiApiService namazVaktiApiService)
        {
            _namazVaktiApiService = namazVaktiApiService;
            _cacheDir = Path.Combine(FileSystem.AppDataDirectory, "prayer_cache");
            EnsureCacheDirectory();
        }

        private void EnsureCacheDirectory()
        {
            try
            {
                if (!Directory.Exists(_cacheDir))
                    Directory.CreateDirectory(_cacheDir);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Cache dizini oluşturma hatası: {ex.Message}");
            }
        }

        /// <summary>
        /// Konum değiştiğinde tüm cache'i siler
        /// </summary>
        public void ClearCache()
        {
            try
            {
                if (Directory.Exists(_cacheDir))
                {
                    foreach (var file in Directory.GetFiles(_cacheDir, "*.json"))
                    {
                        File.Delete(file);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Cache silme hatası: {ex.Message}");
            }
        }

        /// <summary>
        /// Belirli bir tarih için namaz vakitlerini döndürür.
        /// Stratejisi:
        /// 1. Local Cache
        /// 2. Manuel ilçeler için ilçe API'si, koordinatlar için aylık takvim
        /// 3. Offline Cache (fallback)
        /// </summary>
        public async Task<Dictionary<string, DateTime>?> GetPrayerTimesForDateAsync(
            DateTime date, string ilce, string sehir, string ulke = "Türkiye", double? lat = null, double? lon = null)
        {
            // Eski manuel kayıtlardaki koordinatlar il merkezine ait olabilir.
            // GPS konumlarında ise gerçek koordinatları kullanmaya devam et.
            bool hasCoordinates = HasValidCoordinates(lat, lon);
            bool useDistrict = ulke == "Türkiye" && !string.IsNullOrEmpty(sehir)
                && TurkeyDistricts.All.TryGetValue(sehir, out var districts) && districts.Contains(ilce)
                && (!hasCoordinates || !Preferences.Default.Get("OtomatikKonum", false));

            var cachedData = await LoadMonthCacheAsync(sehir, ilce, date, useDistrict);
            if (cachedData != null)
            {
                System.Diagnostics.Debug.WriteLine($"✅ Cache hit: {date:yyyy-MM-dd}");
                return cachedData;
            }

            if (Connectivity.NetworkAccess == NetworkAccess.None)
                return await TryOfflineFallbackAsync(sehir, ilce, date, useDistrict);

            // 2. Koordinatlar mevcutsa aylık takvim kaynağından çek
            if (hasCoordinates && !useDistrict)
            {
                var calendarMonth = await GetPrayerTimesMonthFromCalendarAsync(date, lat!.Value, lon!.Value);
                if (calendarMonth != null && calendarMonth.Count > 0)
                {
                    Dictionary<string, DateTime>? requestedDay = null;

                    foreach (var item in calendarMonth)
                    {
                        await SaveDateCacheAsync(sehir, ilce, item.Date, item.Vakitler, item.TimeZoneId, false);

                        if (item.Date.Date == date.Date)
                            requestedDay = ConvertToDateTimeDictionary(item.Vakitler, date, item.TimeZoneId);
                    }

                    if (requestedDay != null)
                    {
                        System.Diagnostics.Debug.WriteLine($"✅ Takvim kaynağından çekildi: {date:yyyy-MM-dd}");
                        return requestedDay;
                    }
                }
            }

            // 3. Azure API'den ilçe ID'sini bul ve veri çek
            await _districtFetchLock.WaitAsync();
            try
            {
                // Kilidi beklerken başka bir çağrı ayı önbelleğe yazmış olabilir.
                var cachedAfterWait = await LoadMonthCacheAsync(sehir, ilce, date, useDistrict);
                if (cachedAfterWait != null)
                    return cachedAfterWait;

                System.Diagnostics.Debug.WriteLine($"🔄 İlçe ID araniyor: {sehir}/{ilce} ({ulke})");

                // Ana ve ek konumlar birbirinin ilçe kimliğini kullanmamalı.
                var idKey = $"PrayerDistrictId_{sehir}_{ilce}";
                int storedId = useDistrict ? Preferences.Default.Get(idKey, 0) : 0;
                int? ilceId = storedId > 0 ? storedId
                    : await _namazVaktiApiService.GetIlceIdBySehir(sehir, ilce, ulke);
                
                if (ilceId.HasValue)
                {
                    System.Diagnostics.Debug.WriteLine($"✅ İlçe ID bulundu: {ilceId} ({sehir}/{ilce})");
                    
                    string? timeZoneId = useDistrict ? "Europe/Istanbul" : null;
                    DailyNamazVakitleri? vakitler = null;

                    // Monthly yanıtının tamamını önbelleğe yaz: ay başına tek istek yeterli olur ve
                    // sonraki günler (yarın, bildirim planlaması) API'ye gitmeden önbellekten okunur.
                    System.Diagnostics.Debug.WriteLine($"📞 GetAylikVakitler çağrılıyor (ID: {ilceId})");
                    var month = await _namazVaktiApiService.GetAylikVakitler(ilceId.Value);
                    if (month != null)
                    {
                        foreach (var (dayDate, dayVakitler) in month)
                        {
                            await SaveDateCacheAsync(sehir, ilce, dayDate, dayVakitler, timeZoneId, useDistrict);
                            if (dayDate == date.Date)
                                vakitler = dayVakitler;
                        }
                    }

                    // Aylık yanıt bugünü içermiyorsa günlük uca düş.
                    if (vakitler == null && date.Date == DateTime.Now.Date)
                    {
                        System.Diagnostics.Debug.WriteLine($"📞 GetBugunVakitleri çağrılıyor (ID: {ilceId})");
                        vakitler = await _namazVaktiApiService.GetBugunVakitleri(ilceId.Value);
                        if (vakitler != null)
                            await SaveDateCacheAsync(sehir, ilce, date, vakitler, timeZoneId, useDistrict);
                    }

                    if (vakitler != null)
                    {
                        System.Diagnostics.Debug.WriteLine($"✅ Vakitler alındı: İmsak={vakitler.Imsak}, Yatsı={vakitler.Yatsi}");

                        if (useDistrict && storedId == 0)
                            Preferences.Default.Set(idKey, ilceId.Value);

                        System.Diagnostics.Debug.WriteLine($"✅ Azure API'den çekildi: {date:yyyy-MM-dd}");
                        return ConvertToDateTimeDictionary(vakitler, date, timeZoneId);
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Azure API veri döndürmedi (null): {date:yyyy-MM-dd}");
                    }
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"❌ İlçe ID bulunamadı: {sehir}/{ilce}");
                    System.Diagnostics.Debug.WriteLine($"   Tüm ilçeleri listelemek için debug'a bakın");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Azure API hatası: {ex.GetType().Name}: {ex.Message}");
                if (ex.InnerException != null)
                    System.Diagnostics.Debug.WriteLine($"   Inner: {ex.InnerException.Message}");
            }
            finally
            {
                _districtFetchLock.Release();
            }

            // 4. Offline fallback - Tüm cache dosyalarından ara
            var offlineResult = await TryOfflineFallbackAsync(sehir, ilce, date, useDistrict);
            if (offlineResult != null)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Offline fallback: {date:yyyy-MM-dd}");
                return offlineResult;
            }

            System.Diagnostics.Debug.WriteLine($"❌ Veri bulunamadı: {date:yyyy-MM-dd}");
            return null;
        }

        /// <summary>
        /// Sonraki günlerin vakitlerini arka planda önceden yükler.
        /// Varsayılan olarak 15 gün cache'lenir.
        /// </summary>
        public async Task PrefetchNextDaysAsync(string ilce, string sehir, double? lat = null, double? lon = null, int dayCount = 15)
        {
            try
            {
                if (dayCount <= 0)
                    return;

                var startDate = DateTime.Now.Date.AddDays(1);
                var manuelUlke = Preferences.Default.Get("ManuelUlke", "Türkiye");

                for (int offset = 0; offset < dayCount; offset++)
                {
                    var targetDate = startDate.AddDays(offset);

                    var vakitler = await GetPrayerTimesForDateAsync(targetDate, ilce, sehir, manuelUlke, lat, lon);
                    if (vakitler != null)
                    {
                        System.Diagnostics.Debug.WriteLine($"✅ Prefetch tamamlandı: {targetDate:yyyy-MM-dd}");
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Prefetch veri döndürmedi: {targetDate:yyyy-MM-dd}");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Prefetch hatası: {ex.Message}");
            }
        }

        // ================================================================
        // Cache I/O
        // ================================================================

        private static bool MatchesDate(DailyNamazVakitleri day, DateTime date) =>
            PrayerCalendarDate.TryReadOriginalDate(day.GregorianDateLong, out var original)
                ? original == date.Date
                : day.Tarih == date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        public async Task<Dictionary<string, DateTime>?> GetCountdownTimesAsync(
            DateTime date, string ilce, string sehir, string ulke = "Türkiye", double? lat = null, double? lon = null)
        {
            // Bildirim ayarları yalnızca ana konumun adını gönderir.
            if (lat == null && lon == null && !string.IsNullOrEmpty(sehir)
                && sehir == Preferences.Default.Get("ManuelSehir", "")
                && ilce == Preferences.Default.Get("ManuelIlce", ""))
            {
                ulke = Preferences.Default.Get("ManuelUlke", ulke);
                lat = Preferences.Default.Get("ManuelLatitude", 0.0);
                lon = Preferences.Default.Get("ManuelLongitude", 0.0);
            }

            var today = await GetPrayerTimesForDateAsync(date, ilce, sehir, ulke, lat, lon);
            if (today == null) return null;

            var tomorrow = await GetPrayerTimesForDateAsync(date.Date.AddDays(1), ilce, sehir, ulke, lat, lon);
            // Saat dilimi dönüşümünden sonra imsak cihazda farklı bir güne düşebilir.
            if (tomorrow != null && tomorrow.TryGetValue("Imsak", out var imsak) && imsak != DateTime.MinValue)
                today[PrayerTimeHelper.NextImsakKey] = imsak;

            return today;
        }

        private string GetCacheFilePath(string sehir, string ilce, DateTime date)
        {
            var s = sehir?.Replace(" ", "").ToLowerInvariant() ?? "";
            var i = ilce?.Replace(" ", "").ToLowerInvariant() ?? "";
            return Path.Combine(_cacheDir, $"prayer_{s}_{i}_{date:yyyy_MM_dd}.json");
        }

        private sealed class CachedDay : DailyNamazVakitleri
        {
            public string? TimeZoneId { get; set; }
            // Eski dosyalarda null. Çevrimiçiyken bu kayıtları API'den yenile.
            public bool? IsDistrict { get; set; }
        }

        private async Task<Dictionary<string, DateTime>?> LoadMonthCacheAsync(string sehir, string ilce, DateTime date, bool useDistrict)
        {
            try
            {
                string filePath = GetCacheFilePath(sehir, ilce, date);
                if (!File.Exists(filePath)) 
                    return null;

                // TTL kontrolü
                var fileInfo = new FileInfo(filePath);
                if ((DateTime.Now - fileInfo.LastWriteTime).TotalDays > CACHE_TTL_DAYS)
                {
                    System.Diagnostics.Debug.WriteLine($"⚠️ Cache expired: {filePath}");
                    File.Delete(filePath);
                    return null;
                }

                string json = await File.ReadAllTextAsync(filePath);
                var cachedVakitler = JsonSerializer.Deserialize<CachedDay>(json);
                
                if (cachedVakitler != null && cachedVakitler.IsDistrict == useDistrict && MatchesDate(cachedVakitler, date))
                {
                    return ConvertToDateTimeDictionary(cachedVakitler, date, cachedVakitler.TimeZoneId);
                }

                return null;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Cache yükleme hatası: {ex.Message}");
                return null;
            }
        }

        private async Task SaveDateCacheAsync(string sehir, string ilce, DateTime date, DailyNamazVakitleri vakitler,
            string? timeZoneId, bool useDistrict)
        {
            try
            {
                string filePath = GetCacheFilePath(sehir, ilce, date);
                // Ham saatleri sakla. Cihazın saat dilimi okuma anında değişmiş olabilir.
                var entry = JsonSerializer.SerializeToNode(vakitler)!.AsObject();
                entry[nameof(CachedDay.TimeZoneId)] = timeZoneId;
                entry[nameof(CachedDay.IsDistrict)] = useDistrict;
                string json = entry.ToJsonString();
                await File.WriteAllTextAsync(filePath, json);

                // Widget ve harici okuyucular için doğrudan tarih önbelleği de kaydedilir
                try
                {
                    string genericPath = Path.Combine(_cacheDir, $"prayer_{date:yyyy_MM_dd}.json");
                    await File.WriteAllTextAsync(genericPath, json);
                }
                catch { }

                // Eski cache dosyalarını temizle
                CleanExpiredCacheFiles();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Cache yazma hatası: {ex.Message}");
            }
        }

        private void CleanExpiredCacheFiles()
        {
            try
            {
                // Günde 1 kez temizle
                var lastClean = Preferences.Default.Get("LastCacheCleanDate", DateTime.MinValue);
                if ((DateTime.Now - lastClean).TotalHours < 24)
                    return;

                if (!Directory.Exists(_cacheDir)) 
                    return;

                foreach (var file in Directory.GetFiles(_cacheDir, "*.json"))
                {
                    var fileInfo = new FileInfo(file);
                    if ((DateTime.Now - fileInfo.LastWriteTime).TotalDays > CACHE_TTL_DAYS)
                    {
                        File.Delete(file);
                        System.Diagnostics.Debug.WriteLine($"🧹 Eski cache silindi: {Path.GetFileName(file)}");
                    }
                }

                Preferences.Default.Set("LastCacheCleanDate", DateTime.Now);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Cache temizleme hatası: {ex.Message}");
            }
        }

        private static bool HasValidCoordinates(double? lat, double? lon)
        {
            return lat.HasValue && lon.HasValue &&
                   Math.Abs(lat.Value) > 0.0001 && Math.Abs(lon.Value) > 0.0001;
        }

        private sealed class CalendarMonth
        {
            public List<CalendarDay>? Data { get; set; }
        }

        private sealed class CalendarDay : CalendarData
        {
            public CalendarMeta? Meta { get; set; }
        }

        private sealed class CalendarMeta
        {
            public string? Timezone { get; set; }
        }

        private async Task<List<(DateTime Date, DailyNamazVakitleri Vakitler, string? TimeZoneId)>?> GetPrayerTimesMonthFromCalendarAsync(DateTime date, double latitude, double longitude)
        {
            try
            {
                var url = string.Format(
                    CultureInfo.InvariantCulture,
                    "https://api.aladhan.com/v1/calendar/{0}/{1}?latitude={2}&longitude={3}&method=13",
                    date.Year,
                    date.Month,
                    latitude,
                    longitude);

                var response = await _calendarHttpClient.GetFromJsonAsync<CalendarMonth>(url);
                var monthData = response?.Data;
                if (monthData == null || monthData.Count == 0)
                    return null;

                var result = new List<(DateTime Date, DailyNamazVakitleri Vakitler, string? TimeZoneId)>();

                foreach (var day in monthData)
                {
                    if (day?.Timings == null)
                        continue;

                    if (!PrayerCalendarDate.TryParse(day.Date?.Gregorian?.Date, date.Year, date.Month, out var dayDate))
                        continue;

                    result.Add((dayDate, new DailyNamazVakitleri
                    {
                        Imsak = NormalizeCalendarTime(day.Timings.Fajr),
                        Gunes = NormalizeCalendarTime(day.Timings.Sunrise),
                        Ogle = NormalizeCalendarTime(day.Timings.Dhuhr),
                        Ikindi = NormalizeCalendarTime(day.Timings.Asr),
                        Aksam = NormalizeCalendarTime(day.Timings.Maghrib),
                        Yatsi = NormalizeCalendarTime(day.Timings.Isha),
                        GregorianDateShort = dayDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
                        GregorianDateLong = day.Date?.Readable ?? dayDate.ToString("dd.MM.yyyy"),
                        GregorianDateIso = dayDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        HijriDateShort = string.Empty,
                        HijriDateLong = string.Empty,
                        QiblaTime = string.Empty,
                        ShapeMoonUrl = string.Empty,
                        AstronomicalSunset = string.Empty,
                        AstronomicalSunrise = string.Empty
                    }, day.Meta?.Timezone));
                }

                return result;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Calendar API hatası: {ex.Message}");
                return null;
            }
        }

        private static string NormalizeCalendarTime(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            var match = Regex.Match(value, @"\d{1,2}:\d{2}");
            return match.Success ? match.Value : value.Trim();
        }

        // ================================================================
        // Offline Fallback
        // ================================================================

        private async Task<Dictionary<string, DateTime>?> TryOfflineFallbackAsync(string sehir, string ilce, DateTime date, bool useDistrict)
        {
            try
            {
                if (!Directory.Exists(_cacheDir)) 
                    return null;

                var s = sehir?.Replace(" ", "").ToLowerInvariant() ?? "";
                var i = ilce?.Replace(" ", "").ToLowerInvariant() ?? "";
                string pattern = $"prayer_{s}_{i}_*.json";

                // Tüm cache dosyalarında aradığımız tarihi bul
                foreach (var file in Directory.GetFiles(_cacheDir, pattern))
                {
                    try
                    {
                        string json = await File.ReadAllTextAsync(file);
                        var vakitler = JsonSerializer.Deserialize<CachedDay>(json);
                        
                        // IsDistrict alanı olmayan eski sürüm önbellekleri de kabul edilir: aynı
                        // şehir/ilçe dosyasıdır ve çevrimdışıyken eski vakit, hiç vakit olmamasından iyidir.
                        if (vakitler != null && (vakitler.IsDistrict == null || vakitler.IsDistrict == useDistrict) && MatchesDate(vakitler, date))
                        {
                            System.Diagnostics.Debug.WriteLine($"✅ Offline cache'te tarih bulundu: {file}");
                            return ConvertToDateTimeDictionary(vakitler, date, vakitler.TimeZoneId);
                        }
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Offline fallback hatası: {ex.Message}");
            }

            return null;
        }

        // ================================================================
        // Helpers
        // ================================================================

        private static Dictionary<string, DateTime> ConvertToDateTimeDictionary(DailyNamazVakitleri vakitler, DateTime date, string? timeZoneId)
        {
            DateTime ParseTime(string timeStr)
            {
                return TimeOnly.TryParse(timeStr, CultureInfo.InvariantCulture, out var time)
                    ? PrayerTimeHelper.ToDeviceLocalTime(date.Date + time.ToTimeSpan(), timeZoneId)
                    : DateTime.MinValue;
            }

            return new Dictionary<string, DateTime>
            {
                { "Imsak", ParseTime(vakitler.Imsak) },
                { "gunes", ParseTime(vakitler.Gunes) },
                { "Ogle", ParseTime(vakitler.Ogle) },
                { "Ikindi", ParseTime(vakitler.Ikindi) },
                { "Aksam", ParseTime(vakitler.Aksam) },
                { "Yatsi", ParseTime(vakitler.Yatsi) }
            };
        }
    }
}
