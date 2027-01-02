using Microsoft.Extensions.DependencyInjection;
using ReAchieve.Core.OwnedGames;

namespace ReAchieve.Infrastructure.Refresh;

public static class OwnedGamesRuleRegistration
{
    /// <summary>The special rules in use (SPEC 5.2), one line each. Removing a line turns that rule off.</summary>
    public static IServiceCollection AddOwnedGamesRules(this IServiceCollection services)
    {
        services.AddSingleton<OwnedGamesRules>();
        services.AddSingleton<IOwnedGamesRule, HalfLife2EpisodesRule>();
        return services;
    }
}
