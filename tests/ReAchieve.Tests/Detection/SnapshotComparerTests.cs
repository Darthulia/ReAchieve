using ReAchieve.Core.Detection;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Steam;
using Xunit;

namespace ReAchieve.Tests.Detection;

public class SnapshotComparerTests
{
    private static readonly DateTime When = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    // Fake data only. "+" marks an unlocked achievement, "-" a locked one.
    private static PlayerAchievement[] Fetched(params string[] entries) =>
        [.. entries.Select(e => new PlayerAchievement(e[1..], e[0] == '+', e[0] == '+' ? When : null, null, null))];

    private static GameAchievement[] Stored(params string[] entries) =>
        [.. entries.Select(e => new GameAchievement { AppId = 10, ApiName = e[1..], Unlocked = e[0] == '+' })];

    private static GameSnapshot Snapshot(params string[] entries)
    {
        var unlocked = entries.Count(e => e[0] == '+');
        return new GameSnapshot
        {
            AppId = 10,
            TakenAt = When.AddDays(-1),
            Total = entries.Length,
            Unlocked = unlocked,
            Completed = entries.Length > 0 && unlocked == entries.Length,
            ApiNames = ApiNameSet.Encode(entries.Select(e => e[1..])),
        };
    }

    private static SnapshotDiff Compare(string[] before, string[] now) =>
        SnapshotComparer.Compare(Snapshot(before), Stored(before), Fetched(now));

    [Fact]
    public void First_fetch_is_a_baseline_that_writes_a_snapshot_and_reports_no_changes()
    {
        var diff = SnapshotComparer.Compare(null, [], Fetched("+FAKE_A", "-FAKE_B"));

        Assert.True(diff.IsBaseline);
        Assert.True(diff.SnapshotRequired);
        Assert.False(diff.HasChanges);
        Assert.Empty(diff.Added);
        Assert.Empty(diff.Removed);
        Assert.Empty(diff.NewlyUnlocked);
        Assert.Empty(diff.NewlyLocked);
        Assert.Equal(2, diff.Total);
        Assert.Equal(1, diff.Unlocked);
        Assert.False(diff.Completed);
        Assert.Equal("FAKE_A\nFAKE_B", diff.ApiNames);
    }

    [Fact]
    public void Baseline_ignores_stored_achievements_without_a_snapshot()
    {
        var diff = SnapshotComparer.Compare(null, Stored("-FAKE_A"), Fetched("+FAKE_A"));

        Assert.True(diff.IsBaseline);
        Assert.Empty(diff.NewlyUnlocked);
    }

    [Fact]
    public void No_change_writes_no_snapshot()
    {
        var diff = Compare(["+FAKE_A", "-FAKE_B"], ["-FAKE_B", "+FAKE_A"]);

        Assert.False(diff.IsBaseline);
        Assert.False(diff.SnapshotRequired);
        Assert.False(diff.HasChanges);
        Assert.Null(diff.ToSnapshot(10, When));
    }

    [Fact]
    public void One_added_achievement_is_reported_and_writes_a_snapshot()
    {
        var diff = Compare(["+FAKE_A", "+FAKE_B"], ["+FAKE_A", "+FAKE_B", "-FAKE_NEW"]);

        Assert.Equal(["FAKE_NEW"], diff.Added);
        Assert.Empty(diff.Removed);
        Assert.True(diff.SnapshotRequired);
        Assert.Equal(3, diff.Total);
        Assert.Equal(2, diff.Unlocked);
        Assert.False(diff.Completed);
    }

    [Fact]
    public void One_removed_achievement_is_reported_and_writes_a_snapshot()
    {
        var diff = Compare(["+FAKE_A", "-FAKE_GONE"], ["+FAKE_A"]);

        Assert.Empty(diff.Added);
        Assert.Equal(["FAKE_GONE"], diff.Removed);
        Assert.True(diff.SnapshotRequired);
        Assert.True(diff.Completed);
    }

    [Fact]
    public void A_rename_is_reported_as_removed_plus_added_not_guessed()
    {
        var diff = Compare(["+FAKE_A", "+OLD_NAME"], ["+FAKE_A", "+NEW_NAME"]);

        Assert.Equal(["NEW_NAME"], diff.Added);
        Assert.Equal(["OLD_NAME"], diff.Removed);
        Assert.Empty(diff.NewlyUnlocked);
        Assert.Empty(diff.NewlyLocked);
        Assert.True(diff.SnapshotRequired);
    }

    [Fact]
    public void Added_and_removed_together_with_the_same_total_still_write_a_snapshot()
    {
        var diff = Compare(["+FAKE_A", "-FAKE_B", "-FAKE_C"], ["+FAKE_A", "-FAKE_D", "-FAKE_E"]);

        Assert.Equal(["FAKE_D", "FAKE_E"], diff.Added);
        Assert.Equal(["FAKE_B", "FAKE_C"], diff.Removed);
        Assert.Equal(3, diff.Total);
        Assert.True(diff.SnapshotRequired);
    }

    [Fact]
    public void Comparison_is_by_api_name_not_by_position_or_display_name()
    {
        PlayerAchievement[] now =
        [
            new("FAKE_B", false, null, "Renamed display text", "Other description"),
            new("FAKE_A", true, When, "Display A", null),
        ];

        var diff = SnapshotComparer.Compare(Snapshot("+FAKE_A", "-FAKE_B"), Stored("+FAKE_A", "-FAKE_B"), now);

        Assert.False(diff.HasChanges);
        Assert.False(diff.SnapshotRequired);
    }

    [Fact]
    public void Api_names_are_compared_case_sensitively()
    {
        var diff = Compare(["+FAKE_A"], ["+fake_a"]);

        Assert.Equal(["fake_a"], diff.Added);
        Assert.Equal(["FAKE_A"], diff.Removed);
    }

    [Fact]
    public void An_unlock_is_reported_from_the_stored_achievements_and_writes_a_snapshot()
    {
        var diff = Compare(["+FAKE_A", "-FAKE_B"], ["+FAKE_A", "+FAKE_B"]);

        Assert.Equal(["FAKE_B"], diff.NewlyUnlocked);
        Assert.Empty(diff.NewlyLocked);
        Assert.Empty(diff.Added);
        Assert.Empty(diff.Removed);
        Assert.True(diff.SnapshotRequired);
        Assert.Equal(2, diff.Unlocked);
        Assert.True(diff.Completed);
    }

    [Fact]
    public void A_relock_is_reported_and_writes_a_snapshot()
    {
        var diff = Compare(["+FAKE_A", "+FAKE_B"], ["+FAKE_A", "-FAKE_B"]);

        Assert.Equal(["FAKE_B"], diff.NewlyLocked);
        Assert.Empty(diff.NewlyUnlocked);
        Assert.True(diff.SnapshotRequired);
        Assert.False(diff.Completed);
    }

    [Fact]
    public void An_unlock_and_a_relock_that_keep_the_counts_still_write_no_snapshot()
    {
        // Counts and the name set are unchanged, so D7 writes nothing; the changes are still reported.
        var diff = Compare(["+FAKE_A", "-FAKE_B"], ["-FAKE_A", "+FAKE_B"]);

        Assert.Equal(["FAKE_B"], diff.NewlyUnlocked);
        Assert.Equal(["FAKE_A"], diff.NewlyLocked);
        Assert.True(diff.HasChanges);
        Assert.False(diff.SnapshotRequired);
    }

    [Fact]
    public void An_added_achievement_that_is_already_unlocked_is_added_not_newly_unlocked()
    {
        var diff = Compare(["-FAKE_A"], ["-FAKE_A", "+FAKE_NEW"]);

        Assert.Equal(["FAKE_NEW"], diff.Added);
        Assert.Empty(diff.NewlyUnlocked);
    }

    [Fact]
    public void A_name_missing_from_the_stored_achievements_is_never_reported_as_unlocked_or_locked()
    {
        // The snapshot knows FAKE_B, but the stored state does not, so its previous unlock state is unknown.
        var diff = SnapshotComparer.Compare(Snapshot("-FAKE_A", "-FAKE_B"), Stored("-FAKE_A"), Fetched("-FAKE_A", "+FAKE_B"));

        Assert.Empty(diff.NewlyUnlocked);
        Assert.Empty(diff.NewlyLocked);
        Assert.Empty(diff.Added);
        Assert.True(diff.SnapshotRequired);
    }

    [Fact]
    public void Empty_to_non_empty_reports_every_achievement_as_added()
    {
        var diff = Compare([], ["-FAKE_B", "+FAKE_A"]);

        Assert.False(diff.IsBaseline);
        Assert.Equal(["FAKE_A", "FAKE_B"], diff.Added);
        Assert.Empty(diff.Removed);
        Assert.True(diff.SnapshotRequired);
        Assert.Equal(2, diff.Total);
        Assert.Equal(1, diff.Unlocked);
    }

    [Fact]
    public void Non_empty_to_empty_is_unknown_with_no_changes_and_no_snapshot()
    {
        var diff = Compare(["+FAKE_A", "+FAKE_B"], []);

        Assert.True(diff.IsUnknown);
        Assert.False(diff.IsBaseline);
        Assert.False(diff.HasChanges);
        Assert.Empty(diff.Removed);
        Assert.False(diff.SnapshotRequired);
        Assert.Null(diff.ToSnapshot(10, When));
    }

    [Fact]
    public void Non_empty_to_empty_keeps_the_last_snapshot_state_so_completion_is_not_lost()
    {
        var diff = Compare(["+FAKE_A", "+FAKE_B"], []);

        Assert.Equal(2, diff.Total);
        Assert.Equal(2, diff.Unlocked);
        Assert.True(diff.Completed);
        Assert.Equal("FAKE_A\nFAKE_B", diff.ApiNames);
    }

    [Fact]
    public void After_an_ignored_empty_fetch_the_next_fetch_reports_only_the_real_change()
    {
        string[] before = ["+FAKE_A", "+FAKE_B"];
        var empty = SnapshotComparer.Compare(Snapshot(before), Stored(before), []);
        Assert.Null(empty.ToSnapshot(10, When));

        // Nothing was written, so the next fetch is still compared with the last non-empty snapshot.
        var diff = Compare(before, ["+FAKE_A", "+FAKE_B", "-FAKE_C"]);

        Assert.False(diff.IsUnknown);
        Assert.Equal(["FAKE_C"], diff.Added);
        Assert.Empty(diff.Removed);
    }

    [Fact]
    public void Empty_snapshot_then_empty_fetch_writes_no_snapshot()
    {
        var diff = Compare([], []);

        Assert.False(diff.IsUnknown);
        Assert.False(diff.HasChanges);
        Assert.False(diff.SnapshotRequired);
        Assert.Equal(0, diff.Total);
    }

    [Fact]
    public void A_stored_row_missing_from_the_snapshot_is_reported_as_added_only()
    {
        // FAKE_B was removed earlier (snapshot lacks it) but its stored row remains, locked; now it is back, unlocked.
        var diff = SnapshotComparer.Compare(Snapshot("+FAKE_A"), Stored("+FAKE_A", "-FAKE_B"), Fetched("+FAKE_A", "+FAKE_B"));

        Assert.Equal(["FAKE_B"], diff.Added);
        Assert.Empty(diff.NewlyUnlocked);
        Assert.Empty(diff.NewlyLocked);
    }

    [Fact]
    public void Empty_baseline_writes_an_empty_snapshot()
    {
        var diff = SnapshotComparer.Compare(null, [], []);

        Assert.True(diff.SnapshotRequired);
        Assert.Equal(0, diff.Total);
        Assert.False(diff.Completed);
        Assert.Equal(string.Empty, diff.ApiNames);
    }

    [Fact]
    public void Duplicate_api_names_in_the_fetched_list_are_rejected()
    {
        var ex = Assert.Throws<InvalidAchievementDataException>(
            () => SnapshotComparer.Compare(Snapshot("+FAKE_A"), Stored("+FAKE_A"), Fetched("+FAKE_A", "+FAKE_A")));

        Assert.Contains("duplicate", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("FAKE_A", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Duplicate_api_names_are_rejected_on_the_baseline_too()
    {
        Assert.Throws<InvalidAchievementDataException>(
            () => SnapshotComparer.Compare(null, [], Fetched("+FAKE_A", "-FAKE_A")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("BAD\nNAME")]
    public void Unusable_api_names_in_the_fetched_list_are_rejected(string bad)
    {
        PlayerAchievement[] now = [new("FAKE_A", true, When, null, null), new(bad, false, null, null, null)];

        Assert.Throws<InvalidAchievementDataException>(() => SnapshotComparer.Compare(null, [], now));
    }

    [Fact]
    public void A_corrupt_stored_snapshot_is_reported_as_invalid_data_for_this_game()
    {
        var snapshot = Snapshot("+FAKE_A");
        snapshot.ApiNames = "FAKE_A\n\nFAKE_B";

        var ex = Assert.Throws<InvalidAchievementDataException>(
            () => SnapshotComparer.Compare(snapshot, Stored("+FAKE_A"), Fetched("+FAKE_A")));

        Assert.IsType<FormatException>(ex.InnerException);
        Assert.DoesNotContain("FAKE", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Lists_are_sorted_ordinally()
    {
        var diff = Compare(["-Z_OLD", "-A_OLD", "-M"], ["-M", "-z_new", "-B_NEW"]);

        Assert.Equal(["B_NEW", "z_new"], diff.Added);
        Assert.Equal(["A_OLD", "Z_OLD"], diff.Removed);
    }

    [Fact]
    public void ToSnapshot_builds_the_snapshot_to_write()
    {
        var diff = Compare(["+FAKE_A"], ["+FAKE_A", "-FAKE_NEW"]);

        var snapshot = diff.ToSnapshot(10, When);

        Assert.NotNull(snapshot);
        Assert.Equal(10, snapshot.AppId);
        Assert.Equal(When, snapshot.TakenAt);
        Assert.Equal(2, snapshot.Total);
        Assert.Equal(1, snapshot.Unlocked);
        Assert.False(snapshot.Completed);
        Assert.Equal("FAKE_A\nFAKE_NEW", snapshot.ApiNames);
        Assert.Equal(string.Empty, snapshot.ProfileId);
    }

    [Fact]
    public void ToSnapshot_requires_a_utc_time()
    {
        var diff = SnapshotComparer.Compare(null, [], Fetched("+FAKE_A"));

        Assert.Throws<ArgumentException>(() => diff.ToSnapshot(10, DateTime.SpecifyKind(When, DateTimeKind.Local)));
    }

    [Fact]
    public void Arguments_must_not_be_null()
    {
        Assert.Throws<ArgumentNullException>(() => SnapshotComparer.Compare(null, null!, []));
        Assert.Throws<ArgumentNullException>(() => SnapshotComparer.Compare(null, [], null!));
    }
}
