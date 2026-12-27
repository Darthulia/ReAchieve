using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Domain;

namespace ReAchieve.Infrastructure.Persistence;

/// <summary>
/// The profile query filter (SPEC D10, 5.5) and its one named opt-out.
/// </summary>
public static class ProfileIsolation
{
    /// <summary>The name of the query filter on every <see cref="IProfileOwned"/> entity.</summary>
    public const string FilterName = "ProfileIsolation";

    /// <summary>
    /// CROSS-PROFILE READ. Removes only the profile filter from this query, so it can return rows of every profile.
    /// This is the only place in <c>src/</c> allowed to call <c>IgnoreQueryFilters</c> (a test enforces it).
    /// Use it only where cross-profile data is the point, and say why at the call site. Writes stay protected:
    /// saving a change to another profile's row still throws <see cref="ProfileIsolationException"/>.
    /// </summary>
    public static IQueryable<TEntity> IgnoreProfileIsolation<TEntity>(this IQueryable<TEntity> source)
        where TEntity : class, IProfileOwned =>
        source.IgnoreQueryFilters([FilterName]);
}
