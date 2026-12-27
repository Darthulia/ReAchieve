using System.Text.Json;
using ReAchieve.Core.Steam;

namespace ReAchieve.Infrastructure.Steam;

/// <summary>
/// IStoreBrowseService/GetItems: a public endpoint, so no key is sent. It has its own HttpClient, apart from the
/// refresh's, so a lookup never takes a refresh's request slot.
/// </summary>
public sealed class StoreAssetsClient(HttpClient http) : IStoreAssetsClient
{
    private const string AssetBase = "https://shared.akamai.steamstatic.com/store_item_assets/";

    public async Task<IReadOnlyDictionary<int, string>> GetHeaderUrlsAsync(
        IReadOnlyList<int> appIds, CancellationToken cancellationToken = default)
    {
        var input = JsonSerializer.Serialize(new
        {
            ids = appIds.Select(id => new { appid = id }),
            context = new { language = "english", country_code = "US" },
            data_request = new { include_assets = true },
        });

        try
        {
            using var response = await http.GetAsync(
                "IStoreBrowseService/GetItems/v1/?input_json=" + Uri.EscapeDataString(input), cancellationToken)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new SteamApiException(
                    "Steam returned HTTP " + (int)response.StatusCode + ".", (int)response.StatusCode);
            }

            using var doc = JsonDocument.Parse(
                await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            return Parse(doc.RootElement);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SteamApiException("The request to Steam timed out.");
        }
        catch (HttpRequestException)
        {
            throw new SteamApiException("The request to Steam failed.");
        }
        catch (JsonException)
        {
            throw new SteamApiException("Steam returned a response that could not be read.");
        }
    }

    private static Dictionary<int, string> Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("response", out var response) || response.ValueKind != JsonValueKind.Object
            || !response.TryGetProperty("store_items", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            throw new SteamApiException("Steam returned a response that could not be read.");
        }

        var urls = new Dictionary<int, string>();
        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object
                && item.TryGetProperty("appid", out var id) && id.ValueKind == JsonValueKind.Number
                && id.TryGetInt32(out var appId)
                && item.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Object
                && Text(assets, "asset_url_format") is { } format
                && Text(assets, "header") is { } header)
            {
                urls[appId] = AssetBase + format.Replace("${FILENAME}", header, StringComparison.Ordinal);
            }
        }

        return urls;
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            && value.GetString() is { Length: > 0 } text
            ? text
            : null;
}
