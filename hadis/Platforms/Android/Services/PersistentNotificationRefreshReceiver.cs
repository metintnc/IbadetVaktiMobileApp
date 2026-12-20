using Android.App;
using Android.Content;
using Android.OS;

namespace hadis.Platforms.Android.Services
{
    /// <summary>
    /// Kalıcı bildirimin geri sayımı sistem tarafından çizilir (kronometre). Sayaç vakte ulaşınca bir
    /// sonraki vakte geçilmesi için bu alarm, vakit anında bildirimi yeniler. Uygulama kapalı olsa da çalışır.
    /// </summary>
    [BroadcastReceiver(Enabled = true, Exported = false)]
    public class PersistentNotificationRefreshReceiver : BroadcastReceiver
    {
        private const int RequestCode = 7778;

        public override void OnReceive(Context? context, Intent? intent)
        {
            if (context == null) return;

            var pendingResult = GoAsync();
            _ = Task.Run(async () =>
            {
                try
                {
                    await NotificationRescheduler.RefreshPersistentAsync(context);
                }
                finally
                {
                    pendingResult?.Finish();
                }
            });
        }

        /// <summary>Verilen ana yenileme alarmı kurar (önceki alarm yerine geçer).</summary>
        internal static void Schedule(Context context, DateTime when)
        {
            try
            {
                var alarmManager = (AlarmManager?)context.GetSystemService(Context.AlarmService);
                var pendingIntent = CreatePendingIntent(context);
                if (alarmManager == null || pendingIntent == null) return;

                long triggerAtMillis = new DateTimeOffset(when).ToUnixTimeMilliseconds();
                // Uyandırmayan (RTC) alarm yeterli: ekran kapalıyken bildirimi görecek kimse yok,
                // cihaz uyandığında zaten hemen tetiklenir. Tam alarm izni de gerekmez.
                alarmManager.SetAndAllowWhileIdle(AlarmType.Rtc, triggerAtMillis, pendingIntent);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Kalıcı bildirim alarmı kurulamadı: {ex.Message}");
            }
        }

        internal static void Cancel(Context context)
        {
            try
            {
                var alarmManager = (AlarmManager?)context.GetSystemService(Context.AlarmService);
                var pendingIntent = CreatePendingIntent(context);
                if (alarmManager == null || pendingIntent == null) return;

                alarmManager.Cancel(pendingIntent);
                pendingIntent.Cancel();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Kalıcı bildirim alarmı iptal edilemedi: {ex.Message}");
            }
        }

        private static PendingIntent? CreatePendingIntent(Context context)
        {
            var intent = new Intent(context, typeof(PersistentNotificationRefreshReceiver));
            return PendingIntent.GetBroadcast(
                context,
                RequestCode,
                intent,
                PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
        }
    }
}
