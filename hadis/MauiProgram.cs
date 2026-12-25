using Microsoft.Extensions.Logging;
using hadis.Services;
using hadis.ViewModels;
using Plugin.LocalNotification;
using Plugin.MauiMtAdmob;
#if MAUI_DEVFLOW
using Microsoft.Maui.DevFlow.Agent;
#endif

namespace hadis
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {

            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                .UseMauiMTAdmob()
#if ANDROID
                .ConfigureMauiHandlers(handlers =>
                {
                    // Sekmeler arası geçişte sayfaları yok edip yeniden kurmayan Shell renderer'ı
                    handlers.AddHandler(typeof(Shell), typeof(hadis.Platforms.Android.KeepAliveShellRenderer));
                })
#endif
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                    fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                });

#if MAUI_DEVFLOW
            builder.AddMauiDevFlowAgent();
#endif

            // Servisleri kaydet
            builder.Services.AddSingleton<StatusBarService>();
            builder.Services.AddSingleton<TabBarService>();
            builder.Services.AddSingleton<BackgroundService>();
            builder.Services.AddSingleton<ThemeService>();
            
            // HttpClient yapılandırması - Socket exhaustion önleme
            builder.Services.AddHttpClient();
            builder.Services.AddHttpClient("QuranApi", client =>
            {
                client.BaseAddress = new Uri("https://kuran-meali.com.tr/api/v1/");
                client.Timeout = TimeSpan.FromSeconds(30);
            });
            
            // Yeni Namaz Vakti API HttpClient
            builder.Services.AddHttpClient<NamazVaktiApiService>();
            
            builder.Services.AddSingleton<PrayerTimesService>();
            builder.Services.AddSingleton<QuranApiService>(); // Artık DI ile yönetiliyor
            builder.Services.AddSingleton<UpdateCheckerService>();
            
#if ANDROID
            builder.Services.AddSingleton<INativeCompassService, hadis.Platforms.Android.Services.AndroidCompassService>();
            builder.Services.AddSingleton<IImageService, hadis.Platforms.Android.Services.AndroidImageService>();
#else
            builder.Services.AddSingleton<INativeCompassService, hadis.Services.PlatformCompassService>();
            builder.Services.AddSingleton<IImageService, hadis.Services.PlatformImageService>();
#endif

            // Pages
            builder.Services.AddSingleton<MainPageViewModel>();
            builder.Services.AddSingleton<MainPage>();
            builder.Services.AddSingleton<kible>();
            builder.Services.AddSingleton<zikirmatik>();
            builder.Services.AddTransient<Kuran>();
            builder.Services.AddSingleton<Ayarlar>();
            builder.Services.AddTransient<BildirimAyarlari>();
            builder.Services.AddTransient<SehirSecimViewModel>();
            builder.Services.AddTransient<SehirSecim>();
            builder.Services.AddTransient<KonumViewModel>();
            builder.Services.AddTransient<KonumPage>();
            builder.Services.AddTransient<TemaAyarlari>();
            builder.Services.AddTransient<YakindakiCamiler>();
            builder.Services.AddTransient<HicriTakvim>();
            builder.Services.AddSingleton<Kutuphane>();

            // Notification Service
            builder.Services.AddSingleton<IAppNotificationService, NotificationService>();
            
            // AppShell'e IServiceProvider inject et
            builder.Services.AddSingleton<AppShell>();

            // Local Notification
            try
            {
#if ANDROID || IOS
                builder.UseLocalNotification();
#endif
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"LocalNotification initialization failed: {ex.Message}");
            }

            return builder.Build();
        }
    }
}
