using Android.Content;

namespace hadis.Platforms.Android.Services
{
    [BroadcastReceiver(Enabled = true, Exported = true)]
    [global::Android.App.IntentFilter(new[] { Intent.ActionBootCompleted, "android.intent.action.MY_PACKAGE_REPLACED" })]
    public class BootCompletedReceiver : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            if (context != null &&
                intent?.Action is Intent.ActionBootCompleted or "android.intent.action.MY_PACKAGE_REPLACED")
            {
                NotificationAlarmHelper.ScheduleDailyAlarm(context);
            }
        }
    }
}
