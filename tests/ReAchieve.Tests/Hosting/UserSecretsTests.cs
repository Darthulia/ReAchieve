using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Xunit;

namespace ReAchieve.Tests.Hosting;

/// <summary>
/// The app started the documented way, <c>dotnet run --project src/ReAchieve.Web</c>, reads its fallback
/// secrets from User Secrets (SPEC 5.1, #119). <c>APPDATA</c> points at a temp folder holding a fake secrets file, so
/// the machine's own store is never read. No SteamID is configured and outgoing HTTP goes to a dead proxy, so nothing
/// calls Steam.
/// </summary>
public sealed class UserSecretsTests
{
    private const string WebProject = "src/ReAchieve.Web/ReAchieve.Web.csproj";

    private static readonly string FakeKey = new('a', 32);

    [Fact]
    public async Task DotnetRun_ReadsTheApiKeyFromUserSecrets()
    {
        var (status, _) = await GetLandingPageAsync(secretKey: FakeKey);

        Assert.Equal(HttpStatusCode.OK, status);
    }

    [Fact]
    public async Task DotnetRun_WithoutUserSecrets_SendsTheOwnerToTheConfigurePage()
    {
        var (status, location) = await GetLandingPageAsync(secretKey: null);

        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal("/configure", location);
    }

    [Fact]
    public async Task DotnetRun_AnEnvironmentVariableWinsOverUserSecrets()
    {
        // Set but empty, which is observable without a second key: the app then has none.
        var (status, location) = await GetLandingPageAsync(secretKey: FakeKey, environmentKey: "");

        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal("/configure", location);
    }

    private static async Task<(HttpStatusCode Status, string? Location)> GetLandingPageAsync(
        string? secretKey,
        string? environmentKey = null)
    {
        var folder = Directory.CreateTempSubdirectory("sad-secrets-");
        var port = AppProcess.FreePort();
        var project = FindUp(WebProject);
        if (secretKey is not null)
        {
            WriteFakeSecrets(folder.FullName, project, secretKey);
        }

        using var app = Start(folder.FullName, project, port, environmentKey);
        try
        {
            using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
            using var http = new HttpClient(handler) { BaseAddress = new Uri($"http://localhost:{port}") };
            await AppProcess.WaitUntilListeningAsync(app, http);

            using var response = await http.GetAsync("", TestContext.Current.CancellationToken);
            return (response.StatusCode, response.Headers.Location?.OriginalString);
        }
        finally
        {
            await AppProcess.StopAsync(app);
            AppProcess.TryDelete(folder);
        }
    }

    private static void WriteFakeSecrets(string appData, string project, string key)
    {
        var id = XDocument.Load(project).Descendants("UserSecretsId").Single().Value;
        var store = Directory.CreateDirectory(Path.Combine(appData, "Microsoft", "UserSecrets", id));
        File.WriteAllText(
            Path.Combine(store.FullName, "secrets.json"),
            JsonSerializer.Serialize(new Dictionary<string, string> { ["Steam:ApiKey"] = key }));
    }

    // No arguments beyond the documented ones, except those that reuse the build the tests run from.
    private static Process Start(string folder, string project, int port, string? environmentKey)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = folder, UseShellExecute = false };
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        foreach (var argument in new[] { "run", "--project", project, "--no-build", "--configuration", configuration })
        {
            start.ArgumentList.Add(argument);
        }

        // The launch profile, not the caller, decides the environment.
        start.Environment.Remove("ASPNETCORE_ENVIRONMENT");
        start.Environment.Remove("DOTNET_ENVIRONMENT");

        // Where User Secrets are looked for on Windows.
        start.Environment["APPDATA"] = folder;
        start.Environment["DataRoot"] = Path.Combine(folder, "data");
        start.Environment["KeyRingPath"] = Path.Combine(folder, "keys");
        start.Environment["Web__ListenUrl"] = $"http://localhost:{port}";

        start.Environment.Remove("Steam__ApiKey");
        if (environmentKey is not null)
        {
            start.Environment["Steam__ApiKey"] = environmentKey;
        }

        // Belt and braces against any call to Steam: no SteamID (this wins over every other source) and no way out.
        start.Environment["Steam__SteamId"] = "";
        start.Environment["HTTPS_PROXY"] = "http://127.0.0.1:9";
        start.Environment["HTTP_PROXY"] = "http://127.0.0.1:9";

        return Process.Start(start) ?? throw new InvalidOperationException("The app did not start.");
    }

    private static string FindUp(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException(relative);
    }
}
