using Android.Content;

namespace hadis.Platforms.Android.Services
{
    /// <summary>
    /// Cihaz yeniden başlayınca AlarmManager kayıtları silinir. Günlük alarmın yanında, yaklaşık-alarm
    /// yolundaki namaz bildirimleri ve kalıcı bildirim de hemen yeniden kurulur; yoksa ilk 03:00'e
    /// ya da uygulama açılana kadar ezan bildirimi gelmezdi. Sistem yayınları dışarıdan alınmaz.
    /// </summary>
    [BroadcastReceiver(Enabled = true, Exported = false)]
    [global::Android.App.IntentFilter(new[]
    {
        Intent.ActionBootCompleted,
        "android.intent.action.MY_PACKAGE_REPLACED",
        "android.intent.action.QUICKBOOT_POWERON"
    })]
    public class BootCompletedReceiver : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            if (context == null ||
                intent?.Action is not (Intent.ActionBootCompleted or
                    "android.intent.action.MY_PACKAGE_REPLACED" or
                    "android.intent.action.QUICKBOOT_POWERON"))
                return;

            NotificationAlarmHelper.ScheduleDailyAlarm(context);

            var pendingResult = GoAsync();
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
    }
}
