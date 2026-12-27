using ReAchieve.Core.Domain;

namespace ReAchieve.Core.Stores;

/// <summary>The stored games of one profile, summed up for the Home page (SPEC 5.7 page 1).</summary>
/// <param name="Profile">The entry in the profile list.</param>
/// <param name="GameCount">Every stored game, those without achievements included.</param>
/// <param name="CompletedGameCount">Stored games with achievements, all of them unlocked.</param>
/// <param name="UnlockedAchievements">Unlocked achievements over all games.</param>
/// <param name="TotalAchievements">All achievements over all games.</param>
/// <param name="LostCompletionGames">
/// The games marked as lost completion, the latest first. Their achievements are not loaded.
/// </param>
/// <param name="RecentGames">
/// The games with a saved two-week playtime, the most played first. Their achievements are not loaded.
/// </param>
public sealed record LibraryOverview(
    Profile Profile,
    int GameCount,
    int CompletedGameCount,
    int UnlockedAchievements,
    int TotalAchievements,
    IReadOnlyList<Game> LostCompletionGames,
    IReadOnlyList<Game> RecentGames);

/// <summary>One stored game for the Game detail page (SPEC 5.7 page 3).</summary>
/// <param name="Game">The current state, with its achievements.</param>
/// <param name="LastCompletedSnapshot">
/// The newest snapshot taken at 100%, or null when the game never had one. Its API names are what the game had then.
/// </param>
public sealed record GameDetails(
    Game Game, GameSnapshot? LastCompletedSnapshot, IReadOnlyList<GameSnapshot>? History = null);

/// <summary>Read-only views of the stored games of one named profile (a SteamID64). Reads no other profile's data.</summary>
public interface ILibraryQuery
{
    /// <summary>Returns null when the profile is not in the profile list.</summary>
    Task<LibraryOverview?> FindOverviewAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>Every stored game, in no particular order. Achievements are not loaded.</summary>
    Task<IReadOnlyList<Game>> ListGamesAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>Returns null when the game is not stored for the profile.</summary>
    Task<GameDetails?> FindGameAsync(string profileId, int appId, CancellationToken cancellationToken = default);
}
