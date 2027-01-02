using Microsoft.Extensions.DependencyInjection;
using ReAchieve.Core.Achievements;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Steam;

namespace ReAchieve.Infrastructure.Refresh;

public static class RefreshServiceCollectionExtensions
{
    /// <summary>
    /// Registers the refresh engine, the daily job and the setup of the configured profile, with the one coordinator and progress service of the app. Needs
    /// the Steam client, the credential resolver,
    /// the database, the settings store, a <see cref="TimeProvider"/> and logging.
    /// </summary>
    public static IServiceCollection AddRefreshEngine(this IServiceCollection services)
    {
        services.AddSingleton<RefreshCoordinator>();
        services.AddSingleton<RefreshProgressService>();
        services.AddSingleton<IRefreshDiagnostics, LoggingRefreshDiagnostics>();

        // The typed client is transient; each run asks for a new one, so handlers are rotated as usual.
        services.AddSingleton<Func<ISteamApiClient>>(sp => sp.GetRequiredService<ISteamApiClient>);
        services.AddOwnedGamesRules();
        services.AddSingleton<IRefreshService, RefreshService>();
        services.AddSingleton<RetryList>();
        services.AddSingleton<DailyRefreshPolicy>();
        services.AddSingleton<IDailyRefreshJob, DailyRefreshJob>();
        services.AddSingleton<ConfiguredProfileSetup>();
        services.AddSingleton<ProfileService>();
        services.AddSingleton<IAchievementData, AchievementDataService>();
        return services;
    }
}
