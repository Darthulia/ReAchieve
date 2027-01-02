namespace ReAchieve.Core.OwnedGames;

/// <summary>Steam does not list the Half-Life 2 episodes, also for a player who has them through Half-Life 2 (#1).</summary>
public sealed class HalfLife2EpisodesRule : IOwnedGamesRule
{
    private const int HalfLife2 = 220;

    public IEnumerable<AddedGame> GamesToAdd(IReadOnlySet<int> ownedAppIds) => ownedAppIds.Contains(HalfLife2)
        ? [new(380, "Half-Life 2: Episode One"), new(420, "Half-Life 2: Episode Two")]
        : [];
}
