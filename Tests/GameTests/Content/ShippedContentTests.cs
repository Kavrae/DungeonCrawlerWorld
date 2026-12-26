using System.Text.RegularExpressions;
using Engine.Content;
using Engine.Math;
using Game.Areas;
using Game.Content;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Modules.Immunity;
using Game.Modules.Inventory;
using Game.Terrain;
using Game.World;

namespace Tests.GameTests.Content;

/// <summary>What must be true of the shipped content whatever its values: it builds, it is written as the Workshop writes it, and it holds every record the game's code names.</summary>
/// <remarks>Never expects a value of a record: content is retuned freely. A test that needs a known record reads the test master (TestContent).</remarks>
[TestClass]
public sealed partial class ShippedContentTests
{
    private static readonly ContentLayers Layers = GameContent.MasterOnly(ShippedMaster.Directory);

    [GeneratedRegex(@"\b(BuiltIn(?:Action|Item|Aura|Immunity|Terrain)Ids)\.(\w+)")]
    private static partial Regex BuiltInName();

    /// <summary>The whole build over it: every record reads and passes the checks the game makes, and everything blueprints and records name is there.</summary>
    [TestMethod]
    public void TheGameBuildsOverIt() =>
        Assert.IsNotNull(BuiltInTestModules.Build(new Map(new Vector3Int(5, 5, 3)), content: Layers));

    [TestMethod]
    public void EverySpriteItNames_IsInTheSpritesTable()
    {
        var failures = GameContent.Open(Layers, TestContent.Types).SpriteReferenceFailures();

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    public void EveryTable_IsInGuidOrder()
    {
        foreach (var path in Directory.GetFiles(ShippedMaster.Directory, "*.jsonl"))
        {
            var ids = ContentTableLines.Parse(File.ReadAllText(path)).Lines
                .Select(line => ContentTable.TryReadId(line, out var id) ? id : throw new AssertFailedException($"{path}: a line with no id"))
                .ToList();

            CollectionAssert.AreEqual(ids.Order(ContentGuid.FileOrder).ToList(), ids, Path.GetFileName(path));
        }
    }

    [TestMethod]
    public void EveryRecord_IsWrittenAsTheWriterWritesIt()
    {
        var content = GameContent.Load(Layers, TestContent.Types);

        AssertCanonical(GameContent.ActionsFileName, content.Actions, static action => action.Id);
        AssertCanonical(GameContent.ItemsFileName, content.Items, static item => item.Id);
        AssertCanonical(GameContent.AurasFileName, content.Auras, static aura => aura.Id);
        AssertCanonical(GameContent.ImmunitiesFileName, content.Immunities.Select(static record => record.Value), static immunity => immunity.Id);
        AssertCanonical(GameContent.TerrainFileName, content.Terrain.Select(static record => record.Value), static terrain => terrain.Id);
        AssertCanonical(GameContent.AreaPalettesFileName, content.AreaPalettes.Select(static record => record.Value), static palette => palette.Id);
        AssertCanonical(GameContent.AreaPlacementsFileName, content.AreaPlacements.Select(static record => record.Value), static placement => placement.Id);
    }

    [TestMethod]
    public void EveryAreaFile_IsWrittenAsTheWriterWritesIt()
    {
        foreach (var path in Directory.GetFiles(ShippedMaster.PathOf(GameContent.AreasDirectoryName), "*" + GameContent.AreaFileExtension))
        {
            var text = File.ReadAllText(path).ReplaceLineEndings("\n");
            var failures = new List<ContentFailure>();
            var record = ContentDocument.Read<AreaDefinition>(text, path, GameContent.AreasTable, TestContent.Types, NoContentReferences.Instance, failures);

            Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
            Assert.AreEqual(text, ContentDocument.Write(GameContent.AreasTable, record!.Value!, TestContent.Types), Path.GetFileName(path));
        }
    }

    /// <summary>Every record the game's code names by a constant. One only tests name may be deleted.</summary>
    [TestMethod]
    public void EveryRecordCodeNames_IsHeld_OrReplaced()
    {
        var content = GameContent.Load(Layers, TestContent.Types);
        var held = new Dictionary<string, (Type Ids, HashSet<Guid> Held)>
        {
            [nameof(BuiltInActionIds)] = (typeof(BuiltInActionIds), [.. content.Actions.Select(static action => action.Id), .. content.ActionTable.Redirects.Keys]),
            [nameof(BuiltInItemIds)] = (typeof(BuiltInItemIds), [.. content.Items.Select(static item => item.Id), .. content.ItemTable.Redirects.Keys]),
            [nameof(BuiltInAuraIds)] = (typeof(BuiltInAuraIds), [.. content.Auras.Select(static aura => aura.Id), .. content.AuraTable.Redirects.Keys]),
            [nameof(BuiltInImmunityIds)] = (typeof(BuiltInImmunityIds), [.. content.Immunities.Select(static record => record.Value.Id), .. content.ImmunityRedirects.Keys]),
            [nameof(BuiltInTerrainIds)] = (typeof(BuiltInTerrainIds), [.. content.Terrain.Select(static record => record.Value.Id), .. content.TerrainRedirects.Keys]),
        };

        var named = SourceFiles().SelectMany(static path => File.ReadLines(path))
            .Where(static line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal))
            .SelectMany(static line => BuiltInName().Matches(line))
            .Select(static match => (Class: match.Groups[1].Value, Member: match.Groups[2].Value))
            .Distinct()
            .ToList();

        Assert.IsNotEmpty(named);
        var missing = named.Where(name => held[name.Class].Ids.GetField(name.Member)?.GetValue(null) is Guid id && !held[name.Class].Held.Contains(id)).ToList();
        Assert.IsEmpty(missing, $"Named by code, in no shipped table: {string.Join(", ", missing.Select(static name => $"{name.Class}.{name.Member}"))}");
    }

    private static IEnumerable<string> SourceFiles() =>
        new[] { "Game", "Presentation", "GameShell" }
            .SelectMany(static folder => Directory.EnumerateFiles(Path.Combine(TestRepository.Root, "DungeonCrawlerWorld", folder), "*.cs", SearchOption.AllDirectories))
            .Where(static path => !path.Split(Path.DirectorySeparatorChar).Any(static segment => segment is "bin" or "obj"));

    private static void AssertCanonical<T>(string fileName, IEnumerable<T> records, Func<T, Guid> idOf)
        where T : class
    {
        var lines = File.ReadLines(ShippedMaster.PathOf(fileName)).Where(static line => line.Length > 0).Skip(1)
            .ToDictionary(line => ContentTable.TryReadId(line, out var id) ? id : throw new AssertFailedException($"{fileName}: a line with no id"));
        foreach (var record in records)
        {
            Assert.AreEqual(lines[idOf(record)], ContentTable.WriteLine(record, TestContent.Types), fileName);
        }
    }
}
