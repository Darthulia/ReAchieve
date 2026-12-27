using System.Net;
using System.Text;
using Microsoft.Extensions.Logging;
using ReAchieve.Core.Steam;
using Xunit;

namespace ReAchieve.Tests.Steam;

public sealed class SteamApiKeyTestTests
{
    private static readonly string Candidate = new('d', 32);

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"response":{"players":[]}}""", ApiKeyTestResult.Accepted)]
    [InlineData(HttpStatusCode.Forbidden, "", ApiKeyTestResult.Rejected)]
    [InlineData(HttpStatusCode.Unauthorized, "", ApiKeyTestResult.Rejected)]
    [InlineData(HttpStatusCode.InternalServerError, "", ApiKeyTestResult.Unavailable)]
    [InlineData(HttpStatusCode.OK, "<html>", ApiKeyTestResult.Unavailable)]
    public async Task TheCandidateKeyIsTestedAndNeverLogged(HttpStatusCode status, string body, ApiKeyTestResult expected)
    {
        var handler = new Handler(status, body);
        var log = new StringBuilder();
        using var host = new SteamTestHost(
            handler, key: null, logging: b => b.SetMinimumLevel(LogLevel.Trace).AddProvider(new Capture(log)));

        var result = await ((ISteamApiKeyTester)host.Client).TestApiKeyAsync(Candidate, null, TestContext.Current.CancellationToken);

        Assert.Equal(expected, result);
        Assert.Contains("key=" + Candidate, handler.LastQuery, StringComparison.Ordinal);
        Assert.NotEmpty(log.ToString());
        Assert.DoesNotContain(Candidate, log.ToString(), StringComparison.Ordinal);
    }

    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public string LastQuery { get; private set; } = string.Empty;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastQuery = request.RequestUri!.Query;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }

    private sealed class Capture(StringBuilder log) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (log)
            {
                log.AppendLine(formatter(state, exception)).AppendLine(exception?.ToString());
            }
        }

        public void Dispose()
        {
        }
    }
}
