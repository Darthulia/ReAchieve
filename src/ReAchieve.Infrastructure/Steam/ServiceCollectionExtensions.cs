using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ReAchieve.Core.Steam;

namespace ReAchieve.Infrastructure.Steam;

public static class SteamApiServiceCollectionExtensions
{
    /// <summary>The keyless header image lookup (#148), with its own client and no retries.</summary>
    public static IServiceCollection AddGameHeaderImages(this IServiceCollection services)
    {
        services.AddHttpClient<IStoreAssetsClient, StoreAssetsClient>(http =>
            {
                http.BaseAddress = new SteamApiOptions().BaseAddress;
                http.Timeout = TimeSpan.FromSeconds(10);
            })
            .RemoveAllLoggers();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IGameHeaderImages>(sp => new GameHeaderImages(
            sp.GetRequiredService<IStoreAssetsClient>(), sp.GetRequiredService<TimeProvider>()));
        return services;
    }

    /// <summary>
    /// Registers the typed <see cref="ISteamApiClient"/> with its resilience pipeline (concurrency limit, request
    /// spacing, retries with backoff and Retry-After). Base address and the per-attempt timeout come from
    /// <paramref name="options"/> (defaults: the public Steam Web API, 30 seconds). Retry and concurrency settings are
    /// <see cref="SteamResilienceOptions"/>, read through <c>IOptionsMonitor</c>; <paramref name="configureResilience"/>
    /// sets their initial values.
    /// </summary>
    public static IHttpClientBuilder AddSteamApiClient(
        this IServiceCollection services, SteamApiOptions? options = null, Action<SteamResilienceOptions>? configureResilience = null)
    {
        var o = options ?? new SteamApiOptions();

        var resilience = services.AddOptions<SteamResilienceOptions>();
        if (configureResilience is not null)
        {
            resilience.Configure(configureResilience);
        }

        // The saved settings, once a refresh hands them over, win over the values configured above.
        services.AddSingleton<SteamRequestSettings>();
        services.AddSingleton<ISteamRequestSettings>(sp => sp.GetRequiredService<SteamRequestSettings>());
        services.AddSingleton<IConfigureOptions<SteamResilienceOptions>>(sp => sp.GetRequiredService<SteamRequestSettings>());
        services.AddSingleton<IOptionsChangeTokenSource<SteamResilienceOptions>>(sp => sp.GetRequiredService<SteamRequestSettings>());

        var client = services
            .AddHttpClient<ISteamApiClient, SteamApiClient>(http =>
            {
                http.BaseAddress = o.BaseAddress;

                // The timeout is applied per attempt inside the pipeline, so retries and backoff are not cut short.
                http.Timeout = Timeout.InfiniteTimeSpan;
            });
        // The framework's own request logging is replaced: our handler logs the URL through SecretRedactor, so the key
        // can never be written by it (SPEC 5.9). Innermost position: it sees every attempt and sanitises transport exceptions.
        client.RemoveAllLoggers();
        client.AddResilienceHandler(SteamResiliencePipeline.Name, (builder, context) => SteamResiliencePipeline.Configure(builder, context, o.Timeout));
        services.AddTransient<SteamRequestLoggingHandler>();
        client.AddHttpMessageHandler<SteamRequestLoggingHandler>();
        services.AddTransient(sp => (ISteamApiKeyTester)sp.GetRequiredService<ISteamApiClient>());
        return client;
    }
}
