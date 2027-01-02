using ReAchieve.Core.Steam;

namespace ReAchieve.Core.OwnedGames;

/// <summary>Applies every registered rule to the owned list. This is all the refresh engine knows about rules.</summary>
public sealed class OwnedGamesRules(IEnumerable<IOwnedGamesRule> rules)
{
    private readonly IOwnedGamesRule[] _rules = [.. rules];

    /// <summary>Steam's list, each game once, followed by the games the rules add.</summary>
    public IReadOnlyList<OwnedGame> Apply(IEnumerable<OwnedGame> listed)
    {
        var games = listed.DistinctBy(g => g.AppId).ToList();
        var listedIds = games.Select(g => g.AppId).ToHashSet();
        var added = _rules
            .SelectMany(r => r.GamesToAdd(listedIds))
            .Select(g => new OwnedGame(g.AppId, g.Name, TimeSpan.Zero, null) { AddedByRule = true });
        return [.. games.Concat(added).DistinctBy(g => g.AppId)];
    }
}
