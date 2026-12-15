using System;
using System.Globalization;
using System.Threading.Tasks;
using hadis.Services;
using hadis.Helpers;
using Microsoft.Maui.ApplicationModel;

namespace hadis
{
    public partial class kible : ContentPage
    {
        private readonly Pusula compass;
        private readonly BackgroundService _backgroundService;
        private readonly INativeCompassService _nativeCompassService;

        // State flags
        private CancellationTokenSource? _appearance;
        private bool _isCompassRunning;
        private int _displayAngle = -1;
        private bool? _aligned;
        private bool _showCheckmark;
        private Func<Task>? _onPermissionConfirm;

        private static readonly CultureInfo TurkishCulture = new("tr-TR");
        private static readonly Color EmeraldColor = Color.FromArgb("#34D399");
        private static readonly Color EmeraldLightColor = Color.FromArgb("#6EE7B7");
        private static readonly Color EmeraldBgColor = Color.FromArgb("#99022C22");
        private static readonly Color EmeraldStrokeColor = Color.FromArgb("#4D10B981");
        private static readonly Color AmberColor = Color.FromArgb("#FBBF24");
        private static readonly Color AmberLightColor = Color.FromArgb("#FDE68A");
        private static readonly Color AmberBgColor = Color.FromArgb("#99451A03");
        private static readonly Color AmberStrokeColor = Color.FromArgb("#4DF59E0B");

        public kible(
            BackgroundService backgroundService,
            INativeCompassService nativeCompassService)
        {
            InitializeComponent();
            CompassBarTicks.Drawable = new CompassTicks();
            compass = new Pusula();

            _backgroundService = backgroundService;
            _nativeCompassService = nativeCompassService;

            _backgroundService.ApplyBackground(BackgroundImage, BackgroundOverlay, applyBarColors: false);
        }

        // Tek yüzey, eskisiyle aynı 17 çizgi ve 18 birim aralık. Hareket sadece TranslationX ile.
        private sealed class CompassTicks : IDrawable
        {
            private static readonly Color TickColor = Colors.White.WithAlpha(0.45f);

            public void Draw(ICanvas canvas, RectF dirtyRect)
            {
                canvas.FillColor = TickColor;
                float x = (dirtyRect.Width - 307f) / 2;
                for (int i = 0; i < 17; i++)
                {
                    float width = i % 4 == 2 ? 1.5f : 1f;
                    float height = (i % 4) switch { 0 => 10, 2 => 14, _ => 6 };
                    canvas.FillRectangle(x, (dirtyRect.Height - height) / 2, width, height);
                    x += width + 18;
                }
            }
        }

        private void OnBackgroundImageHandlerChanged(object? sender, EventArgs e)
        {
#if ANDROID
            if (BackgroundImage?.Handler?.PlatformView is Android.Widget.ImageView imageView &&
                OperatingSystem.IsAndroidVersionAtLeast(31))
            {
                imageView.SetRenderEffect(
                    Android.Graphics.RenderEffect.CreateBlurEffect(28f, 28f, Android.Graphics.Shader.TileMode.Clamp!));
            }
#endif
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            _appearance ??= new CancellationTokenSource();

            try
            {
                _backgroundService.ApplyBackground(BackgroundImage, BackgroundOverlay);
                UpdateLocationDisplayFromPreferences();

                // Hide calibration warning on entry; it will appear only if compass reports low accuracy
                if (CalibrationWarningFrame != null)
                {
                    CalibrationWarningFrame.IsVisible = false;
                    CalibrationWarningFrame.Opacity = 0;
                }

                await CheckAndStartCompass();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Kible OnAppearing hatası: {ex.Message}");
            }
        }

        private void OnCompassLocationUpdated()
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                if (!_isCompassRunning) return;
                UpdateLocationDisplay(compass.HedefKibleAcisi, compass.MesafeKm);
            });
        }

        private void UpdateLocationDisplayFromPreferences()
        {
            if (compass.MesafeKm > 0)
            {
                UpdateLocationDisplay(compass.HedefKibleAcisi, compass.MesafeKm);
                return;
            }

            string locationName = GetDisplayLocationName();
            if (!string.IsNullOrEmpty(locationName))
            {
                LocationBearingLabel.Text = $"{locationName} • Hesaplanıyor...";
            }
        }

        private void UpdateLocationDisplay(double qiblaBearing, double distanceKm)
        {
            string locationName = GetDisplayLocationName();
            int roundedBearing = (int)Math.Round(qiblaBearing) % 360;
            string cardinal = GetCardinalDirection(roundedBearing);

            LocationBearingLabel.Text = string.IsNullOrEmpty(locationName)
                ? $"{roundedBearing}° {cardinal}"
                : $"{locationName} • {roundedBearing}° {cardinal}";

            if (distanceKm > 0)
            {
                int roundedDistance = (int)Math.Round(distanceKm);
                DistanceLabel.Text = $"{roundedDistance.ToString("N0", TurkishCulture)} km Mesafe";
            }
        }

        private static string GetDisplayLocationName()
        {
            string sehir = Preferences.Default.Get("ManuelSehir", "");
            string ilce = Preferences.Default.Get("ManuelIlce", "");

            if (!string.IsNullOrWhiteSpace(ilce) && !ilce.Equals(sehir, StringComparison.OrdinalIgnoreCase))
            {
                return $"{ilce}, {sehir}";
            }

            return !string.IsNullOrWhiteSpace(sehir) ? sehir : string.Empty;
        }

        private static string GetCardinalDirection(double angle)
        {
            string[] directions = { "K", "KD", "D", "GD", "G", "GB", "B", "KB" };
            int index = (int)Math.Round(((angle % 360) / 45.0)) % 8;
            return directions[index];
        }

        private async Task CheckAndStartCompass()
        {
            if (_appearance == null) return;
            var token = _appearance.Token;
            var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
            if (token.IsCancellationRequested) return;

            if (status != PermissionStatus.Granted)
            {
                LocationWarningFrame.IsVisible = true;
                kibleoku.IsVisible = false;
                AciDegeri.IsVisible = false;
                DirectionHintBorder.IsVisible = false;
                CompassBarContainer.IsVisible = false;
                CalibrationWarningFrame.IsVisible = false;

                StopCompassLogic();
            }
            else
            {
                LocationWarningFrame.IsVisible = false;
                kibleoku.IsVisible = true;
                AciDegeri.IsVisible = true;
                DirectionHintBorder.IsVisible = true;
                CompassBarContainer.IsVisible = true;

                await StartCompassLogic(token);
            }
        }

        private async Task StartCompassLogic(CancellationToken token)
        {
            // Guard: Zaten çalışıyorsa tekrar başlatma
            if (_isCompassRunning) return;

            _isCompassRunning = true;
            compass.KonumBilgisiGuncellendi += OnCompassLocationUpdated;
            _nativeCompassService.AccuracyChanged += OnCompassAccuracyChanged;
            try
            {
                _nativeCompassService.Start();
            }
            catch
            {
                StopCompassLogic();
                throw;
            }

            bool success = await compass.KontrolEt(token);
            if (token.IsCancellationRequested || !_isCompassRunning) return;

            if (success)
            {
                compass.AciDegisti -= KibleOkunuDondur;
                compass.AciDegisti += KibleOkunuDondur;
            }
            else
                ShowPermissionOverlay(
                    "Konum Alınamadı",
                    "Konum bilgisi alınamadı. Lütfen cihazınızın konum (GPS) özelliğinin açık olduğundan emin olun.",
                    "Tamam",
                    () => Task.CompletedTask,
                    "");
        }

        private void StopCompassLogic()
        {
            // Guard: Zaten durmuşsa tekrar durdurma
            if (!_isCompassRunning) return;

            _isCompassRunning = false;
            compass.KonumBilgisiGuncellendi -= OnCompassLocationUpdated;
            compass.AciDegisti -= KibleOkunuDondur;
            _nativeCompassService.AccuracyChanged -= OnCompassAccuracyChanged;
            try { compass.PusulaDurdur(); }
            finally { _nativeCompassService.Stop(); }
        }

        private async void OnRequestLocationPermission_Clicked(object sender, EventArgs e)
        {
            try
            {
                var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();

                if (status == PermissionStatus.Granted)
                {
                    await CheckAndStartCompass();
                    return;
                }

                if (Permissions.ShouldShowRationale<Permissions.LocationWhenInUse>())
                {
                    ShowPermissionOverlay(
                        "Konum İzni",
                        "Kıble yönünü doğru hesaplayabilmek için konum iznine ihtiyacımız var.",
                        "Tamam",
                        async () =>
                        {
                            var s = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
                            if (s == PermissionStatus.Granted) await CheckAndStartCompass();
                        });
                    return;
                }

                status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();

                if (status == PermissionStatus.Granted)
                {
                    await CheckAndStartCompass();
                }
                else
                {
                    ShowPermissionOverlay(
                        "İzin Gerekli",
                        "Konum izni verilmediği için kıble yönü hesaplanamıyor. Ayarlardan izin vermek ister misiniz?",
                        "Ayarlara Git",
                        () => { AppInfo.ShowSettingsUI(); return Task.CompletedTask; },
                        "İptal");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private void ShowPermissionOverlay(string title, string message, string confirmText, Func<Task> onConfirm, string cancelText = "İptal")
        {
            PermissionOverlayTitle.Text = title;
            PermissionOverlayMessage.Text = message;
            PermissionOverlayConfirmButton.Text = confirmText;
            PermissionOverlayCancelButton.Text = cancelText;

            _onPermissionConfirm = onConfirm;

            PermissionOverlayCancelButton.IsVisible = !string.IsNullOrEmpty(cancelText);

            PermissionOverlay.IsVisible = true;
        }

        private async void OnPermissionOverlayConfirm_Clicked(object sender, EventArgs e)
        {
            try
            {
                PermissionOverlay.IsVisible = false;
                if (_onPermissionConfirm != null) await _onPermissionConfirm();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private void OnPermissionOverlayCancel_Clicked(object sender, EventArgs e)
        {
            PermissionOverlay.IsVisible = false;
        }

        private void OnCompassAccuracyChanged(CompassAccuracy accuracy)
        {
            MainThread.BeginInvokeOnMainThread(() => _ = UpdateAccuracyAsync(accuracy));
        }

        private async Task UpdateAccuracyAsync(CompassAccuracy accuracy)
        {
            try
            {
                if (!_isCompassRunning) return;
                UpdateAccuracyBadge(accuracy);

                bool shouldBeVisible = (accuracy != CompassAccuracy.High);

                if (CalibrationWarningFrame != null)
                {
                    if (shouldBeVisible)
                    {
                        if (!CalibrationWarningFrame.IsVisible || CalibrationWarningFrame.Opacity < 1)
                        {
                            CalibrationWarningFrame.IsVisible = true;
                            await CalibrationWarningFrame.FadeTo(1, 250);
                        }
                    }
                    else
                    {
                        if (CalibrationWarningFrame.IsVisible && CalibrationWarningFrame.Opacity > 0)
                        {
                            await CalibrationWarningFrame.FadeTo(0, 1500);
                            CalibrationWarningFrame.IsVisible = false;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private void UpdateAccuracyBadge(CompassAccuracy accuracy)
        {
            switch (accuracy)
            {
                case CompassAccuracy.High:
                    AccuracyIconLabel.Text = "✓";
                    AccuracyIconLabel.TextColor = EmeraldColor;
                    AccuracyTextLabel.Text = "Yüksek Doğruluk";
                    AccuracyTextLabel.TextColor = EmeraldLightColor;
                    break;
                case CompassAccuracy.Medium:
                    AccuracyIconLabel.Text = "•";
                    AccuracyIconLabel.TextColor = AmberColor;
                    AccuracyTextLabel.Text = "Orta Doğruluk";
                    AccuracyTextLabel.TextColor = AmberLightColor;
                    break;
                default:
                    AccuracyIconLabel.Text = "!";
                    AccuracyIconLabel.TextColor = AmberColor;
                    AccuracyTextLabel.Text = "Kalibrasyon Gerekli";
                    AccuracyTextLabel.TextColor = AmberLightColor;
                    break;
            }
        }

        protected override void OnDisappearing()
        {
            base.OnDisappearing();
            _appearance?.Cancel();
            _appearance?.Dispose();
            _appearance = null;
            StopCompassLogic();
        }

        public void KibleOkunuDondur(double gelenaci)
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                if (!_isCompassRunning) return;
                kibleoku.SmoothRotateTo(gelenaci, 100);
                UpdateHorizontalCompassBar(gelenaci);

                double rawAngle = (360 - (gelenaci % 360)) % 360;
                int displayAngle = (int)Math.Round(rawAngle);

                if (displayAngle == 360) displayAngle = 0;
                if (displayAngle == _displayAngle) return;
                _displayAngle = displayAngle;

                int diff = displayAngle <= 180 ? displayAngle : 360 - displayAngle;
                AciDegeri.Text = $"{displayAngle}°";

                DirectionHintLabel.Text = diff <= 3 ? "KIBLE YÖNÜNDESİNİZ"
                    : displayAngle <= 180 ? $"{diff}° SOLA DÖNÜN" : $"{diff}° SAĞA DÖNÜN";
                UpdateAlignmentColors(diff <= 3);

                bool showCheckmark = diff <= 5;
                if (showCheckmark != _showCheckmark)
                {
                    _showCheckmark = showCheckmark;
                    _ = QiblaCheckmark.FadeToAsync(showCheckmark ? 1 : 0, 200);
                }
            });
        }

        private void UpdateHorizontalCompassBar(double gelenaci)
        {
            // gelenaci: 0..360 (Kıble sağdaysa 0..180, soldaysa 180..360)
            double normalized = ((gelenaci % 360) + 360) % 360;
            double signedAngle = normalized <= 180 ? normalized : normalized - 360;

            double barWidth = CompassBarContainer.Width > 0 ? CompassBarContainer.Width : 320;
            double markerWidth = QiblaBarMarker.Width > 0 ? QiblaBarMarker.Width : 74;
            double maxOffset = Math.Max(40, (barWidth - markerWidth) / 2.0 - 8);

            // ±90° görüş açısını çubuk genişliğine ölçekle
            double clamped = Math.Clamp(signedAngle / 90.0, -1.0, 1.0);
            QiblaBarMarker.TranslationX = clamped * maxOffset;

            // Arka plan cetvel çizgilerini açıya göre kaydır
            double tickOffset = (signedAngle % 30.0) / 30.0 * 19.0;
            CompassBarTicks.TranslationX = -tickOffset;

            // 90° dışındaysa kenar yön oklarını göster
            if (QiblaBarArrowLeft.IsVisible != (signedAngle < -90))
                QiblaBarArrowLeft.IsVisible = signedAngle < -90;
            if (QiblaBarArrowRight.IsVisible != (signedAngle > 90))
                QiblaBarArrowRight.IsVisible = signedAngle > 90;
        }

        private void UpdateAlignmentColors(bool isAligned)
        {
            if (_aligned == isAligned) return;
            _aligned = isAligned;

            AciDegeri.TextColor = isAligned ? EmeraldColor : Colors.White;
            DirectionHintLabel.TextColor = isAligned ? EmeraldLightColor : AmberLightColor;
            DirectionHintBorder.BackgroundColor = isAligned ? EmeraldBgColor : AmberBgColor;
            DirectionHintBorder.Stroke = isAligned ? EmeraldStrokeColor : AmberStrokeColor;
            if (isAligned)
            {
                QiblaBarMarker.Stroke = EmeraldColor;
                QiblaBarIcon.TextColor = EmeraldColor;
                QiblaBarText.TextColor = EmeraldLightColor;
                CompassBarCenterLine.Color = EmeraldColor;
            }
            else
            {
                QiblaBarMarker.Stroke = AmberColor;
                QiblaBarIcon.TextColor = AmberColor;
                QiblaBarText.TextColor = AmberLightColor;
                CompassBarCenterLine.Color = Color.FromArgb("#80FFFFFF");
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
