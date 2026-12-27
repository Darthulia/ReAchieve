using ReAchieve.Core.Settings;
using ReAchieve.Core.Stores;

namespace ReAchieve.Web.ViewModels;

/// <summary>The page width and cards per row the pages are drawn with (SPEC 5.8). One per circuit.</summary>
public sealed class PageLayoutViewModel(ISettingsStore store)
{
    public AppSettings Settings { get; private set; } = new();

    public event Action? Changed;

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        Settings = await store.LoadAsync(cancellationToken);
        Changed?.Invoke();
    }
}