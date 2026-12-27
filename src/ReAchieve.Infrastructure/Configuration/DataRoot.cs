using Microsoft.Extensions.Configuration;

namespace ReAchieve.Infrastructure.Configuration;

/// <summary>
/// The data root (SPEC 5.5, 5.9): the folder for logs, the database and backups, outside the repo. Configured with
/// the <c>DataRoot</c> setting; the default is a folder under <c>%LOCALAPPDATA%</c>. A relative value is taken relative to that default
/// folder (never to the working directory, which is the repo during development), and ".." cannot climb out of it.
/// </summary>
public static class DataRoot
{
    public const string ConfigurationKey = "DataRoot";

    public const string DefaultFolderName = "ReAchieveData";

    public static string Resolve(IConfiguration configuration) => Resolve(configuration[ConfigurationKey]);

    public static string Resolve(string? configured)
    {
        var defaultRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), DefaultFolderName);
        if (string.IsNullOrWhiteSpace(configured))
        {
            return defaultRoot;
        }

        var value = configured.Trim();
        if (Path.IsPathRooted(value))
        {
            return Path.GetFullPath(value);
        }

        var combined = Path.GetFullPath(Path.Combine(defaultRoot, value));
        var inside = combined.Equals(defaultRoot, StringComparison.OrdinalIgnoreCase)
            || combined.StartsWith(defaultRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        return inside ? combined : defaultRoot;
    }
}
