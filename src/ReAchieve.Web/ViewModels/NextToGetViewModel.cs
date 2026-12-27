using ReAchieve.Core.Completion;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Stores;

namespace ReAchieve.Web.ViewModels;

/// <summary>
/// What the Next to get page shows (SPEC 5.7 page 5), for the profile selected in the UI: the incomplete games with
/// achievements that are not ignored, closest to completion first. The list is shown a page at a time.
/// </summary>
public sealed class NextToGetViewModel(ILibraryQuery library, IGameStore games, IActiveProfile activeProfile)
{
    public const int PageSize = 60;

    private IReadOnlyList<Game> _games = [];
    private int _page = 1;

    public bool IsLoaded { get; private set; }

    public bool HasProfile { get; private set; }

    public int MatchCount => _games.Count;

    public int PageCount => Math.Max(1, (_games.Count + PageSize - 1) / PageSize);

    /// <summary>The page shown, from 1. Set values are kept within the list.</summary>
    public int Page
    {
        get => _page;
        set => _page = Math.Clamp(value, 1, PageCount);
    }

    public IReadOnlyList<Game> PageGames => [.. _games.Skip((_page - 1) * PageSize).Take(PageSize)];

    /// <summary>Puts the game on the ignore list and reads the list again.</summary>
    public async Task IgnoreAsync(int appId)
    {
        var profileId = activeProfile.ProfileId;
        if (profileId is null)
        {
            return;
        }

        await games.SetIgnoredInNextToGetAsync(profileId, appId, ignored: true);
        await LoadAsync();
    }

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var profileId = activeProfile.ProfileId;
        HasProfile = profileId is not null;
        var saved = profileId is null ? [] : await library.ListGamesAsync(profileId, cancellationToken);
        _games =
        [
            .. saved
                .Where(g => g.HasAchievements == true
                    && !g.IgnoredInNextToGet
                    && !CompletionRule.IsCompleted(g.UnlockedAchievements, g.TotalAchievements))
                // The exact share, not the rounded percentage.
                .OrderByDescending(g => (double)g.UnlockedAchievements / g.TotalAchievements)
                .ThenBy(g => g.TotalAchievements - g.UnlockedAchievements)
                // Never played sorts after every date.
                .ThenByDescending(g => g.LastPlayedAt ?? DateTime.MinValue)
                .ThenBy(g => g.Name, GameNames.Order)
                .ThenBy(g => g.AppId),
        ];
        Page = _page;
        IsLoaded = true;
    }
}
