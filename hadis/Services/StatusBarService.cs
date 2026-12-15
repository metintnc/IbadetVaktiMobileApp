using hadis.Helpers;

#if ANDROID
using Android.Views;
using AndroidX.Core.View;
#endif

namespace hadis.Services
{
    public class StatusBarService
    {
#if ANDROID
        private string? _lastHex;
        private bool _lightBackground;
        private Android.Graphics.Color _legacyColor;
#endif

        public void SetStatusBarColor(string hexColor)
        {
#if ANDROID
            if (MainThread.IsMainThread)
                ApplyColor(hexColor);
            else
                MainThread.BeginInvokeOnMainThread(() => ApplyColor(hexColor));
#endif
        }

#if ANDROID
        private void ApplyColor(string hexColor)
        {
            try
            {
                var window = Platform.CurrentActivity?.Window;
                if (window == null) return;

                if (_lastHex != hexColor)
                {
                    if (!OperatingSystem.IsAndroidVersionAtLeast(35))
                        _legacyColor = Android.Graphics.Color.ParseColor(hexColor);
                    _lightBackground = hexColor.IsLightColor();
                    _lastHex = hexColor;
                }

                // Diğer sayfalar ve tema değişiklikleri Window değerlerini doğrudan değiştirebilir.
                if (!OperatingSystem.IsAndroidVersionAtLeast(35) && window.StatusBarColor != _legacyColor)
                    window.SetStatusBarColor(_legacyColor);

                if (OperatingSystem.IsAndroidVersionAtLeast(30) && window.InsetsController is { } controller)
                {
                    const int mask = (int)WindowInsetsControllerAppearance.LightStatusBars;
                    if (((int)controller.SystemBarsAppearance & mask) != (_lightBackground ? mask : 0))
                        controller.SetSystemBarsAppearance(_lightBackground ? mask : 0, mask);
                }
                else
                {
                    var compat = WindowCompat.GetInsetsController(window, window.DecorView);
                    if (compat != null && compat.AppearanceLightStatusBars != _lightBackground)
                        compat.AppearanceLightStatusBars = _lightBackground;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Status bar renk ayarlama hatası: {ex.Message}");
            }
        }
#endif
    }
}
