using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Extensions.Logging;
using Serilog.Events;

namespace ReAchieve.Infrastructure.Logging;

/// <summary>Serilog setup (SPEC 5.9): console plus a daily rolling file in the data root, 14 days kept, Information default.</summary>
public static class AppLogging
{
    /// <summary>Log files older than this many days are deleted (time based, so it holds even if the app runs on few days).</summary>
    public const int RetentionDays = 14;

    public const string LogFolderName = "logs";

    /// <summary>
    /// Replaces the logging providers with Serilog writing to the console and to
    /// <c>{dataRoot}/logs/reachieve-YYYYMMDD.log</c>. Every event first passes <see cref="RedactingLogEventSink"/>.
    /// </summary>
    public static ILoggingBuilder AddAppLogging(this ILoggingBuilder logging, string dataRoot)
    {
        var logPath = Path.Combine(dataRoot, LogFolderName, "reachieve-.log");

        var destination = new LoggerConfiguration()
            .MinimumLevel.Verbose()
            .WriteTo.Console()
            .WriteTo.File(logPath, rollingInterval: RollingInterval.Day, retainedFileCountLimit: null, retainedFileTimeLimit: TimeSpan.FromDays(RetentionDays), shared: false)
            .CreateLogger();

        var logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .WriteTo.Sink(new RedactingLogEventSink(destination))
            .CreateLogger();

        logging.ClearProviders();
        logging.AddSerilog(logger, dispose: true);
        return logging;
    }
}
