using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Stores;

namespace ReAchieve.Infrastructure.Persistence;

/// <summary><see cref="IRefreshLogStore"/> on the database, with one data scope per call.</summary>
public sealed class RefreshLogStore(IAppDbContextFactory factory, TimeProvider time) : IRefreshLogStore
{
    public async Task<long> StartAsync(string profileId, RefreshMode mode, CancellationToken cancellationToken = default)
    {
        var row = new RefreshLog { Mode = mode, Outcome = RefreshOutcome.Running, StartedAt = time.GetUtcNow().UtcDateTime };
        await using var context = factory.CreateForProfile(profileId);
        context.RefreshLogs.Add(row);
        await context.SaveChangesAsync(cancellationToken);
        return row.Id;
    }

    public async Task FinishAsync(
        string profileId, long refreshId, RefreshLogResult result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Outcome == RefreshOutcome.Running)
        {
            throw new ArgumentException("A finished refresh cannot have the outcome running.", nameof(result));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(result.GamesChecked);
        ArgumentOutOfRangeException.ThrowIfNegative(result.GamesChanged);
        ArgumentOutOfRangeException.ThrowIfNegative(result.Events);
        ArgumentOutOfRangeException.ThrowIfNegative(result.GamesSkipped);

        await using var context = factory.CreateForProfile(profileId);
        var row = await context.RefreshLogs
            .SingleOrDefaultAsync(l => l.Id == refreshId && l.Outcome == RefreshOutcome.Running, cancellationToken)
            ?? throw new InvalidOperationException($"There is no running refresh with id {refreshId} in this profile.");

        row.Outcome = result.Outcome;
        row.FinishedAt = time.GetUtcNow().UtcDateTime;
        row.GamesChecked = result.GamesChecked;
        row.GamesChanged = result.GamesChanged;
        row.GamesFailed = result.FailedGames.Count;
        row.GamesSkipped = result.GamesSkipped;
        row.Events = result.Events;
        row.FailedGames = FailedGameList.Encode(result.FailedGames);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RefreshLog>> ListAsync(string profileId, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);
        return await context.RefreshLogs
            .AsNoTracking()
            .OrderByDescending(l => l.StartedAt)
            .ThenByDescending(l => l.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<RefreshLog?> FindLastSuccessfulHardAsync(string profileId, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);
        return await context.RefreshLogs
            .AsNoTracking()
            .Where(l => l.Mode == RefreshMode.Hard && l.Outcome == RefreshOutcome.Succeeded)
            .OrderByDescending(l => l.StartedAt)
            .ThenByDescending(l => l.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<RefreshLog?> FindLastFinishedHardAsync(string profileId, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);
        return await context.RefreshLogs
            .AsNoTracking()
            .Where(l => l.Mode == RefreshMode.Hard
                && (l.Outcome == RefreshOutcome.Succeeded
                    || l.Outcome == RefreshOutcome.Aborted
                    || l.Outcome == RefreshOutcome.Failed))
            .OrderByDescending(l => l.StartedAt)
            .ThenByDescending(l => l.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
