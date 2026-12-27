using ReAchieve.Core.Profiles;

namespace ReAchieve.Web.Setup;

/// <summary>Runs <see cref="ConfiguredProfileSetup"/> and logs what it did, without the SteamID (SPEC 5.1).</summary>
public static partial class ConfiguredProfileLogging
{
    public static async Task RunAndLogAsync(
        this ConfiguredProfileSetup setup, ILogger logger, CancellationToken cancellationToken)
    {
        var result = await setup.RunAsync(cancellationToken);
        if (result.Outcome == ConfiguredProfileOutcome.Invalid)
        {
            LogInvalid(logger);
        }
        else if (result.Outcome == ConfiguredProfileOutcome.Added)
        {
            LogAdded(logger);
        }

        if (result.SummaryProblem is { } problem)
        {
            LogNoSummary(logger, problem);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "The configured Steam:SteamId is not a SteamID64 (17 digits), so no profile was added")]
    private static partial void LogInvalid(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "The configured profile was added to the profile list")]
    private static partial void LogAdded(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "The profile name and avatar could not be fetched ({Problem}); the next start tries again")]
    private static partial void LogNoSummary(ILogger logger, string problem);
}
