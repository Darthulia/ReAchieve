using System.Diagnostics;
using System.Net;
using Xunit;

namespace ReAchieve.Tests.Hosting;

/// <summary>
/// The built app, started directly in Production (not published, no launch profile), serves its scripts and
/// styles (#117). The app runs as a child process on a loopback port with an empty data root and no key, so nothing
/// calls Steam.
/// </summary>
public sealed class StaticAssetsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheBuiltAppServesBlazorsScriptAndTheStylesInProduction()
    {
        var folder = Directory.CreateTempSubdirectory("sad-assets-");
        var port = AppProcess.FreePort();
        using var app = Start(folder.FullName, port);
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
            await AppProcess.WaitUntilListeningAsync(app, http);

            foreach (var path in new[] { "_framework/blazor.web.js", "css/app.css", "css/variables.css" })
            {
                using var response = await http.GetAsync(path, Ct);
                Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path} answered {(int)response.StatusCode}");

                // Without the files the endpoint can still answer 200, with nothing in it.
                var body = await response.Content.ReadAsByteArrayAsync(Ct);
                Assert.True(body.Length > 0, $"{path} is empty");
            }
        }
        finally
        {
            await AppProcess.StopAsync(app);
            AppProcess.TryDelete(folder);
        }
    }

    // The working folder is empty, so only the static web assets manifest beside the app can find the files.
    private static Process Start(string folder, int port)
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

        // Whatever the machine has configured is not passed on.
        start.Environment.Remove("Steam__ApiKey");
        start.Environment.Remove("Steam__SteamId");

        return Process.Start(start) ?? throw new InvalidOperationException("The app did not start.");
    }
}
