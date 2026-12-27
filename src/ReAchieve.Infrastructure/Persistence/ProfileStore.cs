using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Stores;

namespace ReAchieve.Infrastructure.Persistence;

/// <summary><see cref="IProfileStore"/> on the database. The profile list is not profile-owned, so no profile scope.</summary>
public sealed class ProfileStore(IAppDbContextFactory factory) : IProfileStore
{
    public async Task<bool> ExistsAsync(string profileId, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateWithoutProfile();
        return await context.Profiles.AnyAsync(p => p.ProfileId == profileId, cancellationToken);
    }

    public async Task<Profile?> FindAsync(string profileId, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateWithoutProfile();
        return await context.Profiles.AsNoTracking()
            .SingleOrDefaultAsync(p => p.ProfileId == profileId, cancellationToken);
    }

    public async Task<IReadOnlyList<Profile>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateWithoutProfile();
        return await context.Profiles.AsNoTracking()
            .OrderBy(p => p.AddedAt).ThenBy(p => p.ProfileId)
            .ToListAsync(cancellationToken);
    }

    public async Task SelectAsync(string profileId, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateWithoutProfile();
        foreach (var profile in await context.Profiles.ToListAsync(cancellationToken))
        {
            profile.IsSelected = profile.ProfileId == profileId;
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task AddAsync(Profile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ProfileIds.EnsureValid(profile.ProfileId, nameof(profile));

        await using var context = factory.CreateWithoutProfile();
        context.Profiles.Add(profile);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task SetSummaryAsync(
        string profileId, string personaName, string? avatarUrl, CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateWithoutProfile();
        var profile = await context.Profiles.SingleOrDefaultAsync(p => p.ProfileId == profileId, cancellationToken);
        if (profile is null)
        {
            return;
        }

        profile.PersonaName = personaName;
        profile.AvatarUrl = avatarUrl;
        await context.SaveChangesAsync(cancellationToken);
    }
}
