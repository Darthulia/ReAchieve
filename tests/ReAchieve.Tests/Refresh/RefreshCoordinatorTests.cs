using Xunit;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Refresh;

namespace ReAchieve.Tests.Refresh;

public class RefreshCoordinatorTests
{
    private const string Profile = "test-profile";
    private const string OtherProfile = "other-profile";

    private readonly RefreshCoordinator _coordinator = new();

    [Theory]
    [InlineData(RefreshMode.Hard, RefreshMode.Hard)]
    [InlineData(RefreshMode.Hard, RefreshMode.Soft)]
    [InlineData(RefreshMode.Soft, RefreshMode.Hard)]
    [InlineData(RefreshMode.Soft, RefreshMode.Soft)]
    public void A_second_bulk_refresh_is_refused_with_a_message(RefreshMode first, RefreshMode second)
    {
        using var running = _coordinator.TryStartBulk(first).Lease;

        var refused = _coordinator.TryStartBulk(second);

        Assert.NotNull(running);
        Assert.False(refused.Started);
        Assert.Null(refused.Lease);
        Assert.Contains(first == RefreshMode.Hard ? "hard refresh" : "soft refresh", refused.RefusalMessage);
    }

    [Fact]
    public void Per_game_is_not_a_bulk_mode() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => _coordinator.TryStartBulk(RefreshMode.PerGame));

    [Fact]
    public void The_bulk_lock_is_released_after_success()
    {
        var first = _coordinator.TryStartBulk(RefreshMode.Hard);
        first.Lease!.Dispose();

        using var second = _coordinator.TryStartBulk(RefreshMode.Soft).Lease;

        Assert.NotNull(second);
    }

    [Fact]
    public async Task The_bulk_lock_is_released_after_a_failure()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => RunBulk(() => throw new InvalidOperationException()));

        Assert.True(_coordinator.TryStartBulk(RefreshMode.Hard).Started);
    }

    [Fact]
    public async Task The_bulk_lock_is_released_after_cancellation()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => RunBulk(() => Task.FromCanceled(new CancellationToken(canceled: true))));

        Assert.True(_coordinator.TryStartBulk(RefreshMode.Hard).Started);
    }

    [Fact]
    public void Disposing_an_old_lease_again_does_not_release_the_next_one()
    {
        var first = _coordinator.TryStartBulk(RefreshMode.Hard).Lease!;
        first.Dispose();
        using var second = _coordinator.TryStartBulk(RefreshMode.Hard).Lease;

        first.Dispose();

        Assert.False(_coordinator.TryStartBulk(RefreshMode.Hard).Started);
    }

    [Fact]
    public async Task Only_one_of_many_simultaneous_bulk_starts_succeeds()
    {
        var starts = await Task.WhenAll(Enumerable.Range(0, 50).Select(
            _ => Task.Run(() => _coordinator.TryStartBulk(RefreshMode.Hard), TestContext.Current.CancellationToken)));

        Assert.Single(starts, s => s.Started);
    }

    [Fact]
    public async Task Per_game_runs_during_a_bulk_refresh_for_a_different_game()
    {
        using var bulk = _coordinator.TryStartBulk(RefreshMode.Hard).Lease;
        using var processing = await _coordinator.EnterGameAsync(Profile, 10, TestContext.Current.CancellationToken);

        using var perGame = _coordinator.TryStartGame(Profile, 20).Lease;

        Assert.NotNull(perGame);
    }

    [Fact]
    public async Task Per_game_is_refused_for_the_game_the_bulk_refresh_is_processing()
    {
        using var bulk = _coordinator.TryStartBulk(RefreshMode.Hard).Lease;
        var processing = await _coordinator.EnterGameAsync(Profile, 10, TestContext.Current.CancellationToken);

        var refused = _coordinator.TryStartGame(Profile, 10);

        Assert.False(refused.Started);
        Assert.Equal("This game is already being refreshed.", refused.RefusalMessage);

        processing.Dispose();
        Assert.True(_coordinator.TryStartGame(Profile, 10).Started);
    }

    [Fact]
    public void Two_per_game_refreshes_of_the_same_game_cannot_overlap()
    {
        var first = _coordinator.TryStartGame(Profile, 10);

        Assert.False(_coordinator.TryStartGame(Profile, 10).Started);
        first.Lease!.Dispose();
        Assert.True(_coordinator.TryStartGame(Profile, 10).Started);
    }

    [Fact]
    public void The_same_game_of_another_profile_is_independent()
    {
        using var first = _coordinator.TryStartGame(Profile, 10).Lease;

        Assert.True(_coordinator.TryStartGame(OtherProfile, 10).Started);
    }

    [Fact]
    public async Task The_bulk_refresh_waits_for_a_per_game_refresh_of_the_same_game()
    {
        var perGame = _coordinator.TryStartGame(Profile, 10).Lease!;

        var waiting = _coordinator.EnterGameAsync(Profile, 10, TestContext.Current.CancellationToken);
        Assert.False(waiting.IsCompleted);
        perGame.Dispose();

        using var claim = await waiting.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.False(_coordinator.TryStartGame(Profile, 10).Started);
    }

    [Fact]
    public async Task A_cancelled_wait_claims_nothing()
    {
        using var cancel = new CancellationTokenSource();
        var perGame = _coordinator.TryStartGame(Profile, 10).Lease!;
        var waiting = _coordinator.EnterGameAsync(Profile, 10, cancel.Token);

        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        perGame.Dispose();
        Assert.True(_coordinator.TryStartGame(Profile, 10).Started);
    }

    [Fact]
    public async Task Waiters_for_the_same_game_take_turns()
    {
        var inside = 0;
        var overlapped = false;

        await Task.WhenAll(Enumerable.Range(0, 30).Select(_ => Task.Run(
            async () =>
            {
                using var claim = await _coordinator.EnterGameAsync(Profile, 10);
                overlapped |= Interlocked.Increment(ref inside) != 1;
                await Task.Yield();
                Interlocked.Decrement(ref inside);
            },
            TestContext.Current.CancellationToken)));

        Assert.False(overlapped);
    }

    private async Task RunBulk(Func<Task> work)
    {
        using var lease = _coordinator.TryStartBulk(RefreshMode.Hard).Lease;
        await work();
    }
}
