using ReAchieve.Core.Domain;
using ReAchieve.Core.Steam;
using ReAchieve.Core.Stores;

namespace ReAchieve.Core.Detection;

/// <summary>
/// Turns one game's fetch and its stored state into detection events (SPEC 5.5, D6). Pure logic: no I/O, no clock.
/// <para>
/// Rules, each firing once per transition:
/// <list type="bullet">
/// <item>Nothing for a failed, missing or untrusted fetch (D6, M2-19), or for the baseline.</item>
/// <item><see cref="DetectionEvent.LostCompletion"/>: below 100% now, at 100% in some stored snapshot
/// (<see cref="StoredGame.WasEverCompleted"/>), and not marked yet (<see cref="Game.LostCompletionSince"/> is null).
/// The marker is the record that the loss was reported, so a later refresh does not report it again.</item>
/// <item><see cref="DetectionEvent.CompletionRegained"/>: at 100% now while the marker is set.</item>
/// <item><see cref="DetectionEvent.NoAchievementGameGainedAchievements"/>: the last snapshot had no achievements
/// and the fetch has some; it replaces <see cref="DetectionEvent.NewAchievements"/> for that fetch.</item>
/// <item><see cref="DetectionEvent.NewAchievements"/> and <see cref="DetectionEvent.AchievementsRemoved"/>: names
/// added to or removed from the last snapshot's set, reported separately.</item>
/// </list>
/// </para>
/// <para>
/// For the caller that saves the outcome (#18): set <see cref="Game.LostCompletionSince"/> when the events contain
/// <see cref="DetectionEvent.LostCompletion"/> and clear it when they contain
/// <see cref="DetectionEvent.CompletionRegained"/>, whether or not a snapshot is written. A lost completion can come
/// with no snapshot to write (an unmarked loss seen again unchanged); keying the marker on the snapshot would then
/// leave it unset and repeat the event on every refresh.
/// </para>
/// </summary>
public static class EventDetector
{
    private const string MissingReason = "The game was missing from the fetch.";
    private const string FailedReason = "The game's achievements could not be fetched.";
    private const string InvalidReason = "The fetched or stored achievement data is invalid.";
    private const string EmptiedReason = "The game had achievements and the fetch returned none.";

    /// <param name="appId">The game's app id.</param>
    /// <param name="gameName">
    /// The game's display name, carried by every event. When empty, the stored name is used, else "App {appId}".
    /// </param>
    /// <param name="stored">What is stored about the game, or null when nothing is (the fetch is the baseline).</param>
    /// <param name="fetched">This refresh's result for the game, or null when the game was missing from it.</param>
    /// <param name="globalPercents">
    /// Global unlock percentages by API name, when known. Optional; detection never needs them (SPEC 5.2). A stored
    /// achievement's cached percentage is used for removed names.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="stored"/> belongs to another app id.</exception>
    public static DetectionOutcome Detect(
        int appId,
        string gameName,
        StoredGame? stored,
        AchievementsResult? fetched,
        IReadOnlyDictionary<string, double>? globalPercents = null)
    {
        if (stored is not null && stored.Game.AppId != appId)
        {
            throw new ArgumentException("The stored game belongs to another app id.", nameof(stored));
        }

        // A missing display name never stops detection (GetOwnedGames may omit it).
        gameName = !string.IsNullOrWhiteSpace(gameName) ? gameName
            : !string.IsNullOrWhiteSpace(stored?.Game.Name) ? stored.Game.Name
            : FormattableString.Invariant($"App {appId}");

        IReadOnlyList<PlayerAchievement> items;
        switch (fetched)
        {
            case null:
                return DetectionOutcome.Unknown(null, MissingReason);
            case AchievementsResult.Achievements achievements:
                items = achievements.Items;
                break;
            case AchievementsResult.NoAchievements:
                items = [];
                break;
            default:
                // Failed or AuthorizationFailed: unknown for this refresh, never an event (D6).
                return DetectionOutcome.Unknown(null, FailedReason);
        }

        SnapshotDiff diff;
        try
        {
            diff = SnapshotComparer.Compare(stored?.LatestSnapshot, stored?.Game.Achievements ?? [], items);
        }
        catch (InvalidAchievementDataException)
        {
            return DetectionOutcome.Unknown(null, InvalidReason);
        }

        if (diff.IsUnknown)
        {
            return DetectionOutcome.Unknown(diff, EmptiedReason);
        }

        if (diff.IsBaseline || stored?.LatestSnapshot is null)
        {
            // The baseline marks nothing (SPEC 5.5).
            return new DetectionOutcome(diff, [], null);
        }

        var events = new List<DetectionEvent>();
        var marked = stored.Game.LostCompletionSince is not null;

        if (!diff.Completed && stored.WasEverCompleted && !marked)
        {
            events.Add(new DetectionEvent.LostCompletion(appId, gameName, diff.Total, diff.Unlocked));
        }
        else if (diff.Completed && marked)
        {
            events.Add(new DetectionEvent.CompletionRegained(appId, gameName, diff.Total, diff.Unlocked));
        }

        if (diff.Added.Count > 0)
        {
            var added = Describe(diff.Added, items, globalPercents);
            events.Add(stored.LatestSnapshot.Total == 0
                ? new DetectionEvent.NoAchievementGameGainedAchievements(appId, gameName, diff.Total, diff.Unlocked, added)
                : new DetectionEvent.NewAchievements(appId, gameName, diff.Total, diff.Unlocked, added));
        }

        if (diff.Removed.Count > 0)
        {
            var removed = DescribeStored(diff.Removed, stored.Game.Achievements, globalPercents);
            events.Add(new DetectionEvent.AchievementsRemoved(appId, gameName, diff.Total, diff.Unlocked, removed));
        }

        return new DetectionOutcome(diff, events, null);
    }

    private static EventAchievement[] Describe(
        IReadOnlyList<string> names,
        IReadOnlyList<PlayerAchievement> fetched,
        IReadOnlyDictionary<string, double>? globalPercents)
    {
        var byName = fetched.ToDictionary(a => a.ApiName, StringComparer.Ordinal);
        return
        [
            .. names.Select(name => new EventAchievement(
                name, byName[name].Name, byName[name].Description, Percent(name, null, globalPercents))),
        ];
    }

    private static EventAchievement[] DescribeStored(
        IReadOnlyList<string> names,
        IEnumerable<GameAchievement> stored,
        IReadOnlyDictionary<string, double>? globalPercents)
    {
        var byName = new Dictionary<string, GameAchievement>(StringComparer.Ordinal);
        foreach (var achievement in stored)
        {
            byName[achievement.ApiName] = achievement;
        }

        return
        [
            .. names.Select(name => byName.TryGetValue(name, out var row)
                ? new EventAchievement(name, row.DisplayName, row.Description, Percent(name, row.GlobalPercent, globalPercents))
                : new EventAchievement(name, GlobalPercent: Percent(name, null, globalPercents))),
        ];
    }

    private static double? Percent(string name, double? cached, IReadOnlyDictionary<string, double>? globalPercents) =>
        globalPercents is not null && globalPercents.TryGetValue(name, out var percent) ? percent : cached;
}
