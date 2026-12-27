using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ReAchieve.Core.Configuration;
using ReAchieve.Infrastructure.Configuration;
using ReAchieve.Infrastructure.Steam;

namespace ReAchieve.RealAccountCheck;

/// <summary>
/// Composition of the tool: the same credential resolution and Steam client registration as the application, plus the
/// observer. Takes the configuration and an optional primary HTTP handler so tests can run it against a fake.
/// </summary>
public sealed class CheckHost : IAsyncDisposable
{
    private readonly ServiceProvider _provider;
    private readonly CheckOptions _options;

    private CheckHost(ServiceProvider provider, CheckOptions options, OutputScrubber scrubber)
    {
        _provider = provider;
        _options = options;
        Scrubber = scrubber;
    }

    /// <summary>Removes the resolved key and SteamID from anything printed. Built from the resolved values, never printed itself.</summary>
    public OutputScrubber Scrubber { get; }

    public static CheckHost Build(IConfiguration configuration, CheckOptions options, HttpMessageHandler? primaryHandler = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddSteamCredentials();
        var log = new ObservationLog();
        services.AddSingleton(log);

        var client = services.AddSteamApiClient(null, r =>
        {
            r.MaxConcurrency = options.Concurrency;
            r.RequestSpacing = TimeSpan.FromMilliseconds(options.SpacingMs);
            r.MaxAttempts = options.Attempts;
        });
        client.AddHttpMessageHandler(_ => new ObservingHandler(log));
        if (primaryHandler is not null)
        {
            client.ConfigurePrimaryHttpMessageHandler(() => primaryHandler);
        }

        var provider = services.BuildServiceProvider();
        var resolver = provider.GetRequiredService<ISteamCredentialResolver>();
        var scrubber = new OutputScrubber([resolver.ResolveApiKey().Value, resolver.ResolveSteamId().Value]);
        return new CheckHost(provider, options, scrubber);
    }

    public async Task<CheckReport> RunAsync(CancellationToken cancellationToken)
    {
        var resolver = _provider.GetRequiredService<ISteamCredentialResolver>();
        var key = resolver.ResolveApiKey();
        var id = resolver.ResolveSteamId();
        var settings = $"concurrency {_options.Concurrency}, spacing {_options.SpacingMs} ms, attempts {_options.Attempts}, burst {_options.Burst}";

        if (key.Status != SecretStatus.Valid || id.Status != SecretStatus.Valid || id.Value is null)
        {
            return new CheckReport(settings, Describe(key), Describe(id), [], null);
        }

        var runner = new CheckRunner(_provider.GetRequiredService<Core.Steam.ISteamApiClient>(), _provider.GetRequiredService<ObservationLog>());
        var (calls, burst) = await runner.RunAsync(id.Value, _options, cancellationToken);
        var note = _options.Burst > 0 && _options.BurstTarget is null ? CheckOptions.BurstSkippedNote : null;
        return new CheckReport(settings, Describe(key), Describe(id), calls, burst, note);
    }

    public ValueTask DisposeAsync() => _provider.DisposeAsync();

    private static string Describe(SecretResolution resolution) => resolution.Status switch
    {
        SecretStatus.Valid => "set, valid format",
        SecretStatus.Invalid => "set but not a valid format",
        _ => "not set",
    };
}
