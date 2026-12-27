using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using ReAchieve.Core.Stores;

namespace ReAchieve.Infrastructure.Persistence;

/// <summary>
/// Backup with <c>VACUUM INTO</c>, which reads a consistent state of a live WAL database. Only the database is copied:
/// the Data Protection key ring is not part of it.
/// </summary>
public sealed partial class DatabaseBackup(string dataRoot, TimeProvider clock, ILogger<DatabaseBackup> logger)
    : IDatabaseBackup
{
    public string DefaultFolder { get; } = Path.Combine(dataRoot, "backups");

    public async Task<BackupResult> BackUpAsync(string folder, CancellationToken cancellationToken = default)
    {
        var target = folder?.Trim() ?? string.Empty;
        if (!Path.IsPathFullyQualified(target))
        {
            return new(null, "Enter a full folder path, for example one on another drive.");
        }

        try
        {
            var path = await Task.Run(() => Copy(Path.GetFullPath(target)), cancellationToken);
            LogBackedUp(logger, path);
            return new(path, null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SqliteException
            or ArgumentException or NotSupportedException)
        {
            LogFailed(logger, error);
            return new(null, error.Message);
        }
    }

    private string Copy(string folder)
    {
        Directory.CreateDirectory(folder);

        // Written under a temporary name, so a failed copy never looks like a backup.
        var temporary = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".partial");
        try
        {
            var source = new SqliteConnectionStringBuilder
            {
                DataSource = AppDatabase.GetDatabasePath(dataRoot),
                Mode = SqliteOpenMode.ReadWrite,
                Pooling = false,
            };
            using (var connection = new SqliteConnection(source.ToString()))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "VACUUM INTO $path";
                command.Parameters.AddWithValue("$path", temporary);
                command.ExecuteNonQuery();
            }

            var stamp = clock.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            var name = Path.GetFileNameWithoutExtension(AppDatabase.FileName) + "-" + stamp;
            var path = Path.Combine(folder, name + ".db");
            for (var number = 2; File.Exists(path); number++)
            {
                path = Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"{name}-{number}.db"));
            }

            File.Move(temporary, path, overwrite: false);
            return path;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Database backed up to {Path}")]
    private static partial void LogBackedUp(ILogger logger, string path);

    [LoggerMessage(Level = LogLevel.Error, Message = "Database backup failed")]
    private static partial void LogFailed(ILogger logger, Exception error);
}
