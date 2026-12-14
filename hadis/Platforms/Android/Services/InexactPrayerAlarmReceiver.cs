using Android.App;
using Android.Content;
using Microsoft.Maui.Storage;
using Plugin.LocalNotification;
using Plugin.LocalNotification.AndroidOption;
using System.Globalization;

namespace hadis.Platforms.Android.Services
{
    [BroadcastReceiver(Enabled = true, Exported = false)]
    public class InexactPrayerAlarmReceiver : BroadcastReceiver
    {
        public override async void OnReceive(Context? context, Intent? intent)
        {
            if (context == null || intent == null)
                return;

            var pendingResult = GoAsync();
            try
            {
                int notificationId = intent.GetIntExtra(InexactPrayerAlarm.NotificationIdKey, -1);
                long triggerAtMillis = intent.GetLongExtra(InexactPrayerAlarm.TriggerTimeKey, -1);
                if (!InexactPrayerAlarm.TryTake(context, notificationId, triggerAtMillis))
                    return;

                if (!Preferences.Default.Get("NotificationsEnabled", true))
                    return;

                await LocalNotificationCenter.Current.Show(new NotificationRequest
                {
                    NotificationId = notificationId,
                    Title = intent.GetStringExtra(InexactPrayerAlarm.TitleKey),
                    Description = intent.GetStringExtra(InexactPrayerAlarm.DescriptionKey),
                    ReturningData = intent.GetStringExtra(InexactPrayerAlarm.ReturningDataKey),
                    Android = new AndroidOptions
                    {
                        ChannelId = "prayer_times_channel",
                        Priority = AndroidPriority.High,
                        AutoCancel = true
                    }
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Inexact prayer notification failed: {ex.Message}");
            }
            finally
            {
                pendingResult?.Finish();
            }
        }
    }

    internal static class InexactPrayerAlarm
    {
        internal const string NotificationIdKey = "notificationId";
        internal const string TitleKey = "title";
        internal const string DescriptionKey = "description";
        internal const string ReturningDataKey = "returningData";
        internal const string TriggerTimeKey = "triggerAtMillis";

        private static readonly object Sync = new();
        private const long WindowLengthMillis = 10 * 60 * 1000;

        // Bildirim kimlikleri en fazla ~2.1e8 (yyyyMMdd*10+n) olduğundan 30. bit boştur;
        // ikinci (pencereli) alarm için çakışmayan bir istek kodu üretir.
        private static int WindowRequestCode(int notificationId) => notificationId | 0x40000000;

        internal static void Schedule(NotificationRequest request, DateTime notifyTime)
        {
            var context = global::Android.App.Application.Context;
            var alarmManager = GetAlarmManager(context);
            long triggerAtMillis = new DateTimeOffset(notifyTime).ToUnixTimeMilliseconds();

            using var intent = new Intent(context, typeof(InexactPrayerAlarmReceiver));
            intent.PutExtra(NotificationIdKey, request.NotificationId);
            intent.PutExtra(TitleKey, request.Title);
            intent.PutExtra(DescriptionKey, request.Description);
            intent.PutExtra(ReturningDataKey, request.ReturningData);
            intent.PutExtra(TriggerTimeKey, triggerAtMillis);

            lock (Sync)
            {
                using var pendingIntent = PendingIntent.GetBroadcast(
                    context, request.NotificationId, intent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)
                    ?? throw new InvalidOperationException("Could not create the prayer alarm PendingIntent.");

                var settings = GetPendingAlarms(context);
                using var editor = settings.Edit()!;
                editor.PutLong(GetKey(request.NotificationId), triggerAtMillis);
                editor.Apply();

                try
                {
                    // Doze sırasında da çalışır ama Android uzak tarihli alarmlara ~1 saatlik pencere verir.
                    alarmManager.SetAndAllowWhileIdle(AlarmType.RtcWakeup, triggerAtMillis, pendingIntent);

                    // Cihaz uyanıkken en fazla 10 dk gecikmeyle çalışır (Android 12+ izinsiz en dar pencere).
                    // Hangisi önce çalarsa TryTake bildirimi bir kez gösterir.
                    using var windowIntent = PendingIntent.GetBroadcast(
                        context, WindowRequestCode(request.NotificationId), intent,
                        PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
                    if (windowIntent != null)
                        alarmManager.SetWindow(AlarmType.RtcWakeup, triggerAtMillis, WindowLengthMillis, windowIntent);
                }
                catch
                {
                    Cancel(request.NotificationId);
                    throw;
                }
            }
        }

        internal static void Cancel(params int[] notificationIds)
        {
            CancelPending(notificationIds);
        }

        internal static void CancelAll()
        {
            CancelPending(null);
        }

        private static void CancelPending(IEnumerable<int>? notificationIds)
        {
            lock (Sync)
            {
                var context = global::Android.App.Application.Context;
                var settings = GetPendingAlarms(context);
                // Persisted IDs also cover alarms scheduled before the current process started.
                var ids = notificationIds ?? settings.All!.Keys.Select(key => int.Parse(key, CultureInfo.InvariantCulture));
                var alarmManager = GetAlarmManager(context);
                using var intent = new Intent(context, typeof(InexactPrayerAlarmReceiver));
                using var editor = settings.Edit()!;

                foreach (int id in ids)
                {
                    foreach (int requestCode in new[] { id, WindowRequestCode(id) })
                    {
                        using var pendingIntent = PendingIntent.GetBroadcast(
                            context, requestCode, intent, PendingIntentFlags.NoCreate | PendingIntentFlags.Immutable);
                        if (pendingIntent != null)
                        {
                            alarmManager.Cancel(pendingIntent);
                            pendingIntent.Cancel();
                        }
                    }

                    editor.Remove(GetKey(id));
                }

                editor.Apply();
            }
        }

        internal static bool TryTake(Context context, int notificationId, long triggerAtMillis)
        {
            if (notificationId <= 0 || triggerAtMillis <= 0)
                return false;

            lock (Sync)
            {
                var settings = GetPendingAlarms(context);
                string key = GetKey(notificationId);
                if (settings.GetLong(key, -1) != triggerAtMillis)
                    return false;

                using var editor = settings.Edit()!;
                editor.Remove(key);
                editor.Apply();
                return true;
            }
        }

        private static string GetKey(int id) => id.ToString(CultureInfo.InvariantCulture);

        private static AlarmManager GetAlarmManager(Context context) =>
            (AlarmManager?)context.GetSystemService(Context.AlarmService)
            ?? throw new InvalidOperationException("Android AlarmManager is unavailable.");

        private static ISharedPreferences GetPendingAlarms(Context context) =>
            context.GetSharedPreferences("InexactPrayerAlarms", FileCreationMode.Private)
            ?? throw new InvalidOperationException("Could not open the prayer alarm preferences.");
    }
}
