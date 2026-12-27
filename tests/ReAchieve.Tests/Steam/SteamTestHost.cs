using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReAchieve.Core.Configuration;
using ReAchieve.Core.Steam;
using ReAchieve.Infrastructure.Steam;

namespace ReAchieve.Tests.Steam;

/// <summary>Time source for tests: timers fire immediately and the requested waits are recorded, so nothing sleeps.</summary>
internal sealed class RecordingTimeProvider : TimeProvider
{
    private long _ticks;

    public List<TimeSpan> Waits { get; } = [];

    public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero).AddTicks(Interlocked.Read(ref _ticks));

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        // Waits of ten hours or more are attempt timeouts (the host configures twenty hours): they must never fire.
        if (dueTime != Timeout.InfiniteTimeSpan && dueTime < TimeSpan.FromHours(10))
        {
            lock (Waits)
            {
                Waits.Add(dueTime);
            }

            Interlocked.Add(ref _ticks, dueTime.Ticks);
            callback(state);
        }

        return new NoopTimer();
    }

    private sealed class NoopTimer : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>Options monitor whose value tests can replace to simulate a settings change.</summary>
internal sealed class MutableOptionsMonitor<T>(T initial) : IOptionsMonitor<T>
{
    private readonly List<Action<T, string?>> _listeners = [];

    public T CurrentValue { get; private set; } = initial;

    public T Get(string? name) => CurrentValue;

    public IDisposable? OnChange(Action<T, string?> listener)
    {
        _listeners.Add(listener);
        return null;
    }

    public void Set(T value)
    {
        CurrentValue = value;
        foreach (var l in _listeners.ToArray())
        {
            l(value, Options.DefaultName);
        }
    }
}

internal sealed class FakeResolver(string? key) : ISteamCredentialResolver
{
    public SecretResolution ResolveApiKey() => key is null ? SecretResolution.NotSet : SecretResolution.Valid(key, "test");

    public SecretResolution ResolveSteamId() => SecretResolution.NotSet;
}

/// <summary>Real DI + real resilience pipeline, with a fake primary HTTP handler and fake time.</summary>
internal sealed class SteamTestHost : IDisposable
{
    private readonly ServiceProvider _provider;

    /// <param name="useRealOptions">
    /// Keep the framework's options monitor, so saved settings reach the pipeline as in the app. <see cref="Options"/>
    /// then has no effect.
    /// </param>
    public SteamTestHost(
        HttpMessageHandler handler,
        string? key,
        SteamResilienceOptions? options = null,
        Action<ILoggingBuilder>? logging = null,
        bool useRealOptions = false)
    {
        Time = new RecordingTimeProvider();
        Options = new MutableOptionsMonitor<SteamResilienceOptions>(options ?? new SteamResilienceOptions { RequestSpacing = TimeSpan.Zero });

        var services = new ServiceCollection();
        if (logging is not null)
        {
            services.AddLogging(logging);
        }

        services.AddSingleton<TimeProvider>(Time);
        if (!useRealOptions)
        {
            services.AddSingleton<IOptionsMonitor<SteamResilienceOptions>>(Options);
        }

        services.AddSingleton<ISteamCredentialResolver>(new FakeResolver(key));
        services.AddSteamApiClient(new SteamApiOptions { Timeout = TimeSpan.FromHours(20) }).ConfigurePrimaryHttpMessageHandler(() => handler);
        _provider = services.BuildServiceProvider();
    }

    public RecordingTimeProvider Time { get; }

    public MutableOptionsMonitor<SteamResilienceOptions> Options { get; }

    public ISteamApiClient Client => _provider.GetRequiredService<ISteamApiClient>();

    public ISteamRequestSettings Requests => _provider.GetRequiredService<ISteamRequestSettings>();

    public void Dispose() => _provider.Dispose();
}
