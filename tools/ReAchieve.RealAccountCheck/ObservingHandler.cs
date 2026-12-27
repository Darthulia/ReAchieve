using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ReAchieve.RealAccountCheck;

/// <summary>Collects the attempts seen by <see cref="ObservingHandler"/>; <see cref="Drain"/> hands them to the runner.</summary>
public sealed class ObservationLog
{
    private readonly ConcurrentQueue<AttemptObservation> _items = new();

    public void Add(AttemptObservation observation) => _items.Enqueue(observation);

    public IReadOnlyList<AttemptObservation> Drain()
    {
        var list = new List<AttemptObservation>();
        while (_items.TryDequeue(out var item))
        {
            list.Add(item);
        }

        return list;
    }
}

/// <summary>
/// Sits innermost in the client's handler chain (inside the resilience pipeline), so it sees every single attempt,
/// including retried 429s. It buffers the body so the client can still read it, and keeps only: the status, timing,
/// all response header names and values (the formatter filters), the property names of the JSON (its shape) and the
/// value of an "error" property. It never stores a body, URL, query string or request header.
/// </summary>
public sealed partial class ObservingHandler(ObservationLog log) : DelegatingHandler
{
    private const int MaxBodyBytes = 16 * 1024 * 1024;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var endpoint = EndpointOf(request.RequestUri);
        var watch = Stopwatch.StartNew();
        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        string? body = null;
        try
        {
            await response.Content.LoadIntoBufferAsync(MaxBodyBytes, cancellationToken).ConfigureAwait(false);
            body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or ObjectDisposedException)
        {
            // An unreadable body only means less to observe.
        }

        watch.Stop();

        var headers = response.Headers.Concat(response.Content.Headers)
            .SelectMany(h => h.Value.Select(v => new HeaderObservation(h.Key, v)))
            .ToList();
        var names = headers.Select(h => h.Name).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        var (shape, error) = Analyse(body);
        error ??= headers.FirstOrDefault(h => h.Name.Equals("x-error_message", StringComparison.OrdinalIgnoreCase))?.Value;
        log.Add(new AttemptObservation(endpoint, (int)response.StatusCode, watch.Elapsed, names, headers, shape, error));
        return response;
    }

    /// <summary>The "GetXxx" segment of the path (no query string, so no key or SteamID).</summary>
    public static string EndpointOf(Uri? uri)
    {
        var segment = uri?.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(s => s.StartsWith("Get", StringComparison.Ordinal));
        return segment is not null && EndpointName().IsMatch(segment) ? segment : "unknown";
    }

    /// <summary>Property names two levels deep (arrays as "name[]") and the first string value of a property called "error".</summary>
    public static (string Shape, string? Error) Analyse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return ("empty", null);
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return ("non-object-json", null);
            }

            string? error = null;
            var parts = new List<string>();
            foreach (var top in doc.RootElement.EnumerateObject().Take(6))
            {
                parts.Add(Describe(top, ref error, 0));
            }

            return (parts.Count == 0 ? "empty-object" : string.Join(",", parts), error);
        }
        catch (JsonException)
        {
            return ("non-json", null);
        }
    }

    private static string Describe(JsonProperty property, ref string? error, int depth)
    {
        var name = PropertyName().IsMatch(property.Name) ? property.Name : "?";
        if (name.Equals("error", StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String)
        {
            error ??= property.Value.GetString();
        }

        switch (property.Value.ValueKind)
        {
            case JsonValueKind.Array:
                return name + "[]";
            case JsonValueKind.Object when depth < 1:
                var inner = new List<string>();
                foreach (var child in property.Value.EnumerateObject().Take(12))
                {
                    inner.Add(Describe(child, ref error, depth + 1));
                }

                return name + "{" + string.Join(",", inner) + "}";
            default:
                return name;
        }
    }

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]{0,39}$")]
    private static partial Regex PropertyName();

    [GeneratedRegex(@"^[A-Za-z]{1,40}$")]
    private static partial Regex EndpointName();
}
