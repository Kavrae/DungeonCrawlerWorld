using System.Reflection;
using System.Text.RegularExpressions;
using Game.Content;
using Game.Modules.Rarity;
using Presentation.Rendering;
using SpriteFormat;
using UIEngine.TileMaps;

namespace Tests.Architecture;

/// <summary>
/// Code names a sprite only through BuiltInSpriteIds or PresentationSpriteIds, never a Guid literal, and code naming one is among the users its
/// class declares, so the Workshop can list it as a code user of the sprite (IMPLEMENTATION-NOTES "Sprites as an editing tab").
/// </summary>
[TestClass]
public sealed class SpritesByGuidArchitectureTests
{
    private static readonly string[] ConstantFiles = ["BuiltInSpriteIds.cs", "PresentationSpriteIds.cs"];

    /// <summary>Which declared users a source file under each folder belongs to, by its path under DungeonCrawlerWorld.</summary>
    private static readonly (string Folder, IReadOnlyList<Guid> Declared, string DeclaredBy)[] UsersByFolder =
    [
        (Path.Combine("Game", "Blueprints"), BuiltInSpriteIds.UsedByBlueprints, "BuiltInSpriteIds.UsedByBlueprints"),
        (Path.Combine("Game", "Modules", "Lootboxes"), BuiltInSpriteIds.UsedByLootboxes, "BuiltInSpriteIds.UsedByLootboxes"),
        (Path.Combine("Game", "Modules", "Inventory"), BuiltInSpriteIds.UsedByTomes, "BuiltInSpriteIds.UsedByTomes"),
        ("Presentation", PresentationSpriteIds.UsedByTheInterface, "PresentationSpriteIds.UsedByTheInterface"),
    ];

    [TestMethod]
    public void GameCode_NeverWritesASpritesGuid_ButItsConstant()
    {
        var spriteIds = SpriteManifest.Load(Tests.UIEngine.TestSprites.ShippedManifestPath, global::Presentation.MapRendering.GameMapView.PlacementRules).Entries.Select(entry => entry.Id).ToHashSet();
        var violations = new List<string>();
        foreach (var (relativePath, lines) in GameSourceFiles())
        {
            for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
            {
                foreach (Match match in Regex.Matches(lines[lineIndex], @"""([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})"""))
                {
                    if (spriteIds.Contains(Guid.Parse(match.Groups[1].Value)))
                    {
                        violations.Add($"{relativePath}({lineIndex + 1}): {lines[lineIndex].Trim()}");
                    }
                }
            }
        }

        Assert.IsEmpty(violations, $"A sprite is named through BuiltInSpriteIds or PresentationSpriteIds, never its Guid:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }

    [TestMethod]
    public void GameCodeNamingASprite_IsAmongItsDeclaredUsers()
    {
        var violations = new List<string>();
        foreach (var (relativePath, lines) in GameSourceFiles())
        {
            var named = lines
                .Where(static line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal))
                .SelectMany(static line => Regex.Matches(line, @"\b(BuiltInSpriteIds|PresentationSpriteIds)\.(\w+)").Select(static match => (Class: match.Groups[1].Value, Member: match.Groups[2].Value)))
                .Where(static name => !name.Member.StartsWith("UsedBy", StringComparison.Ordinal))
                .Distinct()
                .ToList();
            if (named.Count == 0)
            {
                continue;
            }

            var users = UsersByFolder.Where(users => relativePath.StartsWith(users.Folder + Path.DirectorySeparatorChar, StringComparison.Ordinal)).ToList();
            if (users.Count == 0)
            {
                violations.Add($"{relativePath} names {string.Join(", ", named.Select(name => $"{name.Class}.{name.Member}"))} but belongs to no declared users (UsersByFolder).");
                continue;
            }

            var (_, declared, declaredBy) = users[0];
            foreach (var (className, member) in named)
            {
                foreach (var spriteId in SpritesNamedBy(className, member).Where(spriteId => !declared.Contains(spriteId)))
                {
                    violations.Add($"{relativePath} names {className}.{member} but {declaredBy} doesn't list {spriteId}.");
                }
            }
        }

        Assert.IsEmpty(violations, $"Code that draws a sprite is listed among its users, so the Workshop shows the code among them:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }

    [TestMethod]
    public void EverySpriteConstant_IsListedByADeclaredUser()
    {
        var listed = UsersByFolder.SelectMany(users => users.Declared).ToHashSet();
        var unlisted = new[] { typeof(BuiltInSpriteIds), typeof(PresentationSpriteIds) }
            .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.FieldType == typeof(Guid)))
            .Where(field => !listed.Contains((Guid)field.GetValue(null)!))
            .Select(field => $"{field.DeclaringType!.Name}.{field.Name}")
            .ToList();

        Assert.IsEmpty(unlisted, $"A sprite constant nothing declares using: {string.Join(", ", unlisted)}");
    }

    /// <summary>The Guids member names: a sprite constant's own, or each of a collection's.</summary>
    private static IEnumerable<Guid> SpritesNamedBy(string className, string member)
    {
        var type = className == nameof(BuiltInSpriteIds) ? typeof(BuiltInSpriteIds) : typeof(PresentationSpriteIds);
        var value = type.GetField(member, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) ?? type.GetProperty(member, BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
        return value switch
        {
            Guid spriteId => [spriteId],
            IReadOnlyDictionary<Game.Modules.Rarity.ItemRarity, Guid> byRarity => byRarity.Values,
            IEnumerable<Guid> spriteIds => spriteIds,
            _ => throw new InvalidOperationException($"{className}.{member} names no sprite."),
        };
    }

    private static IEnumerable<(string RelativePath, string[] Lines)> GameSourceFiles()
    {
        var gameRoot = Path.Combine(TestRepository.Root, "DungeonCrawlerWorld");
        return Directory.EnumerateFiles(gameRoot, "*.cs", SearchOption.AllDirectories)
            .Where(static path => !IsBuildOutput(path) && !ConstantFiles.Contains(Path.GetFileName(path)))
            .Select(path => (Path.GetRelativePath(gameRoot, path), File.ReadAllLines(path)));
    }

    private static bool IsBuildOutput(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal);
}
