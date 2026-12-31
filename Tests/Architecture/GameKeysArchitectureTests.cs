using System.Text.RegularExpressions;

namespace Tests.Architecture;

/// <summary>The game names a key only in GameInputActions, so the player can change every one.</summary>
[TestClass]
public sealed class GameKeysArchitectureTests
{
    private const string TableFile = "GameInputActions.cs";

    [TestMethod]
    public void OnlyGameInputActions_NamesAKey()
    {
        var violations = new[] { "Presentation", "GameShell" }
            .SelectMany(static folder => Directory.EnumerateFiles(Path.Combine(TestRepository.Root, "DungeonCrawlerWorld", folder), "*.cs", SearchOption.AllDirectories))
            .Where(static path => !path.Split(Path.DirectorySeparatorChar).Any(static segment => segment is "bin" or "obj") && Path.GetFileName(path) != TableFile)
            .SelectMany(static path => File.ReadLines(path)
                .Where(static line => Regex.IsMatch(line, @"(?<![\w.])(Microsoft\.Xna\.Framework\.Input\.)?Keys\.[A-Z]"))
                .Select(line => $"{Path.GetFileName(path)}: {line.Trim()}"))
            .ToArray();

        Assert.IsEmpty(violations, $"Add an action to {TableFile} and ask for it instead:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }
}
