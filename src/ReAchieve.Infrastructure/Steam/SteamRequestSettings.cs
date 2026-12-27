using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using ReAchieve.Core.Settings;
using ReAchieve.Core.Steam;

namespace ReAchieve.Infrastructure.Steam;

/// <summary>
/// Puts the saved settings on top of <see cref="SteamResilienceOptions"/>. A change raises the options change token,
/// so the resilience pipeline is rebuilt; applying the same values again does nothing. Before the first
/// <see cref="Apply"/> the options are as configured.
/// </summary>
internal sealed class SteamRequestSettings
    : ISteamRequestSettings, IConfigureOptions<SteamResilienceOptions>, IOptionsChangeTokenSource<SteamResilienceOptions>
{
    private readonly Lock _sync = new();
    private Values? _values;
    private CancellationTokenSource _changed = new();

    public string Name => Options.DefaultName;

    public void Apply(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var values = new Values(
            settings.Concurrency,
            TimeSpan.FromMilliseconds(settings.BatchDelayMilliseconds),
            settings.MaxAttempts,
            TimeSpan.FromMilliseconds(settings.BackoffBaseMilliseconds));

        CancellationTokenSource previous;
        lock (_sync)
        {
            if (values == _values)
            {
                return;
            }

            _values = values;
            previous = _changed;
            _changed = new CancellationTokenSource();
        }

        // Outside the lock: listeners read the options again, which calls Configure.
        previous.Cancel();
    }

    public void Configure(SteamResilienceOptions options)
    {
        Values? values;
        lock (_sync)
        {
            values = _values;
        }

        if (values is null)
        {
            return;
        }

        options.MaxConcurrency = values.Concurrency;
        options.RequestSpacing = values.Spacing;
        options.MaxAttempts = values.Attempts;
        options.BaseDelay = values.BaseDelay;
    }

    public IChangeToken GetChangeToken()
    {
        lock (_sync)
        {
            return new CancellationChangeToken(_changed.Token);
        }
    }

    private sealed record Values(int Concurrency, TimeSpan Spacing, int Attempts, TimeSpan BaseDelay);
}
