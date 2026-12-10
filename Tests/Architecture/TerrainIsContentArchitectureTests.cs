namespace Tests.Architecture;

/// <summary>Every terrain is content -- a record of a Terrain table -- so game code never builds a TerrainDefinition: only its codec decodes one (PLAN-terrain-as-content.md, Decision 4); and code that names a built-in terrain declares it, for the Workshop's Used By (Decision 6).</summary>
[TestClass]
public sealed class TerrainIsContentArchitectureTests
{
    private const string CodecFile = "TerrainContentCodecs.cs";

    [TestMethod]
    public void GameCode_NeverConstructsATerrainDefinition_ButItsCodec()
    {
        var repositoryRoot = TestRepository.Root;
        var violations = new List<string>();
        foreach (var sourceFile in Directory.EnumerateFiles(Path.Combine(repositoryRoot, "DungeonCrawlerWorld"), "*.cs", SearchOption.AllDirectories).Where(static path => !IsBuildOutput(path) && Path.GetFileName(path) != CodecFile))
        {
            var lines = File.ReadAllLines(sourceFile);
            for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
            {
                if (ConstructsATerrainDefinition(lines[lineIndex]))
                {
                    violations.Add($"{Path.GetRelativePath(repositoryRoot, sourceFile)}({lineIndex + 1}): {lines[lineIndex].Trim()}");
                }
            }
        }

        Assert.IsEmpty(violations, $"A terrain is a record of a Terrain table, decoded by its codec; nothing else builds one:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }

    [TestMethod]
    public void GameCodeNamingABuiltInTerrain_DeclaresIt_InItsTerrainUsed()
    {
        var declaredByFile = new Dictionary<string, IReadOnlyList<Guid>>(StringComparer.Ordinal)
        {
            ["TestMapBuilder.cs"] = Game.TestMapBuilder.TerrainUsed,
            ["StructureAdminCommands.cs"] = Game.Admin.StructureAdminCommands.TerrainUsed,
        };
        var repositoryRoot = TestRepository.Root;
        var violations = new List<string>();
        foreach (var sourceFile in Directory.EnumerateFiles(Path.Combine(repositoryRoot, "DungeonCrawlerWorld", "Game"), "*.cs", SearchOption.AllDirectories).Where(static path => !IsBuildOutput(path) && Path.GetFileName(path) != "BuiltInTerrainIds.cs"))
        {
            var named = BuiltInTerrainNamedIn(File.ReadAllLines(sourceFile));
            if (named.Count == 0)
            {
                continue;
            }

            var relativePath = Path.GetRelativePath(repositoryRoot, sourceFile);
            if (!declaredByFile.TryGetValue(Path.GetFileName(sourceFile), out var declared))
            {
                violations.Add($"{relativePath} names {string.Join(", ", named)} but declares no TerrainUsed the Workshop reads.");
                continue;
            }

            foreach (var name in named.Where(name => !declared.Contains(BuiltInTerrainId(name))))
            {
                violations.Add($"{relativePath} names BuiltInTerrainIds.{name} but its TerrainUsed doesn't list it.");
            }
        }

        Assert.IsEmpty(violations, $"Code that lays a built-in terrain lists it, so the Workshop shows the code among the terrain's users:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }

    [TestMethod]
    public void LineCheck_CatchesAConstruction_AndPassesCommentsAndOtherTypes()
    {
        Assert.IsTrue(ConstructsATerrainDefinition("        var definition = new TerrainDefinition("));
        Assert.IsTrue(ConstructsATerrainDefinition("        return new Game.Terrain.TerrainDefinition(id, name, description, glyph, color);"));
        Assert.IsFalse(ConstructsATerrainDefinition("    /// <summary>Unlike new TerrainDefinition(...), ...</summary>"));
        Assert.IsFalse(ConstructsATerrainDefinition("        var terrain = new List<TerrainDefinition>();"));
    }

    private static bool ConstructsATerrainDefinition(string line) =>
        !line.TrimStart().StartsWith("//", StringComparison.Ordinal) && System.Text.RegularExpressions.Regex.IsMatch(line, @"\bnew\s+(?:[\w.]+\.)?TerrainDefinition\(");

    private static HashSet<string> BuiltInTerrainNamedIn(IEnumerable<string> lines) =>
    [
        .. lines
            .Where(static line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal))
            .SelectMany(static line => System.Text.RegularExpressions.Regex.Matches(line, @"\bBuiltInTerrainIds\.(\w+)").Select(static match => match.Groups[1].Value)),
    ];

    private static Guid BuiltInTerrainId(string name) =>
        (Guid)typeof(Game.Terrain.BuiltInTerrainIds).GetField(name)!.GetValue(null)!;

    private static bool IsBuildOutput(string path) =>
        path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(static segment => segment is "bin" or "obj");
}
