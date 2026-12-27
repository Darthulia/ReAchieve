namespace ReAchieve.Core.Steam;

/// <summary>Header images of games whose usual address has none (#148).</summary>
public interface IGameHeaderImages
{
    /// <summary>True when the game was already looked up; <paramref name="url"/> is null when it has no image.</summary>
    bool TryGetKnown(int appId, out string? url);

    /// <summary>The header image URL, or null when there is none or the lookup failed. Never throws.</summary>
    Task<string?> FindAsync(int appId);
}

/// <summary>
/// Looks header images up only when asked, collects the requests made at about the same time into one call, and keeps
/// the answers for as long as the program runs. A failed call is not kept, so those games are asked for again.
/// </summary>
public sealed class GameHeaderImages(IStoreAssetsClient store, TimeProvider time) : IGameHeaderImages
{
    public const int BatchSize = 50;

    private static readonly TimeSpan CollectFor = TimeSpan.FromMilliseconds(100);

    private readonly Lock _sync = new();
    private readonly Dictionary<int, string?> _known = [];
    private readonly Dictionary<int, TaskCompletionSource<string?>> _waiting = [];
    private readonly Queue<int> _queue = new();
    private bool _sending;

    public bool TryGetKnown(int appId, out string? url)
    {
        lock (_sync)
        {
            return _known.TryGetValue(appId, out url);
        }
    }

    public Task<string?> FindAsync(int appId)
    {
        TaskCompletionSource<string?>? answer;
        var start = false;
        lock (_sync)
        {
            if (_known.TryGetValue(appId, out var url))
            {
                return Task.FromResult(url);
            }

            if (!_waiting.TryGetValue(appId, out answer))
            {
                answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
                _waiting.Add(appId, answer);
                _queue.Enqueue(appId);
                start = !_sending;
                _sending = true;
            }
        }

        if (start)
        {
            _ = SendAsync();
        }

        return answer.Task;
    }

    // One call at a time, until nothing is queued.
    private async Task SendAsync()
    {
        while (true)
        {
            await Task.Delay(CollectFor, time).ConfigureAwait(false);

            var batch = new List<int>(BatchSize);
            lock (_sync)
            {
                while (batch.Count < BatchSize && _queue.TryDequeue(out var next))
                {
                    batch.Add(next);
                }

                if (batch.Count == 0)
                {
                    _sending = false;
                    return;
                }
            }

            IReadOnlyDictionary<int, string>? found = null;
            try
            {
                found = await store.GetHeaderUrlsAsync(batch).ConfigureAwait(false);
            }
            catch (SteamApiException)
            {
                // No image for now.
            }

            lock (_sync)
            {
                foreach (var appId in batch)
                {
                    var url = found?.GetValueOrDefault(appId);
                    if (found is not null)
                    {
                        _known[appId] = url;
                    }

                    _waiting.Remove(appId, out var answer);
                    answer!.SetResult(url);
                }
            }
        }
    }
}
