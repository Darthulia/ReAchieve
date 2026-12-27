using ReAchieve.Core.Domain;
using ReAchieve.Core.Stores;

namespace ReAchieve.Core.Detection;

/// <summary>
/// Marks a game as lost completion by hand, for example for a loss that happened before the app first saw it, and
/// removes such a mark again (SPEC 5.5). A manual mark shows and counts like a detected one and is cleared the same
/// way, when 100% is reached. No message is created and no added achievements are claimed.
/// </summary>
public sealed class ManualLostCompletionService(IGameStore store, GameDetectionService detection, TimeProvider time)
{
    /// <summary>Only a game with achievements, not at 100% and not marked yet, can be marked.</summary>
    public static bool CanMark(Game game)
    {
        ArgumentNullException.ThrowIfNull(game);
        return game.HasAchievements == true
            && game.TotalAchievements > 0
            && game.UnlockedAchievements < game.TotalAchievements
            && game.LostCompletionSince is null;
    }

    /// <summary>Only a mark set by hand can be removed by hand; a detected one stays until 100% is regained.</summary>
    public static bool CanUnmark(Game game)
    {
        ArgumentNullException.ThrowIfNull(game);
        return game.LostCompletionSince is not null && game.LostCompletionByHand;
    }

    /// <summary>Marks the profile's game now. Returns false, changing nothing, when it cannot be marked.</summary>
    public async Task<bool> MarkAsync(string profileId, int appId, CancellationToken cancellationToken = default)
    {
        // The game's gate, so a refresh saving this game meanwhile reads the mark and keeps it.
        using var gate = await detection.LockGameAsync(profileId, appId, cancellationToken);
        if (await store.FindAsync(profileId, appId, cancellationToken) is not { } stored || !CanMark(stored.Game))
        {
            return false;
        }

        await store.SetLostCompletionAsync(
            profileId, appId, time.GetUtcNow().UtcDateTime, byHand: true, cancellationToken);
        return true;
    }

    /// <summary>Removes a mark set by hand. Returns false, changing nothing, when there is none.</summary>
    public async Task<bool> UnmarkAsync(string profileId, int appId, CancellationToken cancellationToken = default)
    {
        using var gate = await detection.LockGameAsync(profileId, appId, cancellationToken);
        if (await store.FindAsync(profileId, appId, cancellationToken) is not { } stored || !CanUnmark(stored.Game))
        {
            return false;
        }

        await store.SetLostCompletionAsync(profileId, appId, null, byHand: false, cancellationToken);
        return true;
    }
}
