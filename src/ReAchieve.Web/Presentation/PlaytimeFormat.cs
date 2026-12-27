using System.Globalization;

namespace ReAchieve.Web.Presentation;

/// <summary>Playtime as shown: minutes below an hour, then hours rounded down to one decimal.</summary>
public static class PlaytimeFormat
{
    public static string Label(int minutes) => minutes switch
    {
        <= 0 => "none recorded",
        < 60 => string.Create(CultureInfo.InvariantCulture, $"{minutes} min"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{Math.Floor(minutes / 6m) / 10:0.0} h"),
    };
}
