using Microsoft.Extensions.Logging;
using Test2.Views;

namespace Test2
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

            // Register services
            builder.Services.AddTransient<LoginPage>();
            builder.Services.AddTransient<MainDashboardPage>();
            builder.Services.AddTransient<ChatPage>();
            builder.Services.AddTransient<RatingPage>();

#if DEBUG
    		builder.Logging.AddDebug();
#endif

            return builder.Build();
        }
    }
}
