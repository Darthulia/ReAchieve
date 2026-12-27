namespace ReAchieve.Core.Refresh;

/// <summary>A game that stayed "unknown" in a refresh (SPEC 5.4). The name is kept because it may not be stored.</summary>
public sealed record FailedGame(int AppId, string Name);
