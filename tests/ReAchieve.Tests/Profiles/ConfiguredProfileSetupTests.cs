using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Configuration;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Steam;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Tests.Persistence;
using ReAchieve.Tests.Refresh;
using ReAchieve.Tests.Steam;
using Xunit;

namespace ReAchieve.Tests.Profiles;

/// <summary>Adding and selecting the configured profile before the first refresh (#106).</summary>
public sealed class ConfiguredProfileSetupTests : IDisposable
{
    private static readonly string A = TestDatabase.ProfileA;
    private static readonly string B = TestDatabase.ProfileB;

    private readonly TestDatabase _database = new();
    private readonly FakeClock _clock = new();
    private readonly FakeCredentials _credentials = new() { SteamId = TestDatabase.ProfileA };
    private readonly FakeSteam _steam = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    private ConfiguredProfileSetup Setup(TimeProvider? time = null) => new(
        _credentials,
        new ProfileStore(_database.Factory),
        _database.ActiveProfile,
        () => _steam,
        time ?? _clock);

    private List<Profile> Profiles()
    {
        using var context = _database.Factory.CreateWithoutProfile();
        return [.. context.Profiles.AsNoTracking().OrderBy(p => p.ProfileId)];
    }

    [Fact]
    public async Task TheConfiguredIdIsAddedWithNameAndAvatarAndSelected()
    {
        var result = await Setup().RunAsync(Ct);

        Assert.Equal(ConfiguredProfileOutcome.Added, result.Outcome);
        Assert.Null(result.SummaryProblem);
        var profile = Assert.Single(Profiles());
        Assert.Equal(A, profile.ProfileId);
        Assert.Equal("Fake name", profile.PersonaName);
        Assert.Equal("https://example.invalid/a.jpg", profile.AvatarUrl);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, profile.AddedAt);
        Assert.Equal(A, _database.ActiveProfile.ProfileId);
    }

    [Fact]
    public async Task AProfileAlreadyListedIsSelectedAndNotAddedOrFetchedAgain()
    {
        _database.AddProfiles(A);

        var result = await Setup().RunAsync(Ct);

        Assert.Equal(ConfiguredProfileOutcome.AlreadyListed, result.Outcome);
        Assert.Single(Profiles());
        Assert.Equal(A, _database.ActiveProfile.ProfileId);
        Assert.Equal(0, _steam.Calls);
    }

    [Fact]
    public async Task ANameMissingFromAnEarlierStartIsFetchedLater()
    {
        _steam.Error = new SteamApiException("Steam returned HTTP 500.", 500);
        var first = await Setup().RunAsync(Ct);
        Assert.Equal(ConfiguredProfileOutcome.Added, first.Outcome);
        Assert.Equal(nameof(SteamApiException), first.SummaryProblem);
        Assert.Null(Assert.Single(Profiles()).PersonaName);
        Assert.Equal(A, _database.ActiveProfile.ProfileId);

        _steam.Error = null;
        var second = await Setup().RunAsync(Ct);

        Assert.Equal(ConfiguredProfileOutcome.AlreadyListed, second.Outcome);
        Assert.Equal("Fake name", Assert.Single(Profiles()).PersonaName);
    }

    [Fact]
    public async Task ASteamIdUnknownToSteamIsStillAdded()
    {
        _steam.Summary = null;

        var result = await Setup().RunAsync(Ct);

        Assert.Equal(ConfiguredProfileOutcome.Added, result.Outcome);
        Assert.NotNull(result.SummaryProblem);
        Assert.Null(Assert.Single(Profiles()).PersonaName);
        Assert.Equal(A, _database.ActiveProfile.ProfileId);
    }

    [Fact]
    public async Task ASummaryFetchThatTakesTooLongIsGivenUp()
    {
        _steam.Hang = true;

        var result = await Setup(new RecordingTimeProvider()).RunAsync(Ct);

        Assert.Equal(ConfiguredProfileOutcome.Added, result.Outcome);
        Assert.NotNull(result.SummaryProblem);
        Assert.Equal(A, _database.ActiveProfile.ProfileId);
    }

    [Fact]
    public async Task CancellingTheStartIsNotSwallowed()
    {
        using var source = new CancellationTokenSource();
        _steam.Hang = true;
        _steam.OnCall = source.Cancel;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Setup().RunAsync(source.Token));
    }

    [Fact]
    public async Task WithoutAnApiKeyTheProfileIsAddedWithoutAskingSteam()
    {
        _credentials.KeySet = false;

        var result = await Setup().RunAsync(Ct);

        Assert.Equal(ConfiguredProfileOutcome.Added, result.Outcome);
        Assert.Equal(0, _steam.Calls);
        Assert.Equal(A, _database.ActiveProfile.ProfileId);
    }

    [Fact]
    public async Task WithoutASteamIdNothingIsAddedOrSelected()
    {
        _credentials.SteamId = null;

        var result = await Setup().RunAsync(Ct);

        Assert.Equal(ConfiguredProfileOutcome.NotConfigured, result.Outcome);
        Assert.Empty(Profiles());
        Assert.Null(_database.ActiveProfile.ProfileId);
    }

    [Fact]
    public async Task AMalformedSteamIdIsReportedAndNothingIsAdded()
    {
        _credentials.SteamIdInvalid = true;

        var result = await Setup().RunAsync(Ct);

        Assert.Equal(ConfiguredProfileOutcome.Invalid, result.Outcome);
        Assert.Empty(Profiles());
        Assert.Null(_database.ActiveProfile.ProfileId);
    }

    [Fact]
    public async Task TheSelectionOfAnEarlierRunWinsOverTheConfiguredId()
    {
        _database.AddProfiles(B);
        await new ProfileStore(_database.Factory).SelectAsync(B, Ct);

        await Setup().RunAsync(Ct);

        Assert.Equal(B, _database.ActiveProfile.ProfileId);
    }

    [Fact]
    public async Task TheSelectionIsRestoredAndAMissingNameFetchedWithoutAConfiguredId()
    {
        var store = new ProfileStore(_database.Factory);
        await store.AddAsync(new Profile { ProfileId = B, AddedAt = DateTime.UtcNow }, Ct);
        await store.SelectAsync(B, Ct);
        _credentials.SteamId = null;

        await Setup().RunAsync(Ct);

        Assert.Equal(B, _database.ActiveProfile.ProfileId);
        Assert.Equal("Fake name", Assert.Single(Profiles()).PersonaName);
    }

    [Fact]
    public async Task AProfileAlreadySelectedStaysSelected()
    {
        _database.AddProfiles(B);
        _database.ActiveProfile.Switch(B);

        await Setup().RunAsync(Ct);

        Assert.Equal(B, _database.ActiveProfile.ProfileId);
        Assert.Equal(2, Profiles().Count);
    }

    internal sealed class FakeCredentials : ISteamCredentialResolver
    {
        public bool KeySet { get; set; } = true;

        public string? SteamId { get; set; }

        public bool SteamIdInvalid { get; set; }

        public SecretResolution ResolveApiKey() =>
            KeySet ? SecretResolution.Valid("fake-key", "test") : SecretResolution.NotSet;

        public SecretResolution ResolveSteamId() =>
            SteamIdInvalid ? SecretResolution.Invalid("test")
            : SteamId is null ? SecretResolution.NotSet
            : SecretResolution.Valid(SteamId, "test");
    }

    internal sealed class FakeSteam : ISteamApiClient
    {
        public PlayerSummary? Summary { get; set; } = new("Fake name", "https://example.invalid/a.jpg");

        public Exception? Error { get; set; }

        public bool Hang { get; set; }

        public Action? OnCall { get; set; }

        public int Calls { get; private set; }

        public async Task<PlayerSummary?> GetPlayerSummaryAsync(string steamId, CancellationToken cancellationToken = default)
        {
            Calls++;
            OnCall?.Invoke();
            if (Hang)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            return Error is null ? Summary : throw Error;
        }

        public Task<IReadOnlyList<OwnedGame>> GetOwnedGamesAsync(string steamId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<AchievementsResult> GetPlayerAchievementsAsync(
            string steamId, int appId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<SteamResult<GameSchema>> GetSchemaForGameAsync(int appId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<SteamResult<IReadOnlyList<GlobalAchievementPercentage>>> GetGlobalAchievementPercentagesAsync(
            int appId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
