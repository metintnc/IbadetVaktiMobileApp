using Plugin.LocalNotification;
using hadis.Models;
using hadis.Helpers;
#if ANDROID
using hadis.Platforms.Android.Services;
#endif

namespace hadis.Services
{
    public class NotificationService : IAppNotificationService
    {
        private const int ImsakIndex = 1;
        private const int GunesIndex = 2;
        private const int OgleIndex = 3;
        private const int IkindiIndex = 4;
        private const int AksamIndex = 5;
        private const int YatsiIndex = 6;
        private const int ID_PERSISTENT = 9999;
        private const int ScheduleWindowDays = 7;
        private const string DateBasedIdsMigratedKey = "DateBasedPrayerNotificationIdsMigrated";

        private static Dictionary<string, DateTime>? _cachedPrayerTimes;
        private static DateTime? _persistentCountdownTarget;
        private readonly PrayerTimesService _prayerTimesService;

        public DateTime? PersistentCountdownTarget => _persistentCountdownTarget;

        public NotificationService(PrayerTimesService prayerTimesService)
        {
            _prayerTimesService = prayerTimesService;
        }

        public async Task InitializeAsync()
        {
            try
            {
#if ANDROID || IOS
                if (await LocalNotificationCenter.Current.AreNotificationsEnabled() == false)
                {
                    await Microsoft.Maui.ApplicationModel.MainThread.InvokeOnMainThreadAsync(async () =>
                    {
                        await LocalNotificationCenter.Current.RequestNotificationPermission();
                    });
                }
                System.Diagnostics.Debug.WriteLine("✅ Bildirim izinleri kontrol edildi.");
#endif
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Notification Initialize Hatası: {ex.Message}");
            }
        }

        public async Task ScheduleNotificationsAsync(Dictionary<string, DateTime> prayerTimes, int dayOffset = 0)
        {
            System.Diagnostics.Debug.WriteLine($"📢 ScheduleNotificationsAsync çağrıldı (dayOffset={dayOffset})");
            
            // Vakitleri cache'le
            _cachedPrayerTimes = prayerTimes;
            
            if (!Preferences.Default.Get("NotificationsEnabled", true))
            {
                System.Diagnostics.Debug.WriteLine("⚠️ Bildirimler kapalı (NotificationsEnabled = false)");
                CancelAllNotifications();
                return;
            }

            if (!await EnsureNotificationPermissionAsync(requestPermission: true))
                return;

            CancelStalePrayerNotifications(DateTime.Today, ScheduleWindowDays);
            await ScheduleDayNotificationsAsync(prayerTimes, dayOffset);
        }

        private async Task ScheduleDayNotificationsAsync(Dictionary<string, DateTime> prayerTimes, int dayOffset)
        {
            if (!Preferences.Default.Get("NotificationsEnabled", true))
            {
                CancelAllNotifications();
                return;
            }

            int scheduledCount = 0;
            int skippedCount = 0;

            foreach (var prayer in prayerTimes)
            {
                string key = prayer.Key;
                if (key == PrayerTimeHelper.NextImsakKey) continue;
                DateTime time = prayer.Value;
                
                System.Diagnostics.Debug.WriteLine($"🕌 {key} vakti: {time:HH:mm}");
                
                int prayerIndex = GetPrayerIndex(key);
                if (prayerIndex == 0)
                {
                    System.Diagnostics.Debug.WriteLine($"⚠️ {key} için ID bulunamadı, atlanıyor");
                    continue;
                }

                if (time == DateTime.MinValue) continue;

                int notificationId = GetNotificationId(time.Date, prayerIndex);
                string canonicalKey = GetCanonicalKey(prayerIndex);
                string prefKey = $"Notification_{canonicalKey}";
                string offsetKey = $"NotificationOffset_{canonicalKey}";

                bool isEnabled = Preferences.Default.Get(prefKey, true);
                System.Diagnostics.Debug.WriteLine($"   📌 {canonicalKey} bildirimi: {(isEnabled ? "AÇIK" : "KAPALI")}\n");
                
                if (!isEnabled)
                {
                    CancelPrayerNotifications(notificationId);
                    skippedCount++;
                    continue;
                }

                int offsetMinutes = Preferences.Default.Get(offsetKey, 0);
                DateTime notifyTime = time.AddMinutes(-offsetMinutes);
                
                System.Diagnostics.Debug.WriteLine($"   ⏰ Offset: {offsetMinutes} dk, Bildirim zamanı: {notifyTime:HH:mm:ss}");

                if (notifyTime < DateTime.Now)
                {
                    CancelPrayerNotifications(notificationId);
                    System.Diagnostics.Debug.WriteLine($"   ⭐ Zaman geçmiş, atlanıyor (Şimdi: {DateTime.Now:HH:mm:ss})");
                    skippedCount++;
                    continue; 
                }

                string description;
                string displayName = GetTurkishDisplayName(prayerIndex);
                if (offsetMinutes > 0)
                {
                    description = $"{displayName} vaktine {offsetMinutes} dakika kaldı.";
                }
                else if (offsetMinutes < 0)
                {
                    description = $"{displayName} vaktinden {Math.Abs(offsetMinutes)} dakika geçti.";
                }
                else
                {
                    if (prayerIndex == ImsakIndex)
                        description = "İmsak Vakti!";
                    else if (prayerIndex == GunesIndex)
                        description = "Güneş Doğdu!";
                    else
                        description = $"{displayName} Ezanı!";
                }

                var request = new NotificationRequest
                {
                    NotificationId = notificationId,
                    Title = "İbadet Vakti",
                    Description = description,
                    ReturningData = key,
                    Schedule = new NotificationRequestSchedule
                    {
                        NotifyTime = notifyTime,
                        RepeatType = NotificationRepeat.No
                    },
#if ANDROID
                    Android = new Plugin.LocalNotification.AndroidOption.AndroidOptions
                    {
                        ChannelId = "prayer_times_channel",
                        Priority = Plugin.LocalNotification.AndroidOption.AndroidPriority.High,
                        AutoCancel = true
                    }
#endif
                };

                try
                {
#if ANDROID
                    if (ExactAlarmPermission.CanScheduleExact())
                    {
                        InexactPrayerAlarm.Cancel(notificationId);
                        await LocalNotificationCenter.Current.Show(request);
                    }
                    else
                    {
                        CancelPrayerNotifications(notificationId);
                        InexactPrayerAlarm.Schedule(request, notifyTime);
                    }
#else
                    await LocalNotificationCenter.Current.Show(request);
#endif
                    scheduledCount++;
                    System.Diagnostics.Debug.WriteLine($"   ✅ Bildirim zamanlandı: ID={notificationId}, Zaman={notifyTime:HH:mm:ss}");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"   ❌ Notification Show Hatası ({key}): {ex.Message}");
                }
            }

            System.Diagnostics.Debug.WriteLine($"📊 Toplam: {scheduledCount} bildirim zamanlandı, {skippedCount} atlandı");
            
            // Persistent notification'ı güncelle
            if (dayOffset == 0 && Preferences.Default.Get("PersistentNotificationEnabled", false))
            {
                await UpdatePersistentNotificationAsync(prayerTimes);
            }
        }

        public async Task UpdatePersistentNotificationAsync(Dictionary<string, DateTime> prayerTimes)
        {
            try
            {
                var (title, message, countdownTarget) = PrayerTimeHelper.BuildPersistentNotification(prayerTimes);
                await ShowPersistentNotificationAsync(title, message, countdownTarget);
                System.Diagnostics.Debug.WriteLine($"📌 Sürekli bildirim güncellendi: {title}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Persistent notification güncelleme hatası: {ex.Message}");
            }
        }

        public async Task<bool> RefreshPersistentNotificationAsync()
        {
            try
            {
                if (!Preferences.Default.Get("PersistentNotificationEnabled", false))
                    return false;

                string sehir = Preferences.Default.Get("ManuelSehir", "");
                string ilce = Preferences.Default.Get("ManuelIlce", "");
                string ulke = Preferences.Default.Get("ManuelUlke", "Türkiye");
                double lat = Preferences.Default.Get("ManuelLatitude", 0.0);
                double lon = Preferences.Default.Get("ManuelLongitude", 0.0);

                if (string.IsNullOrEmpty(sehir) && lat == 0.0 && lon == 0.0)
                    return false;

                var vakitler = await _prayerTimesService.GetCountdownTimesAsync(DateTime.Today, ilce, sehir, ulke, lat, lon);
                if (vakitler == null)
                    return false;

                await UpdatePersistentNotificationAsync(vakitler);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Sürekli bildirim yenileme hatası: {ex.Message}");
                return false;
            }
        }

        public void CancelAllNotifications()
        {
#if ANDROID
            InexactPrayerAlarm.CancelAll();
#endif
            LocalNotificationCenter.Current.CancelAll();
            System.Diagnostics.Debug.WriteLine("🗑️ Tüm bildirimler iptal edildi");
        }

        public async Task RescheduleAllAsync()
        {
             if (!Preferences.Default.Get("NotificationsEnabled", true))
            {
                CancelAllNotifications();
                return;
            }
            await ScheduleMultiDayNotificationsAsync(ScheduleWindowDays);
        }

        public Task ScheduleMultiDayNotificationsAsync(int days = 3)
        {
            return ScheduleMultiDayNotificationsAsync(days, requestPermission: true);
        }

        internal async Task ScheduleMultiDayNotificationsAsync(int days, bool requestPermission)
        {
            System.Diagnostics.Debug.WriteLine($"📢 ScheduleMultiDayNotificationsAsync çağrıldı ({days} gün)");

            if (!Preferences.Default.Get("NotificationsEnabled", true))
            {
                CancelAllNotifications();
                return;
            }

            try
            {
                if (!await EnsureNotificationPermissionAsync(requestPermission))
                    return;

                DateTime today = DateTime.Today;
                CancelStalePrayerNotifications(today, days);

                // Konum bilgilerini Preferences'tan al
                string sehir = Preferences.Default.Get("ManuelSehir", "");
                string ilce = Preferences.Default.Get("ManuelIlce", "");
                double lat = Preferences.Default.Get("ManuelLatitude", 0.0);
                double lon = Preferences.Default.Get("ManuelLongitude", 0.0);

                if (string.IsNullOrEmpty(sehir) && lat == 0.0 && lon == 0.0)
                {
                    System.Diagnostics.Debug.WriteLine("⚠️ Konum bilgisi bulunamadı, çoklu gün zamanlama atlanıyor");
                    return;
                }

                for (int dayOffset = 0; dayOffset < days; dayOffset++)
                {
                    DateTime targetDate = today.AddDays(dayOffset);
                    try
                    {
                        string manuelUlke = Preferences.Default.Get("ManuelUlke", "Türkiye");
                        var vakitler = dayOffset == 0
                            ? await _prayerTimesService.GetCountdownTimesAsync(targetDate, ilce, sehir, manuelUlke, lat, lon)
                            : await _prayerTimesService.GetPrayerTimesForDateAsync(targetDate, ilce, sehir, manuelUlke, lat, lon);

                        if (vakitler != null)
                        {
                            _cachedPrayerTimes = vakitler;
                            await ScheduleDayNotificationsAsync(vakitler, dayOffset);
                            System.Diagnostics.Debug.WriteLine($"✅ {targetDate:yyyy-MM-dd} bildirimleri zamanlandı (offset={dayOffset})");
                        }
                        else
                        {
                            System.Diagnostics.Debug.WriteLine($"⚠️ {targetDate:yyyy-MM-dd} vakitleri alınamadı");
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ {targetDate:yyyy-MM-dd} zamanlama hatası: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ ScheduleMultiDayNotificationsAsync hatası: {ex.Message}");
            }
        }

        private static async Task<bool> EnsureNotificationPermissionAsync(bool requestPermission)
        {
#if ANDROID || IOS
            try
            {
                var notifications = LocalNotificationCenter.Current;
                if (await notifications.AreNotificationsEnabled())
                    return true;

                if (!requestPermission)
                    return false;

                await Microsoft.Maui.ApplicationModel.MainThread.InvokeOnMainThreadAsync(async () =>
                {
                    await notifications.RequestNotificationPermission();
                });

                return await notifications.AreNotificationsEnabled();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Notification Permission Hatası: {ex.Message}");
                return false;
            }
#else
            return await Task.FromResult(true);
#endif
        }

        private static void CancelStalePrayerNotifications(DateTime today, int days)
        {
            var ids = new List<int>();

            bool migrateLegacyIds = !Preferences.Default.Get(DateBasedIdsMigratedKey, false);
            if (migrateLegacyIds)
            {
                // Previous releases used 1000 + prayer index + 100 * day offset.
                for (int offset = 0; offset < ScheduleWindowDays; offset++)
                {
                    for (int prayerIndex = ImsakIndex; prayerIndex <= YatsiIndex; prayerIndex++)
                        ids.Add(1000 + prayerIndex + 100 * offset);
                }
            }

            int futureDays = Math.Max(ScheduleWindowDays, days);
            for (int prayerIndex = ImsakIndex; prayerIndex <= YatsiIndex; prayerIndex++)
            {
                if (Preferences.Default.Get($"Notification_{GetCanonicalKey(prayerIndex)}", true))
                    continue;

                for (int offset = -ScheduleWindowDays; offset < futureDays; offset++)
                    ids.Add(GetNotificationId(today.AddDays(offset), prayerIndex));
            }

            if (ids.Count > 0)
                CancelPrayerNotifications(ids.ToArray());

            if (migrateLegacyIds)
                Preferences.Default.Set(DateBasedIdsMigratedKey, true);
        }

        private static void CancelPrayerNotifications(params int[] notificationIds)
        {
#if ANDROID
            InexactPrayerAlarm.Cancel(notificationIds);
#endif
            LocalNotificationCenter.Current.Cancel(notificationIds);
        }

        public async Task ShowPersistentNotificationAsync(string title, string message, DateTime? countdownTo = null)
        {
            try
            {
                _persistentCountdownTarget = countdownTo;
#if ANDROID
                var context = global::Android.App.Application.Context;
                if (OperatingSystem.IsAndroidVersionAtLeast(26))
                {
                    var channel = new global::Android.App.NotificationChannel(
                        "persistent_channel",
                        "Sürekli Bildirim",
                        global::Android.App.NotificationImportance.Low)
                    {
                        Description = "Vakitleri gösteren sürekli bildirim",
                        LockscreenVisibility = global::Android.App.NotificationVisibility.Public
                    };
                    channel.EnableVibration(false);
                    channel.SetSound(null, null);
                    channel.SetShowBadge(false);

                    var systemManager = (global::Android.App.NotificationManager?)context.GetSystemService(global::Android.Content.Context.NotificationService);
                    systemManager?.CreateNotificationChannel(channel);
                }

                var notificationManager = AndroidX.Core.App.NotificationManagerCompat.From(context);
                if (!notificationManager.AreNotificationsEnabled())
                {
                    System.Diagnostics.Debug.WriteLine("⚠️ Bildirim izni kapalı, sürekli bildirim gösterilemedi");
                    return;
                }

                var intent = new global::Android.Content.Intent(context, typeof(MainActivity));
                intent.SetFlags(global::Android.Content.ActivityFlags.NewTask | global::Android.Content.ActivityFlags.ClearTop);
                var pendingIntent = global::Android.App.PendingIntent.GetActivity(
                    context,
                    0,
                    intent,
                    global::Android.App.PendingIntentFlags.Immutable | global::Android.App.PendingIntentFlags.UpdateCurrent);

                var builder = new AndroidX.Core.App.NotificationCompat.Builder(context, "persistent_channel")
                    .SetContentTitle(title)
                    .SetContentText(message)
                    .SetStyle(new AndroidX.Core.App.NotificationCompat.BigTextStyle().BigText(message))
                    .SetSmallIcon(global::hadis.Resource.Mipmap.appicon)
                    .SetContentIntent(pendingIntent)
                    .SetOngoing(true)
                    .SetAutoCancel(false)
                    .SetOnlyAlertOnce(true)
                    .SetPriority(AndroidX.Core.App.NotificationCompat.PriorityLow)
                    .SetCategory(AndroidX.Core.App.NotificationCompat.CategoryStatus)
                    .SetVisibility(AndroidX.Core.App.NotificationCompat.VisibilityPublic);

                if (countdownTo.HasValue)
                {
                    // Geri sayımı sistem çizer: uygulama arka plandayken ya da kapalıyken de doğru kalır.
                    builder.SetShowWhen(true)
                        .SetWhen(new DateTimeOffset(countdownTo.Value).ToUnixTimeMilliseconds())
                        .SetUsesChronometer(true)
                        .SetChronometerCountDown(true);

                    // Sayaç sıfırlanınca bir sonraki vakte geçmek için bildirimi vakit anında yenile.
                    PersistentNotificationRefreshReceiver.Schedule(context, countdownTo.Value.AddSeconds(1));
                }
                else
                {
                    builder.SetShowWhen(false);
                    PersistentNotificationRefreshReceiver.Cancel(context);
                }

                notificationManager.Notify(ID_PERSISTENT, builder.Build());
                System.Diagnostics.Debug.WriteLine($"📌 Sürekli bildirim güncellendi: {title}");
                await Task.CompletedTask;
#elif IOS
                if (await LocalNotificationCenter.Current.AreNotificationsEnabled() == false)
                {
                    await Microsoft.Maui.ApplicationModel.MainThread.InvokeOnMainThreadAsync(async () =>
                    {
                        await LocalNotificationCenter.Current.RequestNotificationPermission();
                    });
                }

                var request = new NotificationRequest
                {
                    NotificationId = ID_PERSISTENT,
                    Title = countdownTo.HasValue ? $"{title} ({countdownTo.Value:HH:mm})" : title,
                    Description = message,
                    Sound = null,
                };

                await LocalNotificationCenter.Current.Show(request);
#endif
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Persistent Notification Hatası: {ex.Message}");
            }
        }

        public void CancelPersistentNotification()
        {
            _persistentCountdownTarget = null;
#if ANDROID
            try
            {
                var context = global::Android.App.Application.Context;
                PersistentNotificationRefreshReceiver.Cancel(context);
                AndroidX.Core.App.NotificationManagerCompat.From(context).Cancel(ID_PERSISTENT);
                System.Diagnostics.Debug.WriteLine("🗑️ Sürekli bildirim iptal edildi");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Sürekli bildirim iptal hatası: {ex.Message}");
            }
#else
            LocalNotificationCenter.Current.Cancel(ID_PERSISTENT);
            System.Diagnostics.Debug.WriteLine("🗑️ Sürekli bildirim iptal edildi");
#endif
        }

        private static int GetNotificationId(DateTime date, int prayerIndex)
        {
            int dateCode = date.Year * 10000 + date.Month * 100 + date.Day;
            return dateCode * 10 + prayerIndex;
        }

        private static int GetPrayerIndex(string prayerName)
        {
            var normalized = prayerName.Normalize()
                .Replace('İ', 'I')
                .ToLowerInvariant()
                .Replace('ı', 'i')
                .Replace('ş', 's')
                .Replace('ğ', 'g')
                .Replace('ü', 'u')
                .Replace('ö', 'o')
                .Replace('ç', 'c');

            if (normalized.Contains("imsak")) return ImsakIndex;
            if (normalized.Contains("gunes")) return GunesIndex;
            if (normalized.Contains("ogle")) return OgleIndex;
            if (normalized.Contains("ikindi")) return IkindiIndex;
            if (normalized.Contains("aksam")) return AksamIndex;
            if (normalized.Contains("yatsi")) return YatsiIndex;

            return 0;
        }

        private static string GetTurkishDisplayName(int prayerIndex)
        {
            return prayerIndex switch
            {
                ImsakIndex => "İmsak",
                GunesIndex => "Güneş",
                OgleIndex => "Öğle",
                IkindiIndex => "İkindi",
                AksamIndex => "Akşam",
                YatsiIndex => "Yatsı",
                _ => ""
            };
        }

        private static string GetCanonicalKey(int prayerIndex)
        {
            switch (prayerIndex)
            {
                case ImsakIndex: return "Imsak";
                case GunesIndex: return "Gunes";
                case OgleIndex: return "Ogle";
                case IkindiIndex: return "Ikindi";
                case AksamIndex: return "Aksam";
                case YatsiIndex: return "Yatsi";
                default: return "";
            }
        }
    }
}

