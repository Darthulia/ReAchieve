using ReAchieve.Core.Domain;
using ReAchieve.Core.Refresh;

namespace ReAchieve.Core.Stores;

/// <summary>
/// The refresh log of one profile (SPEC 5.5, 5.7 page 7): one row per refresh, never deleted. Every call names its
/// profile (a SteamID64).
/// </summary>
public interface IRefreshLogStore
{
    /// <summary>Adds a running row, stamped with the current time, and returns its id.</summary>
    Task<long> StartAsync(string profileId, RefreshMode mode, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ends a running row with its outcome and counts, stamped with the current time. After a cancellation, pass a
    /// token that is not cancelled, or the row stays running.
    /// </summary>
    /// <exception cref="ArgumentException">The outcome is running.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A count is negative.</exception>
    /// <exception cref="InvalidOperationException">The profile has no running row with this id.</exception>
    Task FinishAsync(string profileId, long refreshId, RefreshLogResult result, CancellationToken cancellationToken = default);

    /// <summary>All rows, newest first (the Refresh history page).</summary>
    Task<IReadOnlyList<RefreshLog>> ListAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The latest hard refresh that succeeded, or null: the "last successful hard refresh" of the daily job and the
    /// "last full check" of the UI. Soft, per-game, running, aborted and failed rows do not count.
    /// </summary>
    Task<RefreshLog?> FindLastSuccessfulHardAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The latest hard refresh that ran to a result (succeeded, aborted or failed), or null. Running and cancelled rows
    /// do not count. The daily job cools down after a failure found here.
    /// </summary>
    Task<RefreshLog?> FindLastFinishedHardAsync(string profileId, CancellationToken cancellationToken = default);
}
