using System.Text.Json;

namespace ReAchieve.Core.Refresh;

/// <summary>The text form of <c>RefreshLog.FailedGames</c>: a JSON array, or null when nothing failed.</summary>
public static class FailedGameList
{
    public static string? Encode(IReadOnlyList<FailedGame> games)
    {
        ArgumentNullException.ThrowIfNull(games);
        return games.Count == 0 ? null : JsonSerializer.Serialize(games);
    }

    public static IReadOnlyList<FailedGame> Decode(string? text) =>
        string.IsNullOrEmpty(text) ? [] : JsonSerializer.Deserialize<List<FailedGame>>(text) ?? [];
}
