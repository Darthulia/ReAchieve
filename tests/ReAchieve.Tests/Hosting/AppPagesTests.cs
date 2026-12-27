using System.Diagnostics;
using System.Net;
using Xunit;

namespace ReAchieve.Tests.Hosting;

/// <summary>
/// The built app as a child process with a made-up key, an empty data root and no profile, so nothing calls Steam:
/// the key never reaches the browser, and a wrong address gets a friendly page.
/// </summary>
public sealed class AppPagesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PagesNeverContainTheKeyAndAnUnknownAddressIsFriendly()
    {
        var key = new string('a', 16) + new string('7', 16);
        var folder = Directory.CreateTempSubdirectory("sad-pages-");
        var port = AppProcess.FreePort();
        using var app = Start(folder.FullName, port, key);
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
            await AppProcess.WaitUntilListeningAsync(app, http);

            foreach (var path in new[] { "", "configure", "settings", "games", "notifications" })
            {
                using var response = await http.GetAsync(path, Ct);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.DoesNotContain(key, await response.Content.ReadAsStringAsync(Ct));
            }

            using var missing = await http.GetAsync("no-such-page", Ct);
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            Assert.Contains("Page not found", await missing.Content.ReadAsStringAsync(Ct));
        }
        finally
        {
            await AppProcess.StopAsync(app);
            AppProcess.TryDelete(folder);
        }
    }

    private static Process Start(string folder, int port, string key)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "ReAchieve.dll"));

        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        start.Environment["DOTNET_ENVIRONMENT"] = "Production";
        start.Environment["DataRoot"] = Path.Combine(folder, "data");
        start.Environment["KeyRingPath"] = Path.Combine(folder, "keys");
        start.Environment["Web__ListenUrl"] = $"http://127.0.0.1:{port}";
        start.Environment["Steam__ApiKey"] = key;
        start.Environment.Remove("Steam__SteamId");

        return Process.Start(start) ?? throw new InvalidOperationException("The app did not start.");
    }
}
