using System.Collections.Concurrent;
using ReAchieve.Core.Achievements;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Notifications;
using ReAchieve.Core.Steam;
using ReAchieve.Core.Stores;

namespace ReAchieve.Core.Detection;

/// <summary>
/// Detects and saves one game's fetch for one profile (SPEC 5.5, 5.6, D6, D7): reads the stored state, runs
/// <see cref="EventDetector"/>, and saves the new state, the snapshot (only on change) and the messages in one
/// transaction. An unknown outcome (missing, failed or untrusted fetch) saves nothing. The refresh engine calls this
/// per game; it does not decide which games to fetch.
/// </summary>
public sealed class GameDetectionService(
    IGameStore store, TimeProvider time, Func<ISteamApiClient>? steamClient = null)
{
    // One gate per (profile, game), so read-detect-save of the same game never overlaps in this process (a second
    // apply reads the first one's saved state). Gates are kept for the app's lifetime: a few thousand at most.
    private readonly ConcurrentDictionary<(string ProfileId, int AppId), SemaphoreSlim> _gates = new();

    /// <summary>Holds the game's gate until disposed: no fetch of it is applied meanwhile.</summary>
    public async Task<IDisposable> LockGameAsync(
        string profileId, int appId, CancellationToken cancellationToken = default)
    {
        var gate = _gates.GetOrAdd((profileId, appId), _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        return new Release(gate);
    }

    /// <summary>
    /// Applies one fetch. Calls for the same profile and game run one at a time (in this service instance; it is a
    /// singleton), so concurrent applies cannot duplicate a snapshot or a message.
    /// </summary>
    /// <returns>The detection outcome, also when nothing was saved.</returns>
    public async Task<DetectionOutcome> ApplyAsync(
        string profileId,
        int appId,
        string gameName,
        AchievementsResult? fetched,
        IReadOnlyDictionary<string, double>? globalPercents = null,
        CancellationToken cancellationToken = default)
    {
        using var gate = await LockGameAsync(profileId, appId, cancellationToken);
        var stored = await store.FindAsync(profileId, appId, cancellationToken);
        var outcome = EventDetector.Detect(appId, gameName, stored, fetched, globalPercents);

        // Only a message about added achievements names their percentages (SPEC 5.5); detection does not need them.
        if (globalPercents is null && outcome.Events.Any(e =>
                e is DetectionEvent.NewAchievements or DetectionEvent.NoAchievementGameGainedAchievements))
        {
            globalPercents = await FetchPercentsAsync(appId, cancellationToken);
            outcome = EventDetector.Detect(appId, gameName, stored, fetched, globalPercents);
        }

        var result = BuildResult(appId, gameName, stored, fetched, outcome, time.GetUtcNow().UtcDateTime, globalPercents);
        if (result is not null)
        {
            await store.SaveAsync(profileId, result, cancellationToken);
        }

        return outcome;
    }

    private async Task<IReadOnlyDictionary<string, double>?> FetchPercentsAsync(
        int appId, CancellationToken cancellationToken)
    {
        if (steamClient is null)
        {
            return null;
        }

        try
        {
            return await steamClient().GetGlobalAchievementPercentagesAsync(appId, cancellationToken)
                is SteamResult<IReadOnlyList<GlobalAchievementPercentage>>.Success success
                ? GlobalPercents.ByName(success.Value)
                : null;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private sealed class Release(SemaphoreSlim gate) : IDisposable
    {
        public void Dispose() => gate.Release();
    }

    /// <summary>
    /// The state to save for an outcome, or null when the outcome is unknown (nothing is saved). Pure.
    /// <para>
    /// The lost-completion marker follows the events, not the snapshot (M2-23): set on
    /// <see cref="DetectionEvent.LostCompletion"/> (an existing time is kept), cleared on
    /// <see cref="DetectionEvent.CompletionRegained"/>, else unchanged. Playtime and last played are kept from the
    /// stored game; they come from the owned-games list, not from this fetch.
    /// </para>
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="nowUtc"/> is not of kind UTC.</exception>
    public static GameDetectionResult? BuildResult(
        int appId,
        string gameName,
        StoredGame? stored,
        AchievementsResult? fetched,
        DetectionOutcome outcome,
        DateTime nowUtc,
        IReadOnlyDictionary<string, double>? globalPercents = null)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        if (nowUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("The time must be UTC.", nameof(nowUtc));
        }

        IReadOnlyList<PlayerAchievement> items;
        switch (fetched)
        {
            case AchievementsResult.Achievements achievements when !outcome.IsUnknown && outcome.Diff is not null:
                items = achievements.Items;
                break;
            case AchievementsResult.NoAchievements when !outcome.IsUnknown && outcome.Diff is not null:
                items = [];
                break;
            default:
                return null;
        }

        var diff = outcome.Diff;
        var previous = stored?.Game;
        var marker = previous?.LostCompletionSince;
        var byHand = marker is not null && previous!.LostCompletionByHand;
        if (outcome.Events.Any(e => e is DetectionEvent.LostCompletion))
        {
            marker ??= nowUtc;
        }
        else if (outcome.Events.Any(e => e is DetectionEvent.CompletionRegained))
        {
            // A manual mark is cleared the same way as a detected one.
            marker = null;
            byHand = false;
        }

        var cached = new Dictionary<string, GameAchievement>(StringComparer.Ordinal);
        foreach (var row in previous?.Achievements ?? [])
        {
            cached[row.ApiName] = row;
        }

        var game = new Game
        {
            AppId = appId,
            Name = !string.IsNullOrWhiteSpace(gameName) ? gameName : previous?.Name ?? string.Empty,
            PlaytimeMinutes = previous?.PlaytimeMinutes ?? 0,
            LastPlayedAt = previous?.LastPlayedAt,
            HasAchievements = items.Count > 0,
            TotalAchievements = diff.Total,
            UnlockedAchievements = diff.Unlocked,
            LostCompletionSince = marker,
            LostCompletionByHand = byHand,
            LastCheckedAt = nowUtc,
            Achievements = [.. items.Select(item => ToRow(appId, item, cached.GetValueOrDefault(item.ApiName), globalPercents))],
        };

        return new GameDetectionResult(
            game,
            diff.ToSnapshot(appId, nowUtc),
            outcome.Events,
            NotificationFactory.FromEvents(outcome.Events, nowUtc));
    }

    private static GameAchievement ToRow(
        int appId, PlayerAchievement item, GameAchievement? cached, IReadOnlyDictionary<string, double>? globalPercents) =>
        new()
        {
            AppId = appId,
            ApiName = item.ApiName,
            Unlocked = item.Unlocked,
            UnlockedAt = item.Unlocked ? item.UnlockTimeUtc?.UtcDateTime : null,
            DisplayName = item.Name ?? cached?.DisplayName,
            Description = item.Description ?? cached?.Description,
            Hidden = cached?.Hidden ?? false,
            IconUrl = cached?.IconUrl,
            IconGrayUrl = cached?.IconGrayUrl,
            GlobalPercent = globalPercents is not null && globalPercents.TryGetValue(item.ApiName, out var percent)
                ? percent
                : cached?.GlobalPercent,
        };
}
