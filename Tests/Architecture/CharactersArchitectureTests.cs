namespace Tests.Architecture;

/// <summary>Characters and their saves are what starting the game builds on, never the other way round.</summary>
[TestClass]
public sealed class CharactersArchitectureTests
{
    [TestMethod]
    public void Characters_NeverNameTheBootstrap()
    {
        var folder = Path.Combine(TestRepository.Root, "DungeonCrawlerWorld", "Game", "Characters");
        var files = Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories);
        Assert.IsNotEmpty(files);

        var violations = files.Where(static file => File.ReadAllText(file).Contains("Bootstrap", StringComparison.Ordinal)).Select(static file => Path.GetFileName(file));

        Assert.IsEmpty(violations);
    }
}
