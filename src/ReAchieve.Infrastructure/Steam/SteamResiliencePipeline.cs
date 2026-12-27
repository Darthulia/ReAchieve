using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;

namespace ReAchieve.Infrastructure.Steam;

/// <summary>
/// The resilience pipeline of the Steam HttpClient. Outermost to innermost: concurrency limit, request spacing,
/// retry (429, 5xx, 408, network errors and attempt timeouts; never 401/403), per-attempt timeout. Rebuilt whenever
/// <see cref="SteamResilienceOptions"/> change.
/// </summary>
internal static class SteamResiliencePipeline
{
    internal const string Name = "steam";

    // Large enough that a refresh never sees a queue rejection; the limit itself is what throttles.
    private const int QueueLimit = 100_000;

    public static void Configure(ResiliencePipelineBuilder<HttpResponseMessage> builder, ResilienceHandlerContext context, TimeSpan attemptTimeout)
    {
        context.EnableReloads<SteamResilienceOptions>();
        var options = context.GetOptions<SteamResilienceOptions>();
        var time = context.ServiceProvider.GetService<TimeProvider>() ?? TimeProvider.System;
        builder.TimeProvider = time;

        var baseDelay = Max(options.BaseDelay, TimeSpan.Zero);
        var maxDelay = Max(options.MaxDelay, TimeSpan.Zero);

        builder.AddConcurrencyLimiter(Math.Max(1, options.MaxConcurrency), QueueLimit);

        var spacing = Max(options.RequestSpacing, TimeSpan.Zero);
        if (spacing > TimeSpan.Zero)
        {
            builder.AddStrategy(_ => new SpacingStrategy(spacing, time), new SpacingStrategyOptions());
        }

        var retries = Math.Max(1, options.MaxAttempts) - 1;
        if (retries > 0)
        {
            builder.AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = retries,
                BackoffType = DelayBackoffType.Exponential,
                Delay = baseDelay,
                UseJitter = false,
                ShouldRetryAfterHeader = false,
                DelayGenerator = args => new ValueTask<TimeSpan?>(NextDelay(args, baseDelay, maxDelay, time)),
            });
        }
        // Polly accepts 10 ms to 1 day.
        builder.AddTimeout(attemptTimeout < TimeSpan.FromMilliseconds(10) ? TimeSpan.FromMilliseconds(10) : attemptTimeout > TimeSpan.FromDays(1) ? TimeSpan.FromDays(1) : attemptTimeout);
    }

    private static TimeSpan? NextDelay(RetryDelayGeneratorArguments<HttpResponseMessage> args, TimeSpan baseDelay, TimeSpan maxDelay, TimeProvider time)
    {
        var retryAfter = args.Outcome.Result?.Headers.RetryAfter;
        var delay = FromRetryAfter(retryAfter, time)
            ?? TimeSpan.FromTicks(baseDelay.Ticks << Math.Min(args.AttemptNumber, 20));
        return delay < TimeSpan.Zero ? TimeSpan.Zero : delay > maxDelay ? maxDelay : delay;
    }

    private static TimeSpan? FromRetryAfter(RetryConditionHeaderValue? header, TimeProvider time) =>
        header?.Delta ?? (header?.Date is { } date ? date - time.GetUtcNow() : null);

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    private sealed class SpacingStrategyOptions : ResilienceStrategyOptions
    {
        public SpacingStrategyOptions() => Name = "steam-spacing";
    }

    private sealed class SpacingStrategy(TimeSpan spacing, TimeProvider time) : ResilienceStrategy
    {
        protected override async ValueTask<Outcome<TResult>> ExecuteCore<TResult, TState>(
            Func<ResilienceContext, TState, ValueTask<Outcome<TResult>>> callback, ResilienceContext context, TState state)
        {
            var outcome = await callback(context, state).ConfigureAwait(context.ContinueOnCapturedContext);
            await Task.Delay(spacing, time, context.CancellationToken).ConfigureAwait(context.ContinueOnCapturedContext);
            return outcome;
        }
    }
}
