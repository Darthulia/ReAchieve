using ReAchieve.Core.Domain;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Steam;
using ReAchieve.Core.Stores;

namespace ReAchieve.Tests.Web;

internal sealed class FakeProfileSelection(string? profileId) : IActiveProfile
{
    public string? ProfileId { get; } = profileId;
}

internal sealed class FakeGameLibrary : ILibraryQuery
{
    public IReadOnlyList<Game> Games { get; set; } = [];

    public GameDetails? Details { get; set; }

    public int Calls { get; private set; }

    public Task<LibraryOverview?> FindOverviewAsync(string profileId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<Game>> ListGamesAsync(string profileId, CancellationToken cancellationToken = default)
    {
        Calls++;
        return Task.FromResult(Games);
    }

    public Task<GameDetails?> FindGameAsync(string profileId, int appId, CancellationToken cancellationToken = default)
    {
        Calls++;
        return Task.FromResult(Details?.Game.AppId == appId ? Details : null);
    }
}

internal sealed class FakeUnreadCount : INotificationStore
{
    public int Unread { get; set; }

    public Task<int> CountUnreadAsync(string profileId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Unread);

    public Task AddAsync(string profileId, Notification notification, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<Notification>> ListAsync(string profileId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task MarkReadAsync(string profileId, long notificationId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task MarkUnreadAsync(string profileId, long notificationId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task AcknowledgeAsync(string profileId, long notificationId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}

internal sealed class FakeSavedGames(params int[] saved) : IGameStore
{
    /// <summary>What <see cref="SetIgnoredInNextToGetAsync"/> does; without it the call is not supported.</summary>
    public Action<string, int, bool>? SetIgnored { get; init; }

    public Task<IReadOnlyCollection<int>> ListAppIdsAsync(
        string profileId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyCollection<int>>(saved);

    public Task<IReadOnlyCollection<int>> ListCheckedSinceAsync(
        string profileId, DateTime sinceUtc, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyCollection<int>>([]);

    public Task<StoredGame?> FindAsync(string profileId, int appId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyCollection<IncompleteGame>> ListIncompleteGamesAsync(
        string profileId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task UpdatePlaytimeAtFetchAsync(
        string profileId, IReadOnlyCollection<OwnedGame> fetched, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task SaveAsync(string profileId, GameDetectionResult result, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task SetLostCompletionAsync(
        string profileId, int appId, DateTime? sinceUtc, bool byHand, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task SetIgnoredInNextToGetAsync(
        string profileId, int appId, bool ignored, CancellationToken cancellationToken = default)
    {
        if (SetIgnored is null)
        {
            throw new NotSupportedException();
        }

        SetIgnored(profileId, appId, ignored);
        return Task.CompletedTask;
    }

    public Task UpdatePlayAsync(
        string profileId, IReadOnlyCollection<OwnedGame> owned, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task UpdateRecentPlaytimeAsync(
        string profileId, IReadOnlyCollection<OwnedGame> owned, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
