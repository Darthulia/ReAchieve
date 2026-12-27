using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Steam;
using ReAchieve.Core.Stores;

namespace ReAchieve.Infrastructure.Persistence;

/// <summary>
/// <see cref="IGameStore"/> on the database. Every call opens a data scope for the named profile, so it reads and
/// writes only that profile's rows. A save is one <c>SaveChanges</c>, so one transaction: the game state, its
/// achievements, the snapshot and the messages are saved together or not at all.
/// </summary>
public sealed class GameStore(IAppDbContextFactory factory, TimeProvider time) : IGameStore
{
    public async Task<StoredGame?> FindAsync(string profileId, int appId, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);
        var game = await context.Games.AsNoTracking()
            .Include(g => g.Achievements)
            .SingleOrDefaultAsync(g => g.AppId == appId, cancellationToken);
        if (game is null)
        {
            return null;
        }

        var snapshots = context.GameSnapshots.AsNoTracking().Where(s => s.AppId == appId);
        // Newest by insertion (Id), not by TakenAt: a clock set back must not make an older snapshot the latest.
        var latest = await snapshots.OrderByDescending(s => s.Id)
            .FirstOrDefaultAsync(cancellationToken);
        var everCompleted = await snapshots.AnyAsync(s => s.Completed, cancellationToken);
        return new StoredGame(game, latest, everCompleted);
    }

    public async Task<IReadOnlyCollection<int>> ListAppIdsAsync(
        string profileId, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);
        return await context.Games.Select(g => g.AppId).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<IncompleteGame>> ListIncompleteGamesAsync(
        string profileId, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);
        return await context.Games
            .Where(g => g.HasAchievements == true && g.UnlockedAchievements < g.TotalAchievements)
            .Select(g => new IncompleteGame(g.AppId, g.PlaytimeAtFetchMinutes))
            .ToListAsync(cancellationToken);
    }

    public async Task UpdatePlaytimeAtFetchAsync(
        string profileId, IReadOnlyCollection<OwnedGame> fetched, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fetched);
        var byAppId = fetched.DistinctBy(g => g.AppId).ToDictionary(g => g.AppId);

        await using var context = factory.CreateForProfile(profileId);
        foreach (var game in await context.Games.ToListAsync(cancellationToken))
        {
            if (byAppId.TryGetValue(game.AppId, out var listed))
            {
                game.PlaytimeAtFetchMinutes = (int)Math.Min(listed.Playtime.TotalMinutes, int.MaxValue);
            }
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<int>> ListCheckedSinceAsync(
        string profileId, DateTime sinceUtc, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);
        return await context.Games
            .Where(g => g.LastCheckedAt >= sinceUtc)
            .Select(g => g.AppId)
            .ToListAsync(cancellationToken);
    }

    public async Task SaveAsync(string profileId, GameDetectionResult result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);
        var source = result.Game;

        await using var context = factory.CreateForProfile(profileId);
        var game = await context.Games
            .Include(g => g.Achievements)
            .SingleOrDefaultAsync(g => g.AppId == source.AppId, cancellationToken);
        if (game is null)
        {
            // Playtime and last played belong to the owned-games update (M3); they are written only for a new row.
            game = new Game
            {
                ProfileId = profileId,
                AppId = source.AppId,
                PlaytimeMinutes = source.PlaytimeMinutes,
                LastPlayedAt = source.LastPlayedAt,
            };
            context.Games.Add(game);
        }

        game.Name = source.Name;
        game.HasAchievements = source.HasAchievements;
        game.TotalAchievements = source.TotalAchievements;
        game.UnlockedAchievements = source.UnlockedAchievements;
        game.LostCompletionSince = source.LostCompletionSince;
        game.LostCompletionByHand = source.LostCompletionByHand;
        game.LastCheckedAt = source.LastCheckedAt;
        SyncAchievements(context, game, source.Achievements);

        if (result.NewSnapshot is not null)
        {
            result.NewSnapshot.AppId = source.AppId;
            context.GameSnapshots.Add(result.NewSnapshot);
        }

        context.Notifications.AddRange(result.Notifications);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task SetLostCompletionAsync(
        string profileId, int appId, DateTime? sinceUtc, bool byHand, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);
        if (await context.Games.SingleOrDefaultAsync(g => g.AppId == appId, cancellationToken) is { } game)
        {
            game.LostCompletionSince = sinceUtc;
            game.LostCompletionByHand = byHand;
            await context.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task SetIgnoredInNextToGetAsync(
        string profileId, int appId, bool ignored, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);
        if (await context.Games.SingleOrDefaultAsync(g => g.AppId == appId, cancellationToken) is { } game)
        {
            game.IgnoredInNextToGet = ignored;
            await context.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task UpdatePlayAsync(
        string profileId, IReadOnlyCollection<OwnedGame> owned, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(owned);
        var byAppId = owned.DistinctBy(g => g.AppId).ToDictionary(g => g.AppId);

        await using var context = factory.CreateForProfile(profileId);
        foreach (var game in await context.Games.ToListAsync(cancellationToken))
        {
            if (byAppId.TryGetValue(game.AppId, out var listed))
            {
                game.PlaytimeMinutes = (int)Math.Min(listed.Playtime.TotalMinutes, int.MaxValue);
                game.LastPlayedAt = listed.LastPlayed?.UtcDateTime ?? game.LastPlayedAt;
            }
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateRecentPlaytimeAsync(
        string profileId, IReadOnlyCollection<OwnedGame> owned, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(owned);
        var byAppId = owned.DistinctBy(g => g.AppId).ToDictionary(g => g.AppId, g => g.RecentPlaytime);
        var now = time.GetUtcNow().UtcDateTime;

        await using var context = factory.CreateForProfile(profileId);
        foreach (var game in await context.Games.ToListAsync(cancellationToken))
        {
            var minutes = (int)Math.Min(byAppId.GetValueOrDefault(game.AppId).TotalMinutes, int.MaxValue);
            game.RecentPlaytimeMinutes = minutes;
            game.RecentPlaytimeReadAt = minutes > 0 ? now : null;
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    private static void SyncAchievements(AppDbContext context, Game game, IEnumerable<GameAchievement> fetched)
    {
        var existing = game.Achievements.ToDictionary(a => a.ApiName, StringComparer.Ordinal);
        foreach (var source in fetched)
        {
            if (existing.Remove(source.ApiName, out var row))
            {
                row.Unlocked = source.Unlocked;
                row.UnlockedAt = source.UnlockedAt;
                row.DisplayName = source.DisplayName;
                row.Description = source.Description;
                row.Hidden = source.Hidden;
                row.IconUrl = source.IconUrl;
                row.IconGrayUrl = source.IconGrayUrl;
                row.GlobalPercent = source.GlobalPercent;
            }
            else
            {
                // It has no icon yet, so the schema is fetched again (SPEC 5.2).
                game.SchemaAchievementCount = null;
                context.GameAchievements.Add(new GameAchievement
                {
                    AppId = game.AppId,
                    ApiName = source.ApiName,
                    Unlocked = source.Unlocked,
                    UnlockedAt = source.UnlockedAt,
                    DisplayName = source.DisplayName,
                    Description = source.Description,
                    Hidden = source.Hidden,
                    IconUrl = source.IconUrl,
                    IconGrayUrl = source.IconGrayUrl,
                    GlobalPercent = source.GlobalPercent,
                });
            }
        }

        // Current state lists only what Steam lists now; the removal is recorded by the snapshot and its message.
        foreach (var removed in existing.Values)
        {
            context.GameAchievements.Remove(removed);
        }
    }
}
