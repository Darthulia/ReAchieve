using ReAchieve.Core.Detection;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Steam;
using ReAchieve.Core.Stores;
using Xunit;

namespace ReAchieve.Tests.Detection;

public class EventDetectorTests
{
    private const int AppId = 10;
    private const string GameName = "Fake Game";
    private static readonly DateTime When = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    // Fake data only. "+" marks an unlocked achievement, "-" a locked one.
    private static AchievementsResult Fetched(params string[] entries) =>
        new AchievementsResult.Achievements(
        [
            .. entries.Select(e => new PlayerAchievement(
                e[1..], e[0] == '+', e[0] == '+' ? When : null, $"Name of {e[1..]}", $"Text of {e[1..]}")),
        ]);

    private static GameSnapshot Snapshot(params string[] entries)
    {
        var unlocked = entries.Count(e => e[0] == '+');
        return new GameSnapshot
        {
            AppId = AppId,
            TakenAt = When.AddDays(-1),
            Total = entries.Length,
            Unlocked = unlocked,
            Completed = entries.Length > 0 && unlocked == entries.Length,
            ApiNames = ApiNameSet.Encode(entries.Select(e => e[1..])),
        };
    }

    /// <summary>
    /// The stored state after <paramref name="latest"/> was saved: current-state rows match it, and
    /// <paramref name="wasEverCompleted"/> stands for any earlier snapshot in the history.
    /// </summary>
    private static StoredGame Stored(
        string[] latest, bool wasEverCompleted = false, DateTime? lostCompletionSince = null)
    {
        var snapshot = Snapshot(latest);
        var game = new Game
        {
            AppId = AppId,
            Name = GameName,
            HasAchievements = latest.Length > 0,
            TotalAchievements = snapshot.Total,
            UnlockedAchievements = snapshot.Unlocked,
            LostCompletionSince = lostCompletionSince,
            Achievements =
            [
                .. latest.Select(e => new GameAchievement
                {
                    AppId = AppId,
                    ApiName = e[1..],
                    Unlocked = e[0] == '+',
                    DisplayName = $"Stored name of {e[1..]}",
                    Description = $"Stored text of {e[1..]}",
                    GlobalPercent = 12.5,
                }),
            ],
        };
        return new StoredGame(game, snapshot, wasEverCompleted || snapshot.Completed);
    }

    private static DetectionOutcome Detect(StoredGame? stored, AchievementsResult? fetched) =>
        EventDetector.Detect(AppId, GameName, stored, fetched);

    private static DetectionOutcome Detect(int appId, string gameName, StoredGame? stored, AchievementsResult? fetched) =>
        EventDetector.Detect(appId, gameName, stored, fetched);

    [Fact]
    public void Completed_game_that_gains_an_achievement_gives_lost_completion_and_names_the_new_achievement()
    {
        var outcome = Detect(Stored(["+FAKE_A", "+FAKE_B"]), Fetched("+FAKE_A", "+FAKE_B", "-FAKE_NEW"));

        Assert.Collection(
            outcome.Events,
            e =>
            {
                var lost = Assert.IsType<DetectionEvent.LostCompletion>(e);
                Assert.Equal(AppId, lost.AppId);
                Assert.Equal(GameName, lost.GameName);
                Assert.Equal(3, lost.Total);
                Assert.Equal(2, lost.Unlocked);
            },
            e =>
            {
                var added = Assert.IsType<DetectionEvent.NewAchievements>(e);
                Assert.Equal(3, added.Total);
                Assert.Equal(2, added.Unlocked);
                var achievement = Assert.Single(added.Achievements);
                Assert.Equal(new EventAchievement("FAKE_NEW", "Name of FAKE_NEW", "Text of FAKE_NEW"), achievement);
            });
        Assert.False(outcome.IsUnknown);
        Assert.NotNull(outcome.Diff);
        Assert.True(outcome.Diff.SnapshotRequired);
    }

    [Fact]
    public void Failed_fetch_gives_no_event_and_no_diff()
    {
        var outcome = Detect(
            Stored(["+FAKE_A"]), new AchievementsResult.Failed("Steam answered with an error.", 500));

        Assert.Empty(outcome.Events);
        Assert.True(outcome.IsUnknown);
        Assert.Null(outcome.Diff);
        Assert.NotNull(outcome.UnknownReason);
    }

    [Fact]
    public void Authorization_failure_gives_no_event()
    {
        var outcome = Detect(
            Stored(["+FAKE_A"]), new AchievementsResult.AuthorizationFailed("Steam refused the key.", 403));

        Assert.Empty(outcome.Events);
        Assert.True(outcome.IsUnknown);
        Assert.Null(outcome.Diff);
    }

    [Fact]
    public void Game_missing_from_the_fetch_gives_no_event()
    {
        var outcome = Detect(Stored(["+FAKE_A"]), fetched: null);

        Assert.Empty(outcome.Events);
        Assert.True(outcome.IsUnknown);
        Assert.Null(outcome.Diff);
        Assert.NotNull(outcome.UnknownReason);
    }

    [Fact]
    public void Completed_game_that_suddenly_has_no_achievements_is_unknown_and_gives_no_event()
    {
        var outcome = Detect(Stored(["+FAKE_A", "+FAKE_B"]), new AchievementsResult.NoAchievements());

        Assert.Empty(outcome.Events);
        Assert.True(outcome.IsUnknown);
        Assert.NotNull(outcome.Diff);
        Assert.True(outcome.Diff.IsUnknown);
        Assert.False(outcome.Diff.SnapshotRequired);
        Assert.NotNull(outcome.UnknownReason);
    }

    [Fact]
    public void Invalid_fetched_data_is_unknown_and_gives_no_event()
    {
        var outcome = Detect(Stored(["+FAKE_A"]), Fetched("+FAKE_A", "-FAKE_A"));

        Assert.Empty(outcome.Events);
        Assert.True(outcome.IsUnknown);
        Assert.Null(outcome.Diff);
        Assert.NotNull(outcome.UnknownReason);
    }

    [Fact]
    public void Corrupt_stored_snapshot_is_unknown_and_gives_no_event()
    {
        var stored = Stored(["+FAKE_A"]);
        stored.LatestSnapshot!.ApiNames = "FAKE_A\n\nFAKE_B";

        var outcome = Detect(stored, Fetched("+FAKE_A", "-FAKE_B"));

        Assert.Empty(outcome.Events);
        Assert.True(outcome.IsUnknown);
        Assert.Null(outcome.Diff);
    }

    [Fact]
    public void Regaining_completion_after_a_loss_gives_completion_regained()
    {
        var stored = Stored(["+FAKE_A", "-FAKE_NEW"], wasEverCompleted: true, lostCompletionSince: When.AddDays(-3));

        var outcome = Detect(stored, Fetched("+FAKE_A", "+FAKE_NEW"));

        var regained = Assert.IsType<DetectionEvent.CompletionRegained>(Assert.Single(outcome.Events));
        Assert.Equal(AppId, regained.AppId);
        Assert.Equal(GameName, regained.GameName);
        Assert.Equal(2, regained.Total);
        Assert.Equal(2, regained.Unlocked);
    }

    [Fact]
    public void Regaining_completion_by_a_removed_achievement_gives_regained_and_removed()
    {
        var stored = Stored(["+FAKE_A", "-FAKE_NEW"], wasEverCompleted: true, lostCompletionSince: When.AddDays(-3));

        var outcome = Detect(stored, Fetched("+FAKE_A"));

        Assert.Collection(
            outcome.Events,
            e => Assert.IsType<DetectionEvent.CompletionRegained>(e),
            e =>
            {
                var removed = Assert.IsType<DetectionEvent.AchievementsRemoved>(e);
                Assert.Equal(
                    new EventAchievement("FAKE_NEW", "Stored name of FAKE_NEW", "Stored text of FAKE_NEW", 12.5),
                    Assert.Single(removed.Achievements));
            });
    }

    [Fact]
    public void Completing_a_game_that_never_lost_completion_gives_no_regained_event()
    {
        var outcome = Detect(Stored(["+FAKE_A", "-FAKE_B"]), Fetched("+FAKE_A", "+FAKE_B"));

        Assert.Empty(outcome.Events);
        Assert.NotNull(outcome.Diff);
        Assert.True(outcome.Diff.SnapshotRequired);
    }

    [Fact]
    public void No_achievement_game_that_gains_achievements_gives_one_gained_event_naming_them()
    {
        var outcome = Detect(Stored([]), Fetched("-FAKE_B", "+FAKE_A"));

        var gained = Assert.IsType<DetectionEvent.NoAchievementGameGainedAchievements>(Assert.Single(outcome.Events));
        Assert.Equal(2, gained.Total);
        Assert.Equal(1, gained.Unlocked);
        Assert.Equal(["FAKE_A", "FAKE_B"], gained.Achievements.Select(a => a.ApiName));
        Assert.Equal("Name of FAKE_A", gained.Achievements[0].DisplayName);
    }

    [Fact]
    public void No_achievement_game_that_still_has_none_gives_no_event()
    {
        var outcome = Detect(Stored([]), new AchievementsResult.NoAchievements());

        Assert.Empty(outcome.Events);
        Assert.False(outcome.IsUnknown);
        Assert.NotNull(outcome.Diff);
        Assert.False(outcome.Diff.SnapshotRequired);
    }

    [Fact]
    public void Baseline_gives_nothing_even_when_completed()
    {
        var outcome = Detect(stored: null, Fetched("+FAKE_A", "+FAKE_B"));

        Assert.Empty(outcome.Events);
        Assert.False(outcome.IsUnknown);
        Assert.NotNull(outcome.Diff);
        Assert.True(outcome.Diff.IsBaseline);
        Assert.True(outcome.Diff.SnapshotRequired);
    }

    [Fact]
    public void Baseline_of_a_no_achievement_game_writes_an_empty_snapshot_and_gives_nothing()
    {
        var outcome = Detect(stored: null, new AchievementsResult.NoAchievements());

        Assert.Empty(outcome.Events);
        Assert.NotNull(outcome.Diff);
        Assert.True(outcome.Diff.IsBaseline);
        Assert.True(outcome.Diff.SnapshotRequired);
        Assert.Equal(0, outcome.Diff.Total);
    }

    [Fact]
    public void Stored_game_without_a_snapshot_is_a_baseline_and_gives_nothing()
    {
        var stored = new StoredGame(new Game { AppId = AppId, Name = GameName }, null, WasEverCompleted: false);

        var outcome = Detect(stored, Fetched("+FAKE_A", "-FAKE_B"));

        Assert.Empty(outcome.Events);
        Assert.NotNull(outcome.Diff);
        Assert.True(outcome.Diff.IsBaseline);
    }

    [Fact]
    public void Removed_achievements_are_reported_separately_with_stored_display_data()
    {
        var outcome = Detect(Stored(["+FAKE_A", "-FAKE_B", "-FAKE_C"]), Fetched("+FAKE_A", "-FAKE_C"));

        var removed = Assert.IsType<DetectionEvent.AchievementsRemoved>(Assert.Single(outcome.Events));
        Assert.Equal(2, removed.Total);
        Assert.Equal(1, removed.Unlocked);
        Assert.Equal(
            new EventAchievement("FAKE_B", "Stored name of FAKE_B", "Stored text of FAKE_B", 12.5),
            Assert.Single(removed.Achievements));
    }

    [Fact]
    public void Added_and_removed_in_one_fetch_give_two_separate_events()
    {
        var outcome = Detect(Stored(["+FAKE_A", "-FAKE_OLD"]), Fetched("+FAKE_A", "-FAKE_NEW"));

        Assert.Collection(
            outcome.Events,
            e => Assert.Equal("FAKE_NEW", Assert.Single(Assert.IsType<DetectionEvent.NewAchievements>(e).Achievements).ApiName),
            e => Assert.Equal("FAKE_OLD", Assert.Single(Assert.IsType<DetectionEvent.AchievementsRemoved>(e).Achievements).ApiName));
    }

    [Fact]
    public void Game_never_at_100_percent_that_gains_achievements_gives_new_achievements_but_not_lost_completion()
    {
        var outcome = Detect(Stored(["+FAKE_A", "-FAKE_B"]), Fetched("+FAKE_A", "-FAKE_B", "-FAKE_NEW"));

        var added = Assert.IsType<DetectionEvent.NewAchievements>(Assert.Single(outcome.Events));
        Assert.Equal("FAKE_NEW", Assert.Single(added.Achievements).ApiName);
    }

    [Fact]
    public void Completed_game_that_gains_an_already_unlocked_achievement_stays_completed()
    {
        var outcome = Detect(Stored(["+FAKE_A"]), Fetched("+FAKE_A", "+FAKE_NEW"));

        Assert.IsType<DetectionEvent.NewAchievements>(Assert.Single(outcome.Events));
    }

    [Fact]
    public void Lost_completion_fires_once_and_not_again_on_a_later_unchanged_refresh()
    {
        // After the loss was saved: the latest snapshot shows it and the marker is set.
        var stored = Stored(["+FAKE_A", "-FAKE_NEW"], wasEverCompleted: true, lostCompletionSince: When.AddDays(-1));

        var outcome = Detect(stored, Fetched("+FAKE_A", "-FAKE_NEW"));

        Assert.Empty(outcome.Events);
        Assert.NotNull(outcome.Diff);
        Assert.False(outcome.Diff.SnapshotRequired);
    }

    [Fact]
    public void A_further_new_achievement_on_a_game_already_marked_lost_gives_only_new_achievements()
    {
        var stored = Stored(["+FAKE_A", "-FAKE_NEW"], wasEverCompleted: true, lostCompletionSince: When.AddDays(-1));

        var outcome = Detect(stored, Fetched("+FAKE_A", "-FAKE_NEW", "-FAKE_NEWER"));

        var added = Assert.IsType<DetectionEvent.NewAchievements>(Assert.Single(outcome.Events));
        Assert.Equal("FAKE_NEWER", Assert.Single(added.Achievements).ApiName);
    }

    [Fact]
    public void Loss_after_an_intermediate_incomplete_snapshot_is_still_reported_from_the_history()
    {
        // History: completed, then a later snapshot below 100% whose loss was never marked. The latest snapshot alone
        // is not completed, but the history is, so the loss is reported now (once; saving it sets the marker).
        var stored = Stored(["+FAKE_A", "-FAKE_NEW"], wasEverCompleted: true);

        var outcome = Detect(stored, Fetched("+FAKE_A", "-FAKE_NEW", "-FAKE_NEWER"));

        Assert.Collection(
            outcome.Events,
            e => Assert.IsType<DetectionEvent.LostCompletion>(e),
            e => Assert.IsType<DetectionEvent.NewAchievements>(e));
    }

    [Fact]
    public void Losing_completion_again_after_a_regain_fires_a_second_time()
    {
        // History: completed, lost, regained (marker cleared), and now a new achievement again.
        var stored = Stored(["+FAKE_A", "+FAKE_NEW"], wasEverCompleted: true);

        var outcome = Detect(stored, Fetched("+FAKE_A", "+FAKE_NEW", "-FAKE_NEWER"));

        Assert.Collection(
            outcome.Events,
            e => Assert.IsType<DetectionEvent.LostCompletion>(e),
            e => Assert.IsType<DetectionEvent.NewAchievements>(e));
    }

    [Fact]
    public void Relocked_achievement_on_a_completed_game_gives_lost_completion()
    {
        var outcome = Detect(Stored(["+FAKE_A", "+FAKE_B"]), Fetched("+FAKE_A", "-FAKE_B"));

        var lost = Assert.IsType<DetectionEvent.LostCompletion>(Assert.Single(outcome.Events));
        Assert.Equal(1, lost.Unlocked);
    }

    [Fact]
    public void Unknown_fetch_on_a_marked_game_gives_no_regained_event()
    {
        var stored = Stored(["+FAKE_A", "-FAKE_NEW"], wasEverCompleted: true, lostCompletionSince: When.AddDays(-1));

        var outcome = Detect(stored, new AchievementsResult.NoAchievements());

        Assert.Empty(outcome.Events);
        Assert.True(outcome.IsUnknown);
    }

    [Fact]
    public void Global_percent_of_a_new_achievement_comes_from_the_lookup_when_known()
    {
        var percents = new Dictionary<string, double>(StringComparer.Ordinal) { ["FAKE_NEW"] = 3.25 };

        var outcome = EventDetector.Detect(
            AppId, GameName, Stored(["-FAKE_A"]), Fetched("-FAKE_A", "-FAKE_NEW", "-FAKE_OTHER"), percents);

        var added = Assert.IsType<DetectionEvent.NewAchievements>(Assert.Single(outcome.Events));
        Assert.Equal(3.25, added.Achievements[0].GlobalPercent);
        Assert.Null(added.Achievements[1].GlobalPercent);
    }

    [Fact]
    public void New_achievement_without_returned_text_has_null_display_data()
    {
        var fetched = new AchievementsResult.Achievements(
        [
            new PlayerAchievement("FAKE_A", true, When, null, null),
            new PlayerAchievement("FAKE_HIDDEN", false, null, null, null),
        ]);

        var outcome = Detect(Stored(["+FAKE_A"]), fetched);

        Assert.Equal(
            new EventAchievement("FAKE_HIDDEN"),
            Assert.Single(Assert.IsType<DetectionEvent.NewAchievements>(outcome.Events[1]).Achievements));
    }

    [Fact]
    public void Empty_game_name_falls_back_to_the_stored_name()
    {
        var outcome = Detect(AppId, " ", Stored(["+FAKE_A"]), Fetched("+FAKE_A", "-FAKE_NEW"));

        Assert.All(outcome.Events, e => Assert.Equal(GameName, e.GameName));
        Assert.Equal(2, outcome.Events.Count);
    }

    [Fact]
    public void Empty_game_name_without_a_stored_name_falls_back_to_the_app_id()
    {
        var stored = Stored(["+FAKE_A"]);
        stored.Game.Name = string.Empty;

        var outcome = Detect(AppId, string.Empty, stored, Fetched("+FAKE_A", "-FAKE_NEW"));

        Assert.All(outcome.Events, e => Assert.Equal("App 10", e.GameName));
        Assert.Equal(2, outcome.Events.Count);
    }

    [Fact]
    public void Unchanged_fetch_of_an_unmarked_loss_reports_it_without_a_snapshot()
    {
        // The event, not the snapshot, tells #18 to set the marker (M2-23).
        var stored = Stored(["+FAKE_A", "-FAKE_NEW"], wasEverCompleted: true);

        var outcome = Detect(stored, Fetched("+FAKE_A", "-FAKE_NEW"));

        Assert.IsType<DetectionEvent.LostCompletion>(Assert.Single(outcome.Events));
        Assert.NotNull(outcome.Diff);
        Assert.False(outcome.Diff.SnapshotRequired);
    }

    [Fact]
    public void Marked_incomplete_game_with_only_a_removed_achievement_gives_only_removed()
    {
        var stored = Stored(["+FAKE_A", "-FAKE_B", "-FAKE_C"], wasEverCompleted: true, lostCompletionSince: When);

        var outcome = Detect(stored, Fetched("+FAKE_A", "-FAKE_C"));

        Assert.IsType<DetectionEvent.AchievementsRemoved>(Assert.Single(outcome.Events));
    }

    [Fact]
    public void Removed_name_without_a_stored_row_is_reported_with_its_api_name_only()
    {
        var stored = Stored(["+FAKE_A", "-FAKE_B"]);
        stored.Game.Achievements.RemoveAll(a => a.ApiName == "FAKE_B");

        var outcome = Detect(stored, Fetched("+FAKE_A"));

        var removed = Assert.IsType<DetectionEvent.AchievementsRemoved>(Assert.Single(outcome.Events));
        Assert.Equal(new EventAchievement("FAKE_B"), Assert.Single(removed.Achievements));
    }

    // Multi-refresh sequences: each outcome is saved the way #18 must (marker from the events, snapshot from the
    // diff, current state from the fetch), then the next fetch is compared with that state.
    private sealed class History
    {
        private StoredGame? _stored;

        public DetectionOutcome Refresh(AchievementsResult? fetched)
        {
            var outcome = Detect(_stored, fetched);
            if (outcome.IsUnknown)
            {
                return outcome;
            }

            var diff = outcome.Diff!;
            var items = fetched is AchievementsResult.Achievements a ? a.Items : [];
            var game = _stored?.Game ?? new Game { AppId = AppId, Name = GameName };
            game.Achievements = [.. items.Select(i => new GameAchievement { AppId = AppId, ApiName = i.ApiName, Unlocked = i.Unlocked })];
            if (outcome.Events.Any(e => e is DetectionEvent.LostCompletion))
            {
                game.LostCompletionSince = When;
            }

            if (outcome.Events.Any(e => e is DetectionEvent.CompletionRegained))
            {
                game.LostCompletionSince = null;
            }

            var snapshot = diff.ToSnapshot(AppId, When) ?? _stored?.LatestSnapshot;
            _stored = new StoredGame(game, snapshot, (_stored?.WasEverCompleted ?? false) || snapshot!.Completed);
            return outcome;
        }
    }

    private static Type[] Kinds(DetectionOutcome outcome) => [.. outcome.Events.Select(e => e.GetType())];

    [Fact]
    public void Sequence_completed_then_failed_missing_and_emptied_then_gain_reports_the_loss_once()
    {
        var history = new History();

        Assert.Empty(history.Refresh(Fetched("+FAKE_A", "+FAKE_B")).Events);
        Assert.Empty(history.Refresh(new AchievementsResult.Failed("Steam answered with an error.", 500)).Events);
        Assert.Empty(history.Refresh(null).Events);
        Assert.Empty(history.Refresh(new AchievementsResult.NoAchievements()).Events);
        Assert.Equal(
            [typeof(DetectionEvent.LostCompletion), typeof(DetectionEvent.NewAchievements)],
            Kinds(history.Refresh(Fetched("+FAKE_A", "+FAKE_B", "-FAKE_NEW"))));
        Assert.Empty(history.Refresh(Fetched("+FAKE_A", "+FAKE_B", "-FAKE_NEW")).Events);
        Assert.Empty(history.Refresh(new AchievementsResult.Failed("Steam answered with an error.", 500)).Events);
        Assert.Empty(history.Refresh(Fetched("+FAKE_A", "+FAKE_B", "-FAKE_NEW")).Events);
        Assert.Equal(
            [typeof(DetectionEvent.CompletionRegained)],
            Kinds(history.Refresh(Fetched("+FAKE_A", "+FAKE_B", "+FAKE_NEW"))));
        Assert.Empty(history.Refresh(Fetched("+FAKE_A", "+FAKE_B", "+FAKE_NEW")).Events);
    }

    [Fact]
    public void Sequence_no_achievement_game_gains_all_unlocked_then_a_locked_one()
    {
        var history = new History();

        Assert.Empty(history.Refresh(new AchievementsResult.NoAchievements()).Events);
        Assert.Empty(history.Refresh(new AchievementsResult.NoAchievements()).Events);
        Assert.Equal(
            [typeof(DetectionEvent.NoAchievementGameGainedAchievements)],
            Kinds(history.Refresh(Fetched("+FAKE_A"))));
        Assert.Equal(
            [typeof(DetectionEvent.LostCompletion), typeof(DetectionEvent.NewAchievements)],
            Kinds(history.Refresh(Fetched("+FAKE_A", "-FAKE_NEW"))));
        Assert.Empty(history.Refresh(Fetched("+FAKE_A", "-FAKE_NEW")).Events);
    }

    [Fact]
    public void Sequence_first_seen_incomplete_never_reports_a_loss()
    {
        var history = new History();

        Assert.Empty(history.Refresh(Fetched("+FAKE_A", "-FAKE_B")).Events);
        Assert.Equal(
            [typeof(DetectionEvent.NewAchievements)],
            Kinds(history.Refresh(Fetched("+FAKE_A", "-FAKE_B", "-FAKE_NEW"))));
        Assert.Empty(history.Refresh(Fetched("+FAKE_A", "+FAKE_B", "-FAKE_NEW")).Events);
    }

    [Fact]
    public void Stored_game_of_another_app_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => EventDetector.Detect(AppId + 1, GameName, Stored(["+FAKE_A"]), Fetched("+FAKE_A")));
    }
}
