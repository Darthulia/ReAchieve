using ReAchieve.Infrastructure.Persistence;
using Xunit;

namespace ReAchieve.Tests.Persistence;

public sealed class ProfileStoreTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task ItSaysWhetherAProfileIsInTheList()
    {
        var store = new ProfileStore(_database.Factory);
        _database.AddProfiles(TestDatabase.ProfileA);

        Assert.True(await store.ExistsAsync(TestDatabase.ProfileA, TestContext.Current.CancellationToken));
        Assert.False(await store.ExistsAsync(TestDatabase.ProfileB, TestContext.Current.CancellationToken));
    }
}
