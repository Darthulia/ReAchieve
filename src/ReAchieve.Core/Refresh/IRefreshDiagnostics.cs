using ReAchieve.Core.Domain;

namespace ReAchieve.Core.Refresh;

/// <summary>
/// What a refresh reports for the log file (SPEC 5.9). An interface because Core depends on no logging package.
/// Must not throw.
/// </summary>
public interface IRefreshDiagnostics
{
    /// <summary>The owned games were read. Counts only.</summary>
    void OwnedGamesRead(int games, int withLastPlayed, int withRecentPlaytime);

    /// <summary>A game stayed "unknown". <paramref name="reason"/> is fixed text without names, ids or keys.</summary>
    void GameFailed(int appId, string reason);

    /// <summary>Fetching or saving one game threw; the game stays "unknown".</summary>
    void GameError(int appId, Exception error);

    /// <summary>An abort rule stopped the refresh (SPEC 5.4). <paramref name="reason"/> is fixed text without names, ids or keys.</summary>
    void RefreshAborted(RefreshMode mode, string reason);

    /// <summary>The refresh did not succeed because of <paramref name="error"/>.</summary>
    void RefreshStopped(RefreshMode mode, Exception error);
}
