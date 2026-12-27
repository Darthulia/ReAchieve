using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Configuration;
using ReAchieve.Core.Domain;
using ReAchieve.Infrastructure.Persistence;

namespace ReAchieve.Infrastructure.Secrets;

/// <summary>
/// The UI-saved API key: encrypted with Data Protection in the database (SPEC 5.1). A value that cannot be decrypted
/// (another machine or account, or a lost key ring) counts as not set, so the fallback sources apply. Read on every
/// call, so a saved key takes effect without a restart. Nothing here logs a value.
/// </summary>
public sealed class DataProtectionApiKeyStore(IAppDbContextFactory factory, IDataProtectionProvider protection)
    : IApiKeyStore, IStoredSteamSecretSource
{
    private const string SecretName = "SteamApiKey";

    private readonly IDataProtector _protector = protection.CreateProtector("ReAchieve.StoredSecrets.ApiKey");

    public string Name => "UI-stored";

    public string? GetApiKey() => Read().Value;

    public string? GetSteamId() => null;

    public StoredKeyState ReadState() => Read().State;

    public async Task SaveAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        var protectedValue = _protector.Protect(apiKey);
        await using var context = factory.CreateWithoutProfile();
        var row = await context.StoredSecrets.SingleOrDefaultAsync(s => s.Name == SecretName, cancellationToken);
        if (row is null)
        {
            context.StoredSecrets.Add(new StoredSecret { Name = SecretName, ProtectedValue = protectedValue });
        }
        else
        {
            row.ProtectedValue = protectedValue;
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    private (StoredKeyState State, string? Value) Read()
    {
        using var context = factory.CreateWithoutProfile();
        var stored = context.StoredSecrets.AsNoTracking().SingleOrDefault(s => s.Name == SecretName);
        if (stored is null)
        {
            return (StoredKeyState.None, null);
        }

        try
        {
            return (StoredKeyState.Readable, _protector.Unprotect(stored.ProtectedValue));
        }
        catch (CryptographicException)
        {
            return (StoredKeyState.Unreadable, null);
        }
    }
}
