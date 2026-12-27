using ReAchieve.Core.Domain;

namespace ReAchieve.Core.Refresh;

/// <summary>What one request for a refresh came to.</summary>
/// <param name="Started">
/// False when it was refused (another refresh holds the slot or the game, or a per-game refresh of a game that is not
/// stored); nothing was done.
/// </param>
/// <param name="Outcome">
/// Succeeded; aborted (refused because another refresh runs, cancelled, or stopped by an abort rule of SPEC 5.4);
/// or failed (an error, or no game could be checked).
/// </param>
/// <param name="Message">Why it was refused or did not succeed, in plain words; else null.</param>
/// <param name="GamesChecked">Games that were tried, including the failed ones.</param>
/// <param name="GamesChanged">
/// Games, past their first fetch, whose achievements or unlocks differ from what was stored, or that gave an event.
/// </param>
/// <param name="Events">Detection events, one message each.</param>
/// <param name="FailedGames">Games left "unknown" (SPEC 5.4, D6), by app id.</param>
/// <param name="GamesSkipped">Incomplete games a soft refresh did not fetch because their playtime had not changed.</param>
public sealed record RefreshSummary(
    bool Started,
    RefreshOutcome Outcome,
    string? Message,
    int GamesChecked,
    int GamesChanged,
    int Events,
    IReadOnlyList<FailedGame> FailedGames,
    int GamesSkipped = 0);
