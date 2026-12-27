using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Tests.Refresh;
using Xunit;

namespace ReAchieve.Tests.Persistence;

public sealed class DatabaseBackupTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sad-backup-" + Guid.NewGuid().ToString("N"));
    private readonly string _target;

    public DatabaseBackupTests()
    {
        _target = Path.Combine(_root, "copies");
        Directory.CreateDirectory(_root);
        Execute(AppDatabase.GetDatabasePath(_root), "PRAGMA journal_mode=WAL; CREATE TABLE T (V INTEGER); INSERT INTO T VALUES (1), (2), (3);");
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private DatabaseBackup NewBackup(string? dataRoot = null) =>
        new(dataRoot ?? _root, TimeProvider.System, NullLogger<DatabaseBackup>.Instance);

    private static long Execute(string path, string sql)
    {
        using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar() is long value ? value : 0;
    }

    [Fact]
    public async Task TheCopyOpensAndHoldsTheSameRows()
    {
        var result = await NewBackup().BackUpAsync(_target, Ct);

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(_target, Path.GetDirectoryName(result.FilePath));
        Assert.Equal(3, Execute(result.FilePath!, "SELECT COUNT(*) FROM T"));
        Assert.Single(Directory.GetFiles(_target));
    }

    [Fact]
    public async Task AnExistingFileIsNotOverwritten()
    {
        var clock = new FakeClock();
        var backup = new DatabaseBackup(_root, clock, NullLogger<DatabaseBackup>.Instance);
        var first = await backup.BackUpAsync(_target, Ct);
        Execute(AppDatabase.GetDatabasePath(_root), "INSERT INTO T VALUES (4)");

        var second = await backup.BackUpAsync(_target, Ct);

        Assert.True(second.Succeeded, second.Error);
        Assert.NotEqual(first.FilePath, second.FilePath);
        Assert.Equal(3, Execute(first.FilePath!, "SELECT COUNT(*) FROM T"));
        Assert.Equal(4, Execute(second.FilePath!, "SELECT COUNT(*) FROM T"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative\\folder")]
    public async Task AFolderThatIsNotAFullPathIsRefused(string folder)
    {
        var result = await NewBackup().BackUpAsync(folder, Ct);

        Assert.False(result.Succeeded);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public async Task AFolderThatCannotBeCreatedFails()
    {
        var file = Path.Combine(_root, "a-file");
        await File.WriteAllTextAsync(file, "x", Ct);

        var result = await NewBackup().BackUpAsync(file, Ct);

        Assert.False(result.Succeeded);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public async Task AMissingDatabaseFailsAndCreatesNothing()
    {
        var empty = Path.Combine(_root, "empty");

        var result = await NewBackup(empty).BackUpAsync(_target, Ct);

        Assert.False(result.Succeeded);
        Assert.False(File.Exists(AppDatabase.GetDatabasePath(empty)));
        Assert.Empty(Directory.GetFiles(_target));
    }

    [Fact]
    public void TheDefaultFolderIsInTheDataRoot() =>
        Assert.Equal(Path.Combine(_root, "backups"), NewBackup().DefaultFolder);
}
