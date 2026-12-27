namespace ReAchieve.Core.Detection;

/// <summary>
/// What <see cref="EventDetector"/> found for one game in one refresh.
/// </summary>
/// <param name="Diff">
/// The comparison with the stored state, or null when the fetch failed, the game was missing, or the data was
/// invalid. When not null and not <see cref="SnapshotDiff.IsUnknown"/>, <see cref="SnapshotDiff.ToSnapshot"/> gives
/// the snapshot to write (SPEC D7).
/// </param>
/// <param name="Events">
/// The events, in this order: lost completion or completion regained, then new achievements or no-achievement game
/// gained achievements, then achievements removed. Always empty when <see cref="IsUnknown"/>.
/// </param>
/// <param name="UnknownReason">A fixed text (no names, ids or keys) for the refresh result when unknown; else null.</param>
public sealed record DetectionOutcome(SnapshotDiff? Diff, IReadOnlyList<DetectionEvent> Events, string? UnknownReason)
{
    /// <summary>
    /// True when the game is "unknown" for this refresh (SPEC D6): nothing is to be saved for it and no event is
    /// reported.
    /// </summary>
    public bool IsUnknown => UnknownReason is not null;

    internal static DetectionOutcome Unknown(SnapshotDiff? diff, string reason) => new(diff, [], reason);
}
