namespace ReAchieve.RealAccountCheck;

/// <summary>An app id with the role the owner gave it (hidden, none, normal, extra-N). The role is what the report prints.</summary>
public sealed record AppTarget(string Role, int AppId);

public sealed record CheckOptionsResult(CheckOptions? Options, string? Error);

/// <summary>
/// Command line of the tool. Error messages name the argument, never its value (a mistyped argument must not echo a key).
/// </summary>
public sealed class CheckOptions
{
    public const int DefaultBurst = 20;
    public const int MaxBurst = 100;

    public const string Usage =
        "Usage: dotnet run --project tools/ReAchieve.RealAccountCheck -- --hidden <appid> --none <appid> --normal <appid> [--extra <appid> ...]\n"
        + "       [--burst <0-100, default 20>] [--concurrency <1-16, default 4>] [--spacing-ms <0-5000, default 250>] [--attempts <1-5, default 3>]\n"
        + "  --hidden  a game you own that has hidden achievements\n"
        + "  --none    a game you own that has no achievements\n"
        + "  --normal  an ordinary game with achievements (also used for the burst test)\n"
        + "  --extra   any further game, repeatable";

    public IReadOnlyList<AppTarget> Targets { get; private init; } = [];

    public int Burst { get; private init; } = DefaultBurst;

    public int Concurrency { get; private init; } = 4;

    public int SpacingMs { get; private init; } = 250;

    public int Attempts { get; private init; } = 3;

    /// <summary>The game the burst hits: normal, then hidden, then extra. Never a --none game (null then: no burst).</summary>
    public AppTarget? BurstTarget =>
        Targets.FirstOrDefault(t => t.Role == "normal")
        ?? Targets.FirstOrDefault(t => t.Role == "hidden")
        ?? Targets.FirstOrDefault(t => t.Role.StartsWith("extra", StringComparison.Ordinal));

    public const string BurstSkippedNote = "burst skipped: it needs a game with achievements, so also give --normal or --hidden";

    public static CheckOptionsResult Parse(IReadOnlyList<string> args)
    {
        var targets = new List<AppTarget>();
        int burst = DefaultBurst, concurrency = 4, spacing = 250, attempts = 3, extras = 0;

        for (var i = 0; i < args.Count; i++)
        {
            var name = args[i];
            switch (name)
            {
                case "--hidden" or "--none" or "--normal" or "--extra":
                    if (!TryValue(args, ref i, 1, int.MaxValue, out var app))
                    {
                        return Fail(name);
                    }

                    var role = name == "--extra" ? "extra-" + (++extras) : name[2..];
                    targets.Add(new AppTarget(role, app));
                    break;
                case "--burst":
                    if (!TryValue(args, ref i, 0, MaxBurst, out burst))
                    {
                        return Fail(name);
                    }

                    break;
                case "--concurrency":
                    if (!TryValue(args, ref i, 1, 16, out concurrency))
                    {
                        return Fail(name);
                    }

                    break;
                case "--spacing-ms":
                    if (!TryValue(args, ref i, 0, 5000, out spacing))
                    {
                        return Fail(name);
                    }

                    break;
                case "--attempts":
                    if (!TryValue(args, ref i, 1, 5, out attempts))
                    {
                        return Fail(name);
                    }

                    break;
                default:
                    return new CheckOptionsResult(null, "Unknown argument at position " + (i + 1) + ".");
            }
        }

        if (targets.Count == 0)
        {
            return new CheckOptionsResult(null, "Give at least one app id (--hidden, --none, --normal or --extra).");
        }

        return new CheckOptionsResult(
            new CheckOptions { Targets = targets, Burst = burst, Concurrency = concurrency, SpacingMs = spacing, Attempts = attempts },
            null);
    }

    private static CheckOptionsResult Fail(string name) =>
        new(null, name + " needs a whole number in its allowed range.");

    private static bool TryValue(IReadOnlyList<string> args, ref int index, int min, int max, out int value)
    {
        value = 0;
        if (index + 1 >= args.Count)
        {
            return false;
        }

        index++;
        return int.TryParse(args[index], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out value)
            && value >= min && value <= max;
    }
}
