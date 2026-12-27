using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Domain;
using Xunit;

namespace ReAchieve.Tests.Persistence;

/// <summary>Insert and read back each aggregate on a freshly migrated in-memory database (issue #14).</summary>
public sealed class AggregateSmokeTests : IDisposable
{
    private static readonly DateTime When = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    private readonly TestDatabase _db = new();

    public AggregateSmokeTests() => _db.AddProfiles(TestDatabase.ProfileA);

    public void Dispose() => _db.Dispose();

    [Fact]
    public void Profile()
    {
        using var context = _db.Factory.CreateWithoutProfile();

        var profile = Assert.Single(context.Profiles.ToList());

        Assert.Equal(TestDatabase.ProfileA, profile.ProfileId);
        Assert.Equal(DateTimeKind.Utc, profile.AddedAt.Kind);
    }

    [Fact]
    public void GameWithItsAchievementsAndSnapshots()
    {
        using (var write = _db.Factory.CreateForProfile(TestDatabase.ProfileA))
        {
            var game = new Game
            {
                ProfileId = TestDatabase.ProfileA,
                AppId = 440,
                Name = "Fake game",
                PlaytimeMinutes = 90,
                LastPlayedAt = When,
                HasAchievements = true,
                TotalAchievements = 2,
                UnlockedAchievements = 1,
                LostCompletionSince = When,
                LastCheckedAt = When,
            };
            game.Achievements.Add(new GameAchievement { AppId = 440, ApiName = "FAKE_ONE", Unlocked = true, UnlockedAt = When, GlobalPercent = 12.5 });
            game.Achievements.Add(new GameAchievement { AppId = 440, ApiName = "FAKE_TWO", Hidden = true });
            game.Snapshots.Add(new GameSnapshot { AppId = 440, TakenAt = When, Total = 2, Unlocked = 1, ApiNames = "FAKE_ONE\nFAKE_TWO" });
            write.Games.Add(game);
            write.SaveChanges();
        }

        using var context = _db.Factory.CreateForProfile(TestDatabase.ProfileA);
        var read = context.Games.Include(g => g.Achievements).Include(g => g.Snapshots).Single();

        Assert.Equal((440, 90, 2, 1), (read.AppId, read.PlaytimeMinutes, read.TotalAchievements, read.UnlockedAchievements));
        Assert.Equal(When, read.LostCompletionSince);
        Assert.Equal(DateTimeKind.Utc, read.LastCheckedAt!.Value.Kind);
        Assert.Equal(["FAKE_ONE", "FAKE_TWO"], read.Achievements.Select(a => a.ApiName).Order());
        Assert.Equal(12.5, read.Achievements.Single(a => a.Unlocked).GlobalPercent);
        Assert.Equal("FAKE_ONE\nFAKE_TWO", Assert.Single(read.Snapshots).ApiNames);
    }

    [Fact]
    public void Notification()
    {
        using (var write = _db.Factory.CreateForProfile(TestDatabase.ProfileA))
        {
            write.Notifications.Add(new Notification
            {
                Type = NotificationType.LostCompletion,
                Title = "Fake title",
                Text = "Fake text",
                CreatedAt = When,
                AppId = 440,
                ManualAcknowledge = true,
            });
            write.SaveChanges();
        }

        using var context = _db.Factory.CreateForProfile(TestDatabase.ProfileA);
        var read = context.Notifications.Single(n => n.Type == NotificationType.LostCompletion);

        Assert.Equal((440, true, false), (read.AppId, read.ManualAcknowledge, read.IsRead));
        Assert.Equal(When, read.CreatedAt);
        Assert.Null(read.AcknowledgedAt);
    }

    [Fact]
    public void RefreshLog()
    {
        using (var write = _db.Factory.CreateForProfile(TestDatabase.ProfileA))
        {
            write.RefreshLogs.Add(new RefreshLog
            {
                Mode = RefreshMode.Soft,
                Outcome = RefreshOutcome.Aborted,
                StartedAt = When,
                FinishedAt = When.AddMinutes(1),
                GamesChecked = 3,
                GamesFailed = 1,
                FailedGames = "440",
            });
            write.SaveChanges();
        }

        using var context = _db.Factory.CreateForProfile(TestDatabase.ProfileA);
        var read = context.RefreshLogs.Single(l => l.Mode == RefreshMode.Soft);

        Assert.Equal((RefreshOutcome.Aborted, 3, 1, "440"), (read.Outcome, read.GamesChecked, read.GamesFailed, read.FailedGames));
        Assert.Equal(When.AddMinutes(1), read.FinishedAt);
    }

    [Theory]
    [InlineData(typeof(Game))]
    [InlineData(typeof(GameAchievement))]
    [InlineData(typeof(GameSnapshot))]
    public void GameDataIsIndexedByProfileAndApp(Type type)
    {
        using var context = _db.Factory.CreateWithoutProfile();
        var entity = context.Model.FindEntityType(type)!;

        var indexed = entity.GetIndexes().Select(i => i.Properties).Concat(entity.GetKeys().Select(k => k.Properties));

        Assert.Contains(indexed, p => p.Count >= 2 && p[0].Name == "ProfileId" && p[1].Name == "AppId");
    }
}
