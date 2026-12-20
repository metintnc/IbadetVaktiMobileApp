using Android.Content;
using hadis.Services;

namespace hadis.Platforms.Android.Services
{
    /// <summary>
    /// Broadcast alıcılarından (günlük alarm, cihaz açılışı, paket güncellemesi) çağrılır:
    /// 7 günlük namaz bildirimlerini ve açıksa kalıcı bildirimi uygulama ekranı açılmadan yeniden kurar.
    /// </summary>
    internal static class NotificationRescheduler
    {
        internal static async Task RunAsync(Context context)
        {
            try
            {
                var notificationService = GetNotificationService(context);
                if (notificationService == null)
                    return;

                await notificationService.ScheduleMultiDayNotificationsAsync(7, requestPermission: false);
                await notificationService.RefreshPersistentNotificationAsync();
                System.Diagnostics.Debug.WriteLine("✅ Arka plan bildirim zamanlaması tamamlandı");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Arka plan zamanlama hatası: {ex.Message}");
            }
        }

        /// <summary>Yalnızca kalıcı bildirimi yeniler (vakit anında sonraki vakte geçmek için).</summary>
        internal static async Task RefreshPersistentAsync(Context context)
        {
            try
            {
                var notificationService = GetNotificationService(context);
                if (notificationService == null)
                    return;

                await notificationService.RefreshPersistentNotificationAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Kalıcı bildirim yenileme hatası: {ex.Message}");
            }
        }

        private static NotificationService? GetNotificationService(Context context)
        {
            if (!AndroidX.Core.App.NotificationManagerCompat.From(context).AreNotificationsEnabled())
                return null;

            // MauiApplication.Current, süreç alıcı için başlatıldığında da hazırdır.
            var services = MauiApplication.Current?.Services
                           ?? App.Current?.Handler?.MauiContext?.Services;

            if (services?.GetService<IAppNotificationService>() is NotificationService notificationService)
                return notificationService;

            System.Diagnostics.Debug.WriteLine("❌ Bildirim servisi bulunamadı");
            return null;
        }
    }
}
