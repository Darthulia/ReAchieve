using ReAchieve.Core.Detection;
using ReAchieve.Core.Settings;
using ReAchieve.Core.Steam;
using ReAchieve.Core.Stores;

namespace ReAchieve.Core.Achievements;

/// <summary><see cref="IAchievementData"/>. No part of a refresh calls it.</summary>
public sealed class AchievementDataService(
    Func<ISteamApiClient> steamClient,
    IAchievementDataStore store,
    GameDetectionService detection,
    ISettingsStore settingsStore,
    ISteamRequestSettings requestSettings,
    TimeProvider time) : IAchievementData
{
    public static readonly TimeSpan GlobalPercentLifetime = TimeSpan.FromDays(7);

    public async Task<bool> EnsureSchemaAsync(
        string profileId, int appId, CancellationToken cancellationToken = default)
    {
        var state = (await store.ListCacheStatesAsync(profileId, [appId], cancellationToken)).SingleOrDefault();
        if (state is null || state.TotalAchievements == 0 || state.SchemaAchievementCount == state.TotalAchievements)
        {
            return false;
        }

        requestSettings.Apply(await settingsStore.LoadAsync(cancellationToken));
        if (await steamClient().GetSchemaForGameAsync(appId, cancellationToken)
            is not SteamResult<GameSchema>.Success schema)
        {
            return false;
        }

        // The game's gate, so that a refresh never saves over this with what it read before.
        using var gate = await detection.LockGameAsync(profileId, appId, cancellationToken);
        await store.SaveSchemaAsync(profileId, appId, schema.Value, state.TotalAchievements, cancellationToken);
        return true;
    }

    public async Task<int> EnsureGlobalPercentsAsync(
        string profileId,
        IReadOnlyCollection<int> appIds,
        IProgress<(int Done, int Total)>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var stale = (await store.ListCacheStatesAsync(profileId, appIds, cancellationToken))
            .Where(s => s.TotalAchievements > 0
                && (s.GlobalPercentsFetchedAt is not { } at || now - at >= GlobalPercentLifetime))
            .ToList();
        if (stale.Count == 0)
        {
            return 0;
        }

        var settings = await settingsStore.LoadAsync(cancellationToken);
        requestSettings.Apply(settings);
        var client = steamClient();
        var done = 0;
        var saved = 0;
        var parallel = new ParallelOptions
        {
            MaxDegreeOfParallelism = settings.Concurrency,
            CancellationToken = cancellationToken,
        };
        await Parallel.ForEachAsync(stale, parallel, async (game, token) =>
        {
            var result = await client.GetGlobalAchievementPercentagesAsync(game.AppId, token);

            // "Not found" is an answer too: it is not asked again for a week.
            IReadOnlyList<GlobalAchievementPercentage>? percentages = result switch
            {
                SteamResult<IReadOnlyList<GlobalAchievementPercentage>>.Success success => success.Value,
                SteamResult<IReadOnlyList<GlobalAchievementPercentage>>.NotFound => [],
                _ => null,
            };
            if (percentages is not null)
            {
                using var gate = await detection.LockGameAsync(profileId, game.AppId, token);
                await store.SaveGlobalPercentsAsync(
                    profileId, game.AppId, GlobalPercents.ByName(percentages), now, token);
                Interlocked.Increment(ref saved);
            }

            progress?.Report((Interlocked.Increment(ref done), stale.Count));
        });
        return saved;
    }
}
