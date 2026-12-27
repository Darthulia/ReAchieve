using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Stores;

namespace ReAchieve.Infrastructure.Persistence;

/// <summary><see cref="ILibraryQuery"/> on the database, with one data scope bound to the named profile per call.</summary>
public sealed class LibraryQuery(IAppDbContextFactory factory) : ILibraryQuery
{
    public async Task<LibraryOverview?> FindOverviewAsync(string profileId, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);

        // The profile list is not filtered, so the id is named here.
        var profile = await context.Profiles.AsNoTracking()
            .SingleOrDefaultAsync(p => p.ProfileId == profileId, cancellationToken);
        if (profile is null)
        {
            return null;
        }

        var gameCount = await context.Games.CountAsync(cancellationToken);
        // CompletionRule.IsCompleted, as a database query.
        var completed = await context.Games.CountAsync(
            g => g.TotalAchievements > 0 && g.UnlockedAchievements == g.TotalAchievements, cancellationToken);
        var unlocked = await context.Games.SumAsync(g => g.UnlockedAchievements, cancellationToken);
        var total = await context.Games.SumAsync(g => g.TotalAchievements, cancellationToken);
        var lost = await context.Games.AsNoTracking()
            .Where(g => g.LostCompletionSince != null)
            .ToListAsync(cancellationToken);
        var recent = await context.Games.AsNoTracking()
            .Where(g => g.RecentPlaytimeMinutes > 0)
            .ToListAsync(cancellationToken);
        // Ordered here: the database cannot ignore whitespace in names the way GameNames does.
        return new LibraryOverview(
            profile,
            gameCount,
            completed,
            unlocked,
            total,
            [.. lost.OrderByDescending(g => g.LostCompletionSince).ThenBy(g => g.Name, GameNames.Order)],
            [.. recent.OrderByDescending(g => g.RecentPlaytimeMinutes).ThenBy(g => g.Name, GameNames.Order)]);
    }

    public async Task<IReadOnlyList<Game>> ListGamesAsync(
        string profileId, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);
        return await context.Games.AsNoTracking().ToListAsync(cancellationToken);
    }

    public async Task<GameDetails?> FindGameAsync(
        string profileId, int appId, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);
        var game = await context.Games.AsNoTracking()
            .Include(g => g.Achievements)
            .SingleOrDefaultAsync(g => g.AppId == appId, cancellationToken);
        if (game is null)
        {
            return null;
        }

        // Newest by insertion (Id), as in GameStore: a clock set back must not reorder snapshots.
        var completed = await context.GameSnapshots.AsNoTracking()
            .Where(s => s.AppId == appId && s.Completed)
            .OrderByDescending(s => s.Id)
            .FirstOrDefaultAsync(cancellationToken);
        var history = await context.GameSnapshots.AsNoTracking()
            .Where(s => s.AppId == appId)
            .OrderBy(s => s.Id)
            .ToListAsync(cancellationToken);
        return new GameDetails(game, completed, history);
    }
}
