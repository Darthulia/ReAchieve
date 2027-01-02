using System.Collections.Concurrent;
using System.Numerics;
using ReAchieve.Core.Detection;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Notifications;
using ReAchieve.Core.OwnedGames;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Steam;
using ReAchieve.Core.Stores;

namespace ReAchieve.Core.Refresh;

/// <summary>
/// The refresh engine (SPEC 5.3, 5.4). Holds no state between runs. <paramref name="steamClient"/> is called once per
/// run, so a long-lived service never keeps one HTTP client.
/// <para>
/// A run has two phases. First every game is fetched (in parallel, up to the concurrency setting) and held in memory.
/// Only when no abort rule applies are the results saved, one game at a time. A refusal from Steam (401, 403, private
/// profile), a list that fails the sanity check, a cancellation or a run in which every game failed therefore changes
/// no saved data. Saving cannot be cancelled.
/// </para>
/// <para>
/// A 401 or 403 for one game does not by itself say that the key or the profile is at fault (#85), so the owned list is
/// asked for again. If that fails, the run stops on that error; if it works, only that game is unknown, unless no game's
/// achievements could be read at all.
/// </para>
/// <para>
/// An error fetching or saving one game leaves that game "unknown" (D6). A game that is stored but no longer listed by
/// Steam is left as it is.
/// </para>
/// <para>
/// A soft refresh is the same run over the incomplete games only. The per-game refresh is in its own file.
/// </para>
/// </summary>
public sealed partial class RefreshService(
    Func<ISteamApiClient> steamClient,
    OwnedGamesRules ownedGamesRules,
    IGameStore games,
    GameDetectionService detection,
    ISettingsStore settingsStore,
    ISteamRequestSettings requestSettings,
    IRefreshLogStore refreshLog,
    NotificationService notifications,
    RefreshCoordinator coordinator,
    RefreshProgressService progress,
    IRefreshDiagnostics diagnostics) : IRefreshService
{
    public const string NothingToRetry = "No failed game is left to retry.";

    private const string CancelledMessage = "The refresh was cancelled.";

    public Task<RefreshSummary> RunHardAsync(string profileId, CancellationToken cancellationToken = default) =>
        RunBulkAsync(profileId, RefreshMode.Hard, false, cancellationToken);

    public Task<RefreshSummary> RunDailyAsync(
        string profileId, bool failureAlreadyReported, CancellationToken cancellationToken = default) =>
        RunBulkAsync(profileId, RefreshMode.Hard, failureAlreadyReported, cancellationToken);

    public Task<RefreshSummary> RunSoftAsync(string profileId, CancellationToken cancellationToken = default) =>
        RunBulkAsync(profileId, RefreshMode.Soft, false, cancellationToken);

    public Task<RefreshSummary> RunRetryAsync(string profileId, CancellationToken cancellationToken = default) =>
        RunBulkAsync(profileId, RefreshMode.Retry, false, cancellationToken);

    // The bulk modes differ only in which of the owned games are fetched.
    private async Task<RefreshSummary> RunBulkAsync(
        string profileId, RefreshMode mode, bool failureAlreadyReported, CancellationToken cancellationToken)
    {
        ProfileIds.EnsureValid(profileId, nameof(profileId));

        var start = coordinator.TryStartBulk(mode);
        if (!start.Started)
        {
            return NotStarted(start.RefusalMessage!);
        }

        // Disposed in reverse order: the progress run ends before the slot is free for the next one.
        using var lease = start.Lease;
        var retry = new HashSet<int>();
        if (mode == RefreshMode.Retry)
        {
            var pending = await new RetryList(refreshLog, games).ListAsync(profileId, cancellationToken);
            if (pending.Count == 0)
            {
                return NotStarted(NothingToRetry);
            }

            retry.UnionWith(pending.Select(g => g.AppId));
        }

        using var run = progress.Start(mode);
        var tally = new Tally { FailureAlreadyReported = failureAlreadyReported };
        long? logId = null;

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var settings = await settingsStore.LoadAsync(cancellationToken);
            requestSettings.Apply(settings);
            logId = await refreshLog.StartAsync(profileId, mode, cancellationToken);

            var client = steamClient();
            var listed = (await client.GetOwnedGamesAsync(profileId, cancellationToken))
                .DistinctBy(g => g.AppId)
                .ToList();
            ReportOwnedGames(listed);
            var owned = ownedGamesRules.Apply(listed);

            var known = await games.ListAppIdsAsync(profileId, cancellationToken);
            var found = known.Intersect(owned.Select(g => g.AppId)).Count();
            if (RefreshSanityCheck.IsSuspect(found, known.Count, settings.SanityThresholdPercent))
            {
                return await AbortAsync(
                    profileId,
                    mode,
                    logId.Value,
                    run,
                    tally,
                    RefreshFailureText.Suspect(found, known.Count, settings.SanityThresholdPercent),
                    "The list of owned games failed the sanity check.");
            }

            var selected = owned.ToList();
            if (mode == RefreshMode.Soft)
            {
                // An incomplete game is fetched only when its playtime changed since its last fetch, or that is unknown.
                var incomplete = (await games.ListIncompleteGamesAsync(profileId, cancellationToken))
                    .ToDictionary(g => g.AppId, g => g.PlaytimeAtFetchMinutes);
                var candidates = owned.Where(g => incomplete.ContainsKey(g.AppId)).ToList();
                selected = [.. candidates.Where(g => incomplete[g.AppId] != PlaytimeMinutes(g))];
                tally.Skipped = candidates.Count - selected.Count;
                run.SetSkipped(tally.Skipped);
            }
            else if (mode == RefreshMode.Retry)
            {
                selected = [.. owned.Where(g => retry.Contains(g.AppId))];
            }

            run.SetTotal(selected.Count);
            var fetched = await FetchAsync(
                client, profileId, selected, known, settings.Concurrency, run, tally, cancellationToken);
            if (fetched.Count < selected.Count)
            {
                // Games left out quietly are no part of the run from here on.
                selected = [.. fetched.Select(f => f.Game)];
                run.SetTotal(selected.Count);
            }

            // The owned list may work while every game's achievements are refused: then it is not one game's problem.
            var refused = fetched.Find(f => f.Result is AchievementsResult.AuthorizationFailed)?.Game;
            if (refused is not null && !fetched.Exists(f => f.Result is AchievementsResult.Achievements))
            {
                return await AbortAsync(
                    profileId,
                    mode,
                    logId.Value,
                    run,
                    tally,
                    RefreshFailureText.RefusedFor(DisplayName(refused)),
                    "Steam refused the request for a game and no game's achievements could be read.",
                    known.Contains(refused.AppId) ? refused.AppId : null);
            }

            if (fetched.Count > 0 && fetched.All(f => f.Result is AchievementsResult.Failed))
            {
                return await FailAsync(
                    profileId, mode, logId, run, tally, RefreshFailureText.EveryGameFailed(selected.Count));
            }

            // The last chance to cancel: from here on the run is finished, so that saving is never left half done.
            cancellationToken.ThrowIfCancellationRequested();
            await SaveAsync(client, profileId, fetched, run, tally);

            if (selected.Count > 0 && tally.FailedCount == selected.Count)
            {
                var message = tally.SaveFailed
                    ? RefreshFailureText.EverySaveFailed(selected.Count)
                    : RefreshFailureText.EveryGameFailed(selected.Count);
                return await FailAsync(profileId, mode, logId, run, tally, message);
            }

            // Only for the games of this run: a soft refresh or a retry leaves the other games alone.
            await games.UpdatePlayAsync(profileId, selected, CancellationToken.None);
            // The playtime at the fetch is saved only for games fetched and saved; a skipped or failed game keeps its own.
            var failedNow = tally.FailedAppIds();
            await games.UpdatePlaytimeAtFetchAsync(
                profileId, [.. selected.Where(g => !failedNow.Contains(g.AppId))], CancellationToken.None);
            // The whole list, also in a soft refresh or a retry: a game that left the two-week window must be cleared.
            await games.UpdateRecentPlaytimeAsync(profileId, owned, CancellationToken.None);

            var summary = tally.ToSummary(RefreshOutcome.Succeeded, null);
            await notifications.CreateAsync(
                profileId,
                NotificationType.RefreshFinished,
                "Refresh finished",
                FinishedText(summary),
                cancellationToken: CancellationToken.None);
            await FinishLogAsync(profileId, logId.Value, summary);
            run.Finish(summary.Outcome, summary.Message);
            return summary;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await StopAsync(profileId, mode, logId, run, tally.ToSummary(RefreshOutcome.Cancelled, CancelledMessage));
            throw;
        }
        catch (Exception error)
        {
            return await StopOnErrorAsync(profileId, mode, logId, run, tally, error);
        }
    }

    private static int PlaytimeMinutes(OwnedGame game) => (int)Math.Min(game.Playtime.TotalMinutes, int.MaxValue);

    private void ReportOwnedGames(IReadOnlyCollection<OwnedGame> owned) => diagnostics.OwnedGamesRead(
        owned.Count,
        owned.Count(g => g.LastPlayed is not null),
        owned.Count(g => g.RecentPlaytime > TimeSpan.Zero));

    // Ends a run that threw: a refusal or a private profile aborts it, anything else fails it.
    private Task<RefreshSummary> StopOnErrorAsync(
        string profileId,
        RefreshMode mode,
        long? logId,
        RefreshRun? run,
        Tally tally,
        Exception error,
        int? appId = null)
    {
        diagnostics.RefreshStopped(mode, error);

        // Steam exception messages are fixed, redacted text; anything else is not shown to the owner.
        var (outcome, message) = error switch
        {
            SteamAuthorizationException => (RefreshOutcome.Aborted, RefreshFailureText.Refused),
            SteamPrivateProfileException => (RefreshOutcome.Aborted, RefreshFailureText.PrivateProfile),
            SteamApiException => (RefreshOutcome.Failed, RefreshFailureText.SteamFailed(error.Message)),
            _ => (RefreshOutcome.Failed, RefreshFailureText.Unexpected),
        };
        return NotifyAndStopAsync(profileId, mode, logId, run, tally, outcome, message, appId);
    }

    // Fetches every game and saves nothing. Throws, cancelling the rest, when a refusal turns out not to be about one
    // game. A game left out quietly is not in the result.
    private async Task<List<Fetched>> FetchAsync(
        ISteamApiClient client,
        string profileId,
        List<OwnedGame> owned,
        IReadOnlyCollection<int> known,
        int concurrency,
        RefreshRun run,
        Tally tally,
        CancellationToken cancellationToken)
    {
        var fetched = new ConcurrentQueue<Fetched>();
        var refusals = new RefusalCheck(token => client.GetOwnedGamesAsync(profileId, token));
        var parallel = new ParallelOptions
        {
            MaxDegreeOfParallelism = concurrency,
            CancellationToken = cancellationToken,
        };
        await Parallel.ForEachAsync(owned, parallel, async (game, token) =>
        {
            using var claim = await coordinator.EnterGameAsync(profileId, game.AppId, token);
            var name = DisplayName(game);
            run.GameStarted(name);

            var perGameRefreshes = coordinator.PerGameRefreshCount(profileId, game.AppId);
            var result = await FetchGameAsync(client, profileId, game.AppId, token);
            if (game.AddedByRule
                && result is AchievementsResult.AuthorizationFailed { StatusCode: 403 }
                && !known.Contains(game.AppId))
            {
                // Only a rule says the player has this game, and Steam does not agree (SPEC 5.4).
                return;
            }

            fetched.Enqueue(new Fetched(game, result, perGameRefreshes));
            tally.AddFetched(new FailedGame(game.AppId, name), result);
            var failed = IsFailure(result);
            if (failed)
            {
                diagnostics.GameFailed(game.AppId, FailureReason(result));
            }

            run.GameFinished(failed);
            if (result is AchievementsResult.AuthorizationFailed)
            {
                await refusals.RefusedAsync(token);
            }
        });

        await refusals.ConfirmAsync(cancellationToken);
        return [.. fetched.OrderBy(f => f.Game.AppId)];
    }

    // Saves the fetched games one at a time (SQLite has one writer).
    private async Task SaveAsync(
        ISteamApiClient client, string profileId, List<Fetched> fetched, RefreshRun run, Tally tally)
    {
        foreach (var (game, earlier, perGameRefreshes) in fetched)
        {
            var failedAtFetch = IsFailure(earlier);
            var failed = new FailedGame(game.AppId, DisplayName(game));
            using var claim = await coordinator.EnterGameAsync(profileId, game.AppId, CancellationToken.None);

            // A per-game refresh since the fetch has newer data: saving the old fetch over it would invent changes.
            var result = coordinator.PerGameRefreshCount(profileId, game.AppId) == perGameRefreshes
                ? earlier
                : await FetchGameAsync(client, profileId, game.AppId, CancellationToken.None);

            DetectionOutcome? outcome = null;
            try
            {
                outcome = await detection.ApplyAsync(
                    profileId, game.AppId, game.Name, result, cancellationToken: CancellationToken.None);
            }
            catch (Exception error)
            {
                diagnostics.GameError(game.AppId, error);
            }

            if (outcome is { IsUnknown: true } && !(failedAtFetch && ReferenceEquals(result, earlier)))
            {
                diagnostics.GameFailed(game.AppId, outcome.UnknownReason!);
            }

            var unknown = outcome is null || outcome.IsUnknown;
            tally.AddSaved(failed, outcome);
            if (unknown && !failedAtFetch)
            {
                run.GameUnsaved();
            }
        }
    }

    // An unexpected error for one game never ends the run: the game is unknown.
    private async Task<AchievementsResult> FetchGameAsync(
        ISteamApiClient client, string profileId, int appId, CancellationToken cancellationToken)
    {
        try
        {
            return await client.GetPlayerAchievementsAsync(profileId, appId, cancellationToken);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            diagnostics.GameError(appId, error);
            return new AchievementsResult.Failed("The game could not be fetched because of an unexpected error.");
        }
    }

    private Task<RefreshSummary> AbortAsync(
        string profileId,
        RefreshMode mode,
        long logId,
        RefreshRun run,
        Tally tally,
        string message,
        string reason,
        int? appId = null)
    {
        diagnostics.RefreshAborted(mode, reason);
        return NotifyAndStopAsync(profileId, mode, logId, run, tally, RefreshOutcome.Aborted, message, appId);
    }

    private Task<RefreshSummary> FailAsync(
        string profileId,
        RefreshMode mode,
        long? logId,
        RefreshRun? run,
        Tally tally,
        string message,
        int? appId = null) =>
        NotifyAndStopAsync(profileId, mode, logId, run, tally, RefreshOutcome.Failed, message, appId);

    private async Task<RefreshSummary> NotifyAndStopAsync(
        string profileId,
        RefreshMode mode,
        long? logId,
        RefreshRun? run,
        Tally tally,
        RefreshOutcome outcome,
        string message,
        int? appId)
    {
        var summary = tally.ToSummary(outcome, message);
        try
        {
            if (!tally.FailureAlreadyReported)
            {
                await notifications.CreateAsync(
                    profileId,
                    NotificationType.RefreshFailed,
                    RefreshFailureText.Title,
                    message,
                    appId,
                    CancellationToken.None);
            }
        }
        catch (Exception error)
        {
            diagnostics.RefreshStopped(mode, error);
        }

        await StopAsync(profileId, mode, logId, run, summary);
        return summary;
    }

    private async Task StopAsync(
        string profileId, RefreshMode mode, long? logId, RefreshRun? run, RefreshSummary summary)
    {
        try
        {
            if (logId is { } id)
            {
                await FinishLogAsync(profileId, id, summary);
            }
        }
        catch (Exception error)
        {
            // The row stays running and never counts as a success; the first reason is what the caller gets.
            diagnostics.RefreshStopped(mode, error);
        }

        run?.Finish(summary.Outcome, summary.Message);
    }

    // Never with the caller's token: after a cancellation the row must still be ended.
    private Task FinishLogAsync(string profileId, long logId, RefreshSummary summary) =>
        refreshLog.FinishAsync(
            profileId,
            logId,
            new RefreshLogResult(
                summary.Outcome, summary.GamesChecked, summary.GamesChanged, summary.Events, summary.FailedGames, summary.GamesSkipped),
            CancellationToken.None);

    private static string DisplayName(OwnedGame game) => string.IsNullOrWhiteSpace(game.Name)
        ? FormattableString.Invariant($"App {game.AppId}")
        : game.Name;

    private static bool IsFailure(AchievementsResult result) =>
        result is AchievementsResult.Failed or AchievementsResult.AuthorizationFailed;

    private static string FailureReason(AchievementsResult fetched) => fetched switch
    {
        AchievementsResult.Failed failed => failed.Reason,
        AchievementsResult.AuthorizationFailed { StatusCode: { } status } =>
            FormattableString.Invariant($"Steam refused the request for this game (HTTP {status})."),
        AchievementsResult.AuthorizationFailed refused => refused.Reason,
        _ => throw new ArgumentOutOfRangeException(nameof(fetched)),
    };

    private static string FinishedText(RefreshSummary summary) => FormattableString.Invariant(
        $"Checked {summary.GamesChecked} games: {summary.GamesChanged} changed, {summary.FailedGames.Count} could not be checked.")
        + SkippedText(summary.GamesSkipped);

    private static string SkippedText(int skipped) =>
        skipped > 0 ? FormattableString.Invariant($" {skipped} skipped, playtime unchanged.") : "";

    private sealed record Fetched(OwnedGame Game, AchievementsResult Result, int PerGameRefreshes);

    // Asks for the owned list again after refusals; a bad key or a private profile makes that throw. Asked after the
    // 1st, 2nd, 4th, 8th... refusal, so a key revoked mid-run is noticed early without one extra call per refused game.
    private sealed class RefusalCheck(Func<CancellationToken, Task> readOwnedList)
    {
        private readonly Lock _sync = new();
        private int _refusals;
        private int _checked;

        public Task RefusedAsync(CancellationToken cancellationToken)
        {
            int count;
            lock (_sync)
            {
                count = ++_refusals;
            }

            return BitOperations.IsPow2(count) ? CheckAsync(cancellationToken) : Task.CompletedTask;
        }

        /// <summary>Checks once more if a refusal came after the last check. Call when all fetches are done.</summary>
        public Task ConfirmAsync(CancellationToken cancellationToken) =>
            _refusals > _checked ? CheckAsync(cancellationToken) : Task.CompletedTask;

        private async Task CheckAsync(CancellationToken cancellationToken)
        {
            int covered;
            lock (_sync)
            {
                covered = _refusals;
            }

            await readOwnedList(cancellationToken);
            lock (_sync)
            {
                _checked = Math.Max(_checked, covered);
            }
        }
    }

    // Counts games as they are fetched (from parallel tasks), and what saving them changed.
    private sealed class Tally
    {
        private readonly Lock _sync = new();
        private readonly Dictionary<int, FailedGame> _failed = [];
        private int _checked;
        private int _changed;
        private int _events;
        private bool _saveFailed;

        /// <summary>Incomplete games a soft refresh left out; set once before the fetch.</summary>
        public int Skipped { get; set; }

        public HashSet<int> FailedAppIds()
        {
            lock (_sync)
            {
                return [.. _failed.Keys];
            }
        }

        /// <summary>True for a retry of the daily job: its failure gets no second message.</summary>
        public bool FailureAlreadyReported { get; init; }

        /// <summary>True when saving any game threw, so the fault is not (only) with Steam.</summary>
        public bool SaveFailed
        {
            get
            {
                lock (_sync)
                {
                    return _saveFailed;
                }
            }
        }

        public int FailedCount
        {
            get
            {
                lock (_sync)
                {
                    return _failed.Count;
                }
            }
        }

        public void AddFetched(FailedGame game, AchievementsResult result)
        {
            lock (_sync)
            {
                _checked++;
                if (IsFailure(result))
                {
                    _failed[game.AppId] = game;
                }
            }
        }

        /// <param name="game">The game that was saved.</param>
        /// <param name="outcome">Null when saving threw.</param>
        public void AddSaved(FailedGame game, DetectionOutcome? outcome)
        {
            lock (_sync)
            {
                _saveFailed |= outcome is null;
                if (outcome is null || outcome.IsUnknown)
                {
                    _failed[game.AppId] = game;
                    return;
                }

                _failed.Remove(game.AppId);
                _events += outcome.Events.Count;
                if (outcome.Diff is { IsBaseline: false } diff
                    && (diff.SnapshotRequired || diff.HasChanges || outcome.Events.Count > 0))
                {
                    _changed++;
                }
            }
        }

        public RefreshSummary ToSummary(RefreshOutcome outcome, string? message)
        {
            lock (_sync)
            {
                return new RefreshSummary(
                    true, outcome, message, _checked, _changed, _events, [.. _failed.Values.OrderBy(f => f.AppId)], Skipped);
            }
        }
    }
}
