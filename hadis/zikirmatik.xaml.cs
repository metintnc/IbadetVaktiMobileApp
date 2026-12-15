using hadis.Helpers;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading.Tasks;
using hadis.Services;

namespace hadis
{
    public partial class zikirmatik : ContentPage
    {
        private int sayı = 0;
        private int toplam = 0;
        private int hedef = 100;
        private string seciliZikir = "Sübhanallah";
        private bool sesDurum = true;
        private const string ZikirHistoryKey = "ZikirHistory";
        private readonly BackgroundService _backgroundService;
        private bool _stateRestored = false;
        private readonly IDispatcherTimer _saveTimer;
        private Window? _subscribedWindow;
        private Dictionary<string, Dictionary<string, int>> _history = new();
        private DateTime _historyDate;
        private Dictionary<string, int>? _todayCounts;
        private bool _pendingSave;
        private bool _animating;
        private int _lastPercent = -1;
        private int _lastRemaining = -1;

        private static readonly Color CyanLightColor = Color.FromArgb("#67E8F9");
        private static readonly Color EmeraldColor = Color.FromArgb("#34D399");

        public zikirmatik(BackgroundService backgroundService)
        {
            InitializeComponent();
            _backgroundService = backgroundService;
            _saveTimer = Dispatcher.CreateTimer();
            _saveTimer.IsRepeating = false;
            _saveTimer.Interval = TimeSpan.FromMilliseconds(500);
            _saveTimer.Tick += (_, _) => FlushCounts();
            _backgroundService.ApplyBackground(BackgroundImage, BackgroundOverlay, applyBarColors: false);
        }

        private void RestorePersistedState()
        {
            try
            {
                _history = LoadZikirHistory();
            }
            catch (JsonException ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }

            sayı = Preferences.Default.Get("sonSayi", 0);
            toplam = Preferences.Default.Get("Toplam", 0);
            hedef = Preferences.Default.Get("ZikirHedef", 100);
            seciliZikir = Preferences.Default.Get("SeciliZikir", "Sübhanallah");
            sesDurum = Preferences.Default.Get("SesDurum", true);

            zikirsayisi.Text = sayı.ToString();
            HedefLabel.Text = $"Hedef: {hedef}";
            UpdateSelectedDhikrLabels();
            UpdateVibrationUI();
            UpdateProgress();
        }

        private void UpdateSelectedDhikrLabels()
        {
            SeciliZikirLabel.Text = $"Seçili Zikir: {seciliZikir}";
            DhikrPillLabel.Text = seciliZikir switch
            {
                "Sübhanallah" => "سُبْحَانَ اللَّهِ  « Sübhanallah »",
                "Elhamdülillah" => "الْحَمْدُ لِلَّهِ  « Elhamdülillah »",
                "Allahu Ekber" => "اللَّهُ أَكْبَرُ  « Allahu Ekber »",
                "La ilahe illallah" => "لَا إِلَٰهَ إِلَّا اللَّهُ  « La ilahe illallah »",
                "Estağfirullah" => "أَسْتَغْفِرُ اللَّهَ  « Estağfirullah »",
                _ => $"« {seciliZikir} »"
            };
        }

        private void UpdateVibrationUI()
        {
            SesTitresimIcon.Text = sesDurum ? "📳" : "🔕";
            SesTitresimText.Text = sesDurum ? "Titreşim" : "Sessiz";
            HapticToggleBorder.Opacity = sesDurum ? 1.0 : 0.65;
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            _backgroundService.ApplyBackground(BackgroundImage, BackgroundOverlay);
            if (!_stateRestored)
            {
                _stateRestored = true;
                RestorePersistedState();
            }
            if (Window is { } window && _subscribedWindow != window)
            {
                _subscribedWindow = window;
                window.Stopped += OnWindowStopped;
            }
        }

        protected override void OnDisappearing()
        {
            if (_subscribedWindow != null)
            {
                _subscribedWindow.Stopped -= OnWindowStopped;
                _subscribedWindow = null;
            }
            FlushCounts();
            base.OnDisappearing();
        }

        private void OnWindowStopped(object? sender, EventArgs e) => FlushCounts();

        private void FlushCounts()
        {
            _saveTimer.Stop();
            if (!_pendingSave) return;
            try
            {
                Preferences.Default.Set("sonSayi", sayı);
                Preferences.Default.Set("Toplam", toplam);
                SaveZikirHistory(_history);
                _pendingSave = false;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private Dictionary<string, Dictionary<string, int>> LoadZikirHistory()
        {
            var json = Preferences.Default.Get(ZikirHistoryKey, string.Empty);
            if (string.IsNullOrEmpty(json))
                return new Dictionary<string, Dictionary<string, int>>();
            return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, int>>>(json) ?? new();
        }

        private void SaveZikirHistory(Dictionary<string, Dictionary<string, int>> history)
        {
            var json = JsonSerializer.Serialize(history);
            Preferences.Default.Set(ZikirHistoryKey, json);
        }

        private async void zikirbutton_Clicked(object sender, EventArgs e)
        {
            try
            {
                await CountZikirAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private async Task CountZikirAsync()
        {
            sayı++;
            toplam++;
            var today = DateTime.Today;
            if (_todayCounts == null || today != _historyDate)
            {
                _historyDate = today;
                string key = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                if (!_history.TryGetValue(key, out _todayCounts))
                    _history[key] = _todayCounts = new();
            }
            _todayCounts[seciliZikir] = _todayCounts.GetValueOrDefault(seciliZikir) + 1;
            _pendingSave = true;
            _saveTimer.Stop();
            _saveTimer.Start();

            zikirsayisi.Text = sayı.ToString();
            if (sayı <= hedef) UpdateProgress();

            bool reachedTarget = sayı == hedef;
            if (sesDurum)
                VibrateAsync(reachedTarget ? 500 : sayı % 33 == 0 ? 150 : 80);

            if (reachedTarget)
            {
                _ = CelebrateAchievement();
                await DisplayAlert("Tebrikler! 🎉", $"{hedef} {seciliZikir} tamamlandı!", "Tamam");
            }
            else if (!_animating)
            {
                await AnimateButton();
            }
        }

        private static void VibrateAsync(int milliseconds)
        {
            _ = Task.Run(() =>
            {
                try
                {
#if ANDROID
                    if (milliseconds == 80 && OperatingSystem.IsAndroidVersionAtLeast(26) &&
                        Android.App.Application.Context.GetSystemService(Android.Content.Context.VibratorService)
                            is Android.OS.Vibrator vibrator && vibrator.HasVibrator)
                    {
                        using var effect = Android.OS.VibrationEffect.CreateOneShot(80, Android.OS.VibrationEffect.DefaultAmplitude);
                        using var attributes = new Android.Media.AudioAttributes.Builder()
                            .SetContentType(Android.Media.AudioContentType.Sonification)
                            .SetUsage(Android.Media.AudioUsageKind.Alarm)
                            .Build();
                        vibrator.Vibrate(effect, attributes);
                        return;
                    }
#endif
                    Vibration.Default.Vibrate(TimeSpan.FromMilliseconds(milliseconds));
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                }
            });
        }

        private async Task AnimateButton()
        {
            _animating = true;
            try
            {
                if (!await zikirbutton.ScaleTo(0.95, 50, Easing.CubicOut))
                    await zikirbutton.ScaleTo(1.0, 100, Easing.SpringOut);
            }
            finally
            {
                _animating = false;
            }
        }

        private void UpdateProgress()
        {
            double progress = Math.Min((double)sayı / hedef, 1.0);
            _progress = progress;
            ApplyProgressOffset();

            int yuzde = (int)(progress * 100);
            if (_lastPercent != yuzde)
            {
                if (_lastPercent < 0 || (_lastPercent == 100) != (yuzde == 100))
                    IlerlemeYuzdeLabel.TextColor = yuzde == 100 ? EmeraldColor : CyanLightColor;
                _lastPercent = yuzde;
                IlerlemeYuzdeLabel.Text = $"İlerleme: %{yuzde}";
            }

            int kalan = Math.Max(0, hedef - sayı);
            if (_lastRemaining != kalan)
            {
                _lastRemaining = kalan;
                KalanLabel.Text = $"Kalan: {kalan}";
            }
        }

        private double _progress;

        // Çubuk tam genişlikte kalır; Border kırptığı için yalnızca kaydırılır (yerleşim tetiklemez).
        private void ApplyProgressOffset()
        {
            double width = IlerlemeIbresi.Width;
            if (width <= 0) return;
            double offset = -(1 - _progress) * width;
            if (IlerlemeIbresi.TranslationX != offset)
                IlerlemeIbresi.TranslationX = offset;
        }

        private void OnProgressBarSizeChanged(object? sender, EventArgs e) => ApplyProgressOffset();

        private async Task CelebrateAchievement()
        {
            await zikirbutton.ScaleTo(1.15, 200, Easing.SpringOut);
            await zikirbutton.ScaleTo(1.0, 200, Easing.SpringIn);
        }

        private void sifirla_Clicked(object sender, EventArgs e)
        {
            ResetConfirmationOverlay.IsVisible = true;
        }

        private void OnCancelReset_Clicked(object sender, EventArgs e)
        {
            ResetConfirmationOverlay.IsVisible = false;
        }

        private void OnConfirmReset_Clicked(object sender, EventArgs e)
        {
            ResetConfirmationOverlay.IsVisible = false;

            sayı = 0;
            zikirsayisi.Text = sayı.ToString();
            _pendingSave = true;
            FlushCounts();
            UpdateProgress();
            if (sesDurum) VibrateAsync(100);
        }

        private void HedefAyarla_Clicked(object sender, EventArgs e)
        {
            HedefEntry.Text = hedef.ToString();
            TargetSelectionOverlay.IsVisible = true;
        }

        private void OnCancelTarget_Clicked(object sender, EventArgs e)
        {
            HedefEntry.IsEnabled = false;
            HedefEntry.IsEnabled = true;
            HedefEntry.Unfocus();

            TargetSelectionOverlay.IsVisible = false;
        }

        private void OnPresetTarget_Clicked(object sender, EventArgs e)
        {
            if (sender is Button btn)
            {
                HedefEntry.Text = btn.Text;
            }
        }

        protected override bool OnBackButtonPressed()
        {
            if (CustomZikirOverlay.IsVisible)
            {
                CustomZikirOverlay.IsVisible = false;
                ZikirSelectionOverlay.IsVisible = true;
                return true;
            }
            if (ZikirSelectionOverlay.IsVisible)
            {
                ZikirSelectionOverlay.IsVisible = false;
                return true;
            }
            if (TargetSelectionOverlay.IsVisible)
            {
                TargetSelectionOverlay.IsVisible = false;
                return true;
            }
            if (ResetConfirmationOverlay.IsVisible)
            {
                ResetConfirmationOverlay.IsVisible = false;
                return true;
            }

            MainThread.BeginInvokeOnMainThread(async () =>
            {
                try { await Shell.Current.GoToAsync("//MainPage"); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
            });
            return true;
        }

        private async void OnSaveTarget_Clicked(object sender, EventArgs e)
        {
            try
            {
                HedefEntry.IsEnabled = false;
                HedefEntry.IsEnabled = true;
                HedefEntry.Unfocus();

                if (!string.IsNullOrEmpty(HedefEntry.Text) && int.TryParse(HedefEntry.Text, out int yeniHedef) && yeniHedef > 0)
                {
                    hedef = yeniHedef;
                    HedefLabel.Text = $"Hedef: {hedef}";
                    Preferences.Default.Set("ZikirHedef", hedef);
                    UpdateProgress();
                    await AnimateProgressUpdate();
                    TargetSelectionOverlay.IsVisible = false;
                }
                else
                {
                    HedefEntry.Text = "";
                    HedefEntry.Placeholder = "Geçerli sayı girin!";
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private async Task AnimateProgressUpdate()
        {
            await IlerlemeIbresi.ScaleTo(1.05, 200, Easing.CubicOut);
            await IlerlemeIbresi.ScaleTo(1.0, 200, Easing.CubicIn);
        }

        private void ZikirSec_Clicked(object sender, EventArgs e)
        {
            ZikirSelectionOverlay.IsVisible = true;
        }

        private void OnCancelZikirSelection_Clicked(object sender, EventArgs e)
        {
            ZikirSelectionOverlay.IsVisible = false;
        }

        private void OnSelectZikir_Clicked(object sender, EventArgs e)
        {
            if (sender is Button btn)
            {
                seciliZikir = btn.Text;
                UpdateSelectedDhikrLabels();
                Preferences.Default.Set("SeciliZikir", seciliZikir);
                ZikirSelectionOverlay.IsVisible = false;
            }
        }

        private void OnOpenCustomZikir_Clicked(object sender, EventArgs e)
        {
            ZikirSelectionOverlay.IsVisible = false;
            CustomZikirEntry.Text = "";
            CustomZikirOverlay.IsVisible = true;
        }

        private void OnCancelCustomZikir_Clicked(object sender, EventArgs e)
        {
            CustomZikirEntry.IsEnabled = false;
            CustomZikirEntry.IsEnabled = true;
            CustomZikirEntry.Unfocus();

            CustomZikirOverlay.IsVisible = false;
            ZikirSelectionOverlay.IsVisible = true;
        }

        private void OnSaveCustomZikir_Clicked(object sender, EventArgs e)
        {
            CustomZikirEntry.IsEnabled = false;
            CustomZikirEntry.IsEnabled = true;
            CustomZikirEntry.Unfocus();

            if (!string.IsNullOrWhiteSpace(CustomZikirEntry.Text))
            {
                seciliZikir = CustomZikirEntry.Text.Trim();
                UpdateSelectedDhikrLabels();
                Preferences.Default.Set("SeciliZikir", seciliZikir);
                CustomZikirOverlay.IsVisible = false;
            }
            else
            {
                CustomZikirEntry.Placeholder = "Lütfen bir zikir yazın!";
            }
        }

        private void SesTitresim_Clicked(object sender, EventArgs e)
        {
            sesDurum = !sesDurum;
            UpdateVibrationUI();
            Preferences.Default.Set("SesDurum", sesDurum);

            VibrateAsync(50);
        }

        private async void Istatistik_Clicked(object sender, EventArgs e)
        {
            try
            {
                FlushCounts();
                await NavigationGuard.PushAsync(Navigation, () => new IstatistikPage());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }
    }
}
