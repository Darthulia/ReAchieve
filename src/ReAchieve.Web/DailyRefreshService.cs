using ReAchieve.Core.Refresh;

namespace ReAchieve.Web;

/// <summary>
/// Runs the daily job (SPEC 5.3) while the app runs: a first check shortly after startup, then every few minutes. All
/// decisions are <see cref="DailyRefreshJob"/>'s. Nothing logged here names a profile.
/// </summary>
public sealed partial class DailyRefreshService(
    IDailyRefreshJob job, TimeProvider time, ILogger<DailyRefreshService> logger) : BackgroundService
{
    public static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        DailyCheck? previous = null;
        try
        {
            await Task.Delay(StartupDelay, time, stoppingToken);
            while (true)
            {
                try
                {
                    var check = await job.CheckAsync(stoppingToken);

                    // Once per change, so a standing reason does not fill the log every few minutes.
                    if (check != previous)
                    {
                        LogCheck(logger, check);
                        previous = check;
                    }
                }
                catch (Exception error) when (!stoppingToken.IsCancellationRequested)
                {
                    LogError(logger, error);
                }

                await Task.Delay(CheckInterval, time, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is stopping.
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Daily refresh check: {Result}")]
    private static partial void LogCheck(ILogger logger, DailyCheck result);

    [LoggerMessage(Level = LogLevel.Error, Message = "The daily refresh check failed")]
    private static partial void LogError(ILogger logger, Exception error);
}
