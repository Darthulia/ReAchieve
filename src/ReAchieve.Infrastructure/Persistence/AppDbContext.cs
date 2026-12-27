using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using ReAchieve.Core.Domain;

namespace ReAchieve.Infrastructure.Persistence;

/// <summary>
/// The application database (SPEC 5.5, D9, D10). Each instance is bound to one profile, or to none, for its whole
/// lifetime; create it through <see cref="IAppDbContextFactory"/>.
/// <list type="bullet">
/// <item>Reads: every <see cref="IProfileOwned"/> entity has the named query filter
/// <see cref="ProfileIsolation.FilterName"/>, so queries return only rows of <see cref="ProfileId"/>. A context
/// bound to no profile sees no profile-owned rows. Non-profile tables (the profile list) are not filtered.</item>
/// <item>Writes: new profile-owned rows with an empty <c>ProfileId</c> are stamped with <see cref="ProfileId"/>.
/// Any new, changed or deleted row of another profile, a change of a row's <c>ProfileId</c>, or a profile-owned
/// write without a bound profile throws <see cref="ProfileIsolationException"/> before anything is sent.</item>
/// <item>Detached updates and deletes (an entity built from an id): <c>ProfileId</c> is a concurrency token, so every
/// UPDATE and DELETE also has <c>WHERE ProfileId = &lt;this profile&gt;</c>. An id of another profile's row matches
/// nothing; the save is rolled back and throws <see cref="ProfileIsolationException"/>.</item>
/// <item>Children of a game reference it by the composite key (ProfileId, AppId), so the database itself refuses a
/// child that points at another profile's game.</item>
/// <item>Bulk <c>ExecuteUpdate</c>/<c>ExecuteDelete</c> are queries and select only this profile's rows. An UPDATE
/// that sets <c>ProfileId</c> is refused by <see cref="ProfileIdUpdateGuard"/>, so rows cannot be moved to another
/// profile.</item>
/// </list>
/// Known limits, guarded by a source scan test instead: raw SQL (<c>ExecuteSql*</c>, <c>SqlQuery*</c>) and EF's own
/// re-read by key (<c>GetDatabaseValues</c>, <c>Reload</c>) do not apply query filters, so they are not used in
/// <c>src/</c>. To re-read a row, query it again through its <c>DbSet</c>.
/// </summary>
public sealed class AppDbContext : DbContext
{
    internal const int ProfileIdMaxLength = 17;

    internal AppDbContext(DbContextOptions<AppDbContext> options, string? profileId)
        : base(options)
    {
        ProfileId = profileId;
    }

    /// <summary>The profile this context is bound to, or null for none.</summary>
    public string? ProfileId { get; }

    public DbSet<Profile> Profiles => Set<Profile>();

    public DbSet<SettingOverride> SettingOverrides => Set<SettingOverride>();

    public DbSet<StoredSecret> StoredSecrets => Set<StoredSecret>();

    public DbSet<Game> Games => Set<Game>();

    public DbSet<GameAchievement> GameAchievements => Set<GameAchievement>();

    public DbSet<GameSnapshot> GameSnapshots => Set<GameSnapshot>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<RefreshLog> RefreshLogs => Set<RefreshLog>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnforceProfileIsolation();
        try
        {
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw RowNotInProfile(ex);
        }
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        EnforceProfileIsolation();
        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw RowNotInProfile(ex);
        }
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.AddInterceptors(ProfileIdUpdateGuard.Instance);

    // ProfileId is the only concurrency token, so a concurrency failure means the row is not in this profile
    // (or no longer exists). It is reported as an isolation failure so no caller "reloads and retries" a foreign id.
    private static ProfileIsolationException RowNotInProfile(DbUpdateConcurrencyException inner) =>
        new("A changed or deleted row was not found in this profile; nothing was saved.", inner);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Profile>(profile =>
        {
            profile.HasKey(p => p.ProfileId);
            profile.Property(p => p.ProfileId).HasMaxLength(ProfileIdMaxLength);
            profile.Property(p => p.PersonaName).HasMaxLength(256);
            profile.Property(p => p.AvatarUrl).HasMaxLength(1024);
        });

        modelBuilder.Entity<SettingOverride>(setting =>
        {
            setting.HasKey(s => s.Name);
            setting.Property(s => s.Name).HasMaxLength(64);
            setting.Property(s => s.Value).HasMaxLength(64);
        });

        modelBuilder.Entity<StoredSecret>(secret =>
        {
            secret.HasKey(s => s.Name);
            secret.Property(s => s.Name).HasMaxLength(64);
        });

        modelBuilder.Entity<Game>(game =>
        {
            ConfigureProfileOwned(game);
            game.HasAlternateKey(g => new { g.ProfileId, g.AppId });
            game.Property(g => g.Name).HasMaxLength(512);
        });

        modelBuilder.Entity<GameAchievement>(achievement =>
        {
            ConfigureProfileOwned(achievement, ownedByGame: false);
            achievement.HasOne<Game>().WithMany(g => g.Achievements)
                .HasForeignKey(a => new { a.ProfileId, a.AppId })
                .HasPrincipalKey(g => new { g.ProfileId, g.AppId })
                .OnDelete(DeleteBehavior.Restrict);
            achievement.HasIndex(a => new { a.ProfileId, a.AppId, a.ApiName }).IsUnique();
            achievement.Property(a => a.ApiName).HasMaxLength(256);
            achievement.Property(a => a.DisplayName).HasMaxLength(512);
            achievement.Property(a => a.IconUrl).HasMaxLength(1024);
            achievement.Property(a => a.IconGrayUrl).HasMaxLength(1024);
        });

        modelBuilder.Entity<GameSnapshot>(snapshot =>
        {
            ConfigureProfileOwned(snapshot, ownedByGame: false);
            snapshot.HasOne<Game>().WithMany(g => g.Snapshots)
                .HasForeignKey(s => new { s.ProfileId, s.AppId })
                .HasPrincipalKey(g => new { g.ProfileId, g.AppId })
                .OnDelete(DeleteBehavior.Restrict);
            snapshot.HasIndex(s => new { s.ProfileId, s.AppId, s.TakenAt });
        });

        modelBuilder.Entity<Notification>(notification =>
        {
            ConfigureProfileOwned(notification);
            notification.Property(n => n.Type).HasConversion<string>().HasMaxLength(64);
            notification.Property(n => n.Title).HasMaxLength(256);
            notification.HasIndex(n => new { n.ProfileId, n.CreatedAt });
        });

        modelBuilder.Entity<RefreshLog>(log =>
        {
            ConfigureProfileOwned(log);
            log.Property(l => l.Mode).HasConversion<string>().HasMaxLength(32);
            log.Property(l => l.Outcome).HasConversion<string>().HasMaxLength(32);
            log.HasIndex(l => new { l.ProfileId, l.StartedAt });
        });

        StoreDateTimesAsUtc(modelBuilder);
    }

    /// <summary>
    /// Key, length and filter for a profile-owned entity. Rows owned by a game reach the profile through the game,
    /// so only the others get their own foreign key to the profile list.
    /// </summary>
    private void ConfigureProfileOwned<TEntity>(EntityTypeBuilder<TEntity> entity, bool ownedByGame = true)
        where TEntity : class, IProfileOwned
    {
        // Concurrency token: every UPDATE and DELETE also checks ProfileId, so an id of another profile's row matches nothing.
        entity.Property(e => e.ProfileId).HasMaxLength(ProfileIdMaxLength).IsRequired().IsConcurrencyToken();
        entity.HasQueryFilter(ProfileIsolation.FilterName, e => e.ProfileId == ProfileId);
        if (ownedByGame)
        {
            entity.HasOne<Profile>().WithMany().HasForeignKey(e => e.ProfileId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    private static void StoreDateTimesAsUtc(ModelBuilder modelBuilder)
    {
        // SPEC 5.2: timestamps are stored in UTC. A local time is converted on write; values read back are marked as UTC.
        // An unspecified kind is taken to be UTC already.
        foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetProperties()))
        {
            if (property.ClrType == typeof(DateTime))
            {
                property.SetValueConverter(new ValueConverter<DateTime, DateTime>(
                    v => ToUtc(v), v => DateTime.SpecifyKind(v, DateTimeKind.Utc)));
            }
            else if (property.ClrType == typeof(DateTime?))
            {
                property.SetValueConverter(new ValueConverter<DateTime?, DateTime?>(
                    v => v.HasValue ? ToUtc(v.Value) : v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v));
            }
        }
    }

    private static DateTime ToUtc(DateTime value) => value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value;

    private void EnforceProfileIsolation()
    {
        ChangeTracker.DetectChanges();
        foreach (var entry in ChangeTracker.Entries<IProfileOwned>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    StampOrCheck(entry);
                    break;
                case EntityState.Modified:
                case EntityState.Deleted:
                    CheckExisting(entry);
                    break;
                case EntityState.Detached:
                case EntityState.Unchanged:
                default:
                    break;
            }
        }
    }

    private void StampOrCheck(EntityEntry<IProfileOwned> entry)
    {
        var typeName = entry.Metadata.ClrType.Name;
        if (ProfileId is null)
        {
            throw new ProfileIsolationException($"A new {typeName} row cannot be saved by a data scope without a profile.");
        }

        var property = entry.Property(e => e.ProfileId);
        if (string.IsNullOrEmpty(property.CurrentValue))
        {
            property.CurrentValue = ProfileId;
        }
        else if (!string.Equals(property.CurrentValue, ProfileId, StringComparison.Ordinal))
        {
            throw new ProfileIsolationException($"A new {typeName} row names a different profile than its data scope.");
        }
    }

    private void CheckExisting(EntityEntry<IProfileOwned> entry)
    {
        var property = entry.Property(e => e.ProfileId);

        // A detached entity built from an id may leave ProfileId empty: it means "in this profile". The concurrency
        // token then limits the UPDATE or DELETE to this profile. (Not possible where ProfileId is part of a key,
        // as on Game: EF does not allow changing key values of an existing row; those must name their profile.)
        if (ProfileId is not null && !property.Metadata.IsKey()
            && string.IsNullOrEmpty(property.OriginalValue) && string.IsNullOrEmpty(property.CurrentValue))
        {
            property.OriginalValue = ProfileId;
            property.CurrentValue = ProfileId;
        }

        if (ProfileId is null
            || !string.Equals(property.OriginalValue, ProfileId, StringComparison.Ordinal)
            || !string.Equals(property.CurrentValue, ProfileId, StringComparison.Ordinal))
        {
            var action = entry.State == EntityState.Deleted ? "deleted" : "changed";
            throw new ProfileIsolationException(
                $"A {entry.Metadata.ClrType.Name} row of another profile cannot be {action}, and a row cannot move to another profile.");
        }

        // Never write ProfileId in an UPDATE (an attached entity marks every property modified); the guard refuses it.
        if (entry.State == EntityState.Modified && !property.Metadata.IsKey())
        {
            property.IsModified = false;
        }
    }
}
