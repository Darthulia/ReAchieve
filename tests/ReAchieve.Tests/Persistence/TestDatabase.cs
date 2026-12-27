using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Domain;
using ReAchieve.Infrastructure.Persistence;

namespace ReAchieve.Tests.Persistence;

/// <summary>
/// An in-memory SQLite database, migrated with the real migrations, that lives as long as this object.
/// Profile ids are fake and built at runtime so no literal in the repo looks like a real SteamID64.
/// </summary>
internal sealed class TestDatabase : IDisposable
{
    public static readonly string ProfileA = FakeSteamId('1');

    public static readonly string ProfileB = FakeSteamId('2');

    private readonly SqliteConnection _connection;

    public TestDatabase()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        Options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        ActiveProfile = new ActiveProfileState();
        Factory = new AppDbContextFactory(Options, ActiveProfile);

        using var context = Factory.CreateWithoutProfile();
        context.Database.Migrate();
    }

    public DbContextOptions<AppDbContext> Options { get; }

    public ActiveProfileState ActiveProfile { get; }

    public AppDbContextFactory Factory { get; }

    public static string FakeSteamId(char digit) => "7656119" + new string(digit, 10);

    public void AddProfiles(params string[] profileIds)
    {
        using var context = Factory.CreateWithoutProfile();
        foreach (var id in profileIds)
        {
            context.Profiles.Add(new Profile { ProfileId = id, PersonaName = "Fake " + id[^1], AddedAt = DateTime.UtcNow });
        }

        context.SaveChanges();
    }

    /// <summary>
    /// Every row of every table as text, except what an aborted refresh may still write: the refresh log and the
    /// "refresh failed" messages.
    /// </summary>
    public string Dump()
    {
        var tables = Read("SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite%' ORDER BY name");
        var text = new StringBuilder();
        foreach (var table in tables.Where(t => t != "RefreshLogs"))
        {
            var filter = table == "Notifications" ? " WHERE Type <> 'RefreshFailed'" : string.Empty;
            text.AppendLine(table);
            foreach (var row in Read($"SELECT * FROM \"{table}\"{filter}").Order(StringComparer.Ordinal))
            {
                text.AppendLine(row);
            }
        }

        return text.ToString();
    }

    public void Dispose() => _connection.Dispose();

    private List<string> Read(string sql)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read())
        {
            var values = new object[reader.FieldCount];
            reader.GetValues(values);
            rows.Add(string.Join('|', values.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture))));
        }

        return rows;
    }
}
