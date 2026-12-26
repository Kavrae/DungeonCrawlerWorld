namespace TestSupport;

/// <summary>The shipped master content, in the source tree: read only to check that it is valid, never to expect a value of it (ShippedContentArchitectureTests lists who may).</summary>
public static class ShippedMaster
{
    /// <summary>The source tree's master folder.</summary>
    public static string Directory { get; } = Path.Combine(TestRepository.Root, "DungeonCrawlerWorld", "Content", "Definitions", "Master");

    /// <summary>One of its files, by the name the game gives it.</summary>
    public static string PathOf(string fileName) => Path.Combine(Directory, fileName);
}
