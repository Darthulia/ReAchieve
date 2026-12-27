using ReAchieve.Core.Completion;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Stores;

namespace ReAchieve.Web.ViewModels;

public enum GameTab
{
    WithAchievements,
    WithoutAchievements,
}

public enum GameSort
{
    Name,
    Completion,
    AchievementsLeft,
    LastPlayed,
    Playtime,
}

public enum GameFilter
{
    All,
    Incomplete,
    Completed,
    LostCompletion,
    Ignored,
}

/// <summary>
/// What the Games page shows (SPEC 5.7 page 2, D17), for the profile selected in the UI. Sorting and the status filter
/// apply to games with achievements; the name search applies to both tabs. The list is shown a page at a time, and
/// any change of tab, sort, filter or search goes back to the first page.
/// </summary>
public sealed class GamesViewModel(ILibraryQuery library, IActiveProfile activeProfile)
{
    public const int PageSize = 60;

    private IReadOnlyList<Game> _games = [];
    private IReadOnlyList<Game> _matches = [];
    private GameTab _tab;
    private GameSort _sort;
    private GameFilter _filter;
    private string _search = string.Empty;
    private int _page = 1;

    public bool IsLoaded { get; private set; }

    public bool HasProfile { get; private set; }

    public int WithAchievementsCount => _games.Count(g => g.HasAchievements == true);

    public int WithoutAchievementsCount => _games.Count(g => g.HasAchievements == false);

    public GameTab Tab
    {
        get => _tab;
        set => Change(ref _tab, value);
    }

    public GameSort Sort
    {
        get => _sort;
        set => Change(ref _sort, value);
    }

    public GameFilter Filter
    {
        get => _filter;
        set => Change(ref _filter, value);
    }

    public string Search
    {
        get => _search;
        set => Change(ref _search, value ?? string.Empty);
    }

    /// <summary>Sorting by last played cannot work: no saved game has a date, so the order is by name.</summary>
    public bool ShowNoLastPlayedNotice =>
        IsLoaded && _tab == GameTab.WithAchievements && _sort == GameSort.LastPlayed
        && _games.Count > 0 && _games.All(g => g.LastPlayedAt is null);

    public int MatchCount => _matches.Count;

    /// <summary>The search or the filter leaves nothing of the tab.</summary>
    public bool HasNoMatches => IsLoaded && _matches.Count == 0;

    public int PageCount => Math.Max(1, (_matches.Count + PageSize - 1) / PageSize);

    /// <summary>The page shown, from 1. Set values are kept within the list.</summary>
    public int Page
    {
        get => _page;
        set => _page = Math.Clamp(value, 1, PageCount);
    }

    public IReadOnlyList<Game> PageGames => [.. _matches.Skip((_page - 1) * PageSize).Take(PageSize)];

    /// <summary>Reads the games again. The chosen tab, sort, filter, search and page are kept.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var profileId = activeProfile.ProfileId;
        HasProfile = profileId is not null;
        _games = profileId is null ? [] : await library.ListGamesAsync(profileId, cancellationToken);
        Apply();
        Page = _page;
        IsLoaded = true;
    }

    private void Change<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        _page = 1;
        Apply();
    }

    private void Apply()
    {
        var withAchievements = _tab == GameTab.WithAchievements;
        var search = _search.Trim();
        var games = _games.Where(g => g.HasAchievements == withAchievements
            && g.Name.Contains(search, StringComparison.OrdinalIgnoreCase));

        if (!withAchievements)
        {
            _matches = [.. games.OrderBy(g => g.Name, GameNames.Order).ThenBy(g => g.AppId)];
            return;
        }

        _matches = [.. Ordered(games.Where(Matches))];
    }

    private bool Matches(Game game) => _filter switch
    {
        GameFilter.Incomplete => !IsCompleted(game),
        GameFilter.Completed => IsCompleted(game),
        GameFilter.LostCompletion => game.LostCompletionSince is not null,
        GameFilter.Ignored => game.IgnoredInNextToGet,
        _ => true,
    };

    private IEnumerable<Game> Ordered(IEnumerable<Game> games)
    {
        var ordered = _sort switch
        {
            GameSort.Completion => games
                .OrderByDescending(Share)
                .ThenBy(Left)
                .ThenByDescending(LastPlayed),
            GameSort.AchievementsLeft => games.OrderBy(Left).ThenByDescending(Share),
            GameSort.LastPlayed => games.OrderByDescending(LastPlayed),
            GameSort.Playtime => games.OrderByDescending(g => g.PlaytimeMinutes),
            _ => games.OrderBy(g => g.Name, GameNames.Order),
        };

        return ordered.ThenBy(g => g.Name, GameNames.Order).ThenBy(g => g.AppId);
    }

    private static bool IsCompleted(Game game) =>
        CompletionRule.IsCompleted(game.UnlockedAchievements, game.TotalAchievements);

    // The exact share, not the rounded percentage, so that 9996 of 10000 comes before 9994 of 10000.
    private static double Share(Game game) =>
        game.TotalAchievements == 0 ? 0 : (double)game.UnlockedAchievements / game.TotalAchievements;

    private static int Left(Game game) => game.TotalAchievements - game.UnlockedAchievements;

    // Never played sorts after every date.
    private static DateTime LastPlayed(Game game) => game.LastPlayedAt ?? DateTime.MinValue;
}
