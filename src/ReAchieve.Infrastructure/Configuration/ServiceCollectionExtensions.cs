using Microsoft.Extensions.DependencyInjection;
using ReAchieve.Core.Configuration;

namespace ReAchieve.Infrastructure.Configuration;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the credential resolver. Source order is priority order: the UI-stored source first
    /// (a null placeholder until the Settings milestone replaces it), then configuration.
    /// </summary>
    public static IServiceCollection AddSteamCredentials(this IServiceCollection services)
    {
        services.AddSingleton<IStoredSteamSecretSource, NullStoredSteamSecretSource>();
        services.AddSingleton<ISteamSecretSource, ConfigurationSteamSecretSource>();
        services.AddSingleton<ISteamCredentialResolver>(sp => new SteamCredentialResolver(
        [
            sp.GetRequiredService<IStoredSteamSecretSource>(),
            sp.GetRequiredService<ISteamSecretSource>(),
        ]));
        return services;
    }
}
