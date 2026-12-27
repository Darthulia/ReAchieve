using System.Security.Cryptography;
using System.Text;
using ReAchieve.Infrastructure.Configuration;

namespace ReAchieve.Web.Hosting;

/// <summary>
/// Allows one running app per data root: two would refresh and write the same database. Held by a named mutex, which
/// Windows releases when the process ends, however it ends.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    public const string DefaultName = @"Local\ReAchieve";

    private readonly Mutex _mutex;

    private SingleInstance(Mutex mutex) => _mutex = mutex;

    /// <summary>
    /// <see cref="DefaultName"/> for the default data root. Another data root (a development run with temporary data)
    /// gets its own name, so it can run beside the owner's app.
    /// </summary>
    public static string NameFor(string dataRoot)
    {
        var folder = Path.TrimEndingDirectorySeparator(dataRoot);
        if (folder.Equals(DataRoot.Resolve((string?)null), StringComparison.OrdinalIgnoreCase))
        {
            return DefaultName;
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(folder.ToUpperInvariant()));
        return $"{DefaultName}-{Convert.ToHexString(hash, 0, 8)}";
    }

    /// <summary>Null when another instance holds the name.</summary>
    public static SingleInstance? TryAcquire(string name = DefaultName)
    {
        var mutex = new Mutex(initiallyOwned: false, name, out var createdNew);
        if (createdNew)
        {
            return new SingleInstance(mutex);
        }

        mutex.Dispose();
        return null;
    }

    public void Dispose() => _mutex.Dispose();
}
