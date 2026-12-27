using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Xunit;

namespace ReAchieve.Tests.Hosting;

/// <summary>Helpers for tests that run the built app as a child process on a loopback port.</summary>
internal static class AppProcess
{
    public static async Task WaitUntilListeningAsync(Process app, HttpClient http)
    {
        var ct = TestContext.Current.CancellationToken;
        var deadline = Stopwatch.StartNew();
        while (true)
        {
            Assert.False(app.HasExited, "The app stopped during startup.");
            try
            {
                using var response = await http.GetAsync("notifications", ct);
                return;
            }
            catch (HttpRequestException) when (deadline.Elapsed < TimeSpan.FromSeconds(60))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(200), ct);
            }
        }
    }

    public static async Task StopAsync(Process app)
    {
        app.Kill(entireProcessTree: true);
        await app.WaitForExitAsync(CancellationToken.None);
    }

    public static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    public static void TryDelete(DirectoryInfo folder)
    {
        try
        {
            folder.Delete(recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A file still held by the stopping app; the temp folder is left behind.
        }
    }
}
