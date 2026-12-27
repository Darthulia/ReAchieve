using System.Threading.Channels;
using Microsoft.Extensions.Logging.Abstractions;
using ReAchieve.Core.Refresh;
using ReAchieve.Web;
using Xunit;

namespace ReAchieve.Tests.Web;

/// <summary>The timing of the hosted service (#26), with timers that fire only when the test says so.</summary>
public sealed class DailyRefreshServiceTests
{
    private readonly TimerClock _clock = new();
    private readonly FakeJob _job = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DailyRefreshService Service() => new(_job, _clock, NullLogger<DailyRefreshService>.Instance);

    [Fact]
    public async Task ItChecksThirtySecondsAfterStartupAndThenEveryFiveMinutes()
    {
        using var service = Service();
        await service.StartAsync(Ct);

        var first = await _clock.NextTimerAsync(Ct);
        Assert.Equal(TimeSpan.FromSeconds(30), first.Due);
        Assert.Equal(0, _job.Checks);

        first.Fire();
        var second = await _clock.NextTimerAsync(Ct);
        Assert.Equal(1, _job.Checks);
        Assert.Equal(TimeSpan.FromMinutes(5), second.Due);

        second.Fire();
        await _clock.NextTimerAsync(Ct);
        Assert.Equal(2, _job.Checks);

        await service.StopAsync(Ct);
    }

    [Fact]
    public async Task AnErrorInACheckDoesNotStopTheService()
    {
        _job.Error = new InvalidOperationException("fake");
        using var service = Service();
        await service.StartAsync(Ct);

        (await _clock.NextTimerAsync(Ct)).Fire();
        (await _clock.NextTimerAsync(Ct)).Fire();
        await _clock.NextTimerAsync(Ct);

        Assert.Equal(2, _job.Checks);
        await service.StopAsync(Ct);
    }

    [Fact]
    public async Task StoppingCancelsARunningCheck()
    {
        _job.BlockUntilCancelled = true;
        using var service = Service();
        await service.StartAsync(Ct);
        (await _clock.NextTimerAsync(Ct)).Fire();
        await _job.Entered.Task.WaitAsync(Ct);

        await service.StopAsync(Ct);

        Assert.True(service.ExecuteTask!.IsCompleted);
        Assert.False(service.ExecuteTask.IsFaulted);
    }

    private sealed class FakeJob : IDailyRefreshJob
    {
        public int Checks { get; private set; }

        public Exception? Error { get; set; }

        public bool BlockUntilCancelled { get; set; }

        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<DailyCheck> CheckAsync(CancellationToken cancellationToken = default)
        {
            Checks++;
            Entered.TrySetResult();
            if (BlockUntilCancelled)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return Error is null ? DailyCheck.NotDue : throw Error;
        }
    }

    private sealed class TimerClock : TimeProvider
    {
        private readonly Channel<FakeTimer> _timers = Channel.CreateUnbounded<FakeTimer>();

        public ValueTask<FakeTimer> NextTimerAsync(CancellationToken cancellationToken) =>
            _timers.Reader.ReadAsync(cancellationToken);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new FakeTimer(dueTime, () => callback(state));
            _timers.Writer.TryWrite(timer);
            return timer;
        }
    }

    private sealed class FakeTimer(TimeSpan due, Action fire) : ITimer
    {
        public TimeSpan Due { get; } = due;

        public void Fire() => fire();

        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
