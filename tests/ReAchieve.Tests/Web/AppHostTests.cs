using Microsoft.Extensions.DependencyInjection;
using ReAchieve.Core.Configuration;
using ReAchieve.Infrastructure.Configuration;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Infrastructure.Secrets;
using ReAchieve.Web.Hosting;
using ReAchieve.Web.Setup;
using Xunit;

namespace ReAchieve.Tests.Web;

/// <summary>
/// The app's services, built as the program builds them but never started, with a temporary data root and no key, so
/// nothing calls Steam. A missing registration would otherwise show only when a page is opened.
/// </summary>
public sealed class AppHostTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EveryViewModelAPageAsksForCanBeCreated()
    {
        var folder = Directory.CreateTempSubdirectory("sad-host-");
        try
        {
            await using (var app = Build(folder.FullName))
            {
                await using var scope = app.Services.CreateAsyncScope();
                var models = typeof(AppHost).Assembly.GetTypes()
                    .Where(t => t.Name.EndsWith("ViewModel", StringComparison.Ordinal) && t.IsClass)
                    .ToList();

                Assert.NotEmpty(models);
                Assert.All(models, t => Assert.NotNull(scope.ServiceProvider.GetRequiredService(t)));
                Assert.NotNull(scope.ServiceProvider.GetRequiredService<SetupStatusService>());
            }
        }
        finally
        {
            AppFolder.TryDelete(folder);
        }
    }

    // The desktop build saved the key from a plain service collection; the web app must still decrypt it (#166).
    [Fact]
    public async Task AKeySavedWithoutTheWebHostIsReadByTheWebApp()
    {
        var key = new string('b', 32);
        var folder = Directory.CreateTempSubdirectory("sad-key-");
        try
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSteamCredentials();
            services.AddAppDatabase(Path.Combine(folder.FullName, "data"));
            services.AddStoredApiKey(Path.Combine(folder.FullName, "keys"));
            await using (var desktop = services.BuildServiceProvider())
            {
                await desktop.GetRequiredService<DatabaseInitializer>().InitializeAsync(Ct);
                await desktop.GetRequiredService<IApiKeyStore>().SaveAsync(key, Ct);
            }

            await using var web = Build(folder.FullName);

            Assert.Equal(key, web.Services.GetRequiredService<DataProtectionApiKeyStore>().GetApiKey());
        }
        finally
        {
            AppFolder.TryDelete(folder);
        }
    }

    [Fact]
    public void OnlyOneInstanceCanHoldTheName()
    {
        var name = $@"Local\sad-test-{Guid.NewGuid():N}";

        using (var first = SingleInstance.TryAcquire(name))
        {
            Assert.NotNull(first);
            Assert.Null(SingleInstance.TryAcquire(name));
        }

        using var next = SingleInstance.TryAcquire(name);
        Assert.NotNull(next);
    }

    [Fact]
    public void OnlyTheDefaultDataRootUsesTheDefaultInstanceName()
    {
        var root = DataRoot.Resolve((string?)null);
        var other = SingleInstance.NameFor(Path.Combine(root, "other"));

        Assert.Equal(SingleInstance.DefaultName, SingleInstance.NameFor(root + Path.DirectorySeparatorChar));
        Assert.NotEqual(SingleInstance.DefaultName, other);
        Assert.Equal(other, SingleInstance.NameFor(Path.Combine(root, "OTHER")));
    }

    private static Microsoft.AspNetCore.Builder.WebApplication Build(string folder) => AppHost.Build(
    [
        "--environment=Production",
        $"--DataRoot={Path.Combine(folder, "data")}",
        $"--KeyRingPath={Path.Combine(folder, "keys")}",
        "--Steam:ApiKey=",
        "--Steam:SteamId=",
    ]);

    private static class AppFolder
    {
        public static void TryDelete(DirectoryInfo folder) => Hosting.AppProcess.TryDelete(folder);
    }
}
