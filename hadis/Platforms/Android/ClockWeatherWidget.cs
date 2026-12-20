using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Widget;
using System.Globalization;
using System.Text.Json;
using Android.Locations;
using System.Net.Http;
using Microsoft.Maui.Storage;

namespace hadis.Platforms.Android
{
    [BroadcastReceiver(Label = "Namaz Vakti Widget", Exported = true)]
    [IntentFilter(new string[] { 
        "android.appwidget.action.APPWIDGET_UPDATE",
        Intent.ActionTimeChanged,
        Intent.ActionTimezoneChanged
    })]
    [MetaData("android.appwidget.provider", Resource = "@xml/clock_weather_widget_info")]
    public class ClockWeatherWidget : AppWidgetProvider
    {
        public override async void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
        {
            try
            {
                if (context == null || appWidgetManager == null || appWidgetIds == null)
                    return;

                var pending = GoAsync();
                try
                {
                    await Task.WhenAll(appWidgetIds.Select(id => UpdateAppWidgetAsync(context, appWidgetManager, id)));
                }
                finally
                {
                    pending?.Finish();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        public override void OnReceive(Context? context, Intent? intent)
        {
            base.OnReceive(context, intent);

            if (context == null || intent == null)
                return;

            var action = intent.Action;
            
            // Standard widget updates are dispatched by AppWidgetProvider.
            if (action == Intent.ActionTimezoneChanged || action == Intent.ActionTimeChanged)
            {
                var appWidgetManager = AppWidgetManager.GetInstance(context);
                var componentName = new ComponentName(context, Java.Lang.Class.FromType(typeof(ClockWeatherWidget)));
                var appWidgetIds = appWidgetManager?.GetAppWidgetIds(componentName);

                if (appWidgetIds != null)
                {
                    OnUpdate(context, appWidgetManager, appWidgetIds);
                }
            }
        }

        private static async Task UpdateAppWidgetAsync(Context context, AppWidgetManager appWidgetManager, int appWidgetId)
        {
            try
            {
                var packageName = context.PackageName;
                var layoutId = context.Resources?.GetIdentifier("clock_weather_widget", "layout", packageName) ?? 0;
                
                if (layoutId == 0)
                    return;

                var views = new RemoteViews(packageName, layoutId);

                // Time/Date is handled by TextClock automatically!
                // We only update Prayer Times

                var namazAdiId = context.Resources?.GetIdentifier("widget_namaz_adi", "id", packageName) ?? 0;
                var kalanSureId = context.Resources?.GetIdentifier("widget_kalan_sure", "id", packageName) ?? 0;
                var containerId = context.Resources?.GetIdentifier("widget_container", "id", packageName) ?? 0;

                // Namaz vakti bilgisini al
                var (namazAdi, kalanSureSpan) = await GetNextPrayerTimeAsync();
                
                if (namazAdiId != 0)
                    views.SetTextViewText(namazAdiId, namazAdi);
                
                if (kalanSureId != 0)
                {
                    // Chronometer'i ayarla
                    long remainingMillis = (long)kalanSureSpan.TotalMilliseconds;
                    // Eğer süre pozitifse (gelecekteyse)
                    if (remainingMillis > 0)
                    {
                        var elapsedRealtime = global::Android.OS.SystemClock.ElapsedRealtime();
                        var baseTime = elapsedRealtime + remainingMillis;
                        views.SetChronometer(kalanSureId, baseTime, null, true);
                        
                        // API 24+ için countdown özelliği
                        if (global::Android.OS.Build.VERSION.SdkInt >= global::Android.OS.BuildVersionCodes.N)
                        {
                            views.SetChronometerCountDown(kalanSureId, true);
                        }
                    }
                    else
                    {
                        views.SetChronometer(kalanSureId, global::Android.OS.SystemClock.ElapsedRealtime(), null, false);
                        views.SetTextViewText(kalanSureId, "--");
                    }
                }

                // Tiklama olayi
                var intent = new Intent(context, typeof(MainActivity));
                intent.SetFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop);
                var pendingIntent = PendingIntent.GetActivity(context, 0, intent, PendingIntentFlags.Immutable);
                
                if (containerId != 0)
                    views.SetOnClickPendingIntent(containerId, pendingIntent);

                appWidgetManager.UpdateAppWidget(appWidgetId, views);

                // Sayaç vakitte sıfırlanır; etiketin eskimemesi için o anda widget'ı yenile.
                ScheduleNextRefresh(context, kalanSureSpan);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Widget update error: {ex.Message}");
            }
        }

        private static async Task<(string namazAdi, TimeSpan kalanSure)> GetNextPrayerTimeAsync()
        {
            try
            {
                var preferences = Preferences.Default;
                bool automatic = preferences.Get("OtomatikKonum", false);
                var city = preferences.Get(automatic ? "LastAutoSehir" : "ManuelSehir", "").Replace(" ", "").ToLowerInvariant();
                var district = preferences.Get(automatic ? "LastAutoIlce" : "ManuelIlce", "").Replace(" ", "").ToLowerInvariant();
                if (string.IsNullOrEmpty(city))
                    return ("Veri Bekleniyor", TimeSpan.Zero);

                // Match PrayerTimesService.GetCacheFilePath for both dates.
                var cachePrefix = $"prayer_{city}_{district}_";
                var today = DateTime.Today;
                var times = await TryLoadFromAppCache(cachePrefix, today);
                if (times != null && times["Yatsi"] > DateTime.Now)
                    return FindNextPrayer(times);

                var tomorrow = await TryLoadFromAppCache(cachePrefix, today.AddDays(1));
                if (tomorrow != null)
                    return FindNextPrayer(tomorrow);

                return ("Veri Bekleniyor", TimeSpan.Zero);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Prayer time error: {ex.Message}");
                return ("Hata", TimeSpan.Zero);
            }
        }

        private static (string namazAdi, TimeSpan kalanSure) FindNextPrayer(Dictionary<string, DateTime> namazVakitleri)
        {
             var now = DateTime.Now;
                
             if (namazVakitleri["Imsak"] > now) return ("İmsak", namazVakitleri["Imsak"] - now);
             else if (namazVakitleri["Gunes"] > now) return ("Güneş", namazVakitleri["Gunes"] - now);
             else if (namazVakitleri["Ogle"] > now) return ("Öğle", namazVakitleri["Ogle"] - now);
             else if (namazVakitleri["Ikindi"] > now) return ("İkindi", namazVakitleri["Ikindi"] - now);
             else if (namazVakitleri["Aksam"] > now) return ("Akşam", namazVakitleri["Aksam"] - now);
             else if (namazVakitleri["Yatsi"] > now) return ("Yatsı", namazVakitleri["Yatsi"] - now);
             return ("Veri Bekleniyor", TimeSpan.Zero);
        }

        // Yeni Diyanet API Onbellek dosyasini okumaya calis
        private static async Task<Dictionary<string, DateTime>?> TryLoadFromAppCache(string cachePrefix, DateTime date)
        {
            try
            {
                var cacheDir = System.IO.Path.Combine(FileSystem.AppDataDirectory, "prayer_cache");
                var foundPath = System.IO.Path.Combine(cacheDir, $"{cachePrefix}{date:yyyy_MM_dd}.json");
                if (System.IO.File.Exists(foundPath))
                {
                    var json = await System.IO.File.ReadAllTextAsync(foundPath);
                    using var doc = JsonDocument.Parse(json);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("gregorianDateLong", out var readable) &&
                        Helpers.PrayerCalendarDate.TryReadOriginalDate(readable.GetString(), out var original) &&
                        original != date.Date)
                        return null;
                    
                    // Önbellekteki saatler şehrin saat dilimindedir; cihaz başka bir dilimdeyse çevir.
                    string? timeZoneId = root.TryGetProperty("TimeZoneId", out var zone) && zone.ValueKind == JsonValueKind.String
                        ? zone.GetString()
                        : null;

                    DateTime ParseTime(string timeStr)
                    {
                        if (string.IsNullOrEmpty(timeStr)) return DateTime.MinValue;
                        try
                        {
                            var cityTime = DateTime.Parse($"{date:yyyy-MM-dd} {timeStr}", CultureInfo.InvariantCulture);
                            return Helpers.PrayerTimeHelper.ToDeviceLocalTime(cityTime, timeZoneId);
                        }
                        catch { return DateTime.MinValue; }
                    }

                    string GetTimeProp(JsonElement el, params string[] names)
                    {
                        foreach (var name in names)
                        {
                            if (el.TryGetProperty(name, out var val))
                                return val.GetString() ?? "";
                        }
                        return "";
                    }

                    var prayerTimes = new Dictionary<string, DateTime>
                    {
                        { "Imsak", ParseTime(GetTimeProp(root, "fajr", "Fajr", "Imsak", "imsak")) },
                        { "Gunes", ParseTime(GetTimeProp(root, "sunrise", "Sunrise", "Gunes", "gunes")) },
                        { "Ogle", ParseTime(GetTimeProp(root, "dhuhr", "Dhuhr", "Ogle", "ogle")) },
                        { "Ikindi", ParseTime(GetTimeProp(root, "asr", "Asr", "Ikindi", "ikindi")) },
                        { "Aksam", ParseTime(GetTimeProp(root, "maghrib", "Maghrib", "Aksam", "aksam")) },
                        { "Yatsi", ParseTime(GetTimeProp(root, "isha", "Isha", "Yatsi", "yatsi")) }
                    };

                    if (prayerTimes.Values.Any(value => value == DateTime.MinValue))
                    {
                        System.Diagnostics.Debug.WriteLine($"Widget cache eksik vakit içeriyor: {foundPath}");
                        return null;
                    }

                    return prayerTimes;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Widget Cache Load Error: {ex.Message}");
            }
            return null;
        }

        private const int RefreshRequestCode = 7779;

        private static PendingIntent? CreateRefreshIntent(Context context)
        {
            var appWidgetManager = AppWidgetManager.GetInstance(context);
            var component = new ComponentName(context, Java.Lang.Class.FromType(typeof(ClockWeatherWidget)));
            var ids = appWidgetManager?.GetAppWidgetIds(component);
            if (ids == null || ids.Length == 0)
                return null;

            var intent = new Intent(context, typeof(ClockWeatherWidget));
            intent.SetAction(AppWidgetManager.ActionAppwidgetUpdate);
            intent.PutExtra(AppWidgetManager.ExtraAppwidgetIds, ids);
            return PendingIntent.GetBroadcast(
                context, RefreshRequestCode, intent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
        }

        private static void ScheduleNextRefresh(Context context, TimeSpan remaining)
        {
            try
            {
                var alarmManager = (AlarmManager?)context.GetSystemService(Context.AlarmService);
                var pendingIntent = CreateRefreshIntent(context);
                if (alarmManager == null || pendingIntent == null)
                    return;

                if (remaining <= TimeSpan.Zero)
                {
                    alarmManager.Cancel(pendingIntent);
                    return;
                }

                long triggerAtMillis = DateTimeOffset.UtcNow.Add(remaining).AddSeconds(1).ToUnixTimeMilliseconds();
                // Uyandırmayan alarm yeterli: ekran kapalıyken widget'ı gören yok, açılınca hemen tetiklenir.
                alarmManager.SetAndAllowWhileIdle(AlarmType.Rtc, triggerAtMillis, pendingIntent);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Widget yenileme alarmı kurulamadı: {ex.Message}");
            }
        }

        public override void OnEnabled(Context? context)
        {
            base.OnEnabled(context);
        }

        public override void OnDisabled(Context? context)
        {
            base.OnDisabled(context);

            // Son widget kaldırıldı: bekleyen yenileme alarmını bırakma.
            if (context == null) return;
            try
            {
                var alarmManager = (AlarmManager?)context.GetSystemService(Context.AlarmService);
                var intent = new Intent(context, typeof(ClockWeatherWidget));
                intent.SetAction(AppWidgetManager.ActionAppwidgetUpdate);
                var pendingIntent = PendingIntent.GetBroadcast(
                    context, RefreshRequestCode, intent, PendingIntentFlags.NoCreate | PendingIntentFlags.Immutable);
                if (pendingIntent != null)
                {
                    alarmManager?.Cancel(pendingIntent);
                    pendingIntent.Cancel();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Widget alarmı iptal edilemedi: {ex.Message}");
            }
        }
    }
}
