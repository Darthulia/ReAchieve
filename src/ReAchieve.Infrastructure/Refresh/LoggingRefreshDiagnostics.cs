using Microsoft.Extensions.Logging;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Refresh;

namespace ReAchieve.Infrastructure.Refresh;

/// <summary>Failed games are warnings, a stopped refresh is an error (SPEC 5.9). Redaction is the log sink's job.</summary>
internal sealed partial class LoggingRefreshDiagnostics(ILogger<LoggingRefreshDiagnostics> logger) : IRefreshDiagnostics
{
    public void OwnedGamesRead(int games, int withLastPlayed, int withRecentPlaytime) =>
        LogOwnedGames(logger, games, withLastPlayed, withRecentPlaytime);

    public void GameFailed(int appId, string reason) => LogGameFailed(logger, appId, reason);

    public void GameError(int appId, Exception error) => LogGameError(logger, appId, error);

    public void RefreshAborted(RefreshMode mode, string reason) => LogAborted(logger, mode, reason);

    public void RefreshStopped(RefreshMode mode, Exception error) => LogStopped(logger, mode, error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Owned games read: {Games}, with rtime_last_played: {WithLastPlayed}, with playtime_2weeks: {WithRecentPlaytime}")]
    private static partial void LogOwnedGames(ILogger logger, int games, int withLastPlayed, int withRecentPlaytime);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Game {AppId} could not be checked: {Reason}")]
    private static partial void LogGameFailed(ILogger logger, int appId, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Game {AppId} could not be checked")]
    private static partial void LogGameError(ILogger logger, int appId, Exception error);

    [LoggerMessage(Level = LogLevel.Error, Message = "The {Mode} refresh was aborted: {Reason}")]
    private static partial void LogAborted(ILogger logger, RefreshMode mode, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "The {Mode} refresh stopped")]
    private static partial void LogStopped(ILogger logger, RefreshMode mode, Exception error);
}
