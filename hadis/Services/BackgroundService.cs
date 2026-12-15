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
            var state = ResolveBackground();
            ApplyVisuals(image, overlay, state);
            if (applyBarColors) ApplyBarColors(state.StatusBar, state.TabBar);
            return (state.Theme, state.IsBright);
        }

        internal readonly record struct BackgroundState(
            string Theme, string Image, bool IsBright, string StatusBar, string TabBar);

        internal static BackgroundState ResolveBackground()
        {
            string theme = Preferences.Default.Get(AppConstants.PREF_APP_THEME, AppConstants.THEME_SYSTEM);
            if (theme == AppConstants.THEME_LIGHT)
                return new(theme, "kuran_light.webp", true, "#FFFFFF", "#FFFFFF");

            if (theme == "PitchBlack")
                return new(theme, "kuranarkaplan.webp", false, "#000000", "#000000");

            var now = DateTime.Now;
            var info = TimeBasedBackgroundConfig.GetBackgroundForTime(now.Hour, now.Minute);
            return new(theme, info.Image, TimeBasedBackgroundConfig.IsBackgroundBright(info.Image),
                info.StatusBarColor, info.TabBarColor);
        }

        internal static void ApplyVisuals(Image image, Grid overlay, BackgroundState state)
        {
            SetImage(image, state.Image);
            SetOverlay(overlay, state.Theme == "PitchBlack" ? PitchBlackOverlay : null);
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

        internal void ApplyBarColors(string statusBar, string tabBar)
        {
            _statusBarService.SetStatusBarColor(statusBar);
            _tabBarService.SetTabBarColor(tabBar);
        }
    }
}
