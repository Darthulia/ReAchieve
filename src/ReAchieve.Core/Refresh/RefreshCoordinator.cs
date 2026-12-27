using ReAchieve.Core.Domain;

namespace ReAchieve.Core.Refresh;

/// <summary>
/// The concurrency rules of SPEC 5.3: one bulk refresh (hard, soft or retry) at a time, and a per-game refresh may run beside
/// it unless the same game is being processed. Register as a singleton. Thread-safe.
/// <para>
/// A bulk refresh calls <see cref="TryStartBulk"/> once, then wraps the fetch and apply of each game in
/// <see cref="EnterGameAsync"/>. A per-game refresh calls <see cref="TryStartGame"/> only. A game is identified by
/// profile and app id.
/// </para>
/// </summary>
public sealed class RefreshCoordinator
{
    private readonly Lock _sync = new();

    // One entry per game being processed; its task completes when the game is released.
    private readonly Dictionary<(string ProfileId, int AppId), TaskCompletionSource> _games = [];

    // How often each game has been claimed by a per-game refresh; lets a bulk refresh see that its fetch is stale.
    private readonly Dictionary<(string ProfileId, int AppId), int> _perGame = [];

    private RefreshMode? _bulk;

    /// <summary>Claims the single bulk slot, or refuses while another hard or soft refresh holds it.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not hard or soft.</exception>
    public RefreshStart TryStartBulk(RefreshMode mode)
    {
        if (mode is not (RefreshMode.Hard or RefreshMode.Soft or RefreshMode.Retry))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "A bulk refresh is hard, soft or a retry.");
        }

        lock (_sync)
        {
            if (_bulk is { } running)
            {
                var name = running switch
                {
                    RefreshMode.Hard => "A hard refresh",
                    RefreshMode.Soft => "A soft refresh",
                    _ => "A retry of failed games",
                };
                return RefreshStart.Refused($"{name} is already running.");
            }

            _bulk = mode;
        }

        return RefreshStart.Accepted(new Lease(() =>
        {
            lock (_sync)
            {
                _bulk = null;
            }
        }));
    }

    /// <summary>Claims one game for a per-game refresh, or refuses while anyone is processing it.</summary>
    public RefreshStart TryStartGame(string profileId, int appId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileId);
        lock (_sync)
        {
            if (_games.ContainsKey((profileId, appId)))
            {
                return RefreshStart.Refused("This game is already being refreshed.");
            }

            _perGame[(profileId, appId)] = _perGame.GetValueOrDefault((profileId, appId)) + 1;
            return RefreshStart.Accepted(Claim((profileId, appId)));
        }
    }

    /// <summary>
    /// How many per-game refreshes of this game have been accepted. A bulk refresh reads it while it holds the game, to
    /// see later whether a newer per-game refresh has run since its own fetch.
    /// </summary>
    public int PerGameRefreshCount(string profileId, int appId)
    {
        lock (_sync)
        {
            return _perGame.GetValueOrDefault((profileId, appId));
        }
    }

    /// <summary>
    /// Claims one game for the bulk refresh, waiting for a per-game refresh of the same game to end first. Dispose the
    /// result when that game is done.
    /// </summary>
    public async Task<IDisposable> EnterGameAsync(string profileId, int appId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileId);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Task released;
            lock (_sync)
            {
                if (!_games.TryGetValue((profileId, appId), out var held))
                {
                    return Claim((profileId, appId));
                }

                released = held.Task;
            }

            await released.WaitAsync(cancellationToken);
        }
    }

    // Call only while holding the lock and only for a free game.
    private Lease Claim((string ProfileId, int AppId) game)
    {
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _games.Add(game, released);
        return new Lease(() =>
        {
            lock (_sync)
            {
                _games.Remove(game);
            }

            released.SetResult();
        });
    }

    // Releases once; disposing again never releases a later holder's claim.
    private sealed class Lease(Action release) : IDisposable
    {
        private Action? _release = release;

        public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
    }
}
