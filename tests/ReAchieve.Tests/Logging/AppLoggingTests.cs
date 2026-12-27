using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ReAchieve.Infrastructure.Configuration;
using ReAchieve.Infrastructure.Logging;
using Xunit;

namespace ReAchieve.Tests.Logging;

public class AppLoggingTests : IDisposable
{
    private static readonly string FakeKey = new string('e', 16) + new string('f', 16);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "steam-dash-test-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void DataRoot_DefaultsToAFolderUnderLocalAppData()
    {
        var root = DataRoot.Resolve((string?)null);

        Assert.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), root, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(root, DataRoot.Resolve("  "));
    }

    [Fact]
    public void DataRoot_ConfiguredAbsoluteValueWins()
    {
        Assert.Equal(_root, DataRoot.Resolve(_root));
    }

    [Fact]
    public void DataRoot_RelativeValue_IsResolvedUnderLocalAppData_NeverAgainstTheWorkingDirectory()
    {
        var root = DataRoot.Resolve("relative-data");

        Assert.StartsWith(DataRoot.Resolve((string?)null) + Path.DirectorySeparatorChar, root, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Directory.GetCurrentDirectory(), root, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DataRoot_RelativeValueCannotEscapeTheDefaultRootUpwards()
    {
        Assert.Equal(DataRoot.Resolve((string?)null), DataRoot.Resolve("."));
        Assert.Equal(DataRoot.Resolve((string?)null), DataRoot.Resolve(".."));
        Assert.StartsWith(DataRoot.Resolve((string?)null), DataRoot.Resolve(Path.Combine("..", "..", "elsewhere")), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DataRoot_ReadFromConfigurationKey()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [DataRoot.ConfigurationKey] = _root }).Build();

        Assert.Equal(_root, DataRoot.Resolve(config));
    }

    [Fact]
    public void FileLogging_WritesDailyRollingFileInDataRoot_InformationAndUp_WithSecretsRedacted()
    {
        var provider = new ServiceCollection()
            .AddLogging(b => b.AddAppLogging(_root))
            .BuildServiceProvider();

        var logger = provider.GetRequiredService<ILogger<AppLoggingTests>>();
        logger.LogDebug("debug line must not be written");
        logger.LogInformation("info line for {Url}", "https://example.test/p?key=" + FakeKey + "&appid=1");
        provider.Dispose();

        var logDir = Path.Combine(_root, "logs");
        var file = Assert.Single(Directory.GetFiles(logDir));
        Assert.Matches(@"reachieve-\d{8}\.log$", file);
        var text = File.ReadAllText(file);
        Assert.Contains("info line", text);
        Assert.DoesNotContain("debug line", text);
        Assert.DoesNotContain(FakeKey, text);
        Assert.Contains("appid=1", text);
    }

    [Fact]
    public void Retention_DeletesLogFilesOlderThanFourteenDays_EvenWhenFewerThanFourteenFilesExist()
    {
        var logDir = Path.Combine(_root, "logs");
        Directory.CreateDirectory(logDir);
        var old = Path.Combine(logDir, "reachieve-20200101.log");
        var recent = Path.Combine(logDir, "reachieve-" + DateTime.Now.AddDays(-3).ToString("yyyyMMdd") + ".log");
        File.WriteAllText(old, "old");
        File.WriteAllText(recent, "recent");
        File.SetLastWriteTime(old, DateTime.Now.AddDays(-400));
        File.SetLastWriteTime(recent, DateTime.Now.AddDays(-3));

        var provider = new ServiceCollection().AddLogging(b => b.AddAppLogging(_root)).BuildServiceProvider();
        provider.GetRequiredService<ILogger<AppLoggingTests>>().LogInformation("trigger");
        provider.Dispose();

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(recent));
        Assert.Equal(14, AppLogging.RetentionDays);
    }
}
