using ReAchieve.Core.Domain;
using ReAchieve.Core.Stores;

namespace ReAchieve.Core.Refresh;

/// <summary>A game a retry would fetch. One that is not saved has no detail page.</summary>
public sealed record RetryGame(int AppId, string Name, bool IsSaved);

/// <summary>
/// The games "Retry failed games" offers (SPEC 5.3): those that failed in the latest hard or soft refresh that recorded
/// failures and have not been fetched successfully since. A later successful hard refresh without failures leaves none.
/// Retries themselves are not looked at, so a game stays until it succeeds, also after a cancelled or aborted retry.
/// </summary>
public sealed class RetryList(IRefreshLogStore refreshLog, IGameStore games)
{
    public async Task<IReadOnlyList<RetryGame>> ListAsync(string profileId, CancellationToken cancellationToken = default)
    {
        var source = (await refreshLog.ListAsync(profileId, cancellationToken)).FirstOrDefault(l =>
            l.Mode is RefreshMode.Hard or RefreshMode.Soft
            && (l.FailedGames is not null || (l.Mode == RefreshMode.Hard && l.Outcome == RefreshOutcome.Succeeded)));
        var failed = FailedGameList.Decode(source?.FailedGames);
        if (source is null || failed.Count == 0)
        {
            return [];
        }

        var since = (await games.ListCheckedSinceAsync(profileId, source.StartedAt, cancellationToken)).ToHashSet();
        var saved = (await games.ListAppIdsAsync(profileId, cancellationToken)).ToHashSet();
        return [.. failed
            .Where(f => !since.Contains(f.AppId))
            .Select(f => new RetryGame(f.AppId, f.Name, saved.Contains(f.AppId)))];
    }
}
