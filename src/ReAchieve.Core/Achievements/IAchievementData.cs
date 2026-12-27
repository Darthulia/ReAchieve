namespace ReAchieve.Core.Achievements;

/// <summary>
/// Display data that detection does not need, loaded from Steam when first wanted and cached (SPEC 5.2). A failed
/// fetch changes nothing and is tried again the next time.
/// </summary>
public interface IAchievementData
{
    /// <summary>Loads the schema when it was never loaded or the achievements have changed since.</summary>
    /// <returns>True when something was saved.</returns>
    Task<bool> EnsureSchemaAsync(string profileId, int appId, CancellationToken cancellationToken = default);

    /// <summary>Loads global percentages for the games whose values are missing or 7 days old.</summary>
    /// <param name="progress">Told (done, to do) after each fetch.</param>
    /// <returns>How many games were saved.</returns>
    Task<int> EnsureGlobalPercentsAsync(
        string profileId,
        IReadOnlyCollection<int> appIds,
        IProgress<(int Done, int Total)>? progress = null,
        CancellationToken cancellationToken = default);
}
