namespace ReAchieve.Core.Steam;

/// <summary>
/// Outcome of a per-game Steam call that is not part of detection (schema, global percentages). Same split as
/// <see cref="AchievementsResult"/>: a failure is never mapped to <see cref="NotFound"/>, which is only produced by a
/// positive signal (the game or its data is absent in a well-formed response). Cancellation still throws.
/// </summary>
public abstract record SteamResult<T>
{
    private SteamResult()
    {
    }

    public sealed record Success(T Value) : SteamResult<T>;

    /// <summary>The game is unknown to Steam or has no such data (for example an empty schema).</summary>
    public sealed record NotFound : SteamResult<T>;

    /// <summary>Fixed-text reason (never contains the URL or key).</summary>
    public sealed record Failed(string Reason, int? StatusCode = null) : SteamResult<T>;

    public sealed record AuthorizationFailed(string Reason, int? StatusCode = null) : SteamResult<T>;
}
