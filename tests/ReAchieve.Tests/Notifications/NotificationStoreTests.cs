using Microsoft.Extensions.DependencyInjection;
using ReAchieve.Core.Detection;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Notifications;
using ReAchieve.Core.Stores;
using ReAchieve.Infrastructure.Persistence;
using ReAchieve.Tests.Persistence;
using Xunit;

namespace ReAchieve.Tests.Notifications;

public sealed class NotificationStoreTests : IDisposable
{
    private static readonly string A = TestDatabase.ProfileA;
    private static readonly string B = TestDatabase.ProfileB;

    private readonly TestDatabase _database = new();
    private readonly FixedTimeProvider _time = new();
    private readonly NotificationStore _store;
    private readonly NotificationService _service;

    public NotificationStoreTests()
    {
        _database.AddProfiles(A, B);
        _store = new NotificationStore(_database.Factory, _time);
        _service = new NotificationService(_store, _time);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task ACreatedMessageIsStoredUnreadWithAUtcTimestamp()
    {
        await _service.CreateAsync(A, NotificationType.RefreshFinished, "Done", "All good", appId: 10, Ct);

        var stored = Assert.Single(await _store.ListAsync(A, Ct));
        Assert.Equal(A, stored.ProfileId);
        Assert.Equal(NotificationType.RefreshFinished, stored.Type);
        Assert.Equal("Done", stored.Title);
        Assert.Equal("All good", stored.Text);
        Assert.Equal(10, stored.AppId);
        Assert.Equal(_time.Now.UtcDateTime, stored.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, stored.CreatedAt.Kind);
        Assert.False(stored.IsRead);
        Assert.False(stored.ManualAcknowledge);
        Assert.Null(stored.AcknowledgedAt);
    }

    [Fact]
    public async Task ListIsNewestFirstAndTiesGoByInsertionOrder()
    {
        await Add("first");
        _time.Advance(TimeSpan.FromMinutes(1));
        await Add("second");
        await Add("third");
        _time.Advance(TimeSpan.FromHours(-1));
        await Add("oldest");

        var titles = (await _store.ListAsync(A, Ct)).Select(n => n.Title);

        Assert.Equal(["third", "second", "first", "oldest"], titles);
    }

    [Fact]
    public async Task ANormalMessageCanBeMarkedReadAndUnreadAgain()
    {
        var id = await Add("normal");

        await _store.MarkReadAsync(A, id, Ct);
        Assert.True((await Get(id)).IsRead);
        Assert.Equal(0, await _store.CountUnreadAsync(A, Ct));

        await _store.MarkUnreadAsync(A, id, Ct);
        Assert.False((await Get(id)).IsRead);
        Assert.Equal(1, await _store.CountUnreadAsync(A, Ct));
    }

    [Theory]
    [InlineData(NotificationType.LostCompletion)]
    [InlineData(NotificationType.NoAchievementGameGainedAchievements)]
    public async Task MarkReadDoesNothingOnAnUnacknowledgedManualMessage(NotificationType type)
    {
        var id = await Add("manual", type);

        await _store.MarkReadAsync(A, id, Ct);

        var stored = await Get(id);
        Assert.False(stored.IsRead);
        Assert.Null(stored.AcknowledgedAt);
        Assert.Equal(1, await _store.CountUnreadAsync(A, Ct));
    }

    [Fact]
    public async Task AcknowledgeMarksReadAndKeepsTheFirstTime()
    {
        var id = await Add("manual", NotificationType.LostCompletion);
        var first = _time.Now.UtcDateTime;

        await _store.AcknowledgeAsync(A, id, Ct);
        _time.Advance(TimeSpan.FromDays(1));
        await _store.AcknowledgeAsync(A, id, Ct);

        var stored = await Get(id);
        Assert.True(stored.IsRead);
        Assert.Equal(first, stored.AcknowledgedAt);
        Assert.Equal(DateTimeKind.Utc, stored.AcknowledgedAt!.Value.Kind);
        Assert.Equal(0, await _store.CountUnreadAsync(A, Ct));
    }

    [Fact]
    public async Task AnAcknowledgedMessageCanBeMarkedUnreadAndReadAgain()
    {
        var id = await Add("manual", NotificationType.LostCompletion);
        await _store.AcknowledgeAsync(A, id, Ct);

        await _store.MarkUnreadAsync(A, id, Ct);
        Assert.False((await Get(id)).IsRead);
        Assert.NotNull((await Get(id)).AcknowledgedAt);
        Assert.Equal(1, await _store.CountUnreadAsync(A, Ct));

        await _store.MarkReadAsync(A, id, Ct);
        Assert.True((await Get(id)).IsRead);
    }

    [Fact]
    public async Task TheUnreadCountIncludesUnacknowledgedMessages()
    {
        var read = await Add("read");
        await Add("unread");
        await Add("lost", NotificationType.LostCompletion);
        var acknowledged = await Add("gained", NotificationType.NoAchievementGameGainedAchievements);
        await _store.MarkReadAsync(A, read, Ct);
        await _store.AcknowledgeAsync(A, acknowledged, Ct);

        Assert.Equal(2, await _store.CountUnreadAsync(A, Ct));
    }

    [Fact]
    public async Task AcknowledgingNeverTouchesTheLostCompletionMarker()
    {
        var since = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await using (var context = _database.Factory.CreateForProfile(A))
        {
            context.Games.Add(new Game { AppId = 10, Name = "Fake Game", LostCompletionSince = since });
            await context.SaveChangesAsync(Ct);
        }

        var id = await Add("lost", NotificationType.LostCompletion);
        await _store.AcknowledgeAsync(A, id, Ct);

        await using var read = _database.Factory.CreateForProfile(A);
        Assert.Equal(since, Assert.Single(read.Games).LostCompletionSince);
    }

    [Fact]
    public async Task ProfilesDoNotSeeOrChangeEachOthersMessages()
    {
        var id = await Add("a normal");
        var manual = await Add("a manual", NotificationType.LostCompletion);
        _database.ActiveProfile.Switch(B);

        Assert.Empty(await _store.ListAsync(B, Ct));
        Assert.Equal(0, await _store.CountUnreadAsync(B, Ct));
        await _store.MarkReadAsync(B, id, Ct);
        await _store.AcknowledgeAsync(B, manual, Ct);

        Assert.All(await _store.ListAsync(A, Ct), n => Assert.False(n.IsRead));
        Assert.Null((await Get(manual)).AcknowledgedAt);

        await _store.MarkReadAsync(A, id, Ct);
        await _store.MarkUnreadAsync(B, id, Ct);
        Assert.True((await Get(id)).IsRead);
    }

    [Fact]
    public async Task AddRefusesAMessageNamingAnotherProfile()
    {
        var notification = NotificationFactory.Create(NotificationType.RefreshFinished, "t", "x", _time.Now.UtcDateTime);
        notification.ProfileId = B;

        await Assert.ThrowsAsync<ProfileIsolationException>(() => _store.AddAsync(A, notification, Ct));
        Assert.Empty(await _store.ListAsync(B, Ct));
    }

    [Fact]
    public async Task AddRefusesAMessageThatBreaksTheAcknowledgeRule()
    {
        var notManual = new Notification { Type = NotificationType.LostCompletion, Title = "t", Text = "x" };
        var alreadyRead = NotificationFactory.Create(NotificationType.LostCompletion, "t", "x", _time.Now.UtcDateTime);
        alreadyRead.IsRead = true;

        await Assert.ThrowsAsync<ArgumentException>(() => _store.AddAsync(A, notManual, Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => _store.AddAsync(A, alreadyRead, Ct));
        Assert.Empty(await _store.ListAsync(A, Ct));
    }

    [Fact]
    public async Task MessagesBuiltFromEventsCanBeSavedInTheCallersTransaction()
    {
        DetectionEvent[] events = [new DetectionEvent.LostCompletion(10, "Fake Game", 2, 1)];

        await using (var context = _database.Factory.CreateForProfile(A))
        {
            await using var transaction = await context.Database.BeginTransactionAsync(Ct);
            context.Notifications.AddRange(NotificationFactory.FromEvents(events, _time.Now.UtcDateTime));
            await context.SaveChangesAsync(Ct);
            await transaction.RollbackAsync(Ct);
        }

        Assert.Empty(await _store.ListAsync(A, Ct));

        await using (var context = _database.Factory.CreateForProfile(A))
        {
            context.Notifications.AddRange(NotificationFactory.FromEvents(events, _time.Now.UtcDateTime));
            await context.SaveChangesAsync(Ct);
        }

        Assert.Equal(A, Assert.Single(await _store.ListAsync(A, Ct)).ProfileId);
    }

    [Fact]
    public void TheStoreAndServiceAreRegisteredWithTheDatabase()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAppDatabase(Path.Combine(Path.GetTempPath(), "never-created"));
        using var provider = services.BuildServiceProvider(validateScopes: true);

        Assert.IsType<NotificationStore>(provider.GetRequiredService<INotificationStore>());
        Assert.NotNull(provider.GetRequiredService<NotificationService>());
    }

    private async Task<long> Add(string title, NotificationType type = NotificationType.RefreshFinished)
    {
        var notification = NotificationFactory.Create(type, title, "text", _time.Now.UtcDateTime);
        await _store.AddAsync(A, notification, Ct);
        return notification.Id;
    }

    private async Task<Notification> Get(long id) => (await _store.ListAsync(A, Ct)).Single(n => n.Id == id);

    private sealed class FixedTimeProvider : TimeProvider
    {
        public DateTimeOffset Now { get; private set; } = new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);

        public void Advance(TimeSpan by) => Now += by;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
