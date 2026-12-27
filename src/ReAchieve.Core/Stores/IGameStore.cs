using ReAchieve.Core.Detection;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Steam;

namespace ReAchieve.Core.Stores;

/// <summary>What is stored about one game before a new fetch is compared with it.</summary>
/// <param name="Game">The current state, including its achievements.</param>
/// <param name="LatestSnapshot">The newest snapshot, or null when there is none yet (the next one is the baseline).</param>
/// <param name="WasEverCompleted">True when any stored snapshot of the game is completed (SPEC 5.5).</param>
public sealed record StoredGame(Game Game, GameSnapshot? LatestSnapshot, bool WasEverCompleted);

/// <summary>The outcome of comparing one successfully fetched game with its stored state.</summary>
/// <param name="Game">The new current state, including its achievements.</param>
/// <param name="NewSnapshot">The snapshot to add, or null when none is to be written (SPEC D7).</param>
/// <param name="Events">What was detected; empty when nothing was.</param>
/// <param name="Notifications">One message per event, saved in the same transaction as the game state (SPEC 5.6).</param>
public sealed record GameDetectionResult(
    Game Game, GameSnapshot? NewSnapshot, IReadOnlyList<DetectionEvent> Events, IReadOnlyList<Notification> Notifications);

/// <summary>
/// Stored games of one profile (SPEC 5.5). Every call names its profile (a SteamID64) and reads or writes only that
/// profile's data, whatever the UI has selected.
/// </summary>
public interface IGameStore
{
    /// <summary>Returns null when the profile has no stored game with this app id.</summary>
    Task<StoredGame?> FindAsync(string profileId, int appId, CancellationToken cancellationToken = default);

    /// <summary>The app ids of every game stored for the profile: the "previously known games" of SPEC 5.4.</summary>
    Task<IReadOnlyCollection<int>> ListAppIdsAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The stored games that have achievements, not all of them unlocked, with their playtime at the last fetch (null
    /// when unknown): what a soft refresh chooses from.
    /// </summary>
    Task<IReadOnlyCollection<IncompleteGame>> ListIncompleteGamesAsync(
        string profileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the playtime of these games from the owned-games list as the playtime at their last fetch. Call it only
    /// for games fetched and saved successfully; a game skipped by a soft refresh keeps its value.
    /// </summary>
    Task UpdatePlaytimeAtFetchAsync(
        string profileId, IReadOnlyCollection<OwnedGame> fetched, CancellationToken cancellationToken = default);

    /// <summary>The app ids of the stored games last fetched successfully at or after this time (UTC).</summary>
    Task<IReadOnlyCollection<int>> ListCheckedSinceAsync(
        string profileId, DateTime sinceUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves one game's result in one transaction: the current state (achievements no longer listed are removed from
    /// it), the snapshot when there is one, and the messages. A failed or missing fetch has no result and is never
    /// saved (D6). History (snapshots, messages) is never deleted.
    /// </summary>
    Task SaveAsync(string profileId, GameDetectionResult result, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes only the lost-completion marker of a stored game: its time (null clears it) and whether it was set by
    /// hand. A game that is not stored is skipped.
    /// </summary>
    Task SetLostCompletionAsync(
        string profileId, int appId, DateTime? sinceUtc, bool byHand, CancellationToken cancellationToken = default);

    /// <summary>
    /// Puts a stored game on the ignore list of "Next to get" or takes it off; a refresh never changes this. A game
    /// that is not stored is skipped.
    /// </summary>
    Task SetIgnoredInNextToGetAsync(
        string profileId, int appId, bool ignored, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes playtime and last played from the owned-games list to the games already stored; others are skipped. A
    /// last played that Steam leaves out keeps the stored one.
    /// </summary>
    Task UpdatePlayAsync(
        string profileId, IReadOnlyCollection<OwnedGame> owned, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the two-week playtime to every stored game from the whole owned-games list; a game that has none in it, or
    /// is not listed, is cleared.
    /// </summary>
    Task UpdateRecentPlaytimeAsync(
        string profileId, IReadOnlyCollection<OwnedGame> owned, CancellationToken cancellationToken = default);
}

/// <summary>An incomplete game with achievements and the playtime saved at its last fetch (null when unknown).</summary>
public sealed record IncompleteGame(int AppId, int? PlaytimeAtFetchMinutes);
