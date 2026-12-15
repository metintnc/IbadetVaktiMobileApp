using Microsoft.Maui.Platform;

#if ANDROID
using Android.Widget;
#elif IOS || MACCATALYST
using UIKit;
#endif

namespace hadis.Controls
{
    public partial class CustomTabBar : Microsoft.Maui.Controls.ContentView
    {
        public static readonly BindableProperty CurrentTabProperty =
            BindableProperty.Create(nameof(CurrentTab), typeof(string), typeof(CustomTabBar), "Vakitler",
                propertyChanged: OnCurrentTabChanged);

        public string CurrentTab
        {
            get => (string)GetValue(CurrentTabProperty);
            set => SetValue(CurrentTabProperty, value);
        }

        private static readonly Color ActiveColor = Color.FromArgb("#67E8F9");
        private static readonly Color InactiveColor = Color.FromArgb("#F1F5F9");
        private readonly (string Key, Image Icon, Label Title, Microsoft.Maui.Controls.Shapes.Shape Dot)[] _tabs;

        public CustomTabBar()
        {
            InitializeComponent();
            _tabs =
            [
                ("Vakitler", ImgVakitler, LblVakitler, DotVakitler),
                ("Kutuphane", ImgKutuphane, LblKutuphane, DotKutuphane),
                ("Kible", ImgKible, LblKible, DotKible),
                ("Zikir", ImgZikir, LblZikir, DotZikir),
                ("Ayarlar", ImgAyarlar, LblAyarlar, DotDotAyarlar)
            ];

            // Her ikon için tek abonelik. Handler yenilendiğinde güncel rengi kullan.
            foreach (var tab in _tabs)
                tab.Icon.HandlerChanged += (_, _) => SetNativeTint(tab.Icon, tab.Title.TextColor);

            UpdateTabStates();
        }

        private static void OnCurrentTabChanged(BindableObject bindable, object oldValue, object newValue)
        {
            ((CustomTabBar)bindable).UpdateTabStates();
        }

        private void UpdateTabStates()
        {
            foreach (var (key, icon, title, dot) in _tabs)
            {
                bool active = key == CurrentTab;
                var color = active ? ActiveColor : InactiveColor;
                icon.Scale = active ? 1.08 : 1;
                icon.Opacity = active ? 1 : 0.8;
                title.TextColor = color;
                title.FontAttributes = active ? FontAttributes.Bold : FontAttributes.None;
                if (active) dot.Fill = ActiveColor;
                dot.Opacity = active ? 1 : 0;
                SetNativeTint(icon, color);
            }
        }

        private void OnTabTapped(object sender, TappedEventArgs e)
        {
            if (e.Parameter is string targetTab)
            {
                if (targetTab == CurrentTab) return;

                if (Shell.Current is AppShell appShell)
                {
                    appShell.ChangeTab(targetTab);
                }
            }
        }

        private static void SetNativeTint(Image img, Color? color)
        {
#if ANDROID
            if (img.Handler?.PlatformView is ImageView imageView)
            {
                if (color == null)
                {
                    imageView.ClearColorFilter();
                }
                else
                {
                    imageView.SetColorFilter(color.ToPlatform());
                }
            }
#elif IOS || MACCATALYST
            if (img.Handler?.PlatformView is UIImageView imageView)
            {
                if (imageView.Image != null)
                {
                    if (color == null)
                    {
                        imageView.Image = imageView.Image.ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
                    }
                    else
                    {
                        imageView.Image = imageView.Image.ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate);
                        imageView.TintColor = color.ToPlatform();
                    }
                }
            }
#endif
        }
    }
}
