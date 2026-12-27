using ReAchieve.Core.Steam;

namespace ReAchieve.Core.Stores;

/// <summary>What is cached for one stored game.</summary>
/// <param name="SchemaAchievementCount">The achievement count when the schema was saved; null when it must be fetched.</param>
public sealed record GameCacheState(
    int AppId, int TotalAchievements, int? SchemaAchievementCount, DateTime? GlobalPercentsFetchedAt);

/// <summary>One unlocked achievement with its game, for the Rarity page (SPEC 5.7 page 4).</summary>
public sealed record UnlockedAchievement(
    int AppId, string GameName, string ApiName, string? DisplayName, double? GlobalPercent, DateTime? UnlockedAt,
    string? IconUrl = null, string? Description = null);

/// <summary>Cached display data of one named profile's stored games (SPEC 5.2).</summary>
public interface IAchievementDataStore
{
    /// <summary>The states of those of <paramref name="appIds"/> that are stored for the profile.</summary>
    Task<IReadOnlyList<GameCacheState>> ListCacheStatesAsync(
        string profileId, IReadOnlyCollection<int> appIds, CancellationToken cancellationToken = default);

    /// <summary>Writes names, descriptions, icons and the hidden flag to the game's achievements.</summary>
    Task SaveSchemaAsync(
        string profileId, int appId, GameSchema schema, int achievementCount,
        CancellationToken cancellationToken = default);

    /// <summary>Writes the percentages; an achievement without one keeps its old value.</summary>
    Task SaveGlobalPercentsAsync(
        string profileId, int appId, IReadOnlyDictionary<string, double> percents, DateTime fetchedAtUtc,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UnlockedAchievement>> ListUnlockedAsync(
        string profileId, CancellationToken cancellationToken = default);
}
