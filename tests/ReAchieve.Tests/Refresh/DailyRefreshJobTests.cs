using ReAchieve.Core.Configuration;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Refresh;
using ReAchieve.Core.Settings;
using ReAchieve.Core.Stores;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Tests.Persistence;
using Xunit;

namespace ReAchieve.Tests.Refresh;

/// <summary>One check of the daily job (#26): which profile, whether to run, cool-down and the single message.</summary>
public sealed class DailyRefreshJobTests : IDisposable
{
    private static readonly string A = TestDatabase.ProfileA;
    private static readonly string B = TestDatabase.ProfileB;

    private readonly TestDatabase _database = new();
    private readonly FakeClock _clock = new();
    private readonly FakeSettings _settings = new();
    private readonly FakeCredentials _credentials = new();
    private readonly RefreshLogStore _log;
    private readonly FakeRefresh _refresh;
    private readonly DailyRefreshJob _job;

    public DailyRefreshJobTests()
    {
        _log = new RefreshLogStore(_database.Factory, _clock);
        _refresh = new FakeRefresh(_log);
        _credentials.SteamId = A;
        _job = Job();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    private DailyRefreshJob Job() => new(
        _refresh,
        _log,
        _settings,
        new ProfileStore(_database.Factory),
        _database.ActiveProfile,
        _credentials,
        new DailyRefreshPolicy(_clock),
        _clock);

    private void Later(int minutes) => _clock.Now += TimeSpan.FromMinutes(minutes);

    [Fact]
    public async Task ADueRefreshRunsForTheConfiguredProfileOncePerDay()
    {
        _database.AddProfiles(A);

        Assert.Equal(DailyCheck.Refreshed, await _job.CheckAsync(Ct));
        Later(5);
        Assert.Equal(DailyCheck.NotDue, await _job.CheckAsync(Ct));
        Later(24 * 60);
        Assert.Equal(DailyCheck.Refreshed, await _job.CheckAsync(Ct));

        Assert.Equal([(A, false), (A, false)], _refresh.Calls);
    }

    [Fact]
    public async Task TheActiveProfileWinsOverTheConfiguredOne()
    {
        _database.AddProfiles(A, B);
        _database.ActiveProfile.Switch(B);

        await _job.CheckAsync(Ct);

        Assert.Equal([(B, false)], _refresh.Calls);
    }

    [Fact]
    public async Task WithoutAProfileRowNothingRunsAndNothingIsWritten()
    {
        // The row is added at startup (ConfiguredProfileSetup); without it there is nothing to refresh.
        Assert.Equal(DailyCheck.NoProfile, await _job.CheckAsync(Ct));
        Assert.Empty(_refresh.Calls);

        _database.AddProfiles(A);
        Assert.Equal(DailyCheck.Refreshed, await _job.CheckAsync(Ct));
    }

    [Fact]
    public async Task WithoutAnyProfileIdNothingRuns()
    {
        _database.AddProfiles(A);
        _credentials.SteamId = null;

        Assert.Equal(DailyCheck.NoProfile, await _job.CheckAsync(Ct));
        Assert.Empty(_refresh.Calls);
    }

    [Fact]
    public async Task WithoutAnApiKeyNothingRuns()
    {
        _database.AddProfiles(A);
        _credentials.KeySet = false;

        Assert.Equal(DailyCheck.NoApiKey, await _job.CheckAsync(Ct));
        Assert.Empty(_refresh.Calls);
    }

    [Fact]
    public async Task TurnedOffNothingRunsAndTurningItOnNeedsNoRestart()
    {
        _database.AddProfiles(A);
        _settings.Value = new AppSettings { DailyRefreshEnabled = false };

        Assert.Equal(DailyCheck.Disabled, await _job.CheckAsync(Ct));

        _settings.Value = new AppSettings();
        Assert.Equal(DailyCheck.Refreshed, await _job.CheckAsync(Ct));
    }

    [Fact]
    public async Task AFailureCoolsDownForAnHourAndLaterRetriesStayQuiet()
    {
        _database.AddProfiles(A);
        _refresh.Outcome = RefreshOutcome.Failed;

        Assert.Equal(DailyCheck.Failed, await _job.CheckAsync(Ct));
        Later(59);
        Assert.Equal(DailyCheck.NotDue, await _job.CheckAsync(Ct));
        Later(1);
        Assert.Equal(DailyCheck.Failed, await _job.CheckAsync(Ct));
        Later(24 * 60);
        Assert.Equal(DailyCheck.Failed, await _job.CheckAsync(Ct));

        Assert.Equal([(A, false), (A, true), (A, true)], _refresh.Calls);
    }

    [Fact]
    public async Task TheCoolDownAndTheSingleMessageSurviveARestart()
    {
        _database.AddProfiles(A);
        _refresh.Outcome = RefreshOutcome.Aborted;
        await _job.CheckAsync(Ct);
        Later(10);

        var restarted = Job();
        Assert.Equal(DailyCheck.NotDue, await restarted.CheckAsync(Ct));
        Later(50);
        await restarted.CheckAsync(Ct);

        Assert.Equal([(A, false), (A, true)], _refresh.Calls);
    }

    [Fact]
    public async Task ASuccessEndsTheStreakSoTheNextFailureIsReportedAgain()
    {
        _database.AddProfiles(A);
        _refresh.Outcome = RefreshOutcome.Failed;
        await _job.CheckAsync(Ct);
        Later(60);
        _refresh.Outcome = RefreshOutcome.Succeeded;
        await _job.CheckAsync(Ct);
        Later(24 * 60);
        _refresh.Outcome = RefreshOutcome.Failed;
        await _job.CheckAsync(Ct);

        Assert.Equal([(A, false), (A, true), (A, false)], _refresh.Calls);
    }

    [Fact]
    public async Task AFailureThatLeftNoLogRowStillCoolsDown()
    {
        _database.AddProfiles(A);
        _refresh.Outcome = RefreshOutcome.Failed;
        _refresh.WritesLog = false;

        await _job.CheckAsync(Ct);
        Later(5);
        Assert.Equal(DailyCheck.NotDue, await _job.CheckAsync(Ct));
        Later(55);
        await _job.CheckAsync(Ct);

        Assert.Equal([(A, false), (A, true)], _refresh.Calls);
    }

    [Fact]
    public async Task AManualSuccessAfterAFailureEndsTheStreak()
    {
        _database.AddProfiles(A);
        _refresh.Outcome = RefreshOutcome.Failed;
        _refresh.WritesLog = false;
        await _job.CheckAsync(Ct);

        Later(30);
        var manual = await _log.StartAsync(A, RefreshMode.Hard, Ct);
        await _log.FinishAsync(A, manual, new RefreshLogResult(RefreshOutcome.Succeeded, 1, 0, 0, []), Ct);
        Later(24 * 60);
        await _job.CheckAsync(Ct);

        Assert.Equal([(A, false), (A, false)], _refresh.Calls);
    }

    [Theory]
    [InlineData(RefreshOutcome.Cancelled)]
    [InlineData(RefreshOutcome.Running)]
    public async Task ACancelledOrUnfinishedRefreshIsNoFailure(RefreshOutcome outcome)
    {
        _database.AddProfiles(A);
        var id = await _log.StartAsync(A, RefreshMode.Hard, Ct);
        if (outcome != RefreshOutcome.Running)
        {
            await _log.FinishAsync(A, id, new RefreshLogResult(outcome, 0, 0, 0, []), Ct);
        }

        Later(1);

        Assert.Equal(DailyCheck.Refreshed, await _job.CheckAsync(Ct));
        Assert.Equal([(A, false)], _refresh.Calls);
    }

    [Theory]
    [InlineData(RefreshMode.Soft)]
    [InlineData(RefreshMode.PerGame)]
    public async Task OnlyHardRefreshesCount(RefreshMode mode)
    {
        _database.AddProfiles(A);
        foreach (var outcome in new[] { RefreshOutcome.Succeeded, RefreshOutcome.Failed })
        {
            var id = await _log.StartAsync(A, mode, Ct);
            await _log.FinishAsync(A, id, new RefreshLogResult(outcome, 0, 0, 0, []), Ct);
        }

        Assert.Equal(DailyCheck.Refreshed, await _job.CheckAsync(Ct));
        Assert.Equal([(A, false)], _refresh.Calls);
    }

    [Fact]
    public async Task ABulkRefreshAlreadyRunningIsNotAFailure()
    {
        _database.AddProfiles(A);
        _refresh.Busy = true;

        Assert.Equal(DailyCheck.Busy, await _job.CheckAsync(Ct));

        _refresh.Busy = false;
        Later(5);
        Assert.Equal(DailyCheck.Refreshed, await _job.CheckAsync(Ct));
        Assert.Equal((A, false), _refresh.Calls[^1]);
    }

    private sealed class FakeRefresh(IRefreshLogStore log) : IRefreshService
    {
        public List<(string Profile, bool AlreadyReported)> Calls { get; } = [];

        public RefreshOutcome Outcome { get; set; } = RefreshOutcome.Succeeded;

        public bool WritesLog { get; set; } = true;

        public bool Busy { get; set; }

        public async Task<RefreshSummary> RunDailyAsync(
            string profileId, bool failureAlreadyReported, CancellationToken cancellationToken = default)
        {
            Calls.Add((profileId, failureAlreadyReported));
            if (Busy)
            {
                return new RefreshSummary(false, RefreshOutcome.Aborted, "Busy.", 0, 0, 0, []);
            }

            if (WritesLog)
            {
                var id = await log.StartAsync(profileId, RefreshMode.Hard, cancellationToken);
                await log.FinishAsync(profileId, id, new RefreshLogResult(Outcome, 0, 0, 0, []), cancellationToken);
            }

            return new RefreshSummary(true, Outcome, null, 0, 0, 0, []);
        }

        public Task<RefreshSummary> RunHardAsync(string profileId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RefreshSummary> RunRetryAsync(string profileId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RefreshSummary> RunSoftAsync(string profileId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<RefreshSummary> RunGameAsync(
            string profileId, int appId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeSettings : ISettingsStore
    {
        public AppSettings Value { get; set; } = new();

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Value with { });

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task ResetAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeCredentials : ISteamCredentialResolver
    {
        public bool KeySet { get; set; } = true;

        public string? SteamId { get; set; }

        public SecretResolution ResolveApiKey() =>
            KeySet ? SecretResolution.Valid("fake-key", "test") : SecretResolution.NotSet;

        public SecretResolution ResolveSteamId() =>
            SteamId is null ? SecretResolution.NotSet : SecretResolution.Valid(SteamId, "test");
    }
}
