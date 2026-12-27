using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Steam;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Tests.Persistence;
using ReAchieve.Tests.Refresh;
using Xunit;

namespace ReAchieve.Tests.Profiles;

/// <summary>Adding, listing and switching profiles (#43).</summary>
public sealed class ProfileServiceTests : IDisposable
{
    private static readonly string A = TestDatabase.ProfileA;
    private static readonly string B = TestDatabase.ProfileB;

    private readonly TestDatabase _database = new();
    private readonly FakeClock _clock = new();
    private readonly ConfiguredProfileSetupTests.FakeCredentials _credentials = new();
    private readonly ConfiguredProfileSetupTests.FakeSteam _steam = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    private ProfileService Service() => new(
        new ProfileStore(_database.Factory), _database.ActiveProfile, _credentials, () => _steam, _clock);

    [Fact]
    public async Task AnAddedProfileIsListedWithNameAndAvatarAndSelectedWhenNoneWas()
    {
        var result = await Service().AddAsync($"  {A} ", Ct);

        Assert.Equal(AddProfileResult.Added, result);
        var profile = Assert.Single(await Service().ListAsync(Ct));
        Assert.Equal(A, profile.ProfileId);
        Assert.Equal("Fake name", profile.PersonaName);
        Assert.Equal("https://example.invalid/a.jpg", profile.AvatarUrl);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, profile.AddedAt);
        Assert.True(profile.IsSelected);
        Assert.Equal(A, _database.ActiveProfile.ProfileId);
    }

    [Fact]
    public async Task AddingDoesNotChangeTheSelection()
    {
        await Service().AddAsync(A, Ct);
        await Service().AddAsync(B, Ct);

        Assert.Equal(A, _database.ActiveProfile.ProfileId);
    }

    [Fact]
    public async Task ADuplicateIsRejectedWithoutAskingSteam()
    {
        _database.AddProfiles(A);

        Assert.Equal(AddProfileResult.Duplicate, await Service().AddAsync(A, Ct));
        Assert.Single(await Service().ListAsync(Ct));
        Assert.Equal(0, _steam.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("12345")]
    [InlineData("not a steam id")]
    public async Task AnInvalidIdIsRejected(string? text)
    {
        Assert.Equal(AddProfileResult.Invalid, await Service().AddAsync(text, Ct));
        Assert.Empty(await Service().ListAsync(Ct));
        Assert.Equal(0, _steam.Calls);
    }

    [Fact]
    public async Task AnIdUnknownToSteamIsRejected()
    {
        _steam.Summary = null;

        Assert.Equal(AddProfileResult.UnknownProfile, await Service().AddAsync(A, Ct));
        Assert.Empty(await Service().ListAsync(Ct));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFailedSummaryFetchStillAddsTheProfile(bool keySet)
    {
        _credentials.KeySet = keySet;
        _steam.Error = new SteamApiException("Steam returned HTTP 500.", 500);

        Assert.Equal(AddProfileResult.AddedWithoutName, await Service().AddAsync(A, Ct));
        Assert.Null(Assert.Single(await Service().ListAsync(Ct)).PersonaName);
    }

    [Fact]
    public async Task SwitchingIsRememberedAndDeletesNothing()
    {
        _database.AddProfiles(A, B);
        foreach (var id in new[] { A, B })
        {
            using var context = _database.Factory.CreateForProfile(id);
            context.Games.Add(new Game { AppId = 440, Name = "Fake game " + id[^1] });
            context.SaveChanges();
        }

        Assert.True(await Service().SwitchAsync(A, Ct));
        Assert.True(await Service().SwitchAsync(B, Ct));

        Assert.Equal(B, _database.ActiveProfile.ProfileId);
        Assert.Equal(B, Assert.Single(await Service().ListAsync(Ct), p => p.IsSelected).ProfileId);
        foreach (var id in new[] { A, B })
        {
            using var context = _database.Factory.CreateForProfile(id);
            Assert.Equal("Fake game " + id[^1], context.Games.AsNoTracking().Single().Name);
        }
    }

    [Fact]
    public async Task SwitchingToAProfileThatIsNotListedDoesNothing()
    {
        await Service().AddAsync(A, Ct);

        Assert.False(await Service().SwitchAsync(B, Ct));
        Assert.Equal(A, _database.ActiveProfile.ProfileId);
        Assert.True(Assert.Single(await Service().ListAsync(Ct)).IsSelected);
    }
}
