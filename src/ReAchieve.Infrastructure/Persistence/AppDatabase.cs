using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using ReAchieve.Infrastructure.Configuration;

namespace ReAchieve.Infrastructure.Persistence;

/// <summary>Where the database lives: one SQLite file directly in the data root, outside the repo (SPEC 5.5).</summary>
public static class AppDatabase
{
    public const string FileName = "reachieve.db";

    public static string GetDatabasePath(string dataRoot) => Path.Combine(dataRoot, FileName);

    public static string GetDatabasePath(IConfiguration configuration) => GetDatabasePath(DataRoot.Resolve(configuration));

    public static string GetConnectionString(string dataRoot) =>
        new SqliteConnectionStringBuilder { DataSource = GetDatabasePath(dataRoot) }.ToString();
}
