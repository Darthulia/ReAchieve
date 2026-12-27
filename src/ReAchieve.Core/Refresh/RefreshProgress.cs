using ReAchieve.Core.Domain;

namespace ReAchieve.Core.Refresh;

/// <summary>How a bulk refresh ended.</summary>
/// <param name="Message">A plain explanation for the owner (for example why it was aborted), or null.</param>
public sealed record RefreshResult(RefreshMode Mode, RefreshOutcome Outcome, int Done, int Total, int Failed, string? Message, int Skipped = 0);

/// <summary>An immutable view of the bulk refresh at one moment.</summary>
/// <param name="Mode">The running mode, or null when idle.</param>
/// <param name="Done">Games finished, including failed ones.</param>
/// <param name="Total">Games to check; 0 until the game list is known.</param>
/// <param name="CurrentGame">The game started most recently (several run at once), or null.</param>
/// <param name="LastResult">The result of the last finished run, or null before the first one since startup.</param>
/// <param name="Skipped">Games a soft refresh left out because their playtime had not changed.</param>
public sealed record RefreshProgress(
    bool IsRunning, RefreshMode? Mode, int Done, int Total, int Failed, string? CurrentGame, RefreshResult? LastResult, int Skipped = 0)
{
    public static RefreshProgress Idle { get; } = new(false, null, 0, 0, 0, null, null);
}
