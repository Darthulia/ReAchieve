using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Steam;
using ReAchieve.Core.Stores;

namespace ReAchieve.Infrastructure.Persistence;

/// <summary><see cref="IAchievementDataStore"/> on the database, with one data scope bound to the named profile per call.</summary>
public sealed class AchievementDataStore(IAppDbContextFactory factory) : IAchievementDataStore
{
    public async Task<IReadOnlyList<GameCacheState>> ListCacheStatesAsync(
        string profileId, IReadOnlyCollection<int> appIds, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);
        return await context.Games.AsNoTracking()
            .Where(g => appIds.Contains(g.AppId))
            .Select(g => new GameCacheState(
                g.AppId, g.TotalAchievements, g.SchemaAchievementCount, g.GlobalPercentsFetchedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task SaveSchemaAsync(
        string profileId, int appId, GameSchema schema, int achievementCount,
        CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);
        var game = await context.Games.Include(g => g.Achievements)
            .SingleOrDefaultAsync(g => g.AppId == appId, cancellationToken);
        if (game is null)
        {
            return;
        }

        var definitions = schema.Achievements.DistinctBy(a => a.ApiName)
            .ToDictionary(a => a.ApiName, StringComparer.Ordinal);
        foreach (var row in game.Achievements)
        {
            if (!definitions.TryGetValue(row.ApiName, out var definition))
            {
                continue;
            }

            row.DisplayName = string.IsNullOrWhiteSpace(definition.DisplayName) ? row.DisplayName : definition.DisplayName;
            row.Description = string.IsNullOrWhiteSpace(definition.Description) ? row.Description : definition.Description;
            row.Hidden = definition.Hidden;
            row.IconUrl = definition.IconUrl;
            row.IconGrayUrl = definition.IconGrayUrl;
        }

        game.SchemaAchievementCount = achievementCount;
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task SaveGlobalPercentsAsync(
        string profileId, int appId, IReadOnlyDictionary<string, double> percents, DateTime fetchedAtUtc,
        CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);
        var game = await context.Games.Include(g => g.Achievements)
            .SingleOrDefaultAsync(g => g.AppId == appId, cancellationToken);
        if (game is null)
        {
            return;
        }

        foreach (var row in game.Achievements)
        {
            if (percents.TryGetValue(row.ApiName, out var percent))
            {
                row.GlobalPercent = percent;
            }
        }

        game.GlobalPercentsFetchedAt = fetchedAtUtc;
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<UnlockedAchievement>> ListUnlockedAsync(
        string profileId, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateForProfile(profileId);
        return await context.GameAchievements.AsNoTracking()
            .Where(a => a.Unlocked)
            .Join(
                context.Games,
                a => a.AppId,
                g => g.AppId,
                (a, g) => new UnlockedAchievement(
                    a.AppId, g.Name, a.ApiName, a.DisplayName, a.GlobalPercent, a.UnlockedAt, a.IconUrl, a.Description))
            .ToListAsync(cancellationToken);
    }
}
