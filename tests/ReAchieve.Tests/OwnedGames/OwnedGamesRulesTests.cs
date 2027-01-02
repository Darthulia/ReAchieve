using Microsoft.Extensions.DependencyInjection;
using ReAchieve.Core.OwnedGames;
using ReAchieve.Core.Steam;
using ReAchieve.Infrastructure.Refresh;
using Xunit;

namespace ReAchieve.Tests.OwnedGames;

/// <summary>The rules that add games Steam leaves out of the owned list (#1).</summary>
public sealed class OwnedGamesRulesTests
{
    private static readonly OwnedGame HalfLife2 = new(220, "Half-Life 2", TimeSpan.FromMinutes(60), DateTimeOffset.UnixEpoch);

    [Fact]
    public void HalfLife2AddsBothEpisodesWithoutPlaytime()
    {
        var games = new OwnedGamesRules([new HalfLife2EpisodesRule()]).Apply([HalfLife2]);

        Assert.Equal(
            [
                HalfLife2,
                new OwnedGame(380, "Half-Life 2: Episode One", TimeSpan.Zero, null) { AddedByRule = true },
                new OwnedGame(420, "Half-Life 2: Episode Two", TimeSpan.Zero, null) { AddedByRule = true },
            ],
            games);
    }

    [Fact]
    public void WithoutHalfLife2NothingIsAdded()
    {
        OwnedGame[] owned = [new(10, "Other", TimeSpan.Zero, null)];

        Assert.Equal(owned, new OwnedGamesRules([new HalfLife2EpisodesRule()]).Apply(owned));
    }

    [Fact]
    public void SteamsOwnEntryWins()
    {
        var listed = new OwnedGame(380, "Listed by Steam", TimeSpan.FromMinutes(5), null);

        var games = new OwnedGamesRules([new HalfLife2EpisodesRule()]).Apply([HalfLife2, listed]);

        Assert.Equal([220, 380, 420], games.Select(g => g.AppId));
        Assert.Same(listed, games[1]);
    }

    [Fact]
    public void TwoRulesWorkTogetherAndAGameBothAddIsAddedOnce()
    {
        var games = new OwnedGamesRules([new HalfLife2EpisodesRule(), new OtherRule()]).Apply([HalfLife2]);

        Assert.Equal([220, 380, 420, 900], games.Select(g => g.AppId));
    }

    [Fact]
    public void WithoutRulesTheListIsUnchanged() =>
        Assert.Equal([HalfLife2], new OwnedGamesRules([]).Apply([HalfLife2]));

    [Fact]
    public void TheAppRegistersTheHalfLife2Rule()
    {
        using var provider = new ServiceCollection().AddOwnedGamesRules().BuildServiceProvider();

        Assert.Single(provider.GetServices<IOwnedGamesRule>(), r => r is HalfLife2EpisodesRule);
        Assert.Equal(3, provider.GetRequiredService<OwnedGamesRules>().Apply([HalfLife2]).Count);
    }

    private sealed class OtherRule : IOwnedGamesRule
    {
        public IEnumerable<AddedGame> GamesToAdd(IReadOnlySet<int> ownedAppIds) =>
            ownedAppIds.Contains(220) ? [new(420, "Same game"), new(900, "Another")] : [];
    }
}
