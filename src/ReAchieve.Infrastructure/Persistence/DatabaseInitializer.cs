using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ReAchieve.Infrastructure.Persistence;

/// <summary>
/// Creates the data root and brings the database up to date at startup (SPEC 5.5). A lost database means lost
/// history (R7), so this only ever applies forward migrations: an existing database is never deleted, recreated or
/// downgraded, and one that cannot be migrated stops the app with the file as it was.
/// </summary>
public sealed partial class DatabaseInitializer(
    IAppDbContextFactory factory, string dataRoot, ILogger<DatabaseInitializer> logger)
{
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(dataRoot);
        var path = AppDatabase.GetDatabasePath(dataRoot);
        var isNew = !File.Exists(path);

        await using var context = factory.CreateWithoutProfile();

        var applied = (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
        var known = context.Database.GetMigrations().ToList();
        if (applied.Except(known, StringComparer.Ordinal).Any())
        {
            throw new InvalidOperationException(
                $"The database at '{path}' was written by a newer version of the app. Run that version; the file was not changed.");
        }

        // Migrate only when needed, so a normal start does not take EF's migration lock.
        var pending = known.Except(applied, StringComparer.Ordinal).Count();
        if (pending == 0)
        {
            return;
        }

        if (isNew)
        {
            LogCreating(logger, path);
        }
        else
        {
            LogMigrating(logger, pending, path);
        }

        await context.Database.MigrateAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "No database found; creating a new one at {Path}")]
    private static partial void LogCreating(ILogger logger, string path);

    [LoggerMessage(Level = LogLevel.Information, Message = "Applying {Count} database migration(s) to {Path}")]
    private static partial void LogMigrating(ILogger logger, int count, string path);
}
