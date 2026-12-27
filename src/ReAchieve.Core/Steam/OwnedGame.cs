namespace ReAchieve.Core.Steam;

/// <summary>
/// A game from GetOwnedGames. <see cref="LastPlayed"/> is null when Steam reports it was never played.
/// <see cref="RecentPlaytime"/> is the last two weeks, zero when Steam sends none.
/// </summary>
public sealed record OwnedGame(
    int AppId, string Name, TimeSpan Playtime, DateTimeOffset? LastPlayed, TimeSpan RecentPlaytime = default);
