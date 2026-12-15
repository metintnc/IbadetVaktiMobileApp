using System.Text.Json;
using hadis.Helpers;
using hadis.Models;

namespace hadis.Services
{
    public class BackgroundService
    {
        private static readonly Color PitchBlackOverlay = Colors.Black.WithAlpha(0.45f);
        private static readonly Color BrightOverlay = Colors.Black.WithAlpha(AppConstants.BRIGHT_OVERLAY_OPACITY);
        private static readonly Color DarkOverlay = Colors.Black.WithAlpha(AppConstants.DARK_OVERLAY_OPACITY);

        private readonly StatusBarService _statusBarService;
        private readonly TabBarService _tabBarService;
        private string? _customJson;
        private CustomTheme? _customTheme;

        public BackgroundService(StatusBarService statusBarService, TabBarService tabBarService)
        {
            _statusBarService = statusBarService;
            _tabBarService = tabBarService;
        }

        // Sayfalar oluşturulurken sadece görseli hazırla. Çubuklar aktif sayfaya aittir.
        public (string Theme, CustomTheme? Custom, bool IsBright) ApplyBackground(
            Image image, Grid overlay, bool applyBarColors = true)
        {
            string theme = Preferences.Default.Get(AppConstants.PREF_APP_THEME, AppConstants.THEME_SYSTEM);
            if (theme == AppConstants.THEME_CUSTOM)
            {
                var custom = GetCustomTheme();
                if (!string.IsNullOrEmpty(custom?.BackgroundImage))
                    ApplyCustomBackground(image, overlay, custom.BackgroundImage, applyBarColors);

                return (theme, custom, false);
            }

            if (theme == AppConstants.THEME_LIGHT)
            {
                SetImage(image, "kuran_light.webp");
                SetOverlay(overlay, null);
                if (applyBarColors) ApplyBarColors("#FFFFFF", "#FFFFFF");
                return (theme, null, true);
            }

            if (theme == "PitchBlack")
            {
                SetImage(image, "kuranarkaplan.webp");
                SetOverlay(overlay, PitchBlackOverlay);
                if (applyBarColors) ApplyBarColors("#000000", "#000000");
                return (theme, null, false);
            }

            var now = DateTime.Now;
            var info = TimeBasedBackgroundConfig.GetBackgroundForTime(now.Hour, now.Minute);
            SetImage(image, info.Image);
            SetOverlay(overlay, null);
            if (applyBarColors) ApplyBarColors(info.StatusBarColor, info.TabBarColor);
            return (theme, null, TimeBasedBackgroundConfig.IsBackgroundBright(info.Image));
        }

        private CustomTheme? GetCustomTheme()
        {
            string json = Preferences.Default.Get(AppConstants.PREF_CUSTOM_THEME, string.Empty);
            if (_customJson == json) return _customTheme;

            _customJson = json;
            try
            {
                _customTheme = string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<CustomTheme>(json);
            }
            catch (JsonException ex)
            {
                System.Diagnostics.Debug.WriteLine($"Özel tema okunamadı: {ex.Message}");
                _customTheme = null;
            }
            return _customTheme;
        }

        private void ApplyCustomBackground(Image image, Grid overlay, string value, bool applyBarColors)
        {
            bool hideImage = value.StartsWith("gradient_", StringComparison.Ordinal) || value.StartsWith('#');
            if (hideImage)
            {
                if (image.IsVisible) image.IsVisible = false;
            }
            else
            {
                SetImage(image, value);
            }

            SetOverlay(overlay, TimeBasedBackgroundConfig.IsBackgroundBright(value) ? BrightOverlay : DarkOverlay);

            if (applyBarColors)
                ApplyBarColors(TimeBasedBackgroundConfig.GetStatusBarColorForCustomBackground(value),
                    TimeBasedBackgroundConfig.GetTabBarColorForCustomBackground(value));
        }

        private static void SetImage(Image image, string file)
        {
            // Kaynağı sayfanın kendisinde karşılaştır. Özel temadan dönüşte de geçerlidir.
            // Paketli WebP dosyaları doğrudan Android drawable önbelleğini kullanır.
            if (image.Source is not FileImageSource source || source.File != file)
                image.Source = ImageSource.FromFile(file);

            if (!image.IsVisible) image.IsVisible = true;
        }

        private static void SetOverlay(Grid overlay, Color? color)
        {
            if (color != null && (overlay.Background is not SolidColorBrush brush || !color.Equals(brush.Color)))
                overlay.Background = new SolidColorBrush(color);

            bool visible = color != null;
            if (overlay.IsVisible != visible) overlay.IsVisible = visible;
        }

        private void ApplyBarColors(string statusBar, string tabBar)
        {
            _statusBarService.SetStatusBarColor(statusBar);
            _tabBarService.SetTabBarColor(tabBar);
        }
    }
}
