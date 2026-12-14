using Android.App;
using Android.Content;
using Android.Provider;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Storage;

namespace hadis.Platforms.Android.Services
{
    public static class ExactAlarmPermission
    {
        private const string PromptShownKey = "ExactAlarmPromptShown";

        public static bool CanScheduleExact()
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(31))
                return true;

            var context = global::Android.App.Application.Context;
            var alarmManager = (AlarmManager?)context.GetSystemService(Context.AlarmService);
            return alarmManager?.CanScheduleExactAlarms() == true;
        }

        public static void OpenSettings()
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(31))
                return;

            var context = global::Android.App.Application.Context;
            using var intent = new Intent(Settings.ActionRequestScheduleExactAlarm);
            intent.SetData(global::Android.Net.Uri.Parse($"package:{context.PackageName}"));

            var activity = Platform.CurrentActivity;
            if (activity != null)
            {
                activity.StartActivity(intent);
            }
            else
            {
                intent.AddFlags(ActivityFlags.NewTask);
                context.StartActivity(intent);
            }
        }

        public static async Task PromptIfNeededAsync(Page page)
        {
            try
            {
                if (CanScheduleExact() || Preferences.Default.Get(PromptShownKey, false))
                    return;

                Preferences.Default.Set(PromptShownKey, true);
                bool openSettings = await page.DisplayAlert(
                    "Tam Vaktinde Ezan Bildirimi",
                    "Ezan bildirimlerinin dakika şaşmadan tam vaktinde gelmesi için 'Alarmlar ve hatırlatıcılar' iznine ihtiyaç vardır. İzin ayarlarını açmak ister misiniz?",
                    "Ayarları Aç",
                    "Daha Sonra");

                if (openSettings)
                    OpenSettings();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Exact alarm izin istemi hatası: {ex.Message}");
            }
        }
    }
}
