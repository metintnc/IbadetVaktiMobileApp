using System.Timers;

namespace hadis.Services
{
    /// <summary>
    /// Uygulama açıkken kalıcı bildirimi vakit değiştiğinde yeniler. Geri sayımı bildirimin kendi
    /// sayacı çizer; bu sınıf yalnızca sayaç bitince bir sonraki vakte geçer. Uygulama kapalıyken
    /// aynı işi <c>PersistentNotificationRefreshReceiver</c> alarmı yapar.
    /// </summary>
    public class PersistentNotificationUpdater
    {
        private static System.Timers.Timer? _updateTimer;
        private static IAppNotificationService? _notificationService;
        private static readonly object _lock = new object();
        private static readonly SemaphoreSlim _updateGate = new(1, 1);

        public static void StartUpdating(IAppNotificationService notificationService)
        {
            lock (_lock)
            {
                // Önceki timer'ı temizle
                StopUpdating();

                _notificationService = notificationService;

                // Sayaç bitişini yarım dakikada bir kontrol et
                _updateTimer = new System.Timers.Timer(30000);
                _updateTimer.Elapsed += OnTimerElapsed;
                _updateTimer.AutoReset = true;
                _updateTimer.Start();

                System.Diagnostics.Debug.WriteLine("📢 Sürekli bildirim güncelleyici başlatıldı");
            }
        }

        /// <summary>Uygulama arka plana geçince timer'ı durdurur; servis referansı korunur.</summary>
        public static void StopUpdating()
        {
            lock (_lock)
            {
                if (_updateTimer != null)
                {
                    _updateTimer.Stop();
                    _updateTimer.Elapsed -= OnTimerElapsed;
                    _updateTimer.Dispose();
                    _updateTimer = null;
                    System.Diagnostics.Debug.WriteLine("🛑 Sürekli bildirim güncelleyici durduruldu");
                }
            }
        }

        /// <summary>Uygulama ön plana dönünce timer'ı yeniden başlatır ve bildirimi hemen tazeler.</summary>
        public static void ResumeUpdating()
        {
            IAppNotificationService? service;
            lock (_lock)
            {
                service = _notificationService;
            }

            if (service == null || !Preferences.Default.Get("PersistentNotificationEnabled", false))
                return;

            StartUpdating(service);
            _ = RefreshAsync(force: true);
        }

        private static void OnTimerElapsed(object? sender, ElapsedEventArgs e)
        {
            _ = RefreshAsync(force: false);
        }

        private static async Task RefreshAsync(bool force)
        {
            IAppNotificationService? service;
            lock (_lock)
            {
                service = _notificationService;
            }

            if (service == null)
                return;

            if (!Preferences.Default.Get("PersistentNotificationEnabled", false))
                return;

            // Sayaç hâlâ geçerliyse bildirime dokunma
            if (!force && service.PersistentCountdownTarget is { } target && DateTime.Now < target)
                return;

            if (!await _updateGate.WaitAsync(0))
                return;

            try
            {
                await service.RefreshPersistentNotificationAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Sürekli bildirim güncelleme hatası: {ex.Message}");
            }
            finally
            {
                _updateGate.Release();
            }
        }
    }
}
