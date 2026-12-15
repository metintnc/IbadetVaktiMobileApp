namespace hadis.Services
{
    public class TabBarService
    {
        private string? _lastHex;
        private Color? _lastColor;

        public void SetTabBarColor(string hexColor)
        {
            if (!MainThread.IsMainThread)
            {
                MainThread.BeginInvokeOnMainThread(() => SetTabBarColor(hexColor));
                return;
            }

            try
            {
                if (_lastColor == null || _lastHex != hexColor)
                {
                    _lastColor = Color.FromArgb(hexColor);
                    _lastHex = hexColor;
                }

                SetTabBarColor(_lastColor);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"TabBar renk ayarlama hatası: {ex.Message}");
            }
        }

        public void SetTabBarColor(Color color)
        {
            if (!MainThread.IsMainThread)
            {
                MainThread.BeginInvokeOnMainThread(() => SetTabBarColor(color));
                return;
            }

            if (Shell.Current is { } shell && !color.Equals(Shell.GetTabBarBackgroundColor(shell)))
                Shell.SetTabBarBackgroundColor(shell, color);
        }
    }
}
