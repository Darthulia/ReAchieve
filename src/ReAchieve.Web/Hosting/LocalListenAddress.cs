using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace ReAchieve.Web.Hosting;

/// <summary>
/// Where Kestrel listens. <see cref="Address"/> is null for <c>localhost</c>, which Kestrel binds to both the IPv4
/// and IPv6 loopback addresses; otherwise it is the loopback IP literal from the URL.
/// </summary>
public sealed record LocalListen(IPAddress? Address, int Port);

/// <summary>
/// The listen address decision (SPEC 5.1, D11): plain HTTP on loopback only. Only <c>http://localhost:port</c>,
/// <c>http://127.0.0.1:port</c> and <c>http://[::1]:port</c> (and other loopback IP literals) are accepted.
/// Wildcards (<c>0.0.0.0</c>, <c>[::]</c>, <c>*</c>, <c>+</c>), LAN or public addresses, host names other than
/// <c>localhost</c>, HTTPS, paths, user info and a missing or out-of-range port are refused. Nothing here listens.
/// </summary>
public static class LocalListenAddress
{
    /// <summary>Configuration key (section <c>Web</c>, key <c>ListenUrl</c>).</summary>
    public const string ConfigurationKey = "Web:ListenUrl";

    /// <summary>The fixed default from SPEC 5.1 (open question #58 settled in the PR for this issue).</summary>
    public const string DefaultUrl = "http://localhost:5080";

    private const string LocalhostName = "localhost";

    /// <summary>
    /// Parses a configured URL. Null or whitespace means the default. Returns false (and no listen target) for
    /// anything that is not a loopback HTTP URL with an explicit port.
    /// </summary>
    public static bool TryParse(string? configured, [NotNullWhen(true)] out LocalListen? listen)
    {
        listen = null;
        var value = string.IsNullOrWhiteSpace(configured) ? DefaultUrl : configured.Trim();

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttp
            || uri.UserInfo.Length > 0
            || (uri.AbsolutePath != "/" && uri.AbsolutePath.Length > 0)
            || uri.Query.Length > 0
            || uri.Fragment.Length > 0
            || !HasExplicitPort(value)
            || uri.Port is < 1 or > 65535)
        {
            return false;
        }

        var host = uri.Host.Trim('[', ']');
        if (host.Equals(LocalhostName, StringComparison.OrdinalIgnoreCase))
        {
            listen = new LocalListen(null, uri.Port);
            return true;
        }

        if (IPAddress.TryParse(host, out var ip) && IPAddress.IsLoopback(ip))
        {
            listen = new LocalListen(ip, uri.Port);
            return true;
        }

        return false;
    }

    /// <summary>Like <see cref="TryParse"/> but throws with a message that names the setting, never the value.</summary>
    public static LocalListen Resolve(string? configured)
    {
        if (TryParse(configured, out var listen))
        {
            return listen;
        }

        throw new InvalidOperationException(
            $"The setting {ConfigurationKey} must be a loopback http URL with a port, such as {DefaultUrl}. " +
            "The app refuses to listen on other addresses.");
    }

    // Uri hides whether the port was written; a missing port would silently become 80, so require it explicitly.
    private static bool HasExplicitPort(string value)
    {
        var schemeEnd = value.IndexOf("://", StringComparison.Ordinal) + 3;
        var authorityEnd = value.IndexOfAny(['/', '?', '#'], schemeEnd);
        var authority = authorityEnd < 0 ? value[schemeEnd..] : value[schemeEnd..authorityEnd];
        return authority.StartsWith('[')
            ? authority.Contains("]:", StringComparison.Ordinal)
            : authority.Contains(':', StringComparison.Ordinal);
    }
}
