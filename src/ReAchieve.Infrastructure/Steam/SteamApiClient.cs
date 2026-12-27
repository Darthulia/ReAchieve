using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Polly.Timeout;
using ReAchieve.Core.Configuration;
using ReAchieve.Core.Steam;

namespace ReAchieve.Infrastructure.Steam;

/// <summary>
/// Typed HttpClient for the Steam Web API. The key is added to the query string here and nowhere else; every
/// exception thrown uses fixed text (no URL, no inner exception) so the key cannot leak through messages.
/// </summary>
public sealed class SteamApiClient(HttpClient http, ISteamCredentialResolver credentials)
    : ISteamApiClient, ISteamApiKeyTester
{
    /// <summary>
    /// Tests a key that is not saved yet with GetPlayerSummaries, which needs a key but no profile data. Without a known
    /// SteamID "0" is asked for: an unknown id gives an empty list, not an error (UNVERIFIED against the real API).
    /// </summary>
    public async Task<ApiKeyTestResult> TestApiKeyAsync(string apiKey, string? steamId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await GetPlayerSummaryAsync(apiKey, steamId ?? "0", cancellationToken).ConfigureAwait(false);
            return ApiKeyTestResult.Accepted;
        }
        catch (SteamAuthorizationException)
        {
            return ApiKeyTestResult.Rejected;
        }
        catch (SteamApiException)
        {
            return ApiKeyTestResult.Unavailable;
        }
    }

    public async Task<IReadOnlyList<OwnedGame>> GetOwnedGamesAsync(string steamId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var key = credentials.ResolveApiKey();
        if (key.Status != SecretStatus.Valid || key.Value is null)
        {
            throw new SteamAuthorizationException("The Steam API key is missing or invalid.");
        }

        var path = "IPlayerService/GetOwnedGames/v0001/"
            + $"?key={Uri.EscapeDataString(key.Value)}"
            + $"&steamid={Uri.EscapeDataString(steamId)}"
            + "&include_played_free_games=true&include_appinfo=true&format=json";

        try
        {
            using var response = await http.GetAsync(path, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new SteamAuthorizationException(
                    "Steam rejected the API key (HTTP " + (int)response.StatusCode + ").", (int)response.StatusCode);
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new SteamApiException(
                    "Steam returned HTTP " + (int)response.StatusCode + ".", (int)response.StatusCode);
            }

            var body = await response.Content.ReadFromJsonAsync<OwnedGamesEnvelope>(cancellationToken).ConfigureAwait(false);
            return Map(body);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SteamApiException("The request to Steam timed out.");
        }
        catch (TimeoutRejectedException)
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

    /// <summary>
    /// GetPlayerSummaries for one profile. Same semantics as <see cref="GetOwnedGamesAsync"/>: failures throw. The response
    /// shape is documented but UNVERIFIED against the real API (checked in #10): <c>response.players[0].personaname</c> and
    /// <c>avatarfull</c>. An empty player list returns null (unknown profile). A player without a name is unreadable.
    /// </summary>
    public async Task<PlayerSummary?> GetPlayerSummaryAsync(string steamId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var key = credentials.ResolveApiKey();
        if (key.Status != SecretStatus.Valid || key.Value is null)
        {
            throw new SteamAuthorizationException("The Steam API key is missing or invalid.");
        }

        return await GetPlayerSummaryAsync(key.Value, steamId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<PlayerSummary?> GetPlayerSummaryAsync(string apiKey, string steamId, CancellationToken cancellationToken)
    {
        var path = "ISteamUser/GetPlayerSummaries/v0002/"
            + $"?key={Uri.EscapeDataString(apiKey)}"
            + $"&steamids={Uri.EscapeDataString(steamId)}&format=json";

        try
        {
            using var response = await http.GetAsync(path, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new SteamAuthorizationException(
                    "Steam rejected the API key (HTTP " + (int)response.StatusCode + ").", (int)response.StatusCode);
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new SteamApiException(
                    "Steam returned HTTP " + (int)response.StatusCode + ".", (int)response.StatusCode);
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("response", out var resp) || resp.ValueKind != JsonValueKind.Object
                || !resp.TryGetProperty("players", out var players) || players.ValueKind != JsonValueKind.Array)
            {
                throw new SteamApiException("Steam returned a response that could not be read.");
            }

            if (players.GetArrayLength() == 0)
            {
                return null;
            }

            var player = players[0];
            var name = player.ValueKind == JsonValueKind.Object ? OptionalString(player, "personaname") : null;
            return name is null
                ? throw new SteamApiException("Steam returned a response that could not be read.")
                : new PlayerSummary(name, OptionalString(player, "avatarfull"));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SteamApiException("The request to Steam timed out.");
        }
        catch (TimeoutRejectedException)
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

    /// <summary>
    /// GetSchemaForGame. Per-game problems come back as a <see cref="SteamResult{T}"/>. Documented shape, UNVERIFIED
    /// until #10 (R1): <c>game.availableGameStats.achievements[]</c> with name, displayName, hidden (0/1), description,
    /// icon, icongray. Missing <c>game</c> content, no <c>achievements</c> or an empty list is NotFound (positive signal);
    /// a missing/non-object <c>game</c> property, a non-array list or an entry without name is Failed. A hidden
    /// achievement keeps whatever description the API returns (null if none).
    /// </summary>
    public async Task<SteamResult<GameSchema>> GetSchemaForGameAsync(int appId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var key = credentials.ResolveApiKey();
        if (key.Status != SecretStatus.Valid || key.Value is null)
        {
            return new SteamResult<GameSchema>.AuthorizationFailed("The Steam API key is missing or invalid.");
        }

        var path = "ISteamUserStats/GetSchemaForGame/v2/"
            + $"?key={Uri.EscapeDataString(key.Value)}"
            + $"&appid={appId}&l=english&format=json";

        return await GetPerGameAsync(path, authorizationApplies: true, ParseSchema, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// GetGlobalAchievementPercentagesForApp. A public endpoint: no key is sent and none is required, so a 401/403 is a
    /// plain failure here (not an authorization abort). UNVERIFIED shape until #10:
    /// <c>achievementpercentages.achievements[]</c> with name and percent (a number or a numeric string).
    /// An empty or missing list is NotFound.
    /// </summary>
    public Task<SteamResult<IReadOnlyList<GlobalAchievementPercentage>>> GetGlobalAchievementPercentagesAsync(int appId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var path = $"ISteamUserStats/GetGlobalAchievementPercentagesForApp/v0002/?gameid={appId}&format=json";
        return GetPerGameAsync(path, authorizationApplies: false, ParsePercentages, cancellationToken);
    }

    private async Task<SteamResult<T>> GetPerGameAsync<T>(
        string path, bool authorizationApplies, Func<int, string, SteamResult<T>> parse, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync(path, cancellationToken).ConfigureAwait(false);
            var status = (int)response.StatusCode;

            if (authorizationApplies && response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return new SteamResult<T>.AuthorizationFailed("Steam rejected the API key (HTTP " + status + ").", status);
            }

            if (!response.IsSuccessStatusCode)
            {
                return new SteamResult<T>.Failed("Steam returned HTTP " + status + ".", status);
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return parse(status, body);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new SteamResult<T>.Failed("The request to Steam timed out.");
        }
        catch (TimeoutRejectedException)
        {
            return new SteamResult<T>.Failed("The request to Steam timed out.");
        }
        catch (HttpRequestException)
        {
            return new SteamResult<T>.Failed("The request to Steam failed.");
        }
    }

    private static SteamResult<GameSchema> ParseSchema(int status, string body)
    {
        var unreadable = new SteamResult<GameSchema>.Failed("Steam returned a response that could not be read.", status);
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("game", out var game) || game.ValueKind != JsonValueKind.Object)
            {
                return unreadable;
            }

            if (!game.TryGetProperty("availableGameStats", out var stats) || stats.ValueKind != JsonValueKind.Object
                || !stats.TryGetProperty("achievements", out var list))
            {
                return new SteamResult<GameSchema>.NotFound();
            }

            if (list.ValueKind != JsonValueKind.Array)
            {
                return unreadable;
            }

            var items = new List<AchievementDefinition>();
            foreach (var item in list.EnumerateArray())
            {
                var apiName = item.ValueKind == JsonValueKind.Object ? OptionalString(item, "name") : null;
                if (apiName is null)
                {
                    return unreadable;
                }

                var hidden = item.TryGetProperty("hidden", out var h)
                    && (h.ValueKind == JsonValueKind.True
                        || (h.ValueKind == JsonValueKind.Number && h.TryGetInt32(out var flag) && flag == 1));

                items.Add(new AchievementDefinition(
                    apiName,
                    OptionalString(item, "displayName") ?? apiName,
                    OptionalString(item, "description"),
                    OptionalString(item, "icon"),
                    OptionalString(item, "icongray"),
                    hidden));
            }

            return items.Count == 0
                ? new SteamResult<GameSchema>.NotFound()
                : new SteamResult<GameSchema>.Success(new GameSchema(items));
        }
        catch (JsonException)
        {
            return unreadable;
        }
    }

    private static SteamResult<IReadOnlyList<GlobalAchievementPercentage>> ParsePercentages(int status, string body)
    {
        var unreadable = new SteamResult<IReadOnlyList<GlobalAchievementPercentage>>.Failed("Steam returned a response that could not be read.", status);
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("achievementpercentages", out var root) || root.ValueKind != JsonValueKind.Object)
            {
                return unreadable;
            }

            if (!root.TryGetProperty("achievements", out var list))
            {
                return new SteamResult<IReadOnlyList<GlobalAchievementPercentage>>.NotFound();
            }

            if (list.ValueKind != JsonValueKind.Array)
            {
                return unreadable;
            }

            var items = new List<GlobalAchievementPercentage>();
            foreach (var item in list.EnumerateArray())
            {
                var apiName = item.ValueKind == JsonValueKind.Object ? OptionalString(item, "name") : null;
                if (apiName is null || !item.TryGetProperty("percent", out var p))
                {
                    return unreadable;
                }

                double percent;
                if (p.ValueKind == JsonValueKind.Number)
                {
                    percent = p.GetDouble();
                }
                else if (p.ValueKind != JsonValueKind.String
                    || !double.TryParse(p.GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out percent))
                {
                    return unreadable;
                }

                items.Add(new GlobalAchievementPercentage(apiName, percent));
            }

            return items.Count == 0
                ? new SteamResult<IReadOnlyList<GlobalAchievementPercentage>>.NotFound()
                : new SteamResult<IReadOnlyList<GlobalAchievementPercentage>>.Success(items);
        }
        catch (JsonException)
        {
            return unreadable;
        }
    }


    /// <summary>
    /// GetPlayerAchievements for one game. Per-game problems come back as an <see cref="AchievementsResult"/>,
    /// never as an exception (cancellation excepted). Retries come from the HttpClient pipeline (SPEC 5.4); no URL, key or inner
    /// exception ever appears in a reason.
    /// </summary>
    public async Task<AchievementsResult> GetPlayerAchievementsAsync(string steamId, int appId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var key = credentials.ResolveApiKey();
        if (key.Status != SecretStatus.Valid || key.Value is null)
        {
            return new AchievementsResult.AuthorizationFailed("The Steam API key is missing or invalid.");
        }

        var path = "ISteamUserStats/GetPlayerAchievements/v0001/"
            + $"?key={Uri.EscapeDataString(key.Value)}"
            + $"&steamid={Uri.EscapeDataString(steamId)}"
            + $"&appid={appId}&l=english&format=json";

        try
        {
            // Retries, backoff, Retry-After and the concurrency limit live in the HttpClient pipeline
            // (SteamResiliencePipeline); an exhausted 429/5xx arrives here as the last response.
            using var response = await http.GetAsync(path, cancellationToken).ConfigureAwait(false);
            var status = (int)response.StatusCode;

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return new AchievementsResult.AuthorizationFailed("Steam rejected the API key (HTTP " + status + ").", status);
            }

            if (status == 500)
            {
                // SPEC 5.4: Steam answers 500 (not the usual 400) for some games that have no achievements. Only
                // a successful, empty schema proves that; every other schema outcome leaves the game unknown (D6).
                var schema = await GetSchemaForGameAsync(appId, cancellationToken).ConfigureAwait(false);
                return schema is SteamResult<GameSchema>.NotFound
                    ? new AchievementsResult.NoAchievements()
                    : new AchievementsResult.Failed("Steam returned HTTP 500 after retries.", status);
            }

            if (status == 429 || status >= 500)
            {
                return new AchievementsResult.Failed("Steam returned HTTP " + status + " after retries.", status);
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return ClassifyAchievementsResponse(status, body);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new AchievementsResult.Failed("The request to Steam timed out.");
        }
        catch (TimeoutRejectedException)
        {
            return new AchievementsResult.Failed("The request to Steam timed out.");
        }
        catch (HttpRequestException)
        {
            return new AchievementsResult.Failed("The request to Steam failed.");
        }
    }
    /// <summary>
    /// THE mapping table for GetPlayerAchievements (SPEC D6, R2). Only HTTP statuses other than 401/403/429/5xx get
    /// here (those are handled by the caller). The "no stats" shape (HTTP 400, "Requested app has no stats") is verified
    /// against the real API, from one sampled game (SPEC section 9, R2).
    /// <code>
    /// Response                                                              Result
    /// --------------------------------------------------------------------  ----------------------------------
    /// JSON unreadable, no "playerstats" object                              Failed
    /// playerstats.error contains "no stats" (any status, e.g. 400)          NoAchievements   (positive signal)
    /// playerstats.error present, any other text                             Failed
    /// non-success HTTP status (e.g. 400/404 without a no-stats error)       Failed
    /// playerstats.success is not true                                       Failed
    /// success true, "achievements" missing or an empty array                NoAchievements   (positive signal)
    /// "achievements" present but not an array, or an entry without apiname  Failed (whole game; no partial data)
    /// success true, non-empty valid "achievements"                          Achievements
    /// </code>
    /// 401/403 are AuthorizationFailed; 429/5xx after retries, network errors and timeouts are Failed.
    /// Unknown extra JSON fields are ignored.
    /// </summary>
    private static AchievementsResult ClassifyAchievementsResponse(int status, string body)
    {
        var unreadable = new AchievementsResult.Failed("Steam returned a response that could not be read.", status);

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return unreadable;
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("playerstats", out var stats)
                || stats.ValueKind != JsonValueKind.Object)
            {
                return unreadable;
            }

            if (stats.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(error.GetString()))
            {
                return error.GetString()!.Contains(NoStatsMarker, StringComparison.OrdinalIgnoreCase)
                    ? new AchievementsResult.NoAchievements()
                    : new AchievementsResult.Failed("Steam reported an error for this game.", status);
            }

            if (status is < 200 or > 299)
            {
                return new AchievementsResult.Failed("Steam returned HTTP " + status + ".", status);
            }

            if (!stats.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.True)
            {
                return unreadable;
            }

            if (!stats.TryGetProperty("achievements", out var list))
            {
                return new AchievementsResult.NoAchievements();
            }

            if (list.ValueKind != JsonValueKind.Array)
            {
                return unreadable;
            }

            var items = new List<PlayerAchievement>();
            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object
                    || !item.TryGetProperty("apiname", out var apiName) || apiName.ValueKind != JsonValueKind.String
                    || string.IsNullOrEmpty(apiName.GetString()))
                {
                    return unreadable;
                }

                // Guessing "locked" here could raise a false lost completion (D6), so the game is unknown instead.
                if (!item.TryGetProperty("achieved", out var achieved) || ReadFlag(achieved) is not { } unlocked)
                {
                    return unreadable;
                }

                DateTimeOffset? unlockTime = item.TryGetProperty("unlocktime", out var time)
                    && time.ValueKind == JsonValueKind.Number && time.TryGetInt64(out var unix) && unix > 0
                    ? DateTimeOffset.FromUnixTimeSeconds(unix)
                    : null;

                items.Add(new PlayerAchievement(
                    apiName.GetString()!,
                    unlocked,
                    unlocked ? unlockTime : null,
                    OptionalString(item, "name"),
                    OptionalString(item, "description")));
            }

            return items.Count == 0 ? new AchievementsResult.NoAchievements() : new AchievementsResult.Achievements(items);
        }
    }

    /// <summary>Case-insensitive text of the "Requested app has no stats" error, verified against the real API (SPEC section 9, R2).</summary>
    private const string NoStatsMarker = "no stats";

    /// <summary>0/1 or false/true; null for anything else.</summary>
    private static bool? ReadFlag(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number when value.TryGetInt32(out var n) && n is 0 or 1 => n == 1,
        _ => null,
    };

    private static string? OptionalString(JsonElement item, string name) =>
        item.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(v.GetString())
            ? v.GetString()
            : null;


    private static IReadOnlyList<OwnedGame> Map(OwnedGamesEnvelope? body)
    {
        var response = body?.Response ?? throw new SteamApiException("Steam returned a response that could not be read.");

        // A private profile returns an empty "response" object; an empty library still has game_count (0).
        if (response.GameCount is null && response.Games is null)
        {
            throw new SteamPrivateProfileException();
        }

        return (response.Games ?? [])
            .Select(g => new OwnedGame(
                g.AppId,
                g.Name ?? string.Empty,
                TimeSpan.FromMinutes(g.PlaytimeForever),
                g.LastPlayedUnix > 0 ? DateTimeOffset.FromUnixTimeSeconds(g.LastPlayedUnix) : null,
                TimeSpan.FromMinutes(g.PlaytimeTwoWeeks)))
            .ToList();
    }

    private sealed class OwnedGamesEnvelope
    {
        [JsonPropertyName("response")]
        public OwnedGamesResponse? Response { get; set; }
    }

    private sealed class OwnedGamesResponse
    {
        [JsonPropertyName("game_count")]
        public int? GameCount { get; set; }

        [JsonPropertyName("games")]
        public List<OwnedGameDto>? Games { get; set; }
    }

    private sealed class OwnedGameDto
    {
        [JsonPropertyName("appid")]
        public int AppId { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("playtime_forever")]
        public long PlaytimeForever { get; set; }

        [JsonPropertyName("playtime_2weeks")]
        public long PlaytimeTwoWeeks { get; set; }

        [JsonPropertyName("rtime_last_played")]
        public long LastPlayedUnix { get; set; }
    }
}
