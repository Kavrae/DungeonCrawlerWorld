namespace Tests.Architecture;

/// <summary>Every aura is content -- a record of an Auras table -- so game code never builds an AuraDefinition: only its codec decodes one (IMPLEMENTATION-NOTES "Auras as edited content").</summary>
[TestClass]
public sealed class AurasAreContentArchitectureTests
{
    [TestMethod]
    public void GameCode_NeverConstructsAnAuraDefinition()
    {
        var repositoryRoot = TestRepository.Root;
        var violations = new List<string>();
        foreach (var sourceFile in Directory.EnumerateFiles(Path.Combine(repositoryRoot, "DungeonCrawlerWorld"), "*.cs", SearchOption.AllDirectories).Where(static path => !IsBuildOutput(path)))
        {
            var lines = File.ReadAllLines(sourceFile);
            for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
            {
                if (ConstructsAnAuraDefinition(lines[lineIndex]))
                {
                    violations.Add($"{Path.GetRelativePath(repositoryRoot, sourceFile)}({lineIndex + 1}): {lines[lineIndex].Trim()}");
                }
            }
        }

        Assert.IsEmpty(violations, $"An aura is a record of an Auras table, decoded by its codec; nothing else builds one:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }

    [TestMethod]
    public void LineCheck_CatchesAConstruction_AndPassesCommentsAndOtherTypes()
    {
        Assert.IsTrue(ConstructsAnAuraDefinition("        var definition = new AuraDefinition("));
        Assert.IsTrue(ConstructsAnAuraDefinition("        return new Game.Modules.Auras.AuraDefinition(id, name, color);"));
        Assert.IsFalse(ConstructsAnAuraDefinition("    /// <summary>Unlike new AuraDefinition(...), ...</summary>"));
        Assert.IsFalse(ConstructsAnAuraDefinition("        var auras = new List<AuraDefinition>();"));
    }

    private static bool ConstructsAnAuraDefinition(string line) =>
        !line.TrimStart().StartsWith("//", StringComparison.Ordinal) && line.Contains("AuraDefinition(", StringComparison.Ordinal) && System.Text.RegularExpressions.Regex.IsMatch(line, @"\bnew\s+(?:[\w.]+\.)?AuraDefinition\(");

    private static bool IsBuildOutput(string path) =>
        path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(static segment => segment is "bin" or "obj");
}
