using System.Diagnostics;
using System.Globalization;
using ReAchieve.Core.Steam;

namespace ReAchieve.RealAccountCheck;

/// <summary>
/// Calls the real client (so the real code paths are exercised) for each owner-chosen app and turns what happens into
/// counts and fixed words. It holds no response data beyond the counting: titles, names, URLs and ids never enter a
/// <see cref="Fact"/>.
/// </summary>
public sealed class CheckRunner(ISteamApiClient client, ObservationLog log)
{
    public async Task<(IReadOnlyList<CallFinding> Calls, BurstFinding? Burst)> RunAsync(
        string steamId, CheckOptions options, CancellationToken cancellationToken)
    {
        var calls = new List<CallFinding>();
        log.Drain();

        calls.Add(await TimedAsync("GetOwnedGames", null, () => OwnedGamesAsync(steamId, cancellationToken)));
        if (calls[^1].Outcome != Outcomes.AuthorizationFailed)
        {
            calls.Add(await TimedAsync("GetPlayerSummaries", null, () => SummaryAsync(steamId, cancellationToken)));
        }

        foreach (var target in options.Targets)
        {
            if (calls.Any(c => c.Outcome == Outcomes.AuthorizationFailed))
            {
                break;
            }

            HashSet<string>? hidden = null;
            var schemaCall = await TimedAsync("GetSchemaForGame", target.Role, async () =>
            {
                var result = await client.GetSchemaForGameAsync(target.AppId, cancellationToken);
                if (result is SteamResult<GameSchema>.Success ok)
                {
                    hidden = ok.Value.Achievements.Where(a => a.Hidden).Select(a => a.ApiName).ToHashSet(StringComparer.Ordinal);
                }

                return Map(result, SchemaFacts);
            });
            calls.Add(schemaCall);
            calls.Add(await TimedAsync("GetPlayerAchievements", target.Role, async () =>
                MapAchievements(await client.GetPlayerAchievementsAsync(steamId, target.AppId, cancellationToken), hidden)));
            calls.Add(await TimedAsync("GetGlobalAchievementPercentagesForApp", target.Role, async () =>
                Map(await client.GetGlobalAchievementPercentagesAsync(target.AppId, cancellationToken), list => PercentFacts(list, hidden))));
        }

        BurstFinding? burst = null;
        if (options.Burst > 0 && options.BurstTarget is { } burstTarget && calls.All(c => c.Outcome != Outcomes.AuthorizationFailed))
        {
            burst = await BurstAsync(steamId, burstTarget, options, cancellationToken);
        }

        return (calls, burst);
    }

    private async Task<BurstFinding> BurstAsync(string steamId, AppTarget target, CheckOptions options, CancellationToken cancellationToken)
    {
        log.Drain();
        var watch = Stopwatch.StartNew();
        var results = await Task.WhenAll(Enumerable.Range(0, options.Burst)
            .Select(_ => client.GetPlayerAchievementsAsync(steamId, target.AppId, cancellationToken)));
        watch.Stop();

        var outcomes = results.GroupBy(r => OutcomeOf(r)).ToDictionary(g => g.Key, g => g.Count());
        return new BurstFinding(
            target.Role, options.Burst, options.Concurrency, TimeSpan.FromMilliseconds(options.SpacingMs), options.Attempts,
            watch.Elapsed, log.Drain(), outcomes);
    }

    private async Task<CallFinding> TimedAsync(string endpoint, string? role, Func<Task<(string Outcome, IReadOnlyList<Fact> Facts)>> call)
    {
        var watch = Stopwatch.StartNew();
        var (outcome, facts) = await call();
        watch.Stop();
        return new CallFinding(endpoint, role, outcome, watch.Elapsed, log.Drain(), facts);
    }

    private async Task<(string, IReadOnlyList<Fact>)> OwnedGamesAsync(string steamId, CancellationToken ct)
    {
        try
        {
            var games = await client.GetOwnedGamesAsync(steamId, ct);
            return (Outcomes.Ok, [new Fact(FactLabels.OwnedGames, Count(games.Count))]);
        }
        catch (SteamAuthorizationException)
        {
            return (Outcomes.AuthorizationFailed, []);
        }
        catch (SteamPrivateProfileException)
        {
            return (Outcomes.PrivateProfile, []);
        }
        catch (SteamApiException)
        {
            return (Outcomes.Failed, []);
        }
    }

    private async Task<(string, IReadOnlyList<Fact>)> SummaryAsync(string steamId, CancellationToken ct)
    {
        try
        {
            var summary = await client.GetPlayerSummaryAsync(steamId, ct);
            return summary is null
                ? (Outcomes.NotFound, [])
                : (Outcomes.Ok,
                [
                    new Fact(FactLabels.PlayerNamePresent, YesNo(!string.IsNullOrWhiteSpace(summary.DisplayName))),
                    new Fact(FactLabels.PlayerAvatarPresent, YesNo(!string.IsNullOrWhiteSpace(summary.AvatarUrl))),
                ]);
        }
        catch (SteamAuthorizationException)
        {
            return (Outcomes.AuthorizationFailed, []);
        }
        catch (SteamApiException)
        {
            return (Outcomes.Failed, []);
        }
    }

    private static (string, IReadOnlyList<Fact>) Map<T>(SteamResult<T> result, Func<T, IReadOnlyList<Fact>> facts) => result switch
    {
        SteamResult<T>.Success ok => (Outcomes.Ok, facts(ok.Value)),
        SteamResult<T>.NotFound => (Outcomes.NotFound, []),
        SteamResult<T>.AuthorizationFailed a => (Outcomes.AuthorizationFailed, StatusFact(a.StatusCode)),
        SteamResult<T>.Failed f => (Outcomes.Failed, StatusFact(f.StatusCode)),
        _ => (Outcomes.Failed, []),
    };

    private static (string, IReadOnlyList<Fact>) MapAchievements(AchievementsResult result, HashSet<string>? hidden) => result switch
    {
        AchievementsResult.Achievements a => (Outcomes.Ok, PlayerFacts(a.Items, hidden)),
        AchievementsResult.NoAchievements => (Outcomes.NoAchievements, []),
        AchievementsResult.AuthorizationFailed x => (Outcomes.AuthorizationFailed, StatusFact(x.StatusCode)),
        AchievementsResult.Failed f => (Outcomes.Failed, StatusFact(f.StatusCode)),
        _ => (Outcomes.Failed, []),
    };

    private static string OutcomeOf(AchievementsResult result) => result switch
    {
        AchievementsResult.Achievements => Outcomes.Ok,
        AchievementsResult.NoAchievements => Outcomes.NoAchievements,
        AchievementsResult.AuthorizationFailed => Outcomes.AuthorizationFailed,
        _ => Outcomes.Failed,
    };

    private static IReadOnlyList<Fact> SchemaFacts(GameSchema schema)
    {
        var all = schema.Achievements;
        return
        [
            new Fact(FactLabels.SchemaAchievements, Count(all.Count)),
            new Fact(FactLabels.SchemaHidden, Count(all.Count(a => a.Hidden))),
            new Fact(FactLabels.SchemaHiddenWithText, Count(all.Count(a => a.Hidden && HasText(a.Description)))),
            new Fact(FactLabels.SchemaVisibleWithText, Count(all.Count(a => !a.Hidden && HasText(a.Description)))),
        ];
    }

    private static IReadOnlyList<Fact> PlayerFacts(IReadOnlyList<PlayerAchievement> items, HashSet<string>? hidden)
    {
        var facts = new List<Fact>
        {
            new(FactLabels.PlayerAchievements, Count(items.Count)),
            new(FactLabels.PlayerUnlocked, Count(items.Count(i => i.Unlocked))),
            new(FactLabels.PlayerWithName, Count(items.Count(i => HasText(i.Name)))),
            new(FactLabels.PlayerWithText, Count(items.Count(i => HasText(i.Description)))),
        };
        if (hidden is not null)
        {
            facts.Add(new Fact(FactLabels.PlayerHiddenWithText, Count(items.Count(i => hidden.Contains(i.ApiName) && HasText(i.Description)))));
            facts.Add(new Fact(FactLabels.PlayerLockedHiddenWithText, Count(items.Count(i => hidden.Contains(i.ApiName) && !i.Unlocked && HasText(i.Description)))));
        }

        return facts;
    }

    private static IReadOnlyList<Fact> PercentFacts(IReadOnlyList<GlobalAchievementPercentage> list, HashSet<string>? hidden)
    {
        var facts = new List<Fact> { new(FactLabels.PercentEntries, Count(list.Count)) };
        if (hidden is not null)
        {
            facts.Add(new Fact(FactLabels.PercentHiddenEntries, Count(list.Count(p => hidden.Contains(p.ApiName)))));
        }

        return facts;
    }

    private static IReadOnlyList<Fact> StatusFact(int? status) =>
        status is { } s ? [new Fact(FactLabels.ClientStatus, Count(s))] : [];

    private static bool HasText(string? value) => !string.IsNullOrWhiteSpace(value);

    private static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static string YesNo(bool value) => value ? "yes" : "no";
}
