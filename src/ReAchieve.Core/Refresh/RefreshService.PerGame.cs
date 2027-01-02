using ReAchieve.Core.Detection;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Steam;

namespace ReAchieve.Core.Refresh;

// The per-game refresh (SPEC 5.3 mode 3), with the refusal rules of SPEC 5.4.
public sealed partial class RefreshService
{
    private const string UnlistedReason = "Steam no longer lists this game for the profile.";

    public async Task<RefreshSummary> RunGameAsync(
        string profileId, int appId, CancellationToken cancellationToken = default)
    {
        ProfileIds.EnsureValid(profileId, nameof(profileId));
        const RefreshMode mode = RefreshMode.PerGame;

        var start = coordinator.TryStartGame(profileId, appId);
        if (!start.Started)
        {
            return NotStarted(start.RefusalMessage!);
        }

        using var lease = start.Lease;
        var tally = new Tally();
        long? logId = null;

        try
        {
            var stored = await games.FindAsync(profileId, appId, cancellationToken);
            if (stored is null)
            {
                return NotStarted("This game is not saved yet. Run a hard refresh first.");
            }

            var game = new FailedGame(
                appId,
                string.IsNullOrWhiteSpace(stored.Game.Name)
                    ? FormattableString.Invariant($"App {appId}")
                    : stored.Game.Name);

            var settings = await settingsStore.LoadAsync(cancellationToken);
            requestSettings.Apply(settings);
            logId = await refreshLog.StartAsync(profileId, mode, cancellationToken);

            var client = steamClient();

            // Read first (#114): what Steam answers for a game it no longer lists is not trusted (D6). A refused or
            // private list throws here, and so does any other failure to read it.
            var listed = await client.GetOwnedGamesAsync(profileId, cancellationToken);
            ReportOwnedGames(listed);
            if (!ownedGamesRules.Apply(listed).Any(g => g.AppId == appId))
            {
                tally.AddFetched(game, new AchievementsResult.Failed(UnlistedReason));
                diagnostics.GameFailed(appId, UnlistedReason);
                return await FailAsync(
                    profileId, mode, logId, null, tally, RefreshFailureText.GameNotListed(game.Name), appId);
            }

            var fetched = await FetchGameAsync(client, profileId, appId, cancellationToken);
            tally.AddFetched(game, fetched);
            if (IsFailure(fetched))
            {
                diagnostics.GameFailed(appId, FailureReason(fetched));
            }

            if (fetched is AchievementsResult.AuthorizationFailed)
            {
                // The list has just answered, so neither the key nor the profile as a whole is at fault (#85).
                return await FailAsync(
                    profileId, mode, logId, null, tally, RefreshFailureText.GameRefused(game.Name), appId);
            }

            if (fetched is AchievementsResult.Failed failed)
            {
                return await FailAsync(
                    profileId, mode, logId, null, tally, RefreshFailureText.GameFailed(game.Name, failed.Reason), appId);
            }

            // The last chance to cancel.
            cancellationToken.ThrowIfCancellationRequested();

            DetectionOutcome outcome;
            try
            {
                outcome = await detection.ApplyAsync(
                    profileId, appId, stored.Game.Name, fetched, cancellationToken: CancellationToken.None);
            }
            catch (Exception error)
            {
                diagnostics.GameError(appId, error);
                tally.AddSaved(game, null);
                return await FailAsync(
                    profileId, mode, logId, null, tally, RefreshFailureText.GameNotSaved(game.Name), appId);
            }

            tally.AddSaved(game, outcome);
            if (outcome.IsUnknown)
            {
                diagnostics.GameFailed(appId, outcome.UnknownReason!);
                return await FailAsync(
                    profileId,
                    mode,
                    logId,
                    null,
                    tally,
                    RefreshFailureText.GameFailed(game.Name, outcome.UnknownReason!),
                    appId);
            }

            var summary = tally.ToSummary(RefreshOutcome.Succeeded, null);
            await FinishLogAsync(profileId, logId.Value, summary);
            return summary;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await StopAsync(
                profileId, mode, logId, null, tally.ToSummary(RefreshOutcome.Cancelled, CancelledMessage));
            throw;
        }
        catch (Exception error)
        {
            return await StopOnErrorAsync(profileId, mode, logId, null, tally, error, appId);
        }
    }

    private static RefreshSummary NotStarted(string message) =>
        new(false, RefreshOutcome.Aborted, message, 0, 0, 0, []);
}
