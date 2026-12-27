namespace ReAchieve.Core.Domain;

/// <summary>One row per refresh (SPEC 5.5, 5.3).</summary>
public class RefreshLog : IProfileOwned
{
    public long Id { get; set; }

    public string ProfileId { get; set; } = string.Empty;

    public RefreshMode Mode { get; set; }

    public RefreshOutcome Outcome { get; set; }

    /// <summary>Start time (UTC).</summary>
    public DateTime StartedAt { get; set; }

    /// <summary>End time (UTC), null while running.</summary>
    public DateTime? FinishedAt { get; set; }

    public int GamesChecked { get; set; }

    public int GamesChanged { get; set; }

    public int GamesFailed { get; set; }

    /// <summary>Games a soft refresh left out because their playtime had not changed.</summary>
    public int GamesSkipped { get; set; }

    public int Events { get; set; }

    /// <summary>The games that failed in this refresh, as written by <c>FailedGameList</c>; null when none did.</summary>
    public string? FailedGames { get; set; }
}
