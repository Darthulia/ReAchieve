using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Forms;
using ReAchieve.Core.Profiles;
using ReAchieve.Infrastructure.Configuration;
using ReAchieve.Infrastructure.Logging;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Web.Hosting;
using ReAchieve.Web.Setup;

namespace ReAchieve.Web;

internal static partial class Program
{
    private const string Title = "ReAchieve";

    private static async Task<int> Main(string[] args)
    {
        try
        {
            return await RunAsync(args);
        }
        catch (Exception) when (AppHost.IsPublished)
        {
            // Before the log exists, for example a refused setting. Fixed text: nothing from the exception is shown.
            ShowError(
                $"The app could not start. Check its settings, such as {LocalListenAddress.ConfigurationKey} and DataRoot.");
            return 1;
        }
    }

    private static async Task<int> RunAsync(string[] args)
    {
        await using var app = AppHost.Build(args);
        var dataRoot = DataRoot.Resolve(app.Configuration);
        var configuredUrl = app.Configuration[LocalListenAddress.ConfigurationKey];
        var url = string.IsNullOrWhiteSpace(configuredUrl) ? LocalListenAddress.DefaultUrl : configuredUrl.Trim();

        // The exe opens the browser; a development run does not.
        var openBrowser = app.Configuration.GetValue("Web:OpenBrowser", AppHost.IsPublished);

        using var instance = SingleInstance.TryAcquire(SingleInstance.NameFor(dataRoot));
        if (instance is null)
        {
            Console.WriteLine($"{Title} is already running at {url}.");
            if (openBrowser)
            {
                OpenBrowser(url);
            }

            return 0;
        }

        try
        {
            // Creates the data root and applies pending migrations before the app listens. An existing database is
            // never deleted or recreated (SPEC 5.5); a failure stops the app here.
            await app.Services.GetRequiredService<DatabaseInitializer>().InitializeAsync();

            // The configured SteamID becomes the selected profile, so that there is something to refresh (#106).
            await app.Services.GetRequiredService<ConfiguredProfileSetup>()
                .RunAndLogAsync(app.Logger, app.Lifetime.ApplicationStopping);

            // Starts listening and the daily refresh.
            await app.StartAsync();
        }
        catch (Exception error)
        {
            LogStartupError(app.Logger, error);

            // Fixed text: nothing from the exception is shown.
            ShowError(
                $"The app could not start. The log file in {Path.Combine(dataRoot, AppLogging.LogFolderName)} has the details.");


            return 1;
        }

        // The exe has no console window; its tray icon opens and stops it.
        using var tray = AppHost.IsPublished
            ? TrayIcon.Show(Title, () => OpenBrowser(url), app.Lifetime.StopApplication)
            : null;
        Console.WriteLine($"{Title} is running at {url}. Close this window to stop it.");
        if (openBrowser)
        {
            OpenBrowser(url);
        }

        await app.WaitForShutdownAsync();
        return 0;
    }

    private static void OpenBrowser(string url)
    {
        try
        {
            using var browser = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Win32Exception)
        {
            ShowError($"The browser could not be opened. Open {url} yourself.");
        }
    }

    /// <summary>In a message box from the exe, which has no console.</summary>
    private static void ShowError(string message)
    {
        if (AppHost.IsPublished)
        {
            MessageBox.Show(message, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        else
        {
            Console.Error.WriteLine(message);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The app could not start")]
    private static partial void LogStartupError(ILogger logger, Exception error);
}
