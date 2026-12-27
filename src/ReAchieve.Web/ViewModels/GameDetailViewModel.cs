using ReAchieve.Core.Achievements;
using ReAchieve.Core.Detection;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Settings;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Stores;
using ReAchieve.Web.Presentation;

namespace ReAchieve.Web.ViewModels;

/// <summary>One row of the Game detail page.</summary>
/// <param name="Achievement">
/// What may be shown: a hidden, locked achievement has no display name and no description here (SPEC D15).
/// </param>
/// <param name="IsNewSinceLoss">Added since the game was last at 100%, while it is marked as lost completion.</param>
public sealed record AchievementItem(GameAchievement Achievement, bool IsNewSinceLoss);

/// <summary>How the achievement list of a game is ordered.</summary>
public enum AchievementSort
{
    /// <summary>Most common first, as on Steam; reversed, rarest first.</summary>
    Rarity,

    /// <summary>The latest unlock first; reversed, the oldest. Locked ones stay below.</summary>
    UnlockDate,

    /// <summary>A to Z; reversed, Z to A.</summary>
    Name,
}

/// <summary>
/// What the Game detail page shows and does (SPEC 5.7 page 3, 5.3 mode 3), for the profile selected in the UI.
/// Register as transient: it follows one visit of the page.
/// </summary>
public sealed partial class GameDetailViewModel(
    ILibraryQuery library,
    IRefreshService refresh,
    IActiveProfile activeProfile,
    NavBadgeViewModel badge,
    IAchievementData data,
    ISettingsStore settingsStore,
    ManualLostCompletionService marking,
    IGameStore games,
    ILogger<GameDetailViewModel> logger)
{
    public const string RefreshedMessage = "Game refreshed.";

    public const string ErrorMessage = "The refresh stopped because of an unexpected error. See the log file.";

    private int _appId;

    public bool IsLoaded { get; private set; }

    public bool HasProfile { get; private set; }

    /// <summary>Null when there is no profile or the game is not saved for it.</summary>
    public Game? Game { get; private set; }

    /// <summary>
    /// New since the loss first, then unlocked (latest first), then locked (most common first, else by shown name).
    /// </summary>
    public IReadOnlyList<AchievementItem> Achievements { get; private set; } = [];

    /// <summary>The stored snapshots, oldest first.</summary>
    public IReadOnlyList<GameSnapshot> History { get; private set; } = [];

    /// <summary>The owner's rarity tiers, lowest first.</summary>
    public IReadOnlyList<RarityTier> Tiers { get; private set; } = [];

    public RarityTier? BandOf(GameAchievement achievement) =>
        RarityViewModel.Band(achievement.GlobalPercent, Tiers);

    /// <summary>
    /// How far across a row its rarity colour reaches: the rarer, the further. Null for a row without colour.
    /// </summary>
    public string? FadeStyle(GameAchievement achievement)
    {
        if (achievement.GlobalPercent is not { } percent || BandOf(achievement) is not { } tier || tier == RarityTiers.Common)
        {
            return null;
        }

        var reach = 15 + (80 * (1 - Math.Clamp(percent / Tiers[^1].Under, 0, 1)));
        return FormattableString.Invariant($"--sad-rarity-reach: {reach:0}%");
    }

    /// <summary>The unlocked achievements fewest players have.</summary>
    public IReadOnlyList<GameAchievement> Rarest => [.. Achievements.Select(a => a.Achievement)
        .Where(a => a.Unlocked && a.GlobalPercent is not null)
        .OrderBy(a => a.GlobalPercent)
        .Take(10)];

    public int UnlockedIn(RarityTier band) =>
        Achievements.Count(a => a.Achievement.Unlocked && BandOf(a.Achievement) == band);

    /// <summary>The locked achievements most players have.</summary>
    public IReadOnlyList<GameAchievement> EasiestRemaining => [.. Achievements.Select(a => a.Achievement)
        .Where(a => !a.Unlocked)
        .OrderByDescending(a => a.GlobalPercent ?? -1)
        .Take(10)];

    public string Search { get; set; } = string.Empty;

    public AchievementSort Sort { get; set; } = AchievementSort.Rarity;

    public bool SortReversed { get; set; }

    /// <summary>The order in words, for the button that turns it around.</summary>
    public string SortDirectionText => (Sort, SortReversed) switch
    {
        (AchievementSort.Rarity, false) => "Most common first",
        (AchievementSort.Rarity, true) => "Rarest first",
        (AchievementSort.UnlockDate, false) => "Newest first",
        (AchievementSort.UnlockDate, true) => "Oldest first",
        (_, false) => "A to Z",
        (_, true) => "Z to A",
    };

    public bool HideCompleted { get; set; }

    public bool HideIncomplete { get; set; }

    /// <summary><see cref="Achievements"/> after the search, the two check boxes and the chosen order.</summary>
    public IReadOnlyList<AchievementItem> VisibleAchievements
    {
        get
        {
            var shown = Achievements.Where(a =>
                !(HideCompleted && a.Achievement.Unlocked)
                && !(HideIncomplete && !a.Achievement.Unlocked)
                && Matches(a.Achievement, Search?.Trim()));

            // What was added since the loss stays on top, except when ordering by name. Without a percentage: last.
            return (Sort, SortReversed) switch
            {
                (AchievementSort.Rarity, true) => [.. shown.OrderByDescending(a => a.IsNewSinceLoss)
                    .ThenBy(a => a.Achievement.GlobalPercent ?? double.MaxValue)],
                (AchievementSort.Rarity, false) => [.. shown.OrderByDescending(a => a.IsNewSinceLoss)
                    .ThenByDescending(a => a.Achievement.GlobalPercent ?? -1)],
                (AchievementSort.Name, false) => [.. shown.OrderBy(a => Title(a.Achievement), StringComparer.InvariantCultureIgnoreCase)],
                (AchievementSort.Name, true) => [.. shown.OrderByDescending(a => Title(a.Achievement), StringComparer.InvariantCultureIgnoreCase)],
                (_, true) => [.. shown.OrderByDescending(a => a.IsNewSinceLoss)
                    .ThenByDescending(a => a.Achievement.Unlocked)
                    .ThenBy(a => a.Achievement.Unlocked ? a.Achievement.UnlockedAt ?? DateTime.MaxValue : default)],
                _ => [.. shown],
            };
        }
    }

    private static string Title(GameAchievement a) =>
        AchievementText.Title(a.Hidden, a.Unlocked, a.DisplayName, a.ApiName);

    // A hidden, locked achievement has no description here, so a search cannot reveal it.
    private static bool Matches(GameAchievement a, string? search) =>
        string.IsNullOrEmpty(search)
        || Title(a).Contains(search, StringComparison.InvariantCultureIgnoreCase)
        || (a.Description?.Contains(search, StringComparison.InvariantCultureIgnoreCase) ?? false);

    public int NewSinceLossCount => Achievements.Count(a => a.IsNewSinceLoss);

    /// <summary>What was added since the game was last at 100%, or null when there is nothing to say.</summary>
    public string? LossText { get; private set; }

    public bool IsRefreshing { get; private set; }

    /// <summary>The outcome of the latest refresh from this page, or null.</summary>
    public string? Message { get; private set; }

    public bool MessageIsError { get; private set; }

    /// <summary>The game can be marked as lost completion by hand (SPEC 5.5).</summary>
    public bool CanMarkLost => Game is not null && ManualLostCompletionService.CanMark(Game);

    /// <summary>The game carries a mark set by hand, which can be removed again.</summary>
    public bool CanUnmarkLost => Game is not null && ManualLostCompletionService.CanUnmark(Game);

    /// <summary>Marks the game as lost completion by hand, then reads it again.</summary>
    public Task MarkLostAsync() => ChangeMarkAsync(mark: true);

    /// <summary>Removes a mark set by hand, then reads the game again.</summary>
    public Task UnmarkLostAsync() => ChangeMarkAsync(mark: false);

    /// <summary>A game with achievements can be hidden from "Next to get"; an ignored one can always be shown.</summary>
    public bool CanIgnore => Game is { HasAchievements: true } or { IgnoredInNextToGet: true };

    /// <summary>Puts the game on the ignore list of "Next to get" or takes it off, then reads it again.</summary>
    public async Task ToggleIgnoredAsync()
    {
        var profileId = activeProfile.ProfileId;
        if (profileId is null || Game is null)
        {
            return;
        }

        var appId = _appId;
        await games.SetIgnoredInNextToGetAsync(profileId, appId, !Game.IgnoredInNextToGet);
        if (appId == _appId)
        {
            await LoadAsync(appId);
        }
    }

    private async Task ChangeMarkAsync(bool mark)
    {
        var profileId = activeProfile.ProfileId;
        if (profileId is null || Game is null)
        {
            return;
        }

        var appId = _appId;
        _ = mark
            ? await marking.MarkAsync(profileId, appId)
            : await marking.UnmarkAsync(profileId, appId);
        if (appId == _appId)
        {
            await LoadAsync(appId);
        }
    }

    public async Task LoadAsync(int appId, CancellationToken cancellationToken = default)
    {
        if (appId != _appId)
        {
            _appId = appId;
            Search = string.Empty;
            Sort = AchievementSort.Rarity;
            SortReversed = false;
            HideCompleted = HideIncomplete = false;
            Show(null, isError: false);
        }

        var profileId = activeProfile.ProfileId;
        HasProfile = profileId is not null;
        var details = profileId is null ? null : await library.FindGameAsync(profileId, appId, cancellationToken);
        var settings = await settingsStore.LoadAsync(cancellationToken);
        Tiers = RarityTiers.Parse(settings.RarityTiers) ?? [];
        History = details?.History ?? [];
        Set(details);
        IsLoaded = true;
    }

    /// <summary>
    /// Loads icons, names and global percentages where they are missing or old (SPEC 5.2), then reads the game again.
    /// A failure leaves what is shown.
    /// </summary>
    public async Task LoadDisplayDataAsync()
    {
        var profileId = activeProfile.ProfileId;
        if (profileId is null || Game is not { TotalAchievements: > 0 })
        {
            return;
        }

        var appId = _appId;
        try
        {
            var schema = await data.EnsureSchemaAsync(profileId, appId);
            var percents = await data.EnsureGlobalPercentsAsync(profileId, [appId]);
            if ((schema || percents > 0) && appId == _appId)
            {
                await LoadAsync(appId);
            }
        }
        catch (Exception error)
        {
            LogDisplayError(logger, error);
        }
    }

    /// <summary>
    /// Refreshes this game and reads it again. It runs on the thread pool and is not cancelled when the page is left.
    /// </summary>
    public async Task RefreshAsync()
    {
        var profileId = activeProfile.ProfileId;
        if (IsRefreshing || profileId is null || Game is null)
        {
            return;
        }

        var appId = _appId;
        IsRefreshing = true;
        Show(null, isError: false);
        try
        {
            var summary = await Task.Run(() => refresh.RunGameAsync(profileId, appId, CancellationToken.None));

            // The run may have written messages, whichever game is shown by now.
            await badge.LoadAsync();
            if (appId != _appId)
            {
                return;
            }

            await LoadAsync(appId);
            if (summary is { Started: true, Outcome: RefreshOutcome.Succeeded })
            {
                Show(RefreshedMessage, isError: false);
            }
            else
            {
                Show(summary.Message ?? ErrorMessage, isError: true);
            }

            // Added achievements have no icon yet.
            await LoadDisplayDataAsync();
        }
        catch (Exception error)
        {
            LogError(logger, error);
            Show(ErrorMessage, isError: true);
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    private void Show(string? message, bool isError)
    {
        Message = message;
        MessageIsError = isError;
    }

    private void Set(GameDetails? details)
    {
        Game = details?.Game;

        // Only a detected mark has "new since the loss"; a mark set by hand, or one without a readable completed set,
        // claims nothing.
        var atCompletion = Game is not { LostCompletionSince: not null, LostCompletionByHand: false }
            ? null
            : Names(details!.LastCompletedSnapshot);

        Achievements =
        [
            .. (Game?.Achievements ?? [])
                .Select(a => new AchievementItem(Shown(a), atCompletion is not null && !atCompletion.Contains(a.ApiName)))
                .OrderByDescending(a => a.IsNewSinceLoss)
                .ThenByDescending(a => a.Achievement.Unlocked)
                .ThenByDescending(a => a.Achievement.Unlocked ? a.Achievement.UnlockedAt ?? DateTime.MinValue : default)
                .ThenByDescending(a => a.Achievement.Unlocked ? 0 : a.Achievement.GlobalPercent ?? -1)
                .ThenBy(
                    a => AchievementText.Title(
                        a.Achievement.Hidden, a.Achievement.Unlocked, a.Achievement.DisplayName, a.Achievement.ApiName),
                    StringComparer.InvariantCultureIgnoreCase)
                .ThenBy(a => a.Achievement.ApiName, StringComparer.Ordinal),
        ];

        LossText = atCompletion is null ? null : NewSinceLossCount switch
        {
            0 => "No achievement was added since this game was last at 100%.",
            1 => "1 achievement was added since this game was last at 100%. It is listed first and marked New.",
            var count => FormattableString.Invariant(
                $"{count} achievements were added since this game was last at 100%. They are listed first and marked New."),
        };
    }

    private static HashSet<string>? Names(GameSnapshot? snapshot)
    {
        if (snapshot is null)
        {
            return null;
        }

        try
        {
            return ApiNameSet.Decode(snapshot.ApiNames);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static GameAchievement Shown(GameAchievement source)
    {
        var secret = source.Hidden && !source.Unlocked;
        return new GameAchievement
        {
            AppId = source.AppId,
            ApiName = source.ApiName,
            Unlocked = source.Unlocked,
            UnlockedAt = source.UnlockedAt,
            DisplayName = secret ? null : source.DisplayName,
            Description = secret ? null : source.Description,
            Hidden = source.Hidden,
            IconUrl = source.IconUrl,
            IconGrayUrl = source.IconGrayUrl,
            GlobalPercent = source.GlobalPercent,
        };
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A per-game refresh started from the page failed")]
    private static partial void LogError(ILogger logger, Exception error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Loading display data for a game failed")]
    private static partial void LogDisplayError(ILogger logger, Exception error);
}
