using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Stores;
using ReAchieve.Web.Presentation;
using ReAchieve.Web.Setup;

namespace ReAchieve.Web.ViewModels;

/// <summary>
/// What the Home page shows (SPEC 5.7 page 1), for the profile selected in the UI. With no profile selected, or one
/// that is not in the profile list, <see cref="HasProfile"/> is false and there is nothing else to show. Call
/// <see cref="LoadAsync"/> to read again.
/// </summary>
public sealed class HomeViewModel(
    ILibraryQuery library,
    IRefreshLogStore refreshLog,
    IActiveProfile activeProfile,
    SetupStatusService setup,
    TimeProvider time)
{
    // Steam's window: a value read longer ago than this says nothing about the last two weeks.
    private static readonly TimeSpan RecentWindow = TimeSpan.FromDays(14);

    private LibraryOverview? _overview;
    private RefreshLog? _lastFullCheck;

    public bool IsLoaded { get; private set; }

    public bool HasProfile => _overview is not null;

    /// <summary>No usable API key, so a refresh cannot work (SPEC 5.1).</summary>
    public bool IsKeyMissing { get; private set; }

    public string Name => _overview?.Profile.PersonaName ?? "Unnamed profile";

    public string? AvatarUrl => _overview?.Profile.AvatarUrl;

    public int GameCount => _overview?.GameCount ?? 0;

    /// <summary>Completed games of all saved games.</summary>
    public string CompletedGamesText => $"{_overview?.CompletedGameCount ?? 0} of {GameCount}";

    public int TotalAchievements => _overview?.TotalAchievements ?? 0;

    /// <summary>Unlocked of all achievements over all games, with the rounding rule of SPEC 5.7.</summary>
    public string CompletionText =>
        ProgressFormat.Label(_overview?.UnlockedAchievements ?? 0, _overview?.TotalAchievements ?? 0);

    public IReadOnlyList<Game> LostGames => _overview?.LostCompletionGames ?? [];

    /// <summary>Games with playtime in the last two weeks, as last read from Steam, the most played first.</summary>
    public IReadOnlyList<Game> RecentGames { get; private set; } = [];

    /// <summary>When that was read, in local time; null when there is nothing to show.</summary>
    public string? RecentReadText => LocalTime.ShowOrNull(RecentGames.Max(g => g.RecentPlaytimeReadAt));

    /// <summary>When the last successful hard refresh ended, in local time, or "never".</summary>
    public string LastFullCheckText =>
        LocalTime.ShowOrNull(_lastFullCheck?.FinishedAt ?? _lastFullCheck?.StartedAt) ?? "never";

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var profileId = activeProfile.ProfileId;
        var overview = profileId is null ? null : await library.FindOverviewAsync(profileId, cancellationToken);
        if (profileId is null || overview is null)
        {
            _overview = null;
            _lastFullCheck = null;
            RecentGames = [];
        }
        else
        {
            _lastFullCheck = await refreshLog.FindLastSuccessfulHardAsync(profileId, cancellationToken);
            _overview = overview;
            var since = time.GetUtcNow().UtcDateTime - RecentWindow;
            RecentGames = [.. overview.RecentGames.Where(g => g.RecentPlaytimeReadAt >= since)];
        }

        IsKeyMissing = !setup.IsApiKeyConfigured;
        IsLoaded = true;
    }
}
