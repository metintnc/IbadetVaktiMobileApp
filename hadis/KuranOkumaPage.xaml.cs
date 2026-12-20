using CommunityToolkit.Mvvm.ComponentModel;
using System.Net.Http;
using System.Collections.Generic;
using System.Threading.Tasks;
using System;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Storage;
using Microsoft.Maui.ApplicationModel;
using hadis.Models;
using hadis.Services;

namespace hadis
{
    public partial class MushafPageImage : ObservableObject
    {
        private const string ImageUrlPrefix = "https://raw.githubusercontent.com/metintnc/IbadetVaktiMobileApp/main/hadis/kuransayfalar%C4%B1/kuran111-g%C3%B6r%C3%BCnt%C3%BCler-";
        private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(12) };
        private CancellationTokenSource? _request;
        private readonly int _number;

        [ObservableProperty] private ImageSource? _source;
        [ObservableProperty] private bool _isLoading;
        [ObservableProperty] private bool _hasError;

        public MushafPageImage(int number) => _number = number;

        public async Task LoadAsync(bool retry = false)
        {
            if (Source != null || _request != null || (HasError && !retry)) return;

            using var request = new CancellationTokenSource();
            _request = request;
            HasError = false;
            IsLoading = true;
            try
            {
                // Disk checks and cache writes also stay off the carousel's UI thread.
                var path = await Task.Run(() => GetFileAsync(request.Token), request.Token);
                if (!request.IsCancellationRequested)
                    Source = ImageSource.FromFile(path);
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested) { }
            catch (Exception ex)
            {
                if (!request.IsCancellationRequested) HasError = true;
                System.Diagnostics.Debug.WriteLine($"Mushaf {_number}: {ex.Message}");
            }
            finally
            {
                if (_request == request)
                {
                    _request = null;
                    IsLoading = false;
                }
            }
        }

        public void Release()
        {
            _request?.Cancel();
            _request = null;
            Source = null;
            IsLoading = false;
            HasError = false;
        }

        private async Task<string> GetFileAsync(CancellationToken token)
        {
            var directory = Path.Combine(FileSystem.CacheDirectory, "mushaf");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"{_number}.jpg");

            // Page scans never change, so a saved copy stays usable at any age, even offline.
            // Copies older than 30 days are renewed quietly in the background; if that fails
            // (no network) the old file keeps being shown instead of an error.
            if (File.Exists(path) && new FileInfo(path).Length > 0)
            {
                if (File.GetLastWriteTimeUtc(path) <= DateTime.UtcNow.AddDays(-30))
                    _ = Task.Run(() => RenewAsync(path));
                return path;
            }

            for (int attempt = 0; ; attempt++)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    await DownloadAsync(path, token);
                    return path;
                }
                catch (Exception ex) when (attempt < 2 && !token.IsCancellationRequested &&
                    ex is HttpRequestException or OperationCanceledException or IOException or InvalidDataException)
                {
                    await Task.Delay(400 << attempt, token);
                }
            }
        }

        private async Task RenewAsync(string path)
        {
            try
            {
                await DownloadAsync(path, CancellationToken.None);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Mushaf {_number} yenilenemedi, eski kopya kullanılıyor: {ex.Message}");
            }
        }

        private async Task DownloadAsync(string path, CancellationToken token)
        {
            var data = await Client.GetByteArrayAsync($"{ImageUrlPrefix}{_number}.jpg", token);
            if (data.Length < 4 || data[0] != 0xff || data[1] != 0xd8 ||
                data[^2] != 0xff || data[^1] != 0xd9)
                throw new InvalidDataException("Geçersiz sayfa görseli.");

            // Only publish complete files, even when a swipe cancels a write.
            var temporary = path + "." + Guid.NewGuid().ToString("N");
            try
            {
                await File.WriteAllBytesAsync(temporary, data, token);
                File.Move(temporary, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }
        }
    }

    public partial class KuranOkumaPage : ContentPage
    {
        private static int TotalPages => KuranDataService.PageCount;
        private readonly List<MushafPageImage> _pages = new();
        private readonly HashSet<int> _imageWindow = new();
        private int _currentPageNumber = 1;
        private bool _isPageVisible;
        private readonly HashSet<int> _prefetchedTranslations = new();
        private readonly QuranApiService _quranApiService;
        private CancellationTokenSource? _translationCts;

        private bool _isTranslationVisible = false;
        private double _currentScale = 1.0;

        public KuranOkumaPage(QuranApiService quranApiService, int startPage = 1)
        {
            InitializeComponent();
            _quranApiService = quranApiService;

            
            // Restore meal panel visibility preference (default false for full-screen Mushaf)
            _isTranslationVisible = Preferences.Get("IsQuranTranslationVisible", false);
            TranslationBorder.IsVisible = _isTranslationVisible;
            MealToggleLabel.TextColor = _isTranslationVisible ? Color.FromArgb("#00BCD4") : Colors.White;

            // Restore saved zoom level
            _currentScale = Preferences.Get("QuranZoomScale", 1.0f);
            if (Math.Abs(_currentScale - 1.0) > 0.01)
            {
                PageCarousel.Scale = _currentScale;
            }

            // If starting from default (1), try to load last saved page
            int targetPage = startPage;
            if (startPage == 1 && Preferences.ContainsKey("LastReadPage"))
            {
                targetPage = Preferences.Get("LastReadPage", 1);
            }

            // Set initial position (0-indexed)
            targetPage = Math.Clamp(targetPage, 1, TotalPages);
            InitializePages();
            int targetIndex = targetPage - 1;
            PageCarousel.Position = targetIndex;
            _currentPageNumber = targetPage;
            UpdatePageLabel(targetPage);
            UpdateTitle(targetPage);
            
        }

        private async void OnZoomInClicked(object sender, EventArgs e)
        {
            try
            {
                if (_currentScale < 2.2)
                {
                    _currentScale = Math.Min(2.2, _currentScale + 0.15);
                    await UpdateZoomAsync();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private async void OnZoomOutClicked(object sender, EventArgs e)
        {
            try
            {
                if (_currentScale > 1.0)
                {
                    _currentScale = Math.Max(1.0, _currentScale - 0.15);
                    await UpdateZoomAsync();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private async Task UpdateZoomAsync()
        {
            Preferences.Set("QuranZoomScale", (float)_currentScale);
            await PageCarousel.ScaleTo(_currentScale, 150, Easing.CubicOut);
        }

        private void InitializePages()
        {
            // JPG 1 is Fâtiha (printed page 0), JPG 605 is printed page 604.
            for (int i = 1; i <= TotalPages; i++)
            {
                _pages.Add(new MushafPageImage(i));
            }
            PageCarousel.ItemsSource = _pages;
        }

        private void OnToggleTranslationClicked(object sender, EventArgs e)
        {
            _isTranslationVisible = !_isTranslationVisible;
            TranslationBorder.IsVisible = _isTranslationVisible;
            MealToggleLabel.TextColor = _isTranslationVisible ? Color.FromArgb("#00BCD4") : Colors.White;

            if (_isTranslationVisible)
            {
                _ = LoadPageTranslationAsync(_currentPageNumber);
            }
            else
            {
                _translationCts?.Cancel();
            }
            Preferences.Set("IsQuranTranslationVisible", _isTranslationVisible);
        }

        private void OnPositionChanged(object sender, PositionChangedEventArgs e)
        {
            int pageNumber = e.CurrentPosition + 1;
            if (pageNumber < 1 || pageNumber > TotalPages) return;
            _currentPageNumber = pageNumber;
            UpdatePageLabel(pageNumber);
            UpdateTitle(pageNumber);
            
            // Save progress
            Preferences.Set("LastReadPage", pageNumber);

            // Prefetch pages around the current page
            if (_isPageVisible) PrefetchPages(pageNumber);
            
            // Load translation for the active page if panel is open
            if (_isPageVisible && _isTranslationVisible)
            {
                _ = LoadPageTranslationAsync(pageNumber);
            }
        }

        private void PrefetchPages(int centerPageNumber)
        {
            foreach (int number in _imageWindow.ToArray())
            {
                if (Math.Abs(number - centerPageNumber) <= 2) continue;
                _pages[number - 1].Release();
                _imageWindow.Remove(number);
            }

            foreach (int offset in new[] { 0, 1, -1, 2, -2 })
            {
                int number = centerPageNumber + offset;
                if (number < 1 || number > TotalPages) continue;
                if (_imageWindow.Add(number))
                    _ = _pages[number - 1].LoadAsync();
                if (offset != 0 && _prefetchedTranslations.Add(number))
                    _ = PrefetchTranslationAsync(number);
            }
        }

        private async Task PrefetchTranslationAsync(int page)
        {
            try
            {
                await Task.Run(async () =>
                {
                    if (!_quranApiService.IsPageTranslationCached(page))
                        await _quranApiService.GetPageTranslationAsync(page);
                });
            }
            catch (Exception ex)
            {
                _prefetchedTranslations.Remove(page);
                System.Diagnostics.Debug.WriteLine($"Meal {page}: {ex.Message}");
            }
        }

        private void OnRetryImageClicked(object sender, EventArgs e)
        {
            if (_isPageVisible && sender is Button { BindingContext: MushafPageImage page })
                _ = page.LoadAsync(retry: true);
        }

        private void UpdatePageLabel(int pageNumber)
        {
            PageNumberLabel.Text = $"Sayfa {pageNumber - 1}";
        }

        private void UpdateTitle(int pageNumber)
        {
            var sure = KuranDataService.GetSureFromPage(pageNumber);
            int juz = KuranDataService.GetCuzNo(pageNumber);

            if (sure != null)
            {
                SurahNameLabel.Text = $"{sure.Ad} Sûresi";
                JuzLabel.Text = $"{juz}. Cüz";
                this.Title = $"{sure.Ad} - {juz}. Cüz";
            }
        }

        private async void OnGoToPageClicked(object sender, EventArgs e)
        {
            try
            {
                string result = await DisplayPromptAsync("Sayfaya Git", 
                    "Gitmek istediğiniz sayfa numarasını girin (0 - 604):",
                    "Git", 
                    "İptal", 
                    placeholder: (_currentPageNumber - 1).ToString(),
                    maxLength: 3, 
                    keyboard: Keyboard.Numeric);

                if (!string.IsNullOrWhiteSpace(result) && int.TryParse(result, out int targetPage))
                {
                    if (targetPage >= 0 && targetPage < TotalPages)
                    {
                        PageCarousel.ScrollTo(targetPage, position: ScrollToPosition.Center, animate: false);
                    }
                    else
                    {
                        await DisplayAlert("Hata", "Lütfen 0 ile 604 arasında geçerli bir sayfa numarası girin.", "Tamam");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private async Task LoadPageTranslationAsync(int pageNumber)
        {
            // Cancel previous active HTTP / I/O request on rapid swipe
            _translationCts?.Cancel();
            _translationCts?.Dispose();
            _translationCts = new CancellationTokenSource();
            var token = _translationCts.Token;

            TranslationListContainer.Children.Clear();
            
            bool isCached = _quranApiService.IsPageTranslationCached(pageNumber);

            // Only show spinner if data is NOT in cache and needs network fetch
            if (!isCached)
            {
                TranslationLoadingIndicator.IsVisible = true;
                TranslationLoadingIndicator.IsRunning = true;
            }
            else
            {
                TranslationLoadingIndicator.IsVisible = false;
                TranslationLoadingIndicator.IsRunning = false;
            }

            try
            {
                var verses = await _quranApiService.GetPageTranslationAsync(pageNumber, token);
                
                // If user swiped away while we were loading, discard results
                if (token.IsCancellationRequested || _currentPageNumber != pageNumber || !_isTranslationVisible)
                {
                    return;
                }

                TranslationListContainer.Children.Clear();

                if (verses == null || verses.Count == 0)
                {
                    var errorLabel = new Label
                    {
                        Text = "Bu sayfa meali yüklenemedi. İnternet bağlantınızı kontrol edin veya tüm sureleri indirmiş olduğunuzdan emin olun.",
                        TextColor = Colors.Red,
                        FontSize = 14,
                        HorizontalOptions = LayoutOptions.Center,
                        HorizontalTextAlignment = TextAlignment.Center,
                        Margin = new Thickness(10, 20)
                    };
                    TranslationListContainer.Children.Add(errorLabel);
                }
                else
                {
                    int lastSurahId = -1;
                    foreach (var ayah in verses)
                    {
                        // If this ayah belongs to a different Surah, show a header
                        if (ayah.SurahId != lastSurahId)
                        {
                            lastSurahId = ayah.SurahId;
                            var surahHeaderLabel = new Label
                            {
                                Text = $"{ayah.SurahName} Sûresi",
                                FontSize = 16,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = Color.FromArgb("#00BCD4"),
                                Margin = new Thickness(0, 10, 0, 5),
                                HorizontalOptions = LayoutOptions.Center
                            };
                            TranslationListContainer.Children.Add(surahHeaderLabel);
                        }

                        var verseStack = new VerticalStackLayout { Spacing = 4 };

                        // Translation text
                        var trLabel = new Label
                        {
                            FontSize = 14,
                            LineBreakMode = LineBreakMode.WordWrap,
                            HorizontalOptions = LayoutOptions.FillAndExpand
                        };
                        
                        var formattedText = new FormattedString();
                        formattedText.Spans.Add(new Span
                        {
                            Text = $"[{ayah.Number}] ",
                            FontAttributes = FontAttributes.Bold,
                            TextColor = Color.FromArgb("#00796B")
                        });
                        formattedText.Spans.Add(new Span
                        {
                            Text = ayah.Translation,
                            TextColor = AppInfo.Current.RequestedTheme == AppTheme.Dark ? Colors.White : Colors.Black
                        });
                        trLabel.FormattedText = formattedText;
                        
                        verseStack.Children.Add(trLabel);

                        // Separator line
                        var separator = new BoxView
                        {
                            HeightRequest = 1,
                            BackgroundColor = Color.FromArgb("#33FFFFFF"),
                            Opacity = 0.15,
                            Margin = new Thickness(0, 8, 0, 4)
                        };
                        verseStack.Children.Add(separator);

                        TranslationListContainer.Children.Add(verseStack);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Active request canceled due to page swipe - ignore cleanly
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading page translation: {ex.Message}");
            }
            finally
            {
                if (!token.IsCancellationRequested)
                {
                    TranslationLoadingIndicator.IsRunning = false;
                    TranslationLoadingIndicator.IsVisible = false;
                }
            }
        }

        private async void OnBackClicked(object sender, EventArgs e)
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

        protected override void OnAppearing()
        {
            base.OnAppearing();
            _isPageVisible = true;
            PrefetchPages(_currentPageNumber);
            if (_isTranslationVisible) _ = LoadPageTranslationAsync(_currentPageNumber);
            Shell.SetTabBarIsVisible(this, false);

            // Prevent screen from sleeping/locking while reading Quran
            try
            {
                DeviceDisplay.Current.KeepScreenOn = true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"KeepScreenOn activation failed: {ex.Message}");
            }
        }

        protected override void OnDisappearing()
        {
            base.OnDisappearing();
            _isPageVisible = false;
            foreach (int number in _imageWindow)
                _pages[number - 1].Release();
            _imageWindow.Clear();
            Shell.SetTabBarIsVisible(this, true);

            // Cancel any active background translation requests when navigating away
            _translationCts?.Cancel();
            _translationCts?.Dispose();
            _translationCts = null;
            
            // Allow screen to lock/sleep again
            try
            {
                DeviceDisplay.Current.KeepScreenOn = false;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"KeepScreenOn deactivation failed: {ex.Message}");
            }
        }
    }
}
