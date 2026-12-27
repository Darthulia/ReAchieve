using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Detection;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Steam;
using Xunit;

namespace ReAchieve.Tests.Refresh;

/// <summary>The first four items of the acceptance checklist (SPEC 10), end to end with fake data.</summary>
public sealed partial class RefreshServiceTests
{
    [Fact]
    public async Task Acceptance_LostCompletionIsReportedKeptAndClearedOnlyByRegaining()
    {
        await Service().RunHardAsync(A, Ct);

        // Gains an achievement.
        _steam.Results[Complete] = Fetch(("ACH_A", true), ("ACH_NEW", false));
        await Service().RunHardAsync(A, Ct);

        var lost = Assert.Single(await Messages(NotificationType.LostCompletion));
        Assert.True(lost.ManualAcknowledge);
        var since = (await Games(A))[Complete].LostCompletionSince;
        Assert.NotNull(since);
        Assert.Contains("ACH_NEW", Assert.Single(await Messages(NotificationType.NewAchievements)).Text);
        var snapshots = await Snapshots(Complete);
        Assert.Equal(["ACH_NEW"], ApiNameSet.Decode(snapshots[^1].ApiNames).Except(ApiNameSet.Decode(snapshots[0].ApiNames)));

        // Failing, then missing from the owned list: unknown, never another loss, and the marker stays.
        _steam.Results[Complete] = new AchievementsResult.Failed("Steam returned HTTP 500 after retries.", 500);
        await Service().RunHardAsync(A, Ct);
        _steam.Owned.RemoveAll(g => g.AppId == Complete);
        await Service().RunHardAsync(A, Ct);

        Assert.Equal(since, (await Games(A))[Complete].LostCompletionSince);
        Assert.Single(await Messages(NotificationType.LostCompletion));
        Assert.Empty(await Messages(NotificationType.CompletionRegained));

        // Back and at 100% again.
        _steam.Add(Complete, "Complete", Fetch(("ACH_A", true), ("ACH_NEW", true)));
        await Service().RunHardAsync(A, Ct);

        Assert.Null((await Games(A))[Complete].LostCompletionSince);
        Assert.Single(await Messages(NotificationType.CompletionRegained));
    }

    [Fact]
    public async Task Acceptance_ANoAchievementGameGainingAchievementsNeedsAcknowledging()
    {
        await Service().RunHardAsync(A, Ct);
        _steam.Results[NoAchievements] = Fetch(("ACH_Z", false));

        await Service().RunHardAsync(A, Ct);

        Assert.True(Assert.Single(await Messages(NotificationType.NoAchievementGameGainedAchievements)).ManualAcknowledge);
    }

    private async Task<List<Notification>> Messages(NotificationType type) =>
        [.. (await _notifications.ListAsync(A, Ct)).Where(n => n.Type == type)];

    private async Task<List<GameSnapshot>> Snapshots(int appId)
    {
        await using var context = _database.Factory.CreateForProfile(A);
        return await context.GameSnapshots.AsNoTracking().Where(s => s.AppId == appId).OrderBy(s => s.Id).ToListAsync(Ct);
    }
}
