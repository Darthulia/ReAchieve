using ReAchieve.Core.Domain;
using ReAchieve.Core.Achievements;
using ReAchieve.Core.Profiles;
using ReAchieve.Core.Settings;
using ReAchieve.Core.Stores;

namespace ReAchieve.Web.ViewModels;

/// <summary>One row of the Rarity page.</summary>
/// <param name="Achievement">The unlocked achievement.</param>
/// <param name="Band">Null when the global percentage is unknown.</param>
public sealed record RarityItem(UnlockedAchievement Achievement, RarityTier? Band);

/// <summary>
/// What the Rarity page shows (SPEC 5.7 page 4): the unlocked achievements of the selected profile, rarest first,
/// those without a known global percentage last, a page at a time. Register as transient: it follows one visit.
/// </summary>
public sealed partial class RarityViewModel(
    IAchievementDataStore store,
    IAchievementData data,
    ISettingsStore settingsStore,
    IActiveProfile activeProfile,
    ILogger<RarityViewModel> logger)
{
    public const int PageSize = 100;

    private IReadOnlyList<RarityItem> _items = [];
    private int _page = 1;

    /// <summary>Raised while percentages load.</summary>
    public event Action? Changed;

    public bool IsLoaded { get; private set; }

    public bool HasProfile { get; private set; }

    public bool IsLoadingPercentages { get; private set; }

    public (int Done, int Total) Progress { get; private set; }

    public int Count => _items.Count;

    public int PageCount => Math.Max(1, (_items.Count + PageSize - 1) / PageSize);

    /// <summary>The page shown, from 1. Set values are kept within the list.</summary>
    public int Page
    {
        get => _page;
        set => _page = Math.Clamp(value, 1, PageCount);
    }

    public IReadOnlyList<RarityItem> PageItems => [.. _items.Skip((_page - 1) * PageSize).Take(PageSize)];

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var profileId = activeProfile.ProfileId;
        HasProfile = profileId is not null;
        if (profileId is not null)
        {
            var settings = await settingsStore.LoadAsync(cancellationToken);
            var tiers = RarityTiers.Parse(settings.RarityTiers) ?? [];
            var rows = await store.ListUnlockedAsync(profileId, cancellationToken);
            _items =
            [
                .. rows
                    .OrderBy(r => r.GlobalPercent ?? double.MaxValue)
                    .ThenByDescending(r => r.UnlockedAt)
                    .ThenBy(r => r.GameName, GameNames.Order)
                    .ThenBy(r => r.ApiName, StringComparer.Ordinal)
                    .Select(r => new RarityItem(r, Band(r.GlobalPercent, tiers))),
            ];
        }

        Page = _page;
        IsLoaded = true;
    }

    /// <summary>Fetches missing or old percentages of the listed games, then reads the list again.</summary>
    public async Task LoadPercentagesAsync(CancellationToken cancellationToken = default)
    {
        var profileId = activeProfile.ProfileId;
        if (profileId is null || _items.Count == 0)
        {
            return;
        }

        IsLoadingPercentages = true;
        try
        {
            var appIds = _items.Select(i => i.Achievement.AppId).Distinct().ToList();
            var saved = await data.EnsureGlobalPercentsAsync(profileId, appIds, new ProgressReport(this), cancellationToken);
            if (saved > 0)
            {
                await LoadAsync(cancellationToken);
            }
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            LogError(logger, error);
        }
        finally
        {
            IsLoadingPercentages = false;
        }
    }

    /// <summary>Fetches the icons the shown page lacks: the schema of those games, a few at a time (SPEC 5.2).</summary>
    public async Task LoadIconsAsync(CancellationToken cancellationToken = default)
    {
        var profileId = activeProfile.ProfileId;
        if (profileId is null)
        {
            return;
        }

        var appIds = PageItems.Where(i => i.Achievement.IconUrl is null).Select(i => i.Achievement.AppId).Distinct().ToList();
        try
        {
            foreach (var batch in appIds.Chunk(4))
            {
                var saved = await Task.WhenAll(batch.Select(id => data.EnsureSchemaAsync(profileId, id, cancellationToken)));
                if (saved.Contains(true))
                {
                    await LoadAsync(cancellationToken);
                    Changed?.Invoke();
                }
            }
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            LogError(logger, error);
        }
    }

    // A value on a threshold belongs to the next tier up ("under 1%"). The tiers come lowest first.
    internal static RarityTier? Band(double? percent, IReadOnlyList<RarityTier> tiers) =>
        percent is { } p ? tiers.FirstOrDefault(t => p < t.Under) ?? RarityTiers.Common : null;

    [LoggerMessage(Level = LogLevel.Error, Message = "Loading data from Steam for the Rarity page failed")]
    private static partial void LogError(ILogger logger, Exception error);

    // Reports on the calling thread (Progress<T> would post to a context the page may not have).
    private sealed class ProgressReport(RarityViewModel owner) : IProgress<(int Done, int Total)>
    {
        public void Report((int Done, int Total) value)
        {
            owner.Progress = value;
            owner.Changed?.Invoke();
        }
    }
}
