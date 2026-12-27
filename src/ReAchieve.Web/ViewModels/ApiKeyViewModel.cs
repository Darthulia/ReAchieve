using ReAchieve.Core.Configuration;

namespace ReAchieve.Web.ViewModels;

/// <summary>
/// The write-only API key form (SPEC 5.1). <see cref="NewKey"/> only carries what is being typed: it is emptied as
/// soon as the form is submitted. Register as transient: it follows one visit of the page.
/// </summary>
public sealed class ApiKeyViewModel(ApiKeyService service, IApiKeyStore store, ISteamCredentialResolver resolver)
{
    public string NewKey { get; set; } = string.Empty;

    public bool IsSet => resolver.ResolveApiKey().Status == SecretStatus.Valid;

    public bool IsStoredKeyUnreadable => store.ReadState() == StoredKeyState.Unreadable;

    public bool IsSaving { get; private set; }

    public string? Message { get; private set; }

    public string? Error { get; private set; }

    public async Task SubmitAsync(CancellationToken cancellationToken = default)
    {
        if (IsSaving)
        {
            return;
        }

        var key = NewKey.Trim();
        NewKey = string.Empty;
        Message = null;
        Error = null;
        IsSaving = true;
        try
        {
            switch (await service.SaveAsync(key, cancellationToken))
            {
                case ApiKeySaveResult.Saved:
                    Message = "The key works and is saved.";
                    break;
                case ApiKeySaveResult.InvalidFormat:
                    Error = "A Steam API key is exactly 32 hexadecimal characters. Nothing was changed.";
                    break;
                case ApiKeySaveResult.Rejected:
                    Error = "Steam rejected the key. Nothing was changed.";
                    break;
                case ApiKeySaveResult.TestFailed:
                default:
                    Error = "The key could not be tested against Steam. Nothing was changed; try again later.";
                    break;
            }
        }
        finally
        {
            IsSaving = false;
        }
    }
}
