using ReAchieve.Core.Settings;
using ReAchieve.Core.Stores;

namespace ReAchieve.Web.ViewModels;

/// <summary>One rarity tier while it is edited.</summary>
public sealed class RarityTierEdit
{
    public string Name { get; set; } = string.Empty;

    public double Under { get; set; }

    public string Color { get; set; } = "#4caf50";
}

/// <summary>The numeric settings form (SPEC 5.7 page 8). Register as transient: it follows one visit of the page.</summary>
public sealed class SettingsViewModel(ISettingsStore store)
{
    /// <summary>The values being edited; null until loaded.</summary>
    public AppSettings? Form { get; private set; }

    /// <summary>The tiers being edited; put into <see cref="Form"/> when saved.</summary>
    public List<RarityTierEdit> Tiers { get; private set; } = [];

    public void AddTier()
    {
        var highest = Tiers.Count == 0 ? 0 : Tiers.Max(t => t.Under);
        Tiers.Add(new RarityTierEdit { Name = "New tier", Under = Math.Min(100, highest + 10) });
    }

    public IReadOnlyList<string> Errors { get; private set; } = [];

    /// <summary>What the last action did; null when it did nothing.</summary>
    public string? Message { get; private set; }

    public Task LoadAsync(CancellationToken cancellationToken = default) => RunAsync(null, null, cancellationToken);

    public Task SaveAsync(CancellationToken cancellationToken = default)
    {
        if (Form is not { } form)
        {
            return Task.CompletedTask;
        }

        form.RarityTiers = RarityTiers.Format(Tiers.Select(t => new RarityTier(t.Name?.Trim() ?? string.Empty, t.Under, t.Color)));
        return RunAsync(() => store.SaveAsync(form, cancellationToken), "Settings saved.", cancellationToken);
    }

    public Task ResetAsync(CancellationToken cancellationToken = default) =>
        RunAsync(() => store.ResetAsync(cancellationToken), "Settings reset to the defaults.", cancellationToken);

    // Refused values stay in the form, so that they can be corrected.
    private async Task RunAsync(Func<Task>? change, string? done, CancellationToken cancellationToken)
    {
        Errors = [];
        Message = null;
        try
        {
            if (change is not null)
            {
                await change();
            }

            Form = await store.LoadAsync(cancellationToken);
            Tiers =
            [
                .. (RarityTiers.Parse(Form.RarityTiers) ?? [])
                    .Select(t => new RarityTierEdit { Name = t.Name, Under = t.Under, Color = t.Color }),
            ];
            Message = done;
        }
        catch (SettingsValidationException error)
        {
            Errors = error.Errors;
        }
    }
}
