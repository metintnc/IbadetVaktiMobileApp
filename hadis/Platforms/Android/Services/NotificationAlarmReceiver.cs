using Android.Content;

namespace hadis.Platforms.Android.Services
{
    /// <summary>
    /// AlarmManager tarafından günde 1 kez tetiklenen BroadcastReceiver.
    /// Bildirimleri arka planda yeniden zamanlar.
    /// </summary>
    [BroadcastReceiver(Enabled = true, Exported = false)]
    public class NotificationAlarmReceiver : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            if (context == null) return;

            // Arka plan işi bitene kadar Android'in process'i sonlandırmasını önlemek için GoAsync çağrılır
            var pendingResult = GoAsync();

            try
            {
                System.Diagnostics.Debug.WriteLine("⏰ Günlük bildirim alarmı tetiklendi");

                // Bir sonraki günün alarmını önce kur: zamanlama başarısız olsa bile zincir kopmasın
                NotificationAlarmHelper.ScheduleDailyAlarm(context);

                _ = Task.Run(async () =>
                {
                    try
                    {
                        await NotificationRescheduler.RunAsync(context);
                    }
                    finally
                    {
                        pendingResult?.Finish();
                    }
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ AlarmReceiver hatası: {ex.Message}");
                pendingResult?.Finish();
            }
        }
    }
}
