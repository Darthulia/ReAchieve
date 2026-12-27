using ReAchieve.Core.Domain;

namespace ReAchieve.Core.Detection;

/// <summary>
/// The result of comparing one freshly fetched game with its last snapshot and stored achievements
/// (<see cref="SnapshotComparer"/>). All name lists are sorted ordinally. <see cref="Total"/>, <see cref="Unlocked"/>,
/// <see cref="Completed"/> and <see cref="ApiNames"/> describe the fetched state (the last snapshot's state when
/// <see cref="IsUnknown"/>).
/// </summary>
public sealed record SnapshotDiff
{
    /// <summary>True when there was no earlier snapshot: the fetch is the baseline, and every list is empty.</summary>
    public required bool IsBaseline { get; init; }

    /// <summary>
    /// True when the last snapshot had achievements and the fetch has none. The game is "unknown" for this refresh
    /// (SPEC D6): every list is empty, no snapshot is written, and the counts and names are those of the last
    /// snapshot, so the next fetch is still compared with the last non-empty set (M2-19).
    /// </summary>
    public bool IsUnknown { get; init; }

    /// <summary>API names in the fetch that the last snapshot did not have.</summary>
    public required IReadOnlyList<string> Added { get; init; }

    /// <summary>API names the last snapshot had that the fetch does not have.</summary>
    public required IReadOnlyList<string> Removed { get; init; }

    /// <summary>Names present before and now, locked in the stored achievements and unlocked in the fetch.</summary>
    public required IReadOnlyList<string> NewlyUnlocked { get; init; }

    /// <summary>Names present before and now, unlocked in the stored achievements and locked in the fetch.</summary>
    public required IReadOnlyList<string> NewlyLocked { get; init; }

    public required int Total { get; init; }

    public required int Unlocked { get; init; }

    public required bool Completed { get; init; }

    /// <summary>The fetched API-name set in the <see cref="ApiNameSet"/> format.</summary>
    public required string ApiNames { get; init; }

    /// <summary>
    /// True when a snapshot must be written (SPEC D7): on the baseline, or when the total, the unlocked count or
    /// the API-name set differs from the last snapshot.
    /// </summary>
    public required bool SnapshotRequired { get; init; }

    /// <summary>True when any name list is non-empty.</summary>
    public bool HasChanges => Added.Count > 0 || Removed.Count > 0 || NewlyUnlocked.Count > 0 || NewlyLocked.Count > 0;

    /// <summary>
    /// The snapshot to write, or null when <see cref="SnapshotRequired"/> is false. <c>ProfileId</c> is left empty:
    /// the data context stamps it with its own profile.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="takenAtUtc"/> is not of kind UTC.</exception>
    public GameSnapshot? ToSnapshot(int appId, DateTime takenAtUtc)
    {
        if (takenAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("The snapshot time must be UTC.", nameof(takenAtUtc));
        }

        if (!SnapshotRequired)
        {
            return null;
        }

        return new GameSnapshot
        {
            AppId = appId,
            TakenAt = takenAtUtc,
            Total = Total,
            Unlocked = Unlocked,
            Completed = Completed,
            ApiNames = ApiNames,
        };
    }
}
