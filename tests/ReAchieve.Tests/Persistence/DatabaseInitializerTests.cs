using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ReAchieve.Core.Domain;
using ReAchieve.Infrastructure.Persistence;
using Xunit;

namespace ReAchieve.Tests.Persistence;

/// <summary>
/// Startup creation and migration (SPEC 5.5, R7; issue #14). Real files, always in a fresh folder under the temp
/// directory, never the real data root.
/// </summary>
public sealed class DatabaseInitializerTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "steam-ach-tests-" + Guid.NewGuid().ToString("N"));

    private string DataRootPath => Path.Combine(_temp, "nested", "data");

    private string DatabasePath => AppDatabase.GetDatabasePath(DataRootPath);

    public void Dispose()
    {
        using (var connection = new SqliteConnection(AppDatabase.GetConnectionString(DataRootPath)))
        {
            SqliteConnection.ClearPool(connection);
        }

        if (Directory.Exists(_temp))
        {
            Directory.Delete(_temp, recursive: true);
        }
    }

    [Fact]
    public async Task CreatesTheDataRootAndAMigratedDatabase()
    {
        await using var provider = BuildProvider();

        await InitializeAsync(provider);

        Assert.True(File.Exists(DatabasePath));
        await using var context = CreateContext(provider);
        Assert.NotEmpty(await context.Database.GetAppliedMigrationsAsync(TestContext.Current.CancellationToken));
        Assert.Empty(await context.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ASecondStartKeepsTheExistingData()
    {
        await using var provider = BuildProvider();
        await InitializeAsync(provider);
        await AddFakeProfileAsync(provider);

        await InitializeAsync(provider);

        await using var context = CreateContext(provider);
        Assert.Equal(1, await context.Profiles.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AFileThatIsNotADatabaseStopsStartupAndIsLeftUntouched()
    {
        Directory.CreateDirectory(DataRootPath);
        var content = Encoding.ASCII.GetBytes(new string('x', 4096));
        await File.WriteAllBytesAsync(DatabasePath, content, TestContext.Current.CancellationToken);
        await using var provider = BuildProvider();

        await Assert.ThrowsAsync<SqliteException>(() => InitializeAsync(provider));

        ClearPools();
        Assert.Equal(content, await File.ReadAllBytesAsync(DatabasePath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ADatabaseFromANewerVersionStopsStartupAndKeepsItsData()
    {
        await using var provider = BuildProvider();
        await InitializeAsync(provider);
        await AddFakeProfileAsync(provider);
        await using (var connection = new SqliteConnection(AppDatabase.GetConnectionString(DataRootPath)))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText =
                "INSERT INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ('99990101000000_FromTheFuture', '99.0.0')";
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => InitializeAsync(provider));

        Assert.Contains("newer version", error.Message, StringComparison.Ordinal);
        await using var context = CreateContext(provider);
        Assert.Equal(1, await context.Profiles.CountAsync(TestContext.Current.CancellationToken));
    }

    private ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAppDatabase(DataRootPath);
        return services.BuildServiceProvider();
    }

    private static Task InitializeAsync(IServiceProvider provider) =>
        provider.GetRequiredService<DatabaseInitializer>().InitializeAsync(TestContext.Current.CancellationToken);

    private static AppDbContext CreateContext(IServiceProvider provider) =>
        provider.GetRequiredService<IAppDbContextFactory>().CreateWithoutProfile();

    private static async Task AddFakeProfileAsync(IServiceProvider provider)
    {
        await using var context = CreateContext(provider);
        context.Profiles.Add(new Profile { ProfileId = TestDatabase.ProfileA, PersonaName = "Fake", AddedAt = DateTime.UtcNow });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private void ClearPools()
    {
        using var connection = new SqliteConnection(AppDatabase.GetConnectionString(DataRootPath));
        SqliteConnection.ClearPool(connection);
    }
}
