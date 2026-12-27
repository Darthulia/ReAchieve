using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;
using ReAchieve.Infrastructure.Persistence;
using Xunit;

namespace ReAchieve.Tests.Persistence;

public sealed class AppDbContextModelTests
{
    [Fact]
    public void EveryEntityWithAProfileIdIsProfileOwnedAndFiltered_AndNoOtherEntityIsFiltered()
    {
        using var db = new TestDatabase();
        using var context = db.Factory.CreateWithoutProfile();

        var entityTypes = context.Model.GetEntityTypes().ToList();
        Assert.NotEmpty(entityTypes);

        foreach (var entityType in entityTypes)
        {
            var owned = typeof(IProfileOwned).IsAssignableFrom(entityType.ClrType);
            var isProfileTable = entityType.ClrType == typeof(Profile);
            var hasProfileIdColumn = entityType.FindProperty(nameof(IProfileOwned.ProfileId)) is not null;
            var filters = entityType.GetDeclaredQueryFilters().ToList();

            if (owned)
            {
                var filter = Assert.Single(filters);
                Assert.Equal(ProfileIsolation.FilterName, filter.Key);
            }
            else
            {
                Assert.Empty(filters);
                // Only the profile list itself may have a ProfileId without being profile-owned.
                Assert.True(!hasProfileIdColumn || isProfileTable, $"{entityType.ClrType.Name} has a ProfileId but is not IProfileOwned.");
            }
        }
    }

    [Fact]
    public void TheProfileOwnedTablesOfSpec55And56AreAllInTheModel()
    {
        using var db = new TestDatabase();
        using var context = db.Factory.CreateWithoutProfile();

        Type[] expected = [typeof(Game), typeof(GameAchievement), typeof(GameSnapshot), typeof(Notification), typeof(RefreshLog)];
        var owned = context.Model.GetEntityTypes().Select(e => e.ClrType).Where(typeof(IProfileOwned).IsAssignableFrom).ToHashSet();

        Assert.True(owned.SetEquals(expected));
    }

    [Fact]
    public void TheMigrationsMatchTheModel()
    {
        using var db = new TestDatabase();
        using var context = db.Factory.CreateWithoutProfile();

        Assert.Empty(context.Database.GetPendingMigrations());
        Assert.False(context.Database.HasPendingModelChanges());
    }

    [Fact]
    public void IgnoreQueryFiltersIsOnlyUsedInTheMarkedOptOut()
    {
        var offenders = SourceFiles()
            .Where(f => File.ReadAllText(f).Contains("IgnoreQueryFilters", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToList();

        Assert.Equal(["ProfileIsolation.cs"], offenders);
    }

    /// <summary>
    /// Calls that read or write without the profile filter: raw SQL, unmapped SQL queries, and EF's own
    /// re-read of a row by key (GetDatabaseValues, Reload), which ignores query filters.
    /// </summary>
    [Theory]
    [InlineData(@"\bExecuteSql\w*\s*\(")]
    [InlineData(@"\bSqlQuery\w*\s*[<(]")]
    [InlineData(@"\bGetDatabaseValues(Async)?\s*\(")]
    [InlineData(@"\.Reload(Async)?\s*\(")]
    public void CallsThatBypassTheProfileFilterAreNotUsedInSource(string pattern)
    {
        var regex = new System.Text.RegularExpressions.Regex(pattern);
        var offenders = SourceFiles()
            .Where(f => Path.GetFileName(f) != "ProfileIsolation.cs" && regex.IsMatch(File.ReadAllText(f)))
            .Select(Path.GetFileName)
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void TheSourceScanSeesRazorFiles()
    {
        Assert.Contains(SourceFiles(), f => f.EndsWith(".razor", StringComparison.Ordinal));
    }

    private static IEnumerable<string> SourceFiles()
    {
        var src = Path.Combine(RepositoryRoot(), "src");
        string[] patterns = ["*.cs", "*.razor", "*.cshtml"];
        return patterns
            .SelectMany(p => Directory.EnumerateFiles(src, p, SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();
    }

    [Fact]
    public void TheDatabaseFileLivesInTheDataRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "fake-data-root");

        var path = AppDatabase.GetDatabasePath(root);

        Assert.Equal(Path.Combine(root, AppDatabase.FileName), path);
        Assert.EndsWith(".db", path, StringComparison.Ordinal);
    }

    [Fact]
    public void AddAppDatabase_RegistersOneActiveProfileAndTheFactory()
    {
        var root = Path.Combine(Path.GetTempPath(), "fake-data-root-" + Guid.NewGuid().ToString("N"));
        var services = new ServiceCollection();

        services.AddAppDatabase(root);
        using var provider = services.BuildServiceProvider();

        var state = provider.GetRequiredService<ActiveProfileState>();
        Assert.Same(state, provider.GetRequiredService<IActiveProfile>());
        var factory = provider.GetRequiredService<IAppDbContextFactory>();
        using var context = factory.CreateWithoutProfile();
        Assert.Contains(AppDatabase.FileName, context.Database.GetConnectionString(), StringComparison.Ordinal);
        Assert.False(Directory.Exists(root), "Registering must not touch the disk.");
    }

    [Fact]
    public void AppDatabaseConfigurationUsesTheDataRootSetting()
    {
        var root = Path.Combine(Path.GetTempPath(), "fake-data-root");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DataRoot"] = root })
            .Build();

        Assert.Equal(Path.Combine(root, AppDatabase.FileName), AppDatabase.GetDatabasePath(configuration));
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ReAchieve.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
