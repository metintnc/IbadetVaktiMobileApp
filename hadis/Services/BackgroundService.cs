using hadis.Helpers;

namespace hadis.Services
{
    public class BackgroundService
    {
        private static readonly Color PitchBlackOverlay = Colors.Black.WithAlpha(0.45f);

        private readonly StatusBarService _statusBarService;
        private readonly TabBarService _tabBarService;

        public BackgroundService(StatusBarService statusBarService, TabBarService tabBarService)
        {
            _statusBarService = statusBarService;
            _tabBarService = tabBarService;
        }

        // Sayfalar oluşturulurken sadece görseli hazırla. Çubuklar aktif sayfaya aittir.
        public (string Theme, bool IsBright) ApplyBackground(
            Image image, Grid overlay, bool applyBarColors = true)
        {
            string theme = Preferences.Default.Get(AppConstants.PREF_APP_THEME, AppConstants.THEME_SYSTEM);

            if (theme == AppConstants.THEME_LIGHT)
            {
                SetImage(image, "kuran_light.webp");
                SetOverlay(overlay, null);
                if (applyBarColors) ApplyBarColors("#FFFFFF", "#FFFFFF");
                return (theme, true);
            }

            if (theme == "PitchBlack")
            {
                SetImage(image, "kuranarkaplan.webp");
                SetOverlay(overlay, PitchBlackOverlay);
                if (applyBarColors) ApplyBarColors("#000000", "#000000");
                return (theme, false);
            }

            var now = DateTime.Now;
            var info = TimeBasedBackgroundConfig.GetBackgroundForTime(now.Hour, now.Minute);
            SetImage(image, info.Image);
            SetOverlay(overlay, null);
            if (applyBarColors) ApplyBarColors(info.StatusBarColor, info.TabBarColor);
            return (theme, TimeBasedBackgroundConfig.IsBackgroundBright(info.Image));
        }

        private static void SetImage(Image image, string file)
        {
            // Kaynağı sayfanın kendisinde karşılaştır.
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
