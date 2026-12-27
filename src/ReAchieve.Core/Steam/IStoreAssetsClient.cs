namespace ReAchieve.Core.Steam;

/// <summary>Steam's public store data. No API key and no SteamID is involved.</summary>
public interface IStoreAssetsClient
{
    /// <summary>
    /// The header image URL of each of the games that has one; the others are absent. Throws
    /// <see cref="SteamApiException"/> when Steam gives no usable answer.
    /// </summary>
    Task<IReadOnlyDictionary<int, string>> GetHeaderUrlsAsync(
        IReadOnlyList<int> appIds, CancellationToken cancellationToken = default);
}
