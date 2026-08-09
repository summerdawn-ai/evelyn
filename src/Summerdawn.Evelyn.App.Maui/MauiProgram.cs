using Microsoft.Extensions.Logging;

using Summerdawn.Evelyn.App.Maui.Storage;
using Summerdawn.Evelyn.App.Services;
using Summerdawn.Evelyn.App.Storage;

namespace Summerdawn.Evelyn.App.Maui;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

#if DEBUG
        builder.Logging.AddDebug();
#endif

        builder.Services.AddSingleton<IAppPreferences, MauiPreferencesStore>();
        builder.Services.AddSingleton<ISecretStore, MauiSecretStore>();
        builder.Services.AddSingleton(new HttpClient());
        builder.Services.AddSingleton<EvelynApiClient>();
        builder.Services.AddSingleton<ConnectionSettingsValidator>();
        builder.Services.AddSingleton<AppStateStore>();
        builder.Services.AddSingleton<MainPageViewModel>();
        builder.Services.AddTransient<MainPage>();
        builder.Services.AddTransient<ConnectionPage>();

        return builder.Build();
    }
}
