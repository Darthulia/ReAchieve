using System.Globalization;

namespace ReAchieve.Web.Presentation;

/// <summary>Links to a game's pages, relative to the app's base address.</summary>
public static class GameLinks
{
    /// <summary>The Game detail page (<c>/games/{appId}</c>).</summary>
    public static string Detail(int appId) => "games/" + appId.ToString(CultureInfo.InvariantCulture);
}
