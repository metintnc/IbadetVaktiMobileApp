using System;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Networking;

namespace hadis.Services
{
    public class UpdateInfoModel
    {
        [JsonPropertyName("latest_version")]
        public string LatestVersion { get; set; } = "1.2.3";

        [JsonPropertyName("minimum_required_version")]
        public string MinimumRequiredVersion { get; set; } = "1.2.1";

        [JsonPropertyName("update_title")]
        public string UpdateTitle { get; set; } = "Yeni Güncelleme Mevcut! 🚀";

        [JsonPropertyName("update_message")]
        public string UpdateMessage { get; set; } = "Uygulamamıza Kur'an-ı Kerim yakınlaştırma, sayfa düzeltmeleri ve performans iyileştirmeleri eklendi. Kesintisiz bir deneyim için lütfen güncelleyin.";

        [JsonPropertyName("is_force_update")]
        public bool IsForceUpdate { get; set; } = false;
    }

    public enum UpdateStatus
    {
        None,
        Optional,
        Force
    }

    public class UpdateCheckResult
    {
        public UpdateStatus Status { get; set; } = UpdateStatus.None;
        public UpdateInfoModel Info { get; set; } = new UpdateInfoModel();
    }

    public class UpdateCheckerService
    {
        private readonly HttpClient _httpClient;
        
        // Paket adınız: com.metintnc.namazvakti
        public const string PackageName = "com.metintnc.namazvakti";

        /// <summary>
        /// Zorunlu güncelleme bekleniyorsa true. Güncelleme penceresi ana sayfadadır; alt sekme çubuğu
        /// ile diğer sayfalara geçilip uygulamanın kullanılmaya devam etmesini engellemek için kullanılır.
        /// </summary>
        public static bool ForceUpdatePending { get; set; }

        // Yedek / Zorunlu Durum Kontrolü için GitHub URL
        public static string DefaultConfigUrl = "https://raw.githubusercontent.com/metintnc/IbadetVaktiMobileApp/main/version.json";

        public UpdateCheckerService(HttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        /// <summary>
        /// Uzak sürüm yapılandırmasını ve Android'de Play Core kullanılabilirliğini kontrol eder.
        /// </summary>
        public async Task<UpdateCheckResult> CheckForUpdateAsync(string? customUrl = null)
        {
            var result = new UpdateCheckResult();

            try
            {
                if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
                    return result;

                Version currentVersion = AppInfo.Current.Version;

                var remoteConfig = await FetchRemoteConfigAsync(customUrl);
                if (remoteConfig == null ||
                    !Version.TryParse(remoteConfig.LatestVersion, out var latestVersion) ||
                    latestVersion <= currentVersion)
                    return result;

#if ANDROID
                if (!await IsPlayStoreUpdateAvailableAsync())
                    return result;
#endif

                if (Version.TryParse(remoteConfig.MinimumRequiredVersion, out var minimumVersion) &&
                    minimumVersion > currentVersion)
                    return new UpdateCheckResult { Status = UpdateStatus.Force, Info = remoteConfig };

                if (ShouldShowUpdateAlert(remoteConfig.LatestVersion))
                    return new UpdateCheckResult { Status = UpdateStatus.Optional, Info = remoteConfig };
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"UpdateCheckerService hatası: {ex.Message}");
            }

            return result;
        }

        /// <summary>
        /// Google Play Resmî In-App Update (Alttan Açılan Bottom Sheet) Akışını Başlatır.
        /// </summary>
        public async Task TriggerInAppUpdateAsync(bool isForce)
        {
#if ANDROID
            try
            {
                var activity = Platform.CurrentActivity;
                if (activity != null)
                {
                    var appUpdateManager = Xamarin.Google.Android.Play.Core.AppUpdate.AppUpdateManagerFactory.Create(activity);
                    var appUpdateInfoTask = appUpdateManager.GetAppUpdateInfo();

                    var listener = new OnSuccessListenerHandler(result =>
                    {
                        try
                        {
                            var info = result as Xamarin.Google.Android.Play.Core.AppUpdate.AppUpdateInfo;
                            if (info != null && info.UpdateAvailability() == Xamarin.Google.Android.Play.Core.AppUpdate.Install.Model.UpdateAvailability.UpdateAvailable)
                            {
                                int updateType = isForce 
                                    ? Xamarin.Google.Android.Play.Core.AppUpdate.Install.Model.AppUpdateType.Immediate 
                                    : Xamarin.Google.Android.Play.Core.AppUpdate.Install.Model.AppUpdateType.Flexible;

                                if (info.IsUpdateTypeAllowed(updateType))
                                {
                                    appUpdateManager.StartUpdateFlowForResult(info, updateType, activity, 999);
                                    return;
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"StartUpdateFlowForResult hatası: {ex.Message}");
                        }

                        // Resmî akış açılamadıysa mağaza linkini aç (Fallback)
                        _ = OpenPlayStoreAsync();
                    });

                    var failureListener = new OnFailureListenerHandler(ex =>
                    {
                        _ = OpenPlayStoreAsync();
                    });

                    appUpdateInfoTask.AddOnSuccessListener(listener);
                    appUpdateInfoTask.AddOnFailureListener(failureListener);
                    return;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Native In-App Update Hatası: {ex.Message}");
            }
#endif

            // Android dışı veya hata durumunda doğrudan Play Store açılır
            await OpenPlayStoreAsync();
        }

        private async Task<UpdateInfoModel?> FetchRemoteConfigAsync(string? customUrl)
        {
            try
            {
                string url = !string.IsNullOrWhiteSpace(customUrl) ? customUrl : DefaultConfigUrl;
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Add("Cache-Control", "no-cache");

                using var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode) return null;

                string jsonContent = await response.Content.ReadAsStringAsync();
                using var document = JsonDocument.Parse(jsonContent);
                var remoteConfig = document.RootElement.Deserialize<UpdateInfoModel>(new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                if (remoteConfig == null)
                    return null;

                // Only explicitly supplied versions can drive update decisions.
                bool hasLatestVersion = false;
                bool hasMinimumVersion = false;
                foreach (var property in document.RootElement.EnumerateObject())
                {
                    var name = property.Name;
                    hasLatestVersion |= string.Equals(name, "latest_version", StringComparison.OrdinalIgnoreCase);
                    hasMinimumVersion |= string.Equals(name, "minimum_required_version", StringComparison.OrdinalIgnoreCase);
                }

                if (!hasLatestVersion)
                    return null;

                if (!hasMinimumVersion)
                    remoteConfig.MinimumRequiredVersion = string.Empty;

                return remoteConfig;
            }
            catch
            {
                return null;
            }
        }

#if ANDROID
        private static async Task<bool> IsPlayStoreUpdateAvailableAsync()
        {
            var manager = Xamarin.Google.Android.Play.Core.AppUpdate.AppUpdateManagerFactory.Create(Android.App.Application.Context);
            var task = manager.GetAppUpdateInfo();
            var availability = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            task.AddOnSuccessListener(new OnSuccessListenerHandler(result =>
            {
                var info = result as Xamarin.Google.Android.Play.Core.AppUpdate.AppUpdateInfo;
                availability.TrySetResult(info?.UpdateAvailability() ==
                    Xamarin.Google.Android.Play.Core.AppUpdate.Install.Model.UpdateAvailability.UpdateAvailable);
            }));
            task.AddOnFailureListener(new OnFailureListenerHandler(_ => availability.TrySetResult(false)));

            return await availability.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
#endif

        private bool ShouldShowUpdateAlert(string latestVersion)
        {
            string lastDismissedVersion = Preferences.Get("LastDismissedUpdateVersion", "");
            if (lastDismissedVersion == latestVersion)
            {
                long lastDismissedTime = Preferences.Get("LastDismissedUpdateTime", 0L);
                DateTime dismissedDate = new DateTime(lastDismissedTime);
                if (DateTime.UtcNow - dismissedDate < TimeSpan.FromDays(1))
                {
                    return false;
                }
            }
            return true;
        }

        public void DismissUpdate(string version)
        {
            Preferences.Set("LastDismissedUpdateVersion", version);
            Preferences.Set("LastDismissedUpdateTime", DateTime.UtcNow.Ticks);
        }

        public async Task OpenPlayStoreAsync()
        {
            try
            {
                string marketUri = $"market://details?id={PackageName}";
                bool opened = await Launcher.OpenAsync(marketUri);

                if (!opened)
                {
                    string webUri = $"https://play.google.com/store/apps/details?id={PackageName}";
                    await Launcher.OpenAsync(webUri);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Play Store açılırken hata oluştu: {ex.Message}");
                try
                {
                    string webUri = $"https://play.google.com/store/apps/details?id={PackageName}";
                    await Launcher.OpenAsync(webUri);
                }
                catch { }
            }
        }
    }

#if ANDROID
    internal class OnSuccessListenerHandler : Java.Lang.Object, Android.Gms.Tasks.IOnSuccessListener
    {
        private readonly Action<Java.Lang.Object?> _onSuccess;
        public OnSuccessListenerHandler(Action<Java.Lang.Object?> onSuccess) => _onSuccess = onSuccess;
        public void OnSuccess(Java.Lang.Object? result) => _onSuccess(result);
    }

    internal class OnFailureListenerHandler : Java.Lang.Object, Android.Gms.Tasks.IOnFailureListener
    {
        private readonly Action<Java.Lang.Exception> _onFailure;
        public OnFailureListenerHandler(Action<Java.Lang.Exception> onFailure) => _onFailure = onFailure;
        public void OnFailure(Java.Lang.Exception e) => _onFailure(e);
    }
#endif
}
