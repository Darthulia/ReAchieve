using ReAchieve.Core.Configuration;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Steam;
using ReAchieve.Web.ViewModels;
using Xunit;

namespace ReAchieve.Tests.Configuration;

public sealed class ApiKeyServiceTests
{
    private readonly FakeTester _tester = new();
    private readonly FakeStore _store = new();

    private static string FakeKey(char c) => new(c, 32);

    [Fact]
    public async Task AnAcceptedKeyReplacesTheOldOne()
    {
        _store.Value = FakeKey('a');

        var result = await Service().SaveAsync(FakeKey('b'), TestContext.Current.CancellationToken);

        Assert.Equal(ApiKeySaveResult.Saved, result);
        Assert.Equal(FakeKey('b'), _store.Value);
    }

    [Theory]
    [InlineData(ApiKeyTestResult.Rejected, ApiKeySaveResult.Rejected)]
    [InlineData(ApiKeyTestResult.Unavailable, ApiKeySaveResult.TestFailed)]
    public async Task AFailedTestKeepsTheOldKey(ApiKeyTestResult test, ApiKeySaveResult expected)
    {
        _store.Value = FakeKey('a');
        _tester.Result = test;

        var result = await Service().SaveAsync(FakeKey('b'), TestContext.Current.CancellationToken);

        Assert.Equal(expected, result);
        Assert.Equal(FakeKey('a'), _store.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    public async Task AnInvalidFormatIsRefusedWithoutACall(string? key)
    {
        var result = await Service().SaveAsync(key, TestContext.Current.CancellationToken);

        Assert.Equal(ApiKeySaveResult.InvalidFormat, result);
        Assert.Equal(0, _tester.Calls);
        Assert.Null(_store.Value);
    }

    [Theory]
    [InlineData(ApiKeyTestResult.Accepted)]
    [InlineData(ApiKeyTestResult.Rejected)]
    public async Task TheViewModelEmptiesTheFieldAndNeverExposesTheValue(ApiKeyTestResult test)
    {
        _tester.Result = test;
        var viewModel = new ApiKeyViewModel(Service(), _store, new NoCredentials()) { NewKey = " " + FakeKey('c') + " " };

        await viewModel.SubmitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, _tester.Calls);
        Assert.Empty(viewModel.NewKey);
        foreach (var property in typeof(ApiKeyViewModel).GetProperties())
        {
            Assert.DoesNotContain(FakeKey('c'), $"{property.GetValue(viewModel)}", StringComparison.Ordinal);
        }
    }

    private ApiKeyService Service() => new(_tester, _store, new NoProfile(), new NoCredentials());

    private sealed class FakeTester : ISteamApiKeyTester
    {
        public ApiKeyTestResult Result { get; set; } = ApiKeyTestResult.Accepted;

        public int Calls { get; private set; }

        public Task<ApiKeyTestResult> TestApiKeyAsync(string apiKey, string? steamId, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(Result);
        }
    }

    private sealed class FakeStore : IApiKeyStore
    {
        public string? Value { get; set; }

        public StoredKeyState ReadState() => Value is null ? StoredKeyState.None : StoredKeyState.Readable;

        public Task SaveAsync(string apiKey, CancellationToken cancellationToken = default)
        {
            Value = apiKey;
            return Task.CompletedTask;
        }
    }

    private sealed class NoProfile : IActiveProfile
    {
        public string? ProfileId => null;
    }

    private sealed class NoCredentials : ISteamCredentialResolver
    {
        public SecretResolution ResolveApiKey() => SecretResolution.NotSet;

        public SecretResolution ResolveSteamId() => SecretResolution.NotSet;
    }
}
