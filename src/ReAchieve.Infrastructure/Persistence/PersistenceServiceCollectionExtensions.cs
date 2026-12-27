using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ReAchieve.Core.Detection;
using ReAchieve.Core.Notifications;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Settings;
using ReAchieve.Core.Stores;

namespace ReAchieve.Infrastructure.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    /// <summary>
    /// Registers the SQLite database in <paramref name="dataRoot"/>, the active profile, the context factory and the
    /// stores built on it.
    /// Nothing touches the disk here; <see cref="DatabaseInitializer"/> creates the folder and migrates at startup.
    /// </summary>
    public static IServiceCollection AddAppDatabase(this IServiceCollection services, string dataRoot)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(AppDatabase.GetConnectionString(dataRoot))
            .Options;

        services.AddSingleton(options);
        services.AddSingleton<ActiveProfileState>();
        services.AddSingleton<IActiveProfile>(sp => sp.GetRequiredService<ActiveProfileState>());
        services.AddSingleton<IProfileSelector>(sp => sp.GetRequiredService<ActiveProfileState>());
        services.AddSingleton<IAppDbContextFactory, AppDbContextFactory>();
        services.AddSingleton(sp => new DatabaseInitializer(
            sp.GetRequiredService<IAppDbContextFactory>(), dataRoot, sp.GetRequiredService<ILogger<DatabaseInitializer>>()));
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<INotificationStore, NotificationStore>();
        services.AddSingleton<NotificationService>();
        services.AddSingleton<IGameStore, GameStore>();
        services.AddSingleton<GameDetectionService>();
        services.AddSingleton<ManualLostCompletionService>();
        services.AddSingleton<IRefreshLogStore, RefreshLogStore>();
        services.AddSingleton<IProfileStore, ProfileStore>();
        services.AddSingleton<ILibraryQuery, LibraryQuery>();
        services.AddSingleton<IAchievementDataStore, AchievementDataStore>();
        services.AddSingleton<IDatabaseBackup>(sp => new DatabaseBackup(
            dataRoot, sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<DatabaseBackup>>()));
        return services;
    }

    /// <summary>
    /// Registers the settings store. Its defaults are the <c>Settings</c> section of <paramref name="configuration"/>.
    /// Needs <see cref="AddAppDatabase"/>.
    /// </summary>
    public static IServiceCollection AddAppSettings(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AppSettings>().Bind(configuration.GetSection(AppSettings.SectionName));
        services.AddSingleton<ISettingsStore, SettingsStore>();
        return services;
    }
}
