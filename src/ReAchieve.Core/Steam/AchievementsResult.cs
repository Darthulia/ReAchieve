namespace ReAchieve.Core.Steam;

/// <summary>
/// Outcome of fetching one game's achievements. Exactly four cases; callers must handle each (SPEC D6, R2):
/// <list type="bullet">
/// <item><see cref="Achievements"/>: the game has achievements (a non-empty list).</item>
/// <item><see cref="NoAchievements"/>: the game genuinely has none. Only ever produced by a positive signal (also: HTTP 500 followed by an empty schema, SPEC 5.4)
/// (an empty list, or the "no stats" error). A failure is never mapped to this.</item>
/// <item><see cref="Failed"/>: this game could not be fetched; its state is "unknown" for this refresh and must
/// never cause a lost-completion event.</item>
/// <item><see cref="AuthorizationFailed"/>: HTTP 401/403 or a missing key. The refresh checks whether it is about this
/// game only or aborts (SPEC 5.4).</item>
/// </list>
/// </summary>
public abstract record AchievementsResult
{
    private AchievementsResult()
    {
    }

    public sealed record Achievements(IReadOnlyList<PlayerAchievement> Items) : AchievementsResult;

    public sealed record NoAchievements : AchievementsResult;

    /// <summary>Fixed-text reason (never contains the URL or key). <see cref="StatusCode"/> is the HTTP status when there was one.</summary>
    public sealed record Failed(string Reason, int? StatusCode = null) : AchievementsResult;

    public sealed record AuthorizationFailed(string Reason, int? StatusCode = null) : AchievementsResult;
}
