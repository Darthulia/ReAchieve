namespace ReAchieve.Core.Refresh;

/// <summary>The refresh modes of SPEC 5.3, for one named profile (a SteamID64), whatever the UI has selected.</summary>
public interface IRefreshService
{
    /// <summary>
    /// Checks every owned game, runs detection, saves per game and writes the refresh log. Live progress goes to
    /// <see cref="RefreshProgressService"/>. An aborted or failed refresh returns a <see cref="RefreshSummary"/> that
    /// says so and creates a "refresh failed" message; it does not throw. The profile must already be in the profile
    /// list.
    /// </summary>
    /// <exception cref="ArgumentException">The profile id is not a SteamID64.</exception>
    /// <exception cref="OperationCanceledException">
    /// The token was cancelled while games were being fetched. The refresh is logged as cancelled first and nothing
    /// else is saved. Once saving has started the token is ignored.
    /// </exception>
    Task<RefreshSummary> RunHardAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The hard refresh as the daily job runs it (<see cref="DailyRefreshJob"/>). With
    /// <paramref name="failureAlreadyReported"/> a refresh that does not succeed creates no "refresh failed" message:
    /// it is a retry of a failure that has one (SPEC 5.3). The summary and the refresh log are the same either way.
    /// </summary>
    /// <exception cref="ArgumentException">The profile id is not a SteamID64.</exception>
    /// <exception cref="OperationCanceledException">As for <see cref="RunHardAsync"/>.</exception>
    Task<RefreshSummary> RunDailyAsync(
        string profileId, bool failureAlreadyReported, CancellationToken cancellationToken = default);

    /// <summary>
    /// Like <see cref="RunHardAsync"/>, with the same abort and failure rules, but fetches only the stored games that
    /// have achievements and are not completed. It therefore cannot detect lost completion or a no-achievement game
    /// gaining achievements, and it does not count as a full check.
    /// </summary>
    /// <exception cref="ArgumentException">The profile id is not a SteamID64.</exception>
    /// <exception cref="OperationCanceledException">As for <see cref="RunHardAsync"/>.</exception>
    Task<RefreshSummary> RunSoftAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Like <see cref="RunHardAsync"/>, with the same abort and failure rules, but fetches only the games of
    /// <see cref="RetryList"/> that Steam still lists, saved or not. It does not count as a full check. With nothing to
    /// retry it does not start (<see cref="RefreshSummary.Started"/> false).
    /// </summary>
    /// <exception cref="ArgumentException">The profile id is not a SteamID64.</exception>
    /// <exception cref="OperationCanceledException">As for <see cref="RunHardAsync"/>.</exception>
    Task<RefreshSummary> RunRetryAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fetches one stored game and runs every detection for it. The owned games are read first: a game Steam no longer
    /// lists is not fetched, nothing is saved and the refresh fails. It may run beside a bulk refresh, and is refused
    /// (<see cref="RefreshSummary.Started"/> false) while that game is being processed or when the game is not stored
    /// for the profile. It writes a refresh log row; a failure also creates a "refresh failed" message. Live progress
    /// is not reported, and playtime and last played are left as they are.
    /// </summary>
    /// <exception cref="ArgumentException">The profile id is not a SteamID64.</exception>
    /// <exception cref="OperationCanceledException">
    /// The token was cancelled before saving. The refresh is logged as cancelled first and nothing else is saved.
    /// </exception>
    Task<RefreshSummary> RunGameAsync(string profileId, int appId, CancellationToken cancellationToken = default);
}
