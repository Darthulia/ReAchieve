using ReAchieve.Core.Configuration;
using Xunit;

namespace ReAchieve.Tests.Configuration;

public class SteamCredentialResolverTests
{
    // Fake values are built at runtime so no literal ever looks like a real key or SteamID.
    private static string FakeKey(char c) => new string(c, 16) + new string(c, 16);

    private static string FakeSteamId(char digit) => "7656119" + new string(digit, 10);

    private sealed class FakeSource(string name, string? key, string? steamId) : ISteamSecretSource
    {
        public string Name { get; } = name;

        public string? GetApiKey() => key;

        public string? GetSteamId() => steamId;
    }

    private static SteamCredentialResolver Resolver(params ISteamSecretSource[] sources) => new(sources);

    [Fact]
    public void NoSources_IsNotSet()
    {
        var r = Resolver();

        Assert.Equal(SecretStatus.NotSet, r.ResolveApiKey().Status);
        Assert.Equal(SecretStatus.NotSet, r.ResolveSteamId().Status);
    }

    [Fact]
    public void NullValue_IsNotSet()
    {
        var r = Resolver(new FakeSource("a", null, null));

        Assert.Equal(SecretStatus.NotSet, r.ResolveApiKey().Status);
        Assert.Equal(SecretStatus.NotSet, r.ResolveSteamId().Status);
    }

    [Fact]
    public void EmptyPlaceholder_IsNotSet()
    {
        var r = Resolver(new FakeSource("a", "", ""));

        Assert.Equal(SecretStatus.NotSet, r.ResolveApiKey().Status);
        Assert.Equal(SecretStatus.NotSet, r.ResolveSteamId().Status);
    }

    [Fact]
    public void ValidValues_AreReturnedWithSourceName()
    {
        var key = FakeKey('a');
        var id = FakeSteamId('1');
        var r = Resolver(new FakeSource("src", key, id));

        var k = r.ResolveApiKey();
        var s = r.ResolveSteamId();

        Assert.Equal(SecretStatus.Valid, k.Status);
        Assert.Equal(key, k.Value);
        Assert.Equal("src", k.Source);
        Assert.Equal(SecretStatus.Valid, s.Status);
        Assert.Equal(id, s.Value);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("   ")]
    public void MalformedKey_IsInvalid_NotNotSet(string bad)
    {
        var r = Resolver(new FakeSource("a", bad, null));

        var k = r.ResolveApiKey();

        Assert.Equal(SecretStatus.Invalid, k.Status);
        Assert.Null(k.Value);
    }

    [Fact]
    public void MalformedSteamId_IsInvalid()
    {
        var r = Resolver(new FakeSource("a", null, "12345"));

        Assert.Equal(SecretStatus.Invalid, r.ResolveSteamId().Status);
    }

    [Fact]
    public void FirstSourceWithAValueWins()
    {
        var high = FakeKey('b');
        var low = FakeKey('c');
        var r = Resolver(new FakeSource("high", high, null), new FakeSource("low", low, null));

        var k = r.ResolveApiKey();

        Assert.Equal(high, k.Value);
        Assert.Equal("high", k.Source);
    }

    [Fact]
    public void EmptyHigherSource_FallsThroughToLower()
    {
        var low = FakeKey('c');
        var r = Resolver(new FakeSource("high", "", null), new FakeSource("low", low, null));

        Assert.Equal(low, r.ResolveApiKey().Value);
    }

    [Fact]
    public void InvalidHigherSource_DoesNotFallThrough()
    {
        var r = Resolver(new FakeSource("high", "bad", null), new FakeSource("low", FakeKey('c'), null));

        var k = r.ResolveApiKey();

        Assert.Equal(SecretStatus.Invalid, k.Status);
        Assert.Equal("high", k.Source);
    }

    [Fact]
    public void KeyAndSteamId_ResolveIndependently()
    {
        var key = FakeKey('d');
        var id = FakeSteamId('2');
        var r = Resolver(new FakeSource("high", key, null), new FakeSource("low", null, id));

        Assert.Equal("high", r.ResolveApiKey().Source);
        Assert.Equal("low", r.ResolveSteamId().Source);
    }

    [Fact]
    public void ToString_NeverContainsTheValue()
    {
        var key = FakeKey('e');
        var r = Resolver(new FakeSource("src", key, null));

        Assert.DoesNotContain(key, r.ResolveApiKey().ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void NoException_ContainsTheValue()
    {
        var bad = "not-a-key-" + FakeKey('f');
        var r = Resolver(new FakeSource("src", bad, null));

        var k = r.ResolveApiKey();

        Assert.DoesNotContain(bad, k.ToString(), StringComparison.Ordinal);
    }
}
