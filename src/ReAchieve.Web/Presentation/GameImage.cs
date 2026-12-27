namespace ReAchieve.Web.Presentation;

/// <summary>
/// Game images load from Steam's CDN by URL (SPEC 3, not cached on disk). Only the app id goes into the URL; no
/// profile or key data ever does.
/// </summary>
public static class GameImage
{
    private const string CdnBase = "https://cdn.akamai.steamstatic.com/steam/apps/";

    private const string OldIconPath = "/steamcommunity/public/images/apps/";

    private const string IconBase = "https://shared.akamai.steamstatic.com/community_assets/images/apps/";

    /// <summary>
    /// The address of an achievement icon. Steam's schema gives addresses on a host that has no icons for newer games;
    /// the same file is under <see cref="IconBase"/>. Done when showing, so stored rows work too.
    /// </summary>
    public static string? IconUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && uri.AbsolutePath.StartsWith(OldIconPath, StringComparison.Ordinal)
            ? IconBase + uri.AbsolutePath[OldIconPath.Length..]
            : url;

    /// <summary>The wide header image of a game.</summary>
    public static string HeaderUrl(int appId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(appId);
        return $"{CdnBase}{appId.ToString(System.Globalization.CultureInfo.InvariantCulture)}/header.jpg";
    }
}
