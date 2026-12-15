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
            var page = _serviceProvider.GetRequiredService<TemaAyarlari>();
            await Navigation.PushAsync(page);
        }

        private async void BildirimButton_Clicked(object sender, TappedEventArgs e)
        {
            var page = _serviceProvider.GetRequiredService<BildirimAyarlari>();
            await Navigation.PushAsync(page);
        }

        private async void WidgetButton_Clicked(object sender, TappedEventArgs e)
        {
            await DisplayAlert("Bilgi", "Widget özelliği yapım aşamasındadır. Yakında eklenecektir!", "Tamam");
        }

        private async void KonumButton_Clicked(object sender, TappedEventArgs e)
        {
            var page = _serviceProvider.GetRequiredService<KonumPage>();
            await Navigation.PushAsync(page);
        }

        private async void GizlilikPolitikasi_Tapped(object sender, TappedEventArgs e)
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

        private async void YakinCamilerButton_Clicked(object sender, TappedEventArgs e)
        {
            var page = _serviceProvider.GetRequiredService<YakindakiCamiler>();
            await Navigation.PushAsync(page);
        }

        private async void HicriTakvimButton_Clicked(object sender, TappedEventArgs e)
        {
            var page = _serviceProvider.GetRequiredService<HicriTakvim>();
            await Navigation.PushAsync(page);
        }

        private async void KuranButton_Clicked(object sender, TappedEventArgs e)
        {
            var page = _serviceProvider.GetRequiredService<Kuran>();
            await Navigation.PushAsync(page);
        }

        protected override bool OnBackButtonPressed()
        {
            // Ana sayfaya (Vakitler) dön
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                await Shell.Current.GoToAsync("//MainPage");
            });
            return true;
        }
    }
}
