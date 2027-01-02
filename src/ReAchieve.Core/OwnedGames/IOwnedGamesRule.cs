namespace ReAchieve.Core.OwnedGames;

/// <summary>
/// One special rule for games Steam leaves out of the owned list (SPEC 5.2). To add a rule, write a class that
/// implements this and register it in <c>OwnedGamesRuleRegistration</c>; removing that line turns it off.
/// </summary>
public interface IOwnedGamesRule
{
    /// <param name="ownedAppIds">The games Steam lists itself, never those added by another rule.</param>
    /// <returns>Games to add. One Steam already lists is ignored, so a rule need not check for that.</returns>
    IEnumerable<AddedGame> GamesToAdd(IReadOnlySet<int> ownedAppIds);
}

public sealed record AddedGame(int AppId, string Name);
