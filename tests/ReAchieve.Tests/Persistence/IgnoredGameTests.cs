using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Detection;
using ReAchieve.Core.Steam;
using ReAchieve.Infrastructure.Persistence;
using Xunit;

namespace ReAchieve.Tests.Persistence;

/// <summary>The ignore list of "Next to get" (#173) on an in-memory SQLite database. Fake data only.</summary>
public sealed class IgnoredGameTests : IDisposable
{
    private const int AppId = 440;

    private static readonly string A = TestDatabase.ProfileA;
    private static readonly string B = TestDatabase.ProfileB;

    private readonly TestDatabase _database = new();
    private readonly GameStore _store;
    private readonly GameDetectionService _detection;

    public IgnoredGameTests()
    {
        _database.AddProfiles(A, B);
        _store = new GameStore(_database.Factory, TimeProvider.System);
        _detection = new GameDetectionService(_store, TimeProvider.System);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task TheFlagSurvivesARefreshAndBelongsToOneProfile()
    {
        await Apply(A, "ACH_A");
        await Apply(B, "ACH_A");

        await _store.SetIgnoredInNextToGetAsync(A, AppId, true, Ct);
        await Apply(A, "ACH_A", "ACH_B");

        Assert.True(await IsIgnored(A));
        Assert.False(await IsIgnored(B));

        await _store.SetIgnoredInNextToGetAsync(A, AppId, false, Ct);

        Assert.False(await IsIgnored(A));
    }

    private Task Apply(string profileId, params string[] apiNames) => _detection.ApplyAsync(
        profileId,
        AppId,
        "Fake Game",
        new AchievementsResult.Achievements([.. apiNames.Select(n => new PlayerAchievement(n, false, null, null, null))]),
        cancellationToken: Ct);

    private async Task<bool> IsIgnored(string profileId)
    {
        await using var context = _database.Factory.CreateForProfile(profileId);
        return (await context.Games.AsNoTracking().SingleAsync(g => g.AppId == AppId, Ct)).IgnoredInNextToGet;
    }
}
