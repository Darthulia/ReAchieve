namespace ReAchieve.Core.Steam;

public interface ISteamApiClient
{
    /// <summary>
    /// Lists every game the profile owns (including played free games). An empty library returns an empty list.
    /// </summary>
    /// <exception cref="SteamAuthorizationException">Missing or rejected key (HTTP 401 or 403).</exception>
    /// <exception cref="SteamPrivateProfileException">The profile's game details are private.</exception>
    /// <exception cref="SteamApiException">Any other failure (HTTP error, timeout, unreadable response).</exception>
    Task<IReadOnlyList<OwnedGame>> GetOwnedGamesAsync(string steamId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fetches all achievements of one game for one profile. Never throws for per-game problems: the outcome is an
    /// <see cref="AchievementsResult"/> that separates "has achievements", "genuinely none" and "failed" (SPEC D6, R2).
    /// Cancellation still throws <see cref="OperationCanceledException"/>.
    /// </summary>
    Task<AchievementsResult> GetPlayerAchievementsAsync(string steamId, int appId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Name and avatar of one profile (SPEC 5.1). Returns null when Steam knows no such profile (empty player list).
    /// </summary>
    /// <exception cref="SteamAuthorizationException">Missing or rejected key (HTTP 401 or 403).</exception>
    /// <exception cref="SteamApiException">Any other failure.</exception>
    Task<PlayerSummary?> GetPlayerSummaryAsync(string steamId, CancellationToken cancellationToken = default);

    /// <summary>Achievement definitions of one game (names, descriptions, icons, hidden flag). Never throws for per-game problems.</summary>
    Task<SteamResult<GameSchema>> GetSchemaForGameAsync(int appId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Global unlock percentage per achievement API name. Never throws for per-game problems. This endpoint is public:
    /// no key is sent (see DECISIONS M1-15).
    /// </summary>
    Task<SteamResult<IReadOnlyList<GlobalAchievementPercentage>>> GetGlobalAchievementPercentagesAsync(int appId, CancellationToken cancellationToken = default);
}
