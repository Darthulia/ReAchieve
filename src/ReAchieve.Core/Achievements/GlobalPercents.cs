using ReAchieve.Core.Steam;

namespace ReAchieve.Core.Achievements;

internal static class GlobalPercents
{
    public static Dictionary<string, double> ByName(IEnumerable<GlobalAchievementPercentage> percentages)
    {
        var byName = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var item in percentages)
        {
            byName[item.ApiName] = item.Percent;
        }

        return byName;
    }
}
