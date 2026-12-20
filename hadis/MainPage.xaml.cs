using System;
using System.Text.Json;
using hadis.Models;
using hadis.Services;
using hadis.Helpers;
using hadis.ViewModels;
using Microsoft.Extensions.DependencyInjection;
#if ANDROID
using hadis.Platforms.Android.Services;
#endif

namespace hadis
{
    public partial class MainPage : ContentPage
    {
        private readonly MainPageViewModel _viewModel;
        private readonly IServiceProvider _serviceProvider;
        private BackgroundService.BackgroundState _background;
        private (string Theme, bool Bright, AppTheme Requested)? _appliedTheme;
        private (string City, string District, string Country, string Json)? _cityListKey;
        private bool _isDataLoaded = false;
        private readonly record struct LocationKey(bool Automatic, string City, string District, string Country, double Lat, double Lon);
        private LocationKey _lastLocationKey;
        private string? _cachedCitiesJson;
        private List<AddedCity> _allCities = new();
        private int _indicatorIndex = -1;
        private List<AddedCity> _additionalCities = new();
        private int _activeAdditionalCityIndex = -1; // -1: ana şehir
        private bool _isSwipeTransitionRunning;
        private DateTime _lastLoadedDate = DateTime.MinValue;
        private bool _updateCheckTriggered;

        public MainPage(MainPageViewModel viewModel, IServiceProvider serviceProvider)
        {
            InitializeComponent();
            _viewModel = viewModel;
            _serviceProvider = serviceProvider;
            BindingContext = viewModel;

            _background = BackgroundService.ResolveBackground();
            BackgroundService.ApplyVisuals(BackgroundImage, BackgroundOverlay, _background);

            // Widget güncelleme event'ını dinle
#if ANDROID
            _viewModel.WidgetUpdateRequested += UpdateAndroidWidget;
#endif
            // Konum hatasında şehir seçim sayfasına yönlendir
            _viewModel.NavigateToSehirSecim += OnNavigateToSehirSecim;
            _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        }

        private int _lastHighlightedPrayerIndex = -2;

        private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainPageViewModel.ActivePrayerIndex))
            {
                MainThread.BeginInvokeOnMainThread(() => UpdateActivePrayerCardHighlight());
            }
        }

        private void UpdateActivePrayerCardHighlight(bool force = false)
        {
            int activeIndex = _viewModel.ActivePrayerIndex;
            if (!force && activeIndex == _lastHighlightedPrayerIndex)
                return;

            int previousIndex = _lastHighlightedPrayerIndex;
            _lastHighlightedPrayerIndex = activeIndex;

            (Border Card, Label Title, Microsoft.Maui.Controls.Shapes.Ellipse Dot)[] cards =
            [
                (ImsakFrame, imsakyazı, ImsakDot),
                (GunesFrame, gunesyazı, GunesDot),
                (OgleFrame, ogleyazı, OgleDot),
                (IkindiFrame, ikindiyazı, IkindiDot),
                (AksamFrame, aksamyazı, AksamDot),
                (YatsiFrame, yatsıyazı, YatsiDot)
            ];

            for (int i = 0; i < cards.Length; i++)
            {
                if (!force && i != previousIndex && i != activeIndex)
                    continue;

                bool isActive = i == activeIndex;
                var (card, title, dot) = cards[i];

                dot.IsVisible = isActive;
                card.Scale = isActive ? 1.02 : 1.0;

                if (isActive)
                {
                    card.Stroke = Color.FromArgb("#BF7DD3FC");
                    card.Background = new LinearGradientBrush
                    {
                        StartPoint = new Point(0, 0),
                        EndPoint = new Point(1, 1),
                        GradientStops = new GradientStopCollection
                        {
                            new GradientStop(Color.FromArgb("#5938BDF8"), 0.0f),
                            new GradientStop(Color.FromArgb("#660E7490"), 1.0f)
                        }
                    };
                    title.TextColor = Color.FromArgb("#A5F3FC");
                }
                else
                {
                    card.Stroke = Color.FromArgb("#40FFFFFF");
                    card.Background = new LinearGradientBrush
                    {
                        StartPoint = new Point(0, 0),
                        EndPoint = new Point(1, 1),
                        GradientStops = new GradientStopCollection
                        {
                            new GradientStop(Color.FromArgb("#1FFFFFFF"), 0.0f),
                            new GradientStop(Color.FromArgb("#19FFFFFF"), 1.0f)
                        }
                    };
                    title.TextColor = Colors.White;
                }
            }
        }

        private void OnNavigateToSehirSecim()
        {
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                try
                {
                    await NavigationGuard.PushAsync(Navigation, () => _serviceProvider.GetRequiredService<KonumPage>());
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"SehirSecim navigasyon hatası: {ex.Message}");
                }
            });
        }

        internal async Task RefreshOnResumeAsync()
        {
            var today = DateTime.Today;
            bool reloadPrimary = _isDataLoaded && _lastLoadedDate != today && _activeAdditionalCityIndex < 0;
            _viewModel.ResumeCountdown(reloadPrimary);
            if (reloadPrimary)
            {
                _lastLoadedDate = today;
                await _viewModel.LoadDataCommand.ExecuteAsync(null);
            }
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();

            try
            {
                var background = BackgroundService.ResolveBackground();
                if (_background != background)
                {
                    BackgroundService.ApplyVisuals(BackgroundImage, BackgroundOverlay, background);
                    _background = background;
                }

                // Başka bir sayfa ortak sistem çubuklarının rengini değiştirmiş olabilir.
                _viewModel.BackgroundService.ApplyBarColors(background.StatusBar, background.TabBar);
                var themeKey = (background.Theme, background.IsBright, Application.Current?.RequestedTheme ?? AppTheme.Unspecified);
                if (_appliedTheme != themeKey)
                {
                    ApplyTheme(background.Theme, background.IsBright);
                    _appliedTheme = themeKey;
                }

                // Connectivity event her OnAppearing'de bağlanır
                Connectivity.ConnectivityChanged += Connectivity_ConnectivityChanged;

                // İlk açılışta konum seçili mi kontrol et
                bool isFirstLaunch = !_isDataLoaded && !Preferences.Default.ContainsKey("OtomatikKonum")
                    && string.IsNullOrEmpty(Preferences.Default.Get("ManuelSehir", ""));

                if (isFirstLaunch)
                {
                    // Artık ilk açılış olmadığını kaydet ki geri tuşuna basınca tekrar tekrar uyarı popup'ı vermesin
                    Preferences.Default.Set("OtomatikKonum", false);
                    
                    // Ana sayfadaki arka plan uyarı arayüzünü (overlay) hemen görünür yap
                    _viewModel.IsLocationErrorVisible = true;

                    // İlk kez açılıyor - konum seçtir
                    await DisplayAlert(
                        "Konum Seçimi", 
                        "Namaz vakitlerini görebilmek için lütfen bir konum seçiniz.",
                        "Tamam");

                    await NavigationGuard.PushAsync(Navigation, () => _serviceProvider.GetRequiredService<KonumPage>());
                    return;
                }

                // Her girişte veriyi tazele; cache ve son kayıt sayesinde bu hafif kalır
                var currentLocationKey = GetLocationKey();
                var today = DateTime.Today;

                if (_isDataLoaded && currentLocationKey == _lastLocationKey && _lastLoadedDate == today)
                {
                    // Geri sayım sekme değişimlerinde çalışmaya devam eder.
                    RefreshAdditionalCities(currentLocationKey);
                    return;
                }

                _isDataLoaded = true;
                _activeAdditionalCityIndex = -1;
                _lastLocationKey = currentLocationKey;
                _lastLoadedDate = today;
                await _viewModel.LoadDataCommand.ExecuteAsync(null);

                if (_viewModel.IsLocationErrorVisible)
                {
                    bool redirect = await DisplayAlert(
                        "Konum Seçimi Gerekli", 
                        "Namaz vakitlerini görebilmek için bir şehir seçmelisiniz veya konum izni vermelisiniz.\nŞimdi şehir seçmek ister misiniz?", 
                        "Evet", 
                        "Hayır");

                    if (redirect)
                    {
                        await NavigationGuard.PushAsync(Navigation, () => _serviceProvider.GetRequiredService<KonumPage>());
                    }
                }

                RefreshAdditionalCities();

                if (!_updateCheckTriggered)
                {
                    _updateCheckTriggered = true;
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(2000);
                        await CheckAppUpdateAsync();
                    });
                }

#if ANDROID
                if (!_viewModel.IsLocationErrorVisible &&
                    !_viewModel.IsInternetErrorVisible &&
                    _viewModel.NamazVakitleri is { Count: > 0 })
                {
                    _ = ExactAlarmPermission.PromptIfNeededAsync(this);
                }
#endif
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"OnAppearing hatası: {ex.Message}");
            }
        }

        private string? _detectedUpdateVersion;
        private bool _isForceUpdate;

        private async Task CheckAppUpdateAsync()
        {
            try
            {
                var updateChecker = _serviceProvider.GetService<UpdateCheckerService>();
                if (updateChecker == null) return;

                var result = await updateChecker.CheckForUpdateAsync();
                if (result.Status == UpdateStatus.None || result.Info == null) return;

                _detectedUpdateVersion = result.Info.LatestVersion;
                _isForceUpdate = (result.Status == UpdateStatus.Force);
                UpdateCheckerService.ForceUpdatePending = _isForceUpdate;

                MainThread.BeginInvokeOnMainThread(async () =>
                {
                    await ShowUpdateBottomSheetAsync(result);
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Update check hatası: {ex.Message}");
            }
        }

        private async Task ShowUpdateBottomSheetAsync(UpdateCheckResult result)
        {
            if (result.Info == null) return;

            UpdateSheetTitle.Text = string.IsNullOrWhiteSpace(result.Info.UpdateTitle) 
                ? "Yeni Güncelleme Mevcut! 🚀" 
                : result.Info.UpdateTitle;

            UpdateSheetVersion.Text = $"Sürüm {result.Info.LatestVersion}";
            
            UpdateSheetMessage.Text = string.IsNullOrWhiteSpace(result.Info.UpdateMessage)
                ? "Namaz Vakti uygulamasının yeni sürümü Play Store'da yayınlandı. Kesintisiz bir deneyim için lütfen güncelleyin."
                : result.Info.UpdateMessage;

            if (result.Status == UpdateStatus.Force)
            {
                UpdateSheetDismissButton.IsVisible = false;
                Grid.SetColumnSpan(UpdateSheetActionButton, 2);
            }
            else
            {
                UpdateSheetDismissButton.IsVisible = true;
                Grid.SetColumnSpan(UpdateSheetActionButton, 1);
            }

            UpdateBottomSheetOverlay.IsVisible = true;
            UpdateBottomSheetCard.TranslationY = 350;
            await Task.Delay(30);

            // Yumuşak Alttan Kayma Animasyonu
            await UpdateBottomSheetCard.TranslateTo(0, 0, 350, Easing.CubicOut);
        }

        private async Task HideUpdateBottomSheetAsync()
        {
            await UpdateBottomSheetCard.TranslateTo(0, 400, 250, Easing.CubicIn);
            UpdateBottomSheetOverlay.IsVisible = false;
        }

        private async void OnUpdateNowClicked(object sender, EventArgs e)
        {
            try
            {
                var updateChecker = _serviceProvider.GetService<UpdateCheckerService>();
                if (updateChecker != null)
                {
                    await updateChecker.OpenPlayStoreAsync();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private async void OnUpdateDismissClicked(object sender, EventArgs e)
        {
            try
            {
                await HideUpdateBottomSheetAsync();

                var updateChecker = _serviceProvider.GetService<UpdateCheckerService>();
                if (updateChecker != null && _detectedUpdateVersion != null)
                {
                    updateChecker.DismissUpdate(_detectedUpdateVersion);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private async void OnUpdateBackdropTapped(object sender, EventArgs e)
        {
            try
            {
                if (_isForceUpdate) return; // Zorunlu güncellemede arka plana tıklanarak kapatılamaz
                await HideUpdateBottomSheetAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        protected override void OnDisappearing()
        {
            base.OnDisappearing();
            Connectivity.ConnectivityChanged -= Connectivity_ConnectivityChanged;
        }

        private void Connectivity_ConnectivityChanged(object? sender, ConnectivityChangedEventArgs e)
        {
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                try
                {
                    // Eklenen bir şehir gösteriliyorsa ana şehrin vakitleri onun üzerine yazılmasın:
                    // bağlantı gelince yalnızca gösterilen şehir, hata görünüyorsa yeniden yüklenir.
                    if (_activeAdditionalCityIndex >= 0)
                    {
                        if (e.NetworkAccess != NetworkAccess.None &&
                            _viewModel.IsInternetErrorVisible &&
                            _activeAdditionalCityIndex < _additionalCities.Count)
                        {
                            var selected = _additionalCities[_activeAdditionalCityIndex];
                            await _viewModel.ShowPrayerTimesForCityAsync(selected.Sehir, selected.Ilce, selected.Ulke, selected.Latitude, selected.Longitude);
                        }
                        return;
                    }

                    await _viewModel.OnConnectivityChangedAsync(e.NetworkAccess);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Connectivity değişiklik hatası: {ex.Message}");
                }
            });
        }

        // ============================================================
        // TEMA / ARKAPLAN (UI element referansı gerektiren kod)
        // ============================================================

        private void ApplyTheme(string theme, bool isBright)
        {
            if (theme == "PitchBlack")
            {
                _viewModel.ThemeService.ResetToDefaultStyles(
                    MainCountdownFrame, namazismi, kalan, Konum,
                    ImsakFrame, imsakyazı, imsakvakit,
                    GunesFrame, gunesyazı, gunesvakit,
                    OgleFrame, ogleyazı, oglevakit,
                    IkindiFrame, ikindiyazı, ikindivakit,
                    AksamFrame, aksamyazı, aksamvakit,
                    YatsiFrame, yatsıyazı, yatsıvakit,
                    AyetFrame, gununayeti);
            }
            else
            {
                _viewModel.ThemeService.ApplyAdaptiveGlassTheme(isBright,
                    MainCountdownFrame, namazismi, kalan, Konum,
                    ImsakFrame, imsakyazı, imsakvakit,
                    GunesFrame, gunesyazı, gunesvakit,
                    OgleFrame, ogleyazı, oglevakit,
                    IkindiFrame, ikindiyazı, ikindivakit,
                    AksamFrame, aksamyazı, aksamvakit,
                    YatsiFrame, yatsıyazı, yatsıvakit,
                    AyetFrame, gununayeti);
            }

            UpdateActivePrayerCardHighlight(force: true);
        }

        // ============================================================
        // EVENT HANDLERS (Navigation)
        // ============================================================

        private async void Konum_Tapped(object? sender, EventArgs e)
        {
            try
            {
                await NavigationGuard.PushAsync(Navigation, () => _serviceProvider.GetRequiredService<KonumPage>());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Konum navigasyon hatası: {ex.Message}");
            }
        }

        private async void OnLocationErrorRetry_Clicked(object sender, EventArgs e)
        {
            try
            {
                await NavigationGuard.PushAsync(Navigation, () => _serviceProvider.GetRequiredService<KonumPage>());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Retry navigasyon hatası: {ex.Message}");
            }
        }

#if ANDROID
        private void UpdateAndroidWidget()
        {
            try
            {
                var context = Android.App.Application.Context;
                var appWidgetManager = Android.Appwidget.AppWidgetManager.GetInstance(context);
                var componentName = new Android.Content.ComponentName(context, Java.Lang.Class.FromType(typeof(hadis.Platforms.Android.ClockWeatherWidget)));
                var appWidgetIds = appWidgetManager?.GetAppWidgetIds(componentName);

                if (appWidgetIds != null && appWidgetIds.Length > 0)
                {
                    var intent = new Android.Content.Intent(context, typeof(hadis.Platforms.Android.ClockWeatherWidget));
                    intent.SetAction(Android.Appwidget.AppWidgetManager.ActionAppwidgetUpdate);
                    intent.PutExtra(Android.Appwidget.AppWidgetManager.ExtraAppwidgetIds, appWidgetIds);
                    context.SendBroadcast(intent);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Widget update trigger error: {ex.Message}");
            }
        }
#endif

        /// <summary>
        /// Konum tercihlerinden bir anahtar oluşturur; değişiklik tespiti için kullanılır.
        /// </summary>
        private static LocationKey GetLocationKey()
        {
            var otomatik = Preferences.Default.Get("OtomatikKonum", false);
            var sehir = Preferences.Default.Get("ManuelSehir", "");
            var ilce = Preferences.Default.Get("ManuelIlce", "");
            var ulke = Preferences.Default.Get("ManuelUlke", "Türkiye");
            var lat = Preferences.Default.Get("ManuelLatitude", 0.0);
            var lon = Preferences.Default.Get("ManuelLongitude", 0.0);
            return new(otomatik, sehir, ilce, ulke, lat, lon);
        }

        /// <summary>
        /// Ayet kutusuna tıklanınca küçülüp büyüme animasyonu ile ayet değiştirir
        /// </summary>
        private async void AyetFrame_Tapped(object? sender, EventArgs e)
        {
            try
            {
                // Optimize edilmiş tap bounce animasyonu
                await AyetFrame.TapBounce();

                // Ayet değiştir
                _viewModel.GununAyeti = Helpers.PrayerTimeHelper.GetRandomAyet(_viewModel.GununAyeti);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Ayet animasyon hatası: {ex.Message}");
            }
        }

        private async void OnPrayerFramesSwiped(object? sender, SwipedEventArgs e)
        {
            if (_isSwipeTransitionRunning || (e.Direction != SwipeDirection.Right && e.Direction != SwipeDirection.Left))
            {
                return;
            }

            try
            {
                RefreshAdditionalCities();
                bool isSwipeRight = e.Direction == SwipeDirection.Right;

                if (_additionalCities.Count == 0)
                {
                    _activeAdditionalCityIndex = -1;
                    return;
                }

                if (isSwipeRight)
                {
                    // Right swipe -> Go to previous (or circle to end)
                    if (_activeAdditionalCityIndex == -1)
                    {
                        _activeAdditionalCityIndex = _additionalCities.Count - 1;
                    }
                    else if (_activeAdditionalCityIndex > 0)
                    {
                        _activeAdditionalCityIndex--;
                    }
                    else
                    {
                        _activeAdditionalCityIndex = -1;
                        await AnimatePrayerFramesTransitionAsync(async () =>
                        {
                            await _viewModel.LoadDataCommand.ExecuteAsync(null);
                        }, true);
                        return;
                    }
                }
                else
                {
                    // Left swipe -> Go to next (or circle back to start/main)
                    if (_activeAdditionalCityIndex == -1)
                    {
                        _activeAdditionalCityIndex = 0;
                    }
                    else if (_activeAdditionalCityIndex < _additionalCities.Count - 1)
                    {
                        _activeAdditionalCityIndex++;
                    }
                    else
                    {
                        _activeAdditionalCityIndex = -1;
                        await AnimatePrayerFramesTransitionAsync(async () =>
                        {
                            await _viewModel.LoadDataCommand.ExecuteAsync(null);
                        }, false);
                        return;
                    }
                }

                var selected = _additionalCities[_activeAdditionalCityIndex];
                await AnimatePrayerFramesTransitionAsync(async () =>
                {
                    await _viewModel.ShowPrayerTimesForCityAsync(selected.Sehir, selected.Ilce, selected.Ulke, selected.Latitude, selected.Longitude);
                }, isSwipeRight);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Swipe şehir değiştirme hatası: {ex.Message}");
            }
        }

        private async Task AnimatePrayerFramesTransitionAsync(Func<Task> updateContent, bool slideRight)
        {
            _isSwipeTransitionRunning = true;
            UpdatePageIndicator(); // Dot'ı hemen güncelle
            try
            {
                double slideDistance = 40; // Çok daha kısa ve akıcı bir kayma
                double outX = slideRight ? slideDistance : -slideDistance;
                double inX = slideRight ? -slideDistance : slideDistance;

                // Eski içeriği kaydırıp şeffaflaştırarak gizle
                await Task.WhenAll(
                    MainContentGrid.TranslateTo(outX, 0, 180, Easing.CubicIn),
                    MainContentGrid.FadeTo(0, 180, Easing.CubicIn)
                );

                // İçeriği güncelle
                await updateContent();

                // Görünmezken ekranın ters tarafına al
                MainContentGrid.TranslationX = inX;
                
                // Olduğu konuma geri kaydırarak şeffaflığı kaldırıp görünür yap
                await Task.WhenAll(
                    MainContentGrid.TranslateTo(0, 0, 220, Easing.CubicOut),
                    MainContentGrid.FadeTo(1, 220, Easing.CubicOut)
                );
            }
            finally
            {
                MainContentGrid.TranslationX = 0;
                MainContentGrid.Opacity = 1;
                MainContentGrid.Scale = 1;
                _isSwipeTransitionRunning = false;
            }
        }

        private void RefreshAdditionalCities(LocationKey? location = null)
        {
            try
            {
                var currentSehir = location?.City ?? Preferences.Default.Get("ManuelSehir", "");
                var currentIlce = location?.District ?? Preferences.Default.Get("ManuelIlce", "");
                var country = location?.Country ?? Preferences.Default.Get("ManuelUlke", "Türkiye");
                var json = Preferences.Default.Get(AppConstants.PREF_ADDED_CITIES, string.Empty);
                var key = (currentSehir, currentIlce, country, json);

                if (_cityListKey != key)
                {
                    if (_cachedCitiesJson != json)
                    {
                        _allCities = string.IsNullOrWhiteSpace(json)
                            ? new List<AddedCity>()
                            : JsonSerializer.Deserialize<List<AddedCity>>(json) ?? new List<AddedCity>();
                        _cachedCitiesJson = json;
                    }

                    var currentCountry = LocationCountry.Normalize(country);
                    _additionalCities = _allCities.Where(c =>
                        !string.Equals(LocationCountry.Normalize(c.Ulke), currentCountry, StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(c.Sehir, currentSehir, StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(c.Ilce, currentIlce, StringComparison.OrdinalIgnoreCase))
                        .ToList();
                    _cityListKey = key;
                    if (_activeAdditionalCityIndex >= _additionalCities.Count)
                        _activeAdditionalCityIndex = -1;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                _cityListKey = null;
                _additionalCities.Clear();
                _activeAdditionalCityIndex = -1;
            }

            // Gün değişince liste aynı kalsa da ana şehre dönülür.
            UpdatePageIndicator();
        }

        private void UpdatePageIndicator()
        {
            int count = _additionalCities.Count == 0 ? 0 : _additionalCities.Count + 1;
            int active = count == 0 ? -1 : _activeAdditionalCityIndex + 1;
            var dots = PageIndicator.Children;
            if (dots.Count == count && _indicatorIndex == active) return;

            while (dots.Count > count)
                dots.RemoveAt(dots.Count - 1);

            for (int i = 0; i < count; i++)
            {
                bool added = i == dots.Count;
                if (added)
                    dots.Add(new Microsoft.Maui.Controls.Shapes.Ellipse { VerticalOptions = LayoutOptions.Center });
                else if (i != active && i != _indicatorIndex)
                    continue;

                var dot = (Microsoft.Maui.Controls.Shapes.Ellipse)dots[i];
                dot.WidthRequest = dot.HeightRequest = i == active ? 10 : 8;
                dot.Fill = i == active ? Colors.White : Colors.White.WithAlpha(0.4f);
            }

            _indicatorIndex = active;
            if (PageIndicator.IsVisible != (count > 0))
                PageIndicator.IsVisible = count > 0;
        }

    }
}

