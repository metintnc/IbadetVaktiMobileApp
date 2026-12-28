using hadis.Helpers;
using hadis.Services;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;

namespace hadis
{
    public partial class Ayarlar : ContentPage
    {
        private readonly BackgroundService _backgroundService;
        private readonly IServiceProvider _serviceProvider;

        public Ayarlar(
            BackgroundService backgroundService,
            IServiceProvider serviceProvider)
        {
            InitializeComponent();
            _backgroundService = backgroundService;
            _serviceProvider = serviceProvider;

            UpdateVersionInfo();
            _backgroundService.ApplyBackground(BackgroundImage, BackgroundOverlay, applyBarColors: false);
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            _backgroundService.ApplyBackground(BackgroundImage, BackgroundOverlay);
            UpdateLocationSummary();
        }

        private void UpdateLocationSummary()
        {
            bool otomatik = Preferences.Default.Get("OtomatikKonum", false);
            string sehir = Preferences.Default.Get("ManuelSehir", "");
            string ilce = Preferences.Default.Get("ManuelIlce", "");

            string konumText;
            if (!string.IsNullOrWhiteSpace(ilce) && !ilce.Equals(sehir, StringComparison.OrdinalIgnoreCase))
            {
                konumText = $"{ilce}, {sehir}";
            }
            else if (!string.IsNullOrWhiteSpace(sehir))
            {
                konumText = sehir;
            }
            else
            {
                konumText = "Seçilmedi";
            }

            SeciliKonumLabel.Text = konumText;
            HeaderLocationLabel.Text = konumText == "Seçilmedi" ? "Konum Seç" : konumText;
            GpsStatusLabel.Text = otomatik ? "Otomatik GPS" : "Manuel Seçim";
        }

        private void UpdateVersionInfo()
        {
            VersionLabel.Text = $"İbadet Vakti • Versiyon {AppInfo.VersionString}";
            CopyrightLabel.Text = $"© {DateTime.Now.Year} İbadet Vakti Uygulaması";
        }

        private async void TemaButton_Clicked(object sender, TappedEventArgs e)
        {
            try
            {
                await NavigationGuard.PushAsync(Navigation, () => _serviceProvider.GetRequiredService<TemaAyarlari>());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private async void BildirimButton_Clicked(object sender, TappedEventArgs e)
        {
            try
            {
                await NavigationGuard.PushAsync(Navigation, () => _serviceProvider.GetRequiredService<BildirimAyarlari>());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private static readonly Color WidgetIdleStroke = Color.FromArgb("#6622D3EE");
        private static readonly Color WidgetIdleBg = Color.FromArgb("#3306B6D4");
        private static readonly Color WidgetIdleText = Color.FromArgb("#A5F3FC");
        private static readonly Color WidgetIdleAction = Color.FromArgb("#67E8F9");
        private static readonly Color WidgetDoneStroke = Color.FromArgb("#6634D399");
        private static readonly Color WidgetDoneBg = Color.FromArgb("#3310B981");
        private static readonly Color WidgetDoneText = Color.FromArgb("#A7F3D0");
        private static readonly Color WidgetDoneAction = Color.FromArgb("#6EE7B7");

        private int _widgetStateVersion;

        private void OnWidgetPinned() => ShowWidgetAdded();

        /// <summary>Düğmeyi uygulamanın temasına uygun "eklendi" görünümüne çevirir, kısa süre sonra geri alır.</summary>
        private async void ShowWidgetAdded()
        {
            int version = ++_widgetStateVersion;
            try
            {
                WidgetFrame.Stroke = WidgetDoneStroke;
                WidgetFrame.BackgroundColor = WidgetDoneBg;
                WidgetIcon.Text = "✅";
                WidgetTitle.Text = "Widget eklendi";
                WidgetTitle.TextColor = WidgetDoneText;
                WidgetAction.Text = "✓";
                WidgetAction.TextColor = WidgetDoneAction;

                await Task.Delay(3500);
                if (version != _widgetStateVersion) return;

                WidgetFrame.Stroke = WidgetIdleStroke;
                WidgetFrame.BackgroundColor = WidgetIdleBg;
                WidgetIcon.Text = "📱";
                WidgetTitle.Text = "Widget Ekle";
                WidgetTitle.TextColor = WidgetIdleText;
                WidgetAction.Text = "＋";
                WidgetAction.TextColor = WidgetIdleAction;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private async void WidgetButton_Clicked(object sender, TappedEventArgs e)
        {
            try
            {
                if (sender is VisualElement element)
                    await element.TapBounce(0.96, 80);

#if ANDROID
                // Launcher destekliyorsa widget'ı doğrudan ana ekrana eklemeyi öner. Kullanıcı sistem
                // penceresinde onaylayınca launcher bildirim gönderir ve "eklendi" görünümü açılır.
                var context = global::Android.App.Application.Context;
                var widgetManager = global::Android.Appwidget.AppWidgetManager.GetInstance(context);
                if (OperatingSystem.IsAndroidVersionAtLeast(26) && widgetManager != null &&
                    widgetManager.IsRequestPinAppWidgetSupported)
                {
                    var provider = new global::Android.Content.ComponentName(
                        context, Java.Lang.Class.FromType(typeof(global::hadis.Platforms.Android.ClockWeatherWidget)));

                    var callbackIntent = new global::Android.Content.Intent(
                        context, typeof(global::hadis.Platforms.Android.WidgetPinnedReceiver));
                    var flags = global::Android.App.PendingIntentFlags.UpdateCurrent;
                    if (OperatingSystem.IsAndroidVersionAtLeast(31))
                        flags |= global::Android.App.PendingIntentFlags.Mutable;
                    var callback = global::Android.App.PendingIntent.GetBroadcast(context, 7780, callbackIntent, flags);

                    global::hadis.Platforms.Android.WidgetPinnedReceiver.Pinned -= OnWidgetPinned;
                    global::hadis.Platforms.Android.WidgetPinnedReceiver.Pinned += OnWidgetPinned;

                    if (widgetManager.RequestPinAppWidget(provider, null, callback))
                        return;

                    global::hadis.Platforms.Android.WidgetPinnedReceiver.Pinned -= OnWidgetPinned;
                }
#endif
                await DisplayAlert("Widget Ekle",
                    "Ana ekranınızda boş bir yere uzun basın, \"Widget'lar\" bölümünden \"Namaz Vakti Widget\"ı seçip ekleyin.",
                    "Tamam");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private async void KonumButton_Clicked(object sender, TappedEventArgs e)
        {
            try
            {
                await NavigationGuard.PushAsync(Navigation, () => _serviceProvider.GetRequiredService<KonumPage>());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private async void GizlilikPolitikasi_Tapped(object sender, TappedEventArgs e)
        {
            try
            {
                string privacyUrl = "https://metintnc.github.io/namazvakti-privacy";
                try
                {
                    await Browser.Default.OpenAsync(privacyUrl, BrowserLaunchMode.SystemPreferred);
                }
                catch (Exception)
                {
                    await DisplayAlert("Hata", "Gizlilik politikası sayfası açılamadı.", "Tamam");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private async void KuranButton_Clicked(object sender, TappedEventArgs e)
        {
            try
            {
                await NavigationGuard.PushAsync(Navigation, () => _serviceProvider.GetRequiredService<Kuran>());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        protected override bool OnBackButtonPressed()
        {
            // Ana sayfaya (Vakitler) dön
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                try { await Shell.Current.GoToAsync("//MainPage"); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
            });
            return true;
        }
    }
}
