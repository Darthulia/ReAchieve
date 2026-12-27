using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ReAchieve.Core.Domain;
using ReAchieve.Core.Settings;
using ReAchieve.Core.Stores;

namespace ReAchieve.Infrastructure.Persistence;

/// <summary>
/// <see cref="ISettingsStore"/> on the database: one row per setting that differs from its default. The defaults are
/// the bound <c>Settings</c> configuration section.
/// </summary>
public sealed partial class SettingsStore(
    IAppDbContextFactory factory, IOptionsMonitor<AppSettings> defaults, ILogger<SettingsStore> logger) : ISettingsStore
{
    private const string TimeFormat = "HH:mm:ss.FFFFFFF";

    private static readonly Field[] Fields =
    [
        Whole(nameof(AppSettings.Concurrency), s => s.Concurrency, (s, v) => s.Concurrency = v),
        Whole(nameof(AppSettings.BatchDelayMilliseconds), s => s.BatchDelayMilliseconds, (s, v) => s.BatchDelayMilliseconds = v),
        Whole(nameof(AppSettings.MaxAttempts), s => s.MaxAttempts, (s, v) => s.MaxAttempts = v),
        Whole(nameof(AppSettings.BackoffBaseMilliseconds), s => s.BackoffBaseMilliseconds, (s, v) => s.BackoffBaseMilliseconds = v),
        Whole(nameof(AppSettings.SanityThresholdPercent), s => s.SanityThresholdPercent, (s, v) => s.SanityThresholdPercent = v),
        Whole(nameof(AppSettings.NotificationPopoverCount), s => s.NotificationPopoverCount, (s, v) => s.NotificationPopoverCount = v),
        Whole(nameof(AppSettings.PageWidthPercent), s => s.PageWidthPercent, (s, v) => s.PageWidthPercent = v),
        Whole(nameof(AppSettings.GamesPerRow), s => s.GamesPerRow, (s, v) => s.GamesPerRow = v),
        Whole(nameof(AppSettings.CompletedRibbonSizePercent), s => s.CompletedRibbonSizePercent, (s, v) => s.CompletedRibbonSizePercent = v),
        new(
            nameof(AppSettings.CompletedMark),
            s => s.CompletedMark.ToString(),
            (s, text) =>
            {
                var ok = Enum.TryParse<CompletedMarkStyle>(text, out var value) && Enum.IsDefined(value);
                if (ok)
                {
                    s.CompletedMark = value;
                }

                return ok;
            }),
        new(
            nameof(AppSettings.CompletedGlowColor),
            s => s.CompletedGlowColor,
            (s, text) =>
            {
                s.CompletedGlowColor = text;
                return true;
            }),
        new(
            nameof(AppSettings.RarityTiers),
            s => s.RarityTiers,
            (s, text) =>
            {
                s.RarityTiers = text;
                return true;
            }),
        new(
            nameof(AppSettings.DailyEarliestTime),
            s => s.DailyEarliestTime.ToString(TimeFormat, CultureInfo.InvariantCulture),
            (s, text) =>
            {
                var ok = TimeOnly.TryParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value);
                if (ok)
                {
                    s.DailyEarliestTime = value;
                }

                return ok;
            }),
        new(
            nameof(AppSettings.DailyRefreshEnabled),
            s => s.DailyRefreshEnabled.ToString(),
            (s, text) =>
            {
                var ok = bool.TryParse(text, out var value);
                if (ok)
                {
                    s.DailyRefreshEnabled = value;
                }

                return ok;
            }),
    ];

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        var fallback = defaults.CurrentValue with { };
        var settings = fallback with { };

        await using var context = factory.CreateWithoutProfile();
        foreach (var row in await context.SettingOverrides.AsNoTracking().ToListAsync(cancellationToken))
        {
            var field = Array.Find(Fields, f => f.Name == row.Name);
            if (field is null || !field.TryApply(settings, row.Value))
            {
                LogIgnored(logger, row.Name);
            }
        }

        // Each pass puts at least one broken value back to its default, so the loop ends.
        while (true)
        {
            var errors = AppSettingsValidator.Validate(settings);
            if (errors.Count == 0)
            {
                return settings;
            }

            var broken = errors.SelectMany(e => e.MemberNames).ToHashSet(StringComparer.Ordinal);
            var reverted = false;
            foreach (var field in Fields.Where(f => broken.Contains(f.Name) && f.Format(settings) != f.Format(fallback)))
            {
                field.TryApply(settings, field.Format(fallback));
                LogIgnored(logger, field.Name);
                reverted = true;
            }

            if (!reverted)
            {
                throw Invalid(errors);
            }
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        var errors = AppSettingsValidator.Validate(settings);
        if (errors.Count > 0)
        {
            throw Invalid(errors);
        }

        var fallback = defaults.CurrentValue;
        await using var context = factory.CreateWithoutProfile();
        var stored = await context.SettingOverrides.ToDictionaryAsync(o => o.Name, cancellationToken);
        foreach (var field in Fields)
        {
            var value = field.Format(settings);
            var differs = value != field.Format(fallback);
            if (stored.Remove(field.Name, out var row))
            {
                if (differs)
                {
                    row.Value = value;
                }
                else
                {
                    context.SettingOverrides.Remove(row);
                }
            }
            else if (differs)
            {
                context.SettingOverrides.Add(new SettingOverride { Name = field.Name, Value = value });
            }
        }

        // Rows left over name settings that no longer exist.
        context.SettingOverrides.RemoveRange(stored.Values);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task ResetAsync(CancellationToken cancellationToken = default)
    {
        await using var context = factory.CreateWithoutProfile();
        await context.SettingOverrides.ExecuteDeleteAsync(cancellationToken);
    }

    private static SettingsValidationException Invalid(IEnumerable<ValidationResult> errors) =>
        new(errors.Select(e => e.ErrorMessage ?? string.Empty).ToList());

    private static Field Whole(string name, Func<AppSettings, int> get, Action<AppSettings, int> set) => new(
        name,
        s => get(s).ToString(CultureInfo.InvariantCulture),
        (s, text) =>
        {
            var ok = int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value);
            if (ok)
            {
                set(s, value);
            }

            return ok;
        });

    [LoggerMessage(Level = LogLevel.Warning, Message = "Stored setting {Name} cannot be used; the default applies")]
    private static partial void LogIgnored(ILogger logger, string name);

    private sealed record Field(string Name, Func<AppSettings, string> Format, Func<AppSettings, string, bool> TryApply);
}
