using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ReAchieve.Core.Configuration;
using ReAchieve.Infrastructure.Configuration;

namespace ReAchieve.Infrastructure.Secrets;

public static class SecretsServiceCollectionExtensions
{
    /// <summary>Optional setting that moves the key ring; blank means the default under %LOCALAPPDATA%.</summary>
    public const string KeyRingPathKey = "KeyRingPath";

    public static string ResolveKeyRingPath(IConfiguration configuration)
    {
        var configured = configuration[KeyRingPathKey];
        return string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(DataRoot.Resolve(configured: null), "keys")
            : DataRoot.Resolve(configured);
    }

    /// <summary>
    /// Replaces the placeholder UI-stored source with the encrypted one, with the key ring in
    /// <paramref name="keyRingPath"/> protected by Windows DPAPI. Needs the database and
    /// <c>AddSteamCredentials</c> (registered first).
    /// </summary>
    public static IServiceCollection AddStoredApiKey(this IServiceCollection services, string keyRingPath)
    {
        // A fixed application name: the default depends on the program's folder, and moving it would lose the key.
        var protection = services.AddDataProtection()
            .SetApplicationName("ReAchieve")
            .PersistKeysToFileSystem(new DirectoryInfo(keyRingPath));
        if (OperatingSystem.IsWindows())
        {
            protection.ProtectKeysWithDpapi();
        }

        services.AddSingleton<DataProtectionApiKeyStore>();
        services.AddSingleton<IApiKeyStore>(sp => sp.GetRequiredService<DataProtectionApiKeyStore>());
        services.AddSingleton<IStoredSteamSecretSource>(sp => sp.GetRequiredService<DataProtectionApiKeyStore>());
        return services;
    }
}
