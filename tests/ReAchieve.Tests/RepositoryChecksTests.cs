using System.Text.RegularExpressions;
using Xunit;

namespace ReAchieve.Tests;

/// <summary>Checks on the repository itself: no secret-like strings, and a CI that uses no secrets (SPEC 10).</summary>
public sealed partial class RepositoryChecksTests
{
    private static readonly string[] Extensions =
        [".cs", ".razor", ".json", ".md", ".yml", ".props", ".csproj", ".slnx", ".css"];

    private static readonly string[] SkippedFolders = ["bin", "obj", ".git", ".vs", ".claude", "TestResults"];

    [Fact]
    public void NoFileHoldsAnythingThatLooksLikeAKeyOrASteamId()
    {
        var root = Root();
        var files = Files(root).ToList();

        Assert.NotEmpty(files);
        Assert.Empty(files.Where(f => SecretLike().IsMatch(File.ReadAllText(f))).Select(f => Path.GetRelativePath(root, f)));
    }

    [Fact]
    public void CiUsesNoSecrets()
    {
        var workflow = File.ReadAllText(Path.Combine(Root(), ".github", "workflows", "ci.yml"));

        Assert.DoesNotContain("secrets.", workflow);
    }

    private static string Root()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "ReAchieve.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("The repository root was not found.");
    }

    private static IEnumerable<string> Files(string folder) =>
        Directory.EnumerateFiles(folder)
            .Where(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Concat(Directory.EnumerateDirectories(folder)
                .Where(d => !SkippedFolders.Contains(Path.GetFileName(d), StringComparer.OrdinalIgnoreCase))
                .SelectMany(Files));

    // 32 hex characters (an API key) or 17 digits starting 7656119 (a SteamID64), not part of a longer run.
    [GeneratedRegex("(?<![0-9a-fA-F])[0-9a-fA-F]{32}(?![0-9a-fA-F])|(?<![0-9])7656119[0-9]{10}(?![0-9])")]
    private static partial Regex SecretLike();
}
