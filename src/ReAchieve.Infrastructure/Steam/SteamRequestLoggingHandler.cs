using System.Diagnostics;
using Microsoft.Extensions.Logging;
using ReAchieve.Core.Security;

namespace ReAchieve.Infrastructure.Steam;

/// <summary>
/// Innermost handler (inside the resilience pipeline, so it logs every attempt). The only HttpClient logging for the Steam client (the framework's own request logging is removed, see
/// <see cref="SteamApiServiceCollectionExtensions.AddSteamApiClient"/>). Logs method, URL with the secret query
/// parameters redacted by <see cref="SecretRedactor"/>, status code and duration. Never the response body, headers or
/// exception text (SPEC 5.9). Success is Debug, an error status is Warning, a transport failure logs only the
/// exception type.
/// </summary>
internal sealed class SteamRequestLoggingHandler(ILogger<SteamRequestLoggingHandler> logger) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri is { } uri ? SecretRedactor.Redact(uri) : "(no uri)";
        var started = Stopwatch.GetTimestamp();
        try
        {
            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var status = (int)response.StatusCode;
            var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            logger.Log(
                response.IsSuccessStatusCode ? LogLevel.Debug : LogLevel.Warning,
                "Steam request {Method} {Url} returned {StatusCode} in {ElapsedMs:0} ms",
                request.Method.Method, url, status, elapsed);
            return response;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Only the exception type is logged: its message may echo the request URL. A transport exception is rethrown
            // with a redacted message and without inner exception, so the retry telemetry and every caller see clean text.
            logger.LogWarning(
                "Steam request {Method} {Url} failed with {ExceptionType} after {ElapsedMs:0} ms",
                request.Method.Method, url, ex.GetType().Name, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            // Any exception type is rewritten when its text (message, inner chain) carries a secret; HttpClient only
            // surfaces HttpRequestException and cancellation, so the clean replacement is an HttpRequestException.
            if (ex is OperationCanceledException)
            {
                throw;
            }

            var text = ex.ToString();
            if (SecretRedactor.Redact(text) == text)
            {
                throw;
            }

            throw new HttpRequestException(SecretRedactor.Redact(ex.Message), inner: null, (ex as HttpRequestException)?.StatusCode);
        }
    }
}
