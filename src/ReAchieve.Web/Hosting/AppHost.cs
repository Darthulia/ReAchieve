using Microsoft.AspNetCore.Hosting.StaticWebAssets;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.FileProviders;
using ReAchieve.Core.Configuration;
using ReAchieve.Infrastructure.Configuration;
using ReAchieve.Infrastructure.Logging;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Infrastructure.Refresh;
using ReAchieve.Infrastructure.Secrets;
using ReAchieve.Infrastructure.Steam;
using ReAchieve.Web.Components;
using ReAchieve.Web.Setup;
using ReAchieve.Web.ViewModels;

namespace ReAchieve.Web.Hosting;

/// <summary>
/// The web app: configuration (the embedded appsettings.json, User Secrets in Development, environment variables,
/// command line), services, the daily refresh and the pages. It listens on loopback only (SPEC 5.1, D11).
/// </summary>
public static class AppHost
{
    private const string Defaults = "appsettings.json";

    private const string PublishedScript = "wwwroot._framework.blazor.web.js";

    /// <summary>True in the published exe, which carries the page's files itself.</summary>
    public static bool IsPublished { get; } =
        typeof(AppHost).Assembly.GetManifestResourceInfo(PublishedScript) is not null;

    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ApplicationName = typeof(AppHost).Assembly.GetName().Name,
            // The exe may be started from any folder. A development run keeps the project folder.
            ContentRootPath = IsPublished ? AppContext.BaseDirectory : null,
        });

        // The defaults are embedded in the program, below every other source.
        builder.Configuration.Sources.Insert(0, new JsonStreamConfigurationSource
        {
            Stream = typeof(AppHost).Assembly.GetManifestResourceStream(Defaults)
                ?? throw new InvalidOperationException($"{Defaults} is missing from the program."),
        });

        // A configured non-loopback address stops the app before it listens.
        var listen = LocalListenAddress.Resolve(builder.Configuration[LocalListenAddress.ConfigurationKey]);
        builder.WebHost.ConfigureKestrel(options =>
        {
            if (listen.Address is null)
            {
                options.ListenLocalhost(listen.Port);
            }
            else
            {
                options.Listen(listen.Address, listen.Port);
            }
        });

        // Scripts and styles from build output, also outside Development (#117). The exe has them embedded.
        if (!IsPublished)
        {
            StaticWebAssetsLoader.UseStaticWebAssets(builder.Environment, builder.Configuration);
        }

        // Serilog: console plus daily rolling file in the data root (outside the repo), with key redaction (SPEC 5.9).
        var dataRoot = DataRoot.Resolve(builder.Configuration);
        builder.Logging.AddAppLogging(dataRoot);

        var services = builder.Services;
        services.AddRazorComponents()
            .AddInteractiveServerComponents();
        services.AddSteamCredentials();

        // SQLite database in the data root; every data scope is bound to one profile (SPEC D10).
        services.AddAppDatabase(dataRoot);
        services.AddAppSettings(builder.Configuration);

        // The API key entered in the UI, encrypted (SPEC 5.1); it wins over User Secrets and environment variables.
        services.AddStoredApiKey(SecretsServiceCollectionExtensions.ResolveKeyRingPath(builder.Configuration));

        // Steam client, refresh engine and the daily refresh (SPEC 5.3). The UI starts manual refreshes (M4).
        services.AddSteamApiClient();
        services.AddGameHeaderImages();
        services.AddRefreshEngine();
        services.AddHostedService<DailyRefreshService>();
        services.AddSingleton<SetupStatusService>();

        // Scoped means for as long as a browser tab's connection lives; transient means one visit of a page.
        // The navigation badge count (SPEC 5.6, #28).
        services.AddScoped<NavBadgeViewModel>();
        // The bell and its popover in the navigation bar.
        services.AddScoped<NotificationBellViewModel>();
        services.AddScoped<PageLayoutViewModel>();
        // The Home page and its refresh buttons (#30, #34).
        services.AddScoped<HomeViewModel>();
        services.AddScoped<RefreshViewModel>();
        // The Notifications page: one visit, so that leaving it marks what that visit showed (#33).
        services.AddTransient<NotificationsViewModel>();
        // The Games page keeps its sort, filters and page; the detail page follows one visit.
        services.AddScoped<GamesViewModel>();
        services.AddTransient<GameDetailViewModel>();
        // The Rarity page (#37).
        services.AddTransient<RarityViewModel>();
        // The sections of the Settings page (#40, #42, #44).
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<ApiKeyService>();
        services.AddTransient<ApiKeyViewModel>();
        services.AddTransient<BackupViewModel>();
        // The profile switcher and the profile section (#43).
        services.AddScoped<ProfilesViewModel>();
        // Next to get (#38) and Refresh history (#39).
        services.AddScoped<NextToGetViewModel>();
        services.AddTransient<RefreshHistoryViewModel>();

        var app = builder.Build();

        app.UseFriendlyErrorPages();

        // Without a usable API key the landing page sends the owner to the configure page (SPEC 5.1).
        app.Use(async (context, next) =>
        {
            if (HttpMethods.IsGet(context.Request.Method)
                && context.Request.Path == "/"
                && !context.RequestServices.GetRequiredService<SetupStatusService>().IsApiKeyConfigured)
            {
                context.Response.Redirect("/configure");
                return;
            }

            await next();
        });

        if (IsPublished)
        {
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = new EmbeddedFileProvider(typeof(AppHost).Assembly, "wwwroot"),
            });
        }

        app.UseAntiforgery();

        if (!IsPublished)
        {
            app.MapStaticAssets();
        }

        app.MapRazorComponents<App>()
            .AddInteractiveServerRenderMode();

        return app;
    }
}
