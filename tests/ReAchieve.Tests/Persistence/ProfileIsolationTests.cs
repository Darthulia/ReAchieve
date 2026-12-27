using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Domain;
using ReAchieve.Infrastructure.Persistence;
using Xunit;

namespace ReAchieve.Tests.Persistence;

/// <summary>
/// Profile isolation (SPEC D10, 5.5; issue #15). Two profiles own the same app ids; every profile-owned table is checked.
/// </summary>
public sealed class ProfileIsolationTests : IDisposable
{
    private static readonly int[] SharedAppIds = [440, 620];

    private readonly TestDatabase _db = new();

    public ProfileIsolationTests()
    {
        _db.AddProfiles(TestDatabase.ProfileA, TestDatabase.ProfileB);
        Seed(TestDatabase.ProfileA, "A");
        Seed(TestDatabase.ProfileB, "B");
    }

    public void Dispose() => _db.Dispose();

    private void Seed(string profileId, string tag)
    {
        using var context = _db.Factory.CreateForProfile(profileId);
        var now = DateTime.UtcNow;
        foreach (var appId in SharedAppIds)
        {
            // ProfileId is left empty on purpose: the context stamps its own profile.
            context.Games.Add(new Game { AppId = appId, Name = $"{tag} game {appId}", TotalAchievements = 1, UnlockedAchievements = 1 });
            context.GameAchievements.Add(new GameAchievement { AppId = appId, ApiName = $"{tag}_ACH_{appId}", Unlocked = true, UnlockedAt = now });
            context.GameSnapshots.Add(new GameSnapshot { AppId = appId, TakenAt = now, Total = 1, Unlocked = 1, Completed = true, ApiNames = $"{tag}_ACH_{appId}" });
            context.Notifications.Add(new Notification { AppId = appId, Type = NotificationType.NewAchievements, Title = $"{tag} title {appId}", Text = $"{tag} text", CreatedAt = now });
        }

        context.RefreshLogs.Add(new RefreshLog { Mode = RefreshMode.Hard, Outcome = RefreshOutcome.Succeeded, StartedAt = now, FinishedAt = now, GamesChecked = 2 });
        context.SaveChanges();
    }

    [Theory]
    [InlineData("A")]
    [InlineData("B")]
    public void EachProfileSeesOnlyItsOwnRowsInEveryProfileOwnedTable(string tag)
    {
        var profileId = tag == "A" ? TestDatabase.ProfileA : TestDatabase.ProfileB;
        using var context = _db.Factory.CreateForProfile(profileId);

        var games = context.Games.OrderBy(g => g.AppId).ToList();
        Assert.Equal(SharedAppIds, games.Select(g => g.AppId));
        Assert.All(games, g => Assert.StartsWith(tag + " ", g.Name, StringComparison.Ordinal));
        Assert.All(games, g => Assert.Equal(profileId, g.ProfileId));

        var achievements = context.GameAchievements.ToList();
        Assert.Equal(2, achievements.Count);
        Assert.All(achievements, a => Assert.StartsWith(tag + "_", a.ApiName, StringComparison.Ordinal));

        var snapshots = context.GameSnapshots.ToList();
        Assert.Equal(2, snapshots.Count);
        Assert.All(snapshots, s => Assert.Equal(profileId, s.ProfileId));

        var notifications = context.Notifications.ToList();
        Assert.Equal(2, notifications.Count);
        Assert.All(notifications, n => Assert.StartsWith(tag + " ", n.Title, StringComparison.Ordinal));

        var logs = context.RefreshLogs.ToList();
        Assert.Single(logs);
        Assert.Equal(profileId, logs[0].ProfileId);
    }

    [Fact]
    public void FilteredQueriesWithJoinsAndLookupsStayInsideTheProfile()
    {
        using var context = _db.Factory.CreateForProfile(TestDatabase.ProfileA);

        // Same app id exists in both profiles; navigation, Include and joins must not cross over.
        var game = context.Games.Include(g => g.Achievements).Single(g => g.AppId == 440);
        Assert.Single(game.Achievements);
        Assert.Equal("A_ACH_440", game.Achievements.Single().ApiName);

        var joined = (from a in context.GameAchievements
                      join g in context.Games on a.AppId equals g.AppId
                      select g.Name).ToList();
        Assert.All(joined, name => Assert.StartsWith("A ", name, StringComparison.Ordinal));
        Assert.Equal(2, joined.Count);

        Assert.Equal(2, context.Games.Count());
        Assert.False(context.Notifications.Any(n => n.Title.StartsWith("B ")));
    }

    [Fact]
    public void FindByKeyCannotReachAnotherProfilesRow()
    {
        long otherGameId;
        using (var b = _db.Factory.CreateForProfile(TestDatabase.ProfileB))
        {
            otherGameId = b.Games.First().Id;
        }

        using var a = _db.Factory.CreateForProfile(TestDatabase.ProfileA);
        Assert.Null(a.Games.Find(otherGameId));
    }

    [Fact]
    public void NonProfileTablesAreUnfiltered()
    {
        using var context = _db.Factory.CreateForProfile(TestDatabase.ProfileA);

        var profiles = context.Profiles.Select(p => p.ProfileId).OrderBy(p => p).ToList();

        Assert.Equal([TestDatabase.ProfileA, TestDatabase.ProfileB], profiles);
    }

    [Fact]
    public void SwitchingTheActiveProfileAndBackDeletesNothing()
    {
        var before = CountAllRows();

        _db.ActiveProfile.Switch(TestDatabase.ProfileA);
        using (var a = _db.Factory.CreateForActiveProfile())
        {
            Assert.All(a.Games.ToList(), g => Assert.Equal(TestDatabase.ProfileA, g.ProfileId));
        }

        _db.ActiveProfile.Switch(TestDatabase.ProfileB);
        using (var b = _db.Factory.CreateForActiveProfile())
        {
            Assert.All(b.Games.ToList(), g => Assert.Equal(TestDatabase.ProfileB, g.ProfileId));
            Assert.Equal(2, b.Games.Count());
        }

        _db.ActiveProfile.Switch(TestDatabase.ProfileA);
        using (var a = _db.Factory.CreateForActiveProfile())
        {
            Assert.Equal(2, a.Games.Count());
            Assert.Equal(2, a.Notifications.Count());
        }

        Assert.Equal(before, CountAllRows());
    }

    [Fact]
    public void AContextKeepsItsProfileWhenTheActiveProfileSwitchesLater()
    {
        _db.ActiveProfile.Switch(TestDatabase.ProfileA);
        using var context = _db.Factory.CreateForActiveProfile();

        _db.ActiveProfile.Switch(TestDatabase.ProfileB);

        Assert.Equal(TestDatabase.ProfileA, context.ProfileId);
        Assert.All(context.Games.ToList(), g => Assert.Equal(TestDatabase.ProfileA, g.ProfileId));

        context.Notifications.Add(new Notification { Type = NotificationType.RefreshFinished, Title = "late write", Text = "t", CreatedAt = DateTime.UtcNow });
        context.SaveChanges();
        Assert.Equal(TestDatabase.ProfileA, RowsOf(TestDatabase.ProfileA).Notifications.Single(n => n.Title == "late write").ProfileId);
        Assert.DoesNotContain(RowsOf(TestDatabase.ProfileB).Notifications, n => n.Title == "late write");
    }

    [Fact]
    public void AnExplicitProfileScopeIgnoresTheActiveProfile()
    {
        // Background refresh code names its profile explicitly; the UI's active profile does not matter.
        _db.ActiveProfile.Switch(TestDatabase.ProfileA);

        using var context = _db.Factory.CreateForProfile(TestDatabase.ProfileB);

        Assert.Equal(TestDatabase.ProfileB, context.ProfileId);
        Assert.All(context.Games.ToList(), g => Assert.Equal(TestDatabase.ProfileB, g.ProfileId));
    }

    [Fact]
    public void AWriteUnderProfileAIsStampedWithA()
    {
        using (var a = _db.Factory.CreateForProfile(TestDatabase.ProfileA))
        {
            a.Games.Add(new Game { AppId = 730, Name = "new A game" });
            a.SaveChanges();
        }

        Assert.Contains(RowsOf(TestDatabase.ProfileA).Games, g => g.AppId == 730);
        Assert.DoesNotContain(RowsOf(TestDatabase.ProfileB).Games, g => g.AppId == 730);
    }

    [Fact]
    public async Task AWriteUnderProfileANamingProfileBIsRejectedAndNothingIsSaved()
    {
        var before = CountAllRows();
        using var a = _db.Factory.CreateForProfile(TestDatabase.ProfileA);

        a.Games.Add(new Game { AppId = 730, Name = "fine" });
        a.Games.Add(new Game { ProfileId = TestDatabase.ProfileB, AppId = 731, Name = "smuggled" });

        Assert.Throws<ProfileIsolationException>(() => a.SaveChanges());
        await Assert.ThrowsAsync<ProfileIsolationException>(() => a.SaveChangesAsync(TestContext.Current.CancellationToken));
        Assert.Equal(before, CountAllRows());
    }

    [Fact]
    public void UpdatingOrDeletingAnotherProfilesRowIsRejected()
    {
        using var a = _db.Factory.CreateForProfile(TestDatabase.ProfileA);
        var foreign = a.Games.IgnoreProfileIsolation().First(g => g.ProfileId == TestDatabase.ProfileB);

        foreign.Name = "tampered";
        Assert.Throws<ProfileIsolationException>(() => a.SaveChanges());

        a.Entry(foreign).State = EntityState.Deleted;
        Assert.Throws<ProfileIsolationException>(() => a.SaveChanges());

        Assert.All(RowsOf(TestDatabase.ProfileB).Games, g => Assert.StartsWith("B ", g.Name, StringComparison.Ordinal));
        Assert.Equal(2, RowsOf(TestDatabase.ProfileB).Games.Count);
    }

    [Fact]
    public void MovingAnOwnRowToAnotherProfileIsRejected()
    {
        using var a = _db.Factory.CreateForProfile(TestDatabase.ProfileA);
        var own = a.Notifications.First();

        own.ProfileId = TestDatabase.ProfileB;

        Assert.Throws<ProfileIsolationException>(() => a.SaveChanges());
        Assert.Equal(2, RowsOf(TestDatabase.ProfileB).Notifications.Count);
    }

    [Fact]
    public void AChildRowCannotPointAtAGameOfAnotherProfile()
    {
        using (var b = _db.Factory.CreateForProfile(TestDatabase.ProfileB))
        {
            b.Games.Add(new Game { AppId = 999, Name = "only B" });
            b.SaveChanges();
        }

        using var a = _db.Factory.CreateForProfile(TestDatabase.ProfileA);
        a.GameAchievements.Add(new GameAchievement { AppId = 999, ApiName = "X" });

        // The child is stamped A, and (A, 999) is not a game: the composite foreign key refuses it.
        Assert.Throws<DbUpdateException>(() => a.SaveChanges());
    }

    [Fact]
    public void ADetachedUpdateWithAnotherProfilesIdIsRejected_Notification()
    {
        var bId = IdOf<Notification>(TestDatabase.ProfileB);
        using var a = _db.Factory.CreateForProfile(TestDatabase.ProfileA);

        // A stale or posted id, stamped with the current profile: must not reach B's row.
        a.Update(new Notification { Id = bId, ProfileId = TestDatabase.ProfileA, Type = NotificationType.RefreshFinished, Title = "hijacked", Text = "t", CreatedAt = DateTime.UtcNow });

        Assert.Throws<ProfileIsolationException>(() => a.SaveChanges());
        Assert.Equal(2, RowsOf(TestDatabase.ProfileB).Notifications.Count);
        Assert.DoesNotContain(RowsOf(TestDatabase.ProfileB).Notifications, n => n.Title == "hijacked");
        Assert.DoesNotContain(RowsOf(TestDatabase.ProfileA).Notifications, n => n.Title == "hijacked");
    }

    [Fact]
    public async Task ADetachedUpdateWithAnotherProfilesIdIsRejected_AchievementAndGame()
    {
        var bAchievementId = IdOf<GameAchievement>(TestDatabase.ProfileB);
        var bGameId = IdOf<Game>(TestDatabase.ProfileB);

        using (var a = _db.Factory.CreateForProfile(TestDatabase.ProfileA))
        {
            a.Update(new GameAchievement { Id = bAchievementId, ProfileId = TestDatabase.ProfileA, AppId = 440, ApiName = "MOVED" });
            await Assert.ThrowsAsync<ProfileIsolationException>(() => a.SaveChangesAsync(TestContext.Current.CancellationToken));
        }

        using (var a = _db.Factory.CreateForProfile(TestDatabase.ProfileA))
        {
            a.Update(new Game { Id = bGameId, ProfileId = TestDatabase.ProfileA, AppId = 440, Name = "overwritten" });
            Assert.Throws<ProfileIsolationException>(() => a.SaveChanges());
        }

        using var b = _db.Factory.CreateForProfile(TestDatabase.ProfileB);
        Assert.Equal(2, b.GameAchievements.Count());
        Assert.DoesNotContain(b.GameAchievements, x => x.ApiName == "MOVED");
        Assert.All(b.Games.ToList(), g => Assert.StartsWith("B ", g.Name, StringComparison.Ordinal));
    }

    [Fact]
    public void ADetachedRemoveWithAnotherProfilesIdIsRejected()
    {
        var bId = IdOf<Notification>(TestDatabase.ProfileB);
        using var a = _db.Factory.CreateForProfile(TestDatabase.ProfileA);

        a.Remove(new Notification { Id = bId, ProfileId = TestDatabase.ProfileA });

        Assert.Throws<ProfileIsolationException>(() => a.SaveChanges());
        Assert.Equal(2, RowsOf(TestDatabase.ProfileB).Notifications.Count);
    }

    [Fact]
    public void ADetachedUpdateAndRemoveOfAnOwnRowStillWork()
    {
        var aId = IdOf<Notification>(TestDatabase.ProfileA);
        using (var a = _db.Factory.CreateForProfile(TestDatabase.ProfileA))
        {
            a.Update(new Notification { Id = aId, Type = NotificationType.RefreshFinished, Title = "updated", Text = "t", CreatedAt = DateTime.UtcNow });
            a.SaveChanges();
        }

        Assert.Contains(RowsOf(TestDatabase.ProfileA).Notifications, n => n.Id == aId && n.Title == "updated");

        using (var a = _db.Factory.CreateForProfile(TestDatabase.ProfileA))
        {
            a.Remove(new Notification { Id = aId });
            a.SaveChanges();
        }

        Assert.DoesNotContain(RowsOf(TestDatabase.ProfileA).Notifications, n => n.Id == aId);
    }

    [Fact]
    public async Task BulkUpdateCannotMoveRowsToAnotherProfile()
    {
        using var a = _db.Factory.CreateForProfile(TestDatabase.ProfileA);

        Assert.Throws<ProfileIsolationException>(() =>
            a.Notifications.ExecuteUpdate(s => s.SetProperty(n => n.ProfileId, TestDatabase.ProfileB)));
        await Assert.ThrowsAsync<ProfileIsolationException>(() =>
            a.RefreshLogs.ExecuteUpdateAsync(s => s.SetProperty(l => l.ProfileId, TestDatabase.ProfileB), TestContext.Current.CancellationToken));

        Assert.Equal(2, RowsOf(TestDatabase.ProfileA).Notifications.Count);
        Assert.Equal(2, RowsOf(TestDatabase.ProfileB).Notifications.Count);
    }

    [Fact]
    public void BulkUpdateOfOtherColumnsStaysInsideTheProfile()
    {
        using (var a = _db.Factory.CreateForProfile(TestDatabase.ProfileA))
        {
            Assert.Equal(2, a.Notifications.ExecuteUpdate(s => s.SetProperty(n => n.IsRead, true)));
        }

        Assert.All(RowsOf(TestDatabase.ProfileA).Notifications, n => Assert.True(n.IsRead));
        Assert.All(RowsOf(TestDatabase.ProfileB).Notifications, n => Assert.False(n.IsRead));
    }

    [Fact]
    public void ALocalTimeIsStoredAsUtc()
    {
        var local = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Local);
        using (var a = _db.Factory.CreateForProfile(TestDatabase.ProfileA))
        {
            a.Games.Single(g => g.AppId == 440).LostCompletionSince = local;
            a.SaveChanges();
        }

        using var read = _db.Factory.CreateForProfile(TestDatabase.ProfileA);
        var stored = read.Games.AsNoTracking().Single(g => g.AppId == 440).LostCompletionSince!.Value;
        Assert.Equal(DateTimeKind.Utc, stored.Kind);
        Assert.Equal(local.ToUniversalTime(), stored);
    }

    [Fact]
    public void BulkDeleteUnderProfileALeavesProfileBUntouched()
    {
        using (var a = _db.Factory.CreateForProfile(TestDatabase.ProfileA))
        {
            Assert.Equal(2, a.Notifications.ExecuteDelete());
        }

        Assert.Empty(RowsOf(TestDatabase.ProfileA).Notifications);
        Assert.Equal(2, RowsOf(TestDatabase.ProfileB).Notifications.Count);
    }

    [Fact]
    public void AContextWithoutAProfileSeesNoProfileOwnedRowsAndCannotWriteThem()
    {
        using var context = _db.Factory.CreateWithoutProfile();

        Assert.Null(context.ProfileId);
        Assert.Empty(context.Games.ToList());
        Assert.Empty(context.GameAchievements.ToList());
        Assert.Empty(context.GameSnapshots.ToList());
        Assert.Empty(context.Notifications.ToList());
        Assert.Empty(context.RefreshLogs.ToList());
        Assert.Equal(2, context.Profiles.Count());

        context.Games.Add(new Game { AppId = 1, Name = "orphan" });
        Assert.Throws<ProfileIsolationException>(() => context.SaveChanges());
    }

    [Fact]
    public void WithNoActiveProfileSelectedTheActiveContextIsBoundToNothing()
    {
        Assert.Null(_db.ActiveProfile.ProfileId);

        using var context = _db.Factory.CreateForActiveProfile();

        Assert.Null(context.ProfileId);
        Assert.Empty(context.Games.ToList());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-steam-id")]
    [InlineData("12345678901234567")]
    public void AnExplicitScopeOrSwitchNeedsAWellFormedProfileId(string? profileId)
    {
        Assert.ThrowsAny<ArgumentException>(() => _db.Factory.CreateForProfile(profileId!));
        Assert.ThrowsAny<ArgumentException>(() => _db.ActiveProfile.Switch(profileId!));
    }

    private long IdOf<TEntity>(string profileId)
        where TEntity : class, IProfileOwned
    {
        using var context = _db.Factory.CreateForProfile(profileId);
        return context.Set<TEntity>().AsNoTracking().Select(e => EF.Property<long>(e, "Id")).First();
    }

    private sealed record Rows(List<Game> Games, List<Notification> Notifications);

    // Test-only, cross-profile read through the named opt-out, to look at what was really stored.
    private Rows RowsOf(string profileId)
    {
        using var context = _db.Factory.CreateWithoutProfile();
        return new Rows(
            context.Games.IgnoreProfileIsolation().Where(g => g.ProfileId == profileId).AsNoTracking().ToList(),
            context.Notifications.IgnoreProfileIsolation().Where(n => n.ProfileId == profileId).AsNoTracking().ToList());
    }

    private (int Profiles, int Games, int Achievements, int Snapshots, int Notifications, int Logs) CountAllRows()
    {
        using var context = _db.Factory.CreateWithoutProfile();
        return (
            context.Profiles.Count(),
            context.Games.IgnoreProfileIsolation().Count(),
            context.GameAchievements.IgnoreProfileIsolation().Count(),
            context.GameSnapshots.IgnoreProfileIsolation().Count(),
            context.Notifications.IgnoreProfileIsolation().Count(),
            context.RefreshLogs.IgnoreProfileIsolation().Count());
    }
}
