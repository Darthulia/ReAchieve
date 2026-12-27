using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Stores;
using ReAchieve.Web.Presentation;

namespace ReAchieve.Web.ViewModels;

/// <summary>One refresh as the Refresh history page shows it. Times are local; no end time while running.</summary>
public sealed record RefreshHistoryRow(
    long Id,
    string Mode,
    string Started,
    string? Finished,
    string Outcome,
    int Checked,
    int Changed,
    int Failed,
    int Events,
    IReadOnlyList<RetryGame> FailedGames,
    int Skipped = 0);

/// <summary>
/// What the Refresh history page shows (SPEC 5.7 page 7), for the profile selected in the UI: one row per refresh,
/// newest first, a page at a time.
/// </summary>
public sealed class RefreshHistoryViewModel(
    IRefreshLogStore refreshLog, IGameStore games, RetryList retries, IActiveProfile activeProfile)
{
    public const int PageSize = 50;

    private IReadOnlyList<RefreshLog> _rows = [];
    private HashSet<int> _saved = [];
    private int _page = 1;

    public bool IsLoaded { get; private set; }

    public bool HasProfile { get; private set; }

    /// <summary>The failed games that can be retried (SPEC 5.3).</summary>
    public IReadOnlyList<RetryGame> Retryable { get; private set; } = [];

    public int RowCount => _rows.Count;

    public int PageCount => Math.Max(1, (_rows.Count + PageSize - 1) / PageSize);

    /// <summary>The page shown, from 1. Set values are kept within the list.</summary>
    public int Page
    {
        get => _page;
        set => _page = Math.Clamp(value, 1, PageCount);
    }

    public IReadOnlyList<RefreshHistoryRow> PageRows => [.. _rows.Skip((_page - 1) * PageSize).Take(PageSize).Select(Row)];

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var profileId = activeProfile.ProfileId;
        HasProfile = profileId is not null;
        _rows = profileId is null ? [] : await refreshLog.ListAsync(profileId, cancellationToken);
        Retryable = profileId is null ? [] : await retries.ListAsync(profileId, cancellationToken);
        _saved = profileId is null ? [] : [.. await games.ListAppIdsAsync(profileId, cancellationToken)];
        Page = _page;
        IsLoaded = true;
    }

    private RefreshHistoryRow Row(RefreshLog log) => new(
        log.Id,
        log.Mode switch
        {
            RefreshMode.PerGame => "Single game",
            RefreshMode.Retry => "Retry failed",
            _ => log.Mode.ToString(),
        },
        LocalTime.Show(log.StartedAt),
        LocalTime.ShowOrNull(log.FinishedAt),
        log.Outcome.ToString(),
        log.GamesChecked,
        log.GamesChanged,
        log.GamesFailed,
        log.Events,
        [.. FailedGameList.Decode(log.FailedGames).Select(g => new RetryGame(g.AppId, g.Name, _saved.Contains(g.AppId)))],
        log.GamesSkipped);
}
