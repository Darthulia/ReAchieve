using ReAchieve.Core.Domain;

namespace ReAchieve.Core.Refresh;

/// <summary>How a refresh ended, as recorded in its log row. The failed count is that of <paramref name="FailedGames"/>.</summary>
/// <param name="Outcome">Succeeded, aborted or failed; never running.</param>
public sealed record RefreshLogResult(
    RefreshOutcome Outcome, int GamesChecked, int GamesChanged, int Events, IReadOnlyList<FailedGame> FailedGames, int GamesSkipped = 0);
