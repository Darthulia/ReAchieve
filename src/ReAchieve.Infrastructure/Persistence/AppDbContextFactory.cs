using Microsoft.EntityFrameworkCore;
using ReAchieve.Core.Profiles;

namespace ReAchieve.Infrastructure.Persistence;

public sealed class AppDbContextFactory(DbContextOptions<AppDbContext> options, IActiveProfile activeProfile) : IAppDbContextFactory
{
    public AppDbContext CreateForActiveProfile() => new(options, activeProfile.ProfileId);

    public AppDbContext CreateForProfile(string profileId) => new(options, ProfileIds.EnsureValid(profileId, nameof(profileId)));

    public AppDbContext CreateWithoutProfile() => new(options, profileId: null);
}
