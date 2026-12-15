namespace hadis.Helpers
{
    /// <summary>
    /// Uygulama genelinde kullanılan sabit değerler
    /// </summary>
    public static class AppConstants
    {
        // Timer Ayarları
        public const int TIMER_INTERVAL_MS = 1000;

        // Parlaklık Hesaplama
        public const int BRIGHTNESS_THRESHOLD = 128;
        public const double RED_LUMINANCE_COEFFICIENT = 0.299;
        public const double GREEN_LUMINANCE_COEFFICIENT = 0.587;
        public const double BLUE_LUMINANCE_COEFFICIENT = 0.114;

        // Glassmorphism Ayarları
        public const float GLASSMORPHISM_ALPHA_START = 0.3f;
        public const float GLASSMORPHISM_ALPHA_END = 0.2f;

        // Preferences Keys
        public const string PREF_APP_THEME = "AppTheme";
        public const string PREF_ADDED_CITIES = "AddedCities";

        // Tema Değerleri
        public const string THEME_SYSTEM = "System";
        public const string THEME_LIGHT = "Light";
        public const string THEME_DARK = "Dark";
    }
}
