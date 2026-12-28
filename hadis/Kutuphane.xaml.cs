using hadis.Helpers;
using hadis.Services;

namespace hadis
{
    public partial class Kutuphane : ContentPage
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly BackgroundService _backgroundService;
        private string _activeFilter = "All";

        private static readonly Color ActiveChipBg = Color.FromArgb("#4006B6D4");
        private static readonly Color ActiveChipStroke = Color.FromArgb("#8022D3EE");
        private static readonly Color ActiveChipText = Color.FromArgb("#A5F3FC");
        private static readonly Color InactiveChipBg = Color.FromArgb("#0FFFFFFF");
        private static readonly Color InactiveChipStroke = Color.FromArgb("#1AFFFFFF");
        private static readonly Color InactiveChipText = Color.FromArgb("#CCFFFFFF");

        public Kutuphane(IServiceProvider serviceProvider, BackgroundService backgroundService)
        {
            InitializeComponent();
            _serviceProvider = serviceProvider;
            _backgroundService = backgroundService;
            _backgroundService.ApplyBackground(BackgroundImage, BackgroundOverlay, applyBarColors: false);
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            _backgroundService.ApplyBackground(BackgroundImage, BackgroundOverlay);
        }

        private void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
        {
            ApplyFilters();
        }

        private void OnFilterTapped(object? sender, TappedEventArgs e)
        {
            if (e.Parameter is string filter)
            {
                _activeFilter = filter;
                UpdateFilterChipVisuals();
                ApplyFilters();
            }
        }

        private void UpdateFilterChipVisuals()
        {
            SetChipState(FilterAllBorder, FilterAllLabel, _activeFilter == "All");
            SetChipState(FilterQuranBorder, FilterQuranLabel, _activeFilter == "Quran");
            SetChipState(FilterIlmihalBorder, FilterIlmihalLabel, _activeFilter == "Ilmihal");
            SetChipState(FilterNamazBorder, FilterNamazLabel, _activeFilter == "Namaz");
            SetChipState(FilterToolsBorder, FilterToolsLabel, _activeFilter == "Tools");
        }

        private static void SetChipState(Border border, Label label, bool isActive)
        {
            border.BackgroundColor = isActive ? ActiveChipBg : InactiveChipBg;
            border.Stroke = isActive ? ActiveChipStroke : InactiveChipStroke;
            label.TextColor = isActive ? ActiveChipText : InactiveChipText;
            label.FontAttributes = isActive ? FontAttributes.Bold : FontAttributes.None;
        }

        private void ApplyFilters()
        {
            string query = (SearchEntry.Text ?? string.Empty).Trim().ToLowerInvariant();

            bool showKuranMeal = (_activeFilter == "All" || _activeFilter == "Quran") &&
                (string.IsNullOrEmpty(query) ||
                 "kur'an-ı kerim ve meali sureler türkçe mealler ayet arama yer işaretleri".Contains(query));

            bool showArapcaKuran = (_activeFilter == "All" || _activeFilter == "Quran") &&
                (string.IsNullOrEmpty(query) ||
                 "arapça kur'an-ı kerim orijinal medine mushafı sayfaları meal paneli".Contains(query));

            bool showIlmihal = (_activeFilter == "All" || _activeFilter == "Ilmihal") &&
                (string.IsNullOrEmpty(query) ||
                 "ilmihal rehberi temel dini bilgiler abdest gusül namaz hükümleri".Contains(query));

            bool showNamazHocasi = (_activeFilter == "All" || _activeFilter == "Namaz") &&
                (string.IsNullOrEmpty(query) ||
                 "namaz hocası adım adım görsel anlatımlı kılavuzu dualar".Contains(query));

            bool showHicriTakvim = (_activeFilter == "All" || _activeFilter == "Tools") &&
                (string.IsNullOrEmpty(query) ||
                 "hicri takvim islami takvim dini günler gün kandil tarihleri bayram ramazan diyanet".Contains(query));

            bool showCamiler = (_activeFilter == "All" || _activeFilter == "Tools") &&
                (string.IsNullOrEmpty(query) ||
                 "yakındaki camiler cami harita yakınınızdaki konum mescit".Contains(query));

            KuranMealFrame.IsVisible = showKuranMeal;
            ArapcaKuranFrame.IsVisible = showArapcaKuran;
            IlmihalFrame.IsVisible = showIlmihal;
            NamazHocasiFrame.IsVisible = showNamazHocasi;
            HicriTakvimFrame.IsVisible = showHicriTakvim;
            CamilerFrame.IsVisible = showCamiler;

            QuranSection.IsVisible = showKuranMeal || showArapcaKuran;
            GuidesSection.IsVisible = showIlmihal || showNamazHocasi;
            ToolsSection.IsVisible = showHicriTakvim || showCamiler;

            EmptySearchLabel.IsVisible = !QuranSection.IsVisible && !GuidesSection.IsVisible && !ToolsSection.IsVisible;
        }

        private async void KuranMealButton_Clicked(object sender, TappedEventArgs e)
        {
            try
            {
                if (sender is VisualElement element)
                    await element.TapBounce(0.94, 80);

                await NavigationGuard.PushAsync(Navigation, () => _serviceProvider.GetRequiredService<Kuran>());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private async void ArapcaKuranButton_Clicked(object sender, TappedEventArgs e)
        {
            try
            {
                if (sender is VisualElement element)
                    await element.TapBounce(0.94, 80);

                var quranApi = _serviceProvider.GetRequiredService<QuranApiService>();
                await NavigationGuard.PushAsync(Navigation, () => new KuranOkumaPage(quranApi, 1));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private async void IlmihalButton_Clicked(object sender, TappedEventArgs e)
        {
            try
            {
                if (sender is VisualElement element)
                    await element.TapBounce(0.94, 80);

                await NavigationGuard.PushAsync(Navigation, () => new Ilmihal());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private async void NamazHocasiButton_Clicked(object sender, TappedEventArgs e)
        {
            try
            {
                if (sender is VisualElement element)
                    await element.TapBounce(0.94, 80);

                await NavigationGuard.PushAsync(Navigation, () => new NamazHocasi());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private async void HicriTakvimButton_Clicked(object sender, TappedEventArgs e)
        {
            try
            {
                if (sender is VisualElement element)
                    await element.TapBounce(0.94, 80);

                await NavigationGuard.PushAsync(Navigation, () => _serviceProvider.GetRequiredService<HicriTakvim>());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private async void YakinCamilerButton_Clicked(object sender, TappedEventArgs e)
        {
            try
            {
                if (sender is VisualElement element)
                    await element.TapBounce(0.94, 80);

                await NavigationGuard.PushAsync(Navigation, () => _serviceProvider.GetRequiredService<YakindakiCamiler>());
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
