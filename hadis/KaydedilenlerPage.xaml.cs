using hadis.Helpers;
using hadis.Models;
using hadis.Services;

using System.Collections.ObjectModel;

namespace hadis
{
    public partial class KaydedilenlerPage : ContentPage
    {
        private readonly IImageService _imageService;
        private readonly QuranApiService _quranApiService;
        private ObservableCollection<SavedAyah> _savedAyahs;

        public KaydedilenlerPage(QuranApiService quranApiService)
        {
            InitializeComponent();
            _imageService = new PlatformImageService();
            _quranApiService = quranApiService;
            LoadSavedAyahs();
        }

        public KaydedilenlerPage(IImageService imageService, QuranApiService quranApiService)
        {
            InitializeComponent();
            _imageService = imageService;
            _quranApiService = quranApiService;
            LoadSavedAyahs();
        }

        protected override async void OnAppearing()
        {
            try
            {
                base.OnAppearing();
                Shell.SetTabBarIsVisible(this, false);
                LoadSavedAyahs(); // Refresh list on appearing in case changes occurred
                await LoadBackground();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        protected override void OnDisappearing()
        {
            base.OnDisappearing();
            Shell.SetTabBarIsVisible(this, true);
        }

        private async Task LoadBackground()
        {
            try
            {
                if (_imageService != null)
                {
                    string imageName = Application.Current.RequestedTheme == AppTheme.Dark ? "kuranarkaplan.png" : "bg_light.jpg";
                    BackgroundImage.Source = await _imageService.GetOptimizedBackgroundImageAsync(imageName);
                    BackgroundImage.IsVisible = true;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Kaydedilenler Background Load Error: {ex.Message}");
            }
        }

        private async void LoadSavedAyahs()
        {
            try
            {
                var list = await SavedAyahsService.GetSavedAyahsAsync();
                
                // Sort by date descending
                list = list.OrderByDescending(x => x.SavedDate).ToList();
                
                _savedAyahs = new ObservableCollection<SavedAyah>(list);
                KaydedilenlerCollection.ItemsSource = _savedAyahs;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading saved ayahs: {ex.Message}");
                _savedAyahs = new ObservableCollection<SavedAyah>();
                KaydedilenlerCollection.ItemsSource = _savedAyahs;
            }
        }

        private async void OnBackButtonClicked(object sender, EventArgs e)
        {
            try
            {
                await Navigation.PopAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private async void OnAyahTapped(object sender, TappedEventArgs e)
        {
            try
            {
                if (e.Parameter is SavedAyah ayah)
                {
                    Preferences.Default.Set("KuranSonSureNo", ayah.SureNo);
                    Preferences.Default.Set("KuranSonAyetNo", ayah.Number);
                    await NavigationGuard.PushAsync(Navigation, () => new SurePage(ayah.SureNo, _quranApiService));
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }
    }
}

