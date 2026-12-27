using Xunit;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Refresh;

namespace ReAchieve.Tests.Refresh;

public class RefreshProgressServiceTests
{
    private readonly RefreshProgressService _progress = new();

    [Fact]
    public void Idle_by_default()
    {
        Assert.Equal(RefreshProgress.Idle, _progress.Current);
        Assert.False(_progress.Current.IsRunning);
        Assert.Null(_progress.Current.LastResult);
    }

    [Fact]
    public void A_run_reports_mode_totals_current_game_and_failures()
    {
        using var run = _progress.Start(RefreshMode.Hard);
        run.SetTotal(3);
        run.GameStarted("First");
        run.GameFinished(failed: false);
        run.GameStarted("Second");
        run.GameFinished(failed: true);

        var current = _progress.Current;

        Assert.True(current.IsRunning);
        Assert.Equal(RefreshMode.Hard, current.Mode);
        Assert.Equal((2, 3, 1), (current.Done, current.Total, current.Failed));
        Assert.Equal("Second", current.CurrentGame);
    }

    [Fact]
    public void Finishing_clears_the_run_and_keeps_the_last_result()
    {
        using var run = _progress.Start(RefreshMode.Soft);
        run.SetTotal(2);
        run.GameStarted("First");
        run.GameFinished(failed: true);

        run.Finish(RefreshOutcome.Aborted, "Stopped.");

        Assert.Equal(
            RefreshProgress.Idle with { LastResult = new RefreshResult(RefreshMode.Soft, RefreshOutcome.Aborted, 1, 2, 1, "Stopped.") },
            _progress.Current);
    }

    [Fact]
    public void The_last_result_stays_while_the_next_run_is_going()
    {
        _progress.Start(RefreshMode.Hard).Finish(RefreshOutcome.Succeeded);

        using var run = _progress.Start(RefreshMode.Soft);

        Assert.Equal(RefreshMode.Hard, _progress.Current.LastResult?.Mode);
        Assert.Equal(0, _progress.Current.Done);
    }

    [Fact]
    public void A_run_disposed_without_finishing_counts_as_failed()
    {
        _progress.Start(RefreshMode.Hard).Dispose();

        Assert.False(_progress.Current.IsRunning);
        Assert.Equal(RefreshOutcome.Failed, _progress.Current.LastResult?.Outcome);
    }

    [Fact]
    public void A_finished_run_cannot_change_anything()
    {
        var old = _progress.Start(RefreshMode.Hard);
        old.Finish(RefreshOutcome.Succeeded);
        using var next = _progress.Start(RefreshMode.Soft);
        var before = _progress.Current;

        old.SetTotal(5);
        old.GameStarted("Late");
        old.GameFinished(failed: true);
        old.Finish(RefreshOutcome.Failed);
        old.Dispose();

        Assert.Equal(before, _progress.Current);
    }

    [Fact]
    public void Invalid_calls_are_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _progress.Start(RefreshMode.PerGame));
        using var run = _progress.Start(RefreshMode.Hard);
        Assert.Throws<InvalidOperationException>(() => _progress.Start(RefreshMode.Soft));
        Assert.Throws<ArgumentOutOfRangeException>(() => run.SetTotal(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => run.Finish(RefreshOutcome.Running));
    }

    [Fact]
    public void A_late_subscriber_gets_the_current_state_and_then_changes()
    {
        using var run = _progress.Start(RefreshMode.Hard);
        run.SetTotal(5);
        run.GameFinished(failed: false);
        var seen = new List<RefreshProgress>();

        using var subscription = _progress.Subscribe(seen.Add);
        run.GameFinished(failed: false);

        Assert.Equal([1, 2], seen.Select(s => s.Done));
        Assert.All(seen, s => Assert.Equal(5, s.Total));
    }

    [Fact]
    public void A_disposed_subscription_gets_nothing_more()
    {
        var seen = new List<RefreshProgress>();
        var subscription = _progress.Subscribe(seen.Add);

        subscription.Dispose();
        _progress.Start(RefreshMode.Hard).Dispose();

        Assert.Single(seen);
    }

    [Fact]
    public void A_throwing_subscriber_breaks_neither_the_refresh_nor_other_subscribers()
    {
        using var bad = _progress.Subscribe(_ => throw new InvalidOperationException());
        var seen = new List<RefreshProgress>();
        using var good = _progress.Subscribe(seen.Add);

        _progress.Start(RefreshMode.Hard).Finish(RefreshOutcome.Succeeded);

        Assert.Equal(3, seen.Count);
    }

    [Fact]
    public void A_subscriber_may_report_from_inside_a_callback_without_reordering()
    {
        using var run = _progress.Start(RefreshMode.Hard);
        using var reentrant = _progress.Subscribe(s =>
        {
            if (s.Done == 1)
            {
                run.GameFinished(failed: false);
            }
        });
        var seen = new List<int>();
        using var observer = _progress.Subscribe(s => seen.Add(s.Done));

        run.GameFinished(failed: false);

        Assert.Equal([0, 1, 2], seen);
    }

    [Fact]
    public async Task Concurrent_updates_are_all_counted_and_delivered_in_order()
    {
        const int games = 2000;
        var seen = new List<RefreshProgress>();
        using var subscription = _progress.Subscribe(seen.Add);
        using var run = _progress.Start(RefreshMode.Hard);
        run.SetTotal(games);

        await Task.WhenAll(Enumerable.Range(0, games).Select(i => Task.Run(
            () =>
            {
                run.GameStarted("Game");
                run.GameFinished(failed: i % 10 == 0);
            },
            TestContext.Current.CancellationToken)));
        run.Finish(RefreshOutcome.Succeeded);

        // Every task has returned, and whichever thread was delivering drains the queue before it does.
        var running = seen.Where(s => s.IsRunning).ToList();
        Assert.Equal(running.Select(s => s.Done).Order(), running.Select(s => s.Done));
        Assert.Equal(running.Select(s => s.Failed).Order(), running.Select(s => s.Failed));
        Assert.Equal((games, games / 10), (running[^1].Done, running[^1].Failed));
        Assert.False(seen[^1].IsRunning);
        Assert.Equal(games, seen[^1].LastResult?.Done);
    }
}
