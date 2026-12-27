namespace ReAchieve.Web.Presentation;

/// <summary>The unread badge text in the navigation bar (SPEC 5.6, 5.7).</summary>
public static class NavBadge
{
    /// <summary>The largest number shown; anything above shows as "99+".</summary>
    public const int Cap = 99;

    /// <summary>Empty for no unread messages (the badge is then hidden), the count up to 99, otherwise "99+".</summary>
    public static string Text(int unreadCount)
    {
        if (unreadCount <= 0)
        {
            return string.Empty;
        }

        return unreadCount > Cap ? $"{Cap}+" : unreadCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
