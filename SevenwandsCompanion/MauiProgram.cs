using Microsoft.Extensions.Logging;

namespace SevenwandsCompanion
{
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

            // Register services for dependency injection
            builder.Services.AddSingleton<SevenwandsCompanion.Services.ThemeService>();
            builder.Services.AddSingleton<SevenwandsCompanion.Services.CarteService>();
            builder.Services.AddSingleton<SevenwandsCompanion.Services.HarvestService>();
#if WINDOWS
            // Lecture de l'écran pour la récolte automatique : Windows uniquement.
            builder.Services.AddSingleton<SevenwandsConsoleTool.IScreenTextReader, WinUI.WindowsScreenReader>();
#endif

#if DEBUG
    		builder.Logging.AddDebug();
#endif

#if WINDOWS
            WinUI.AccessibleRows.Register();
#elif ANDROID
            EditableFields.Register();
#endif

            return builder.Build();
        }
    }
}
