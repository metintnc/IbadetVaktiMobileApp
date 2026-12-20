using hadis.Models;

namespace hadis.Services
{
    public interface IAppNotificationService
    {
        Task InitializeAsync();
        Task ScheduleNotificationsAsync(Dictionary<string, DateTime> prayerTimes, int dayOffset = 0);
        void CancelAllNotifications();
        Task RescheduleAllAsync();
        Task ScheduleMultiDayNotificationsAsync(int days = 3);

        // Persistent Notification
        /// <param name="countdownTo">Verilirse bildirim bu ana kadar sayaçla geri sayar ve o anda yeniden kurulur.</param>
        Task ShowPersistentNotificationAsync(string title, string message, DateTime? countdownTo = null);
        /// <summary>Verilen vakitlerle kalıcı bildirimi günceller ve bir sonraki vakitte yenilenmesini ayarlar.</summary>
        Task UpdatePersistentNotificationAsync(Dictionary<string, DateTime> prayerTimes);
        /// <summary>Kayıtlı konumun vakitlerini bulup kalıcı bildirimi günceller. Gösterilemediyse false döner.</summary>
        Task<bool> RefreshPersistentNotificationAsync();
        /// <summary>Kalıcı bildirimdeki geri sayımın bittiği an; sayaç yoksa null.</summary>
        DateTime? PersistentCountdownTarget { get; }
        void CancelPersistentNotification();
    }
}
