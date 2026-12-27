using ReAchieve.Core.Domain;

namespace ReAchieve.Core.Refresh;

/// <summary>
/// Live progress of the bulk refresh (SPEC 5.3). Register as a singleton. Thread-safe.
/// <para>
/// The refresh calls <see cref="Start"/> and reports through the returned <see cref="RefreshRun"/>. Viewers read
/// <see cref="Current"/> or <see cref="Subscribe"/>. Per-game refreshes are not tracked here.
/// </para>
/// <para>
/// Callbacks are delivered one at a time, in the order the changes happened, and never while a lock is held. They run
/// on whichever thread made a change (or subscribed), so a UI must marshal to its own context and return quickly.
/// A callback that throws is ignored: a broken viewer must not stop a refresh.
/// </para>
/// </summary>
public sealed class RefreshProgressService
{
    private readonly Lock _sync = new();
    private readonly List<Subscription> _subscriptions = [];
    private readonly Queue<(RefreshProgress State, Subscription[] To)> _pending = new();
    private RefreshProgress _current = RefreshProgress.Idle;
    private RefreshRun? _run;
    private bool _delivering;

    public RefreshProgress Current
    {
        get
        {
            lock (_sync)
            {
                return _current;
            }
        }
    }

    /// <summary>
    /// Calls <paramref name="onChanged"/> with the current state and then with every change, until the result is
    /// disposed (a call already on its way may still arrive).
    /// </summary>
    public IDisposable Subscribe(Action<RefreshProgress> onChanged)
    {
        ArgumentNullException.ThrowIfNull(onChanged);
        var subscription = new Subscription(this, onChanged);
        lock (_sync)
        {
            _subscriptions.Add(subscription);
            _pending.Enqueue((_current, [subscription]));
        }

        Deliver();
        return subscription;
    }

    /// <summary>Starts tracking a bulk run.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a bulk mode.</exception>
    /// <exception cref="InvalidOperationException">A run is already being tracked.</exception>
    public RefreshRun Start(RefreshMode mode)
    {
        if (mode is not (RefreshMode.Hard or RefreshMode.Soft or RefreshMode.Retry))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Only bulk refreshes are tracked.");
        }

        RefreshRun run;
        lock (_sync)
        {
            if (_run is not null)
            {
                throw new InvalidOperationException("A refresh is already being tracked.");
            }

            run = _run = new RefreshRun(this);
            Publish(RefreshProgress.Idle with { IsRunning = true, Mode = mode, LastResult = _current.LastResult });
        }

        Deliver();
        return run;
    }

    internal void Update(RefreshRun run, Func<RefreshProgress, RefreshProgress> change)
    {
        lock (_sync)
        {
            if (!ReferenceEquals(_run, run))
            {
                return;
            }

            Publish(change(_current));
        }

        Deliver();
    }

    internal void Finish(RefreshRun run, RefreshOutcome outcome, string? message)
    {
        lock (_sync)
        {
            if (!ReferenceEquals(_run, run))
            {
                return;
            }

            _run = null;
            var result = new RefreshResult(
                _current.Mode!.Value, outcome, _current.Done, _current.Total, _current.Failed, message, _current.Skipped);
            Publish(RefreshProgress.Idle with { LastResult = result });
        }

        Deliver();
    }

    // Call only while holding the lock.
    private void Publish(RefreshProgress state)
    {
        _current = state;
        if (_subscriptions.Count > 0)
        {
            _pending.Enqueue((state, [.. _subscriptions]));
        }
    }

    // One thread at a time drains the queue, which keeps the order without calling out under the lock.
    private void Deliver()
    {
        lock (_sync)
        {
            if (_delivering)
            {
                return;
            }

            _delivering = true;
        }

        while (true)
        {
            (RefreshProgress State, Subscription[] To) next;
            lock (_sync)
            {
                if (!_pending.TryDequeue(out next))
                {
                    _delivering = false;
                    return;
                }
            }

            foreach (var subscription in next.To)
            {
                subscription.Notify(next.State);
            }
        }
    }

    private sealed class Subscription(RefreshProgressService owner, Action<RefreshProgress> onChanged) : IDisposable
    {
        private volatile bool _disposed;

        public void Notify(RefreshProgress state)
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                onChanged(state);
            }
            catch (Exception)
            {
                // A broken viewer must not stop the refresh or starve the other viewers.
            }
        }

        public void Dispose()
        {
            _disposed = true;
            lock (owner._sync)
            {
                owner._subscriptions.Remove(this);
            }
        }
    }
}
