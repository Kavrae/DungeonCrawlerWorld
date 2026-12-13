using Engine.Content;
using Engine.Persistence;
using Game.Bootstrap;
using Game.Content;
using Game.Modules.Inventory;
using Game.World;

namespace Tests.GameTests.Content;

/// <summary>Content names a sprite by its Guid in the Sprites table: a reference to one no layer holds fails its record at its file, line and column.</summary>
[TestClass]
public sealed class SpriteReferenceTests
{
    private static readonly Guid NoSuchSprite = new("00000000-0000-0000-0000-00000000a001");

    private static string MasterLine(string fileName, Guid id) =>
        File.ReadAllLines(Path.Combine(GameContent.DefaultMasterDirectory, fileName)).Single(line => ContentTable.TryReadId(line, out var lineId) && lineId == id);

    private static string WithSprite(string line, Guid spriteId)
    {
        const string spriteKeyText = "\"sp\":\"";
        var start = line.IndexOf(spriteKeyText, StringComparison.Ordinal) + spriteKeyText.Length;
        return line[..start] + ContentGuid.Format(spriteId) + line[line.IndexOf('"', start)..];
    }

    private static ContentLayer LayerOf(string line, ContentLayerKind kind) =>
        ContentLayer.FromText("Edited", kind, new Dictionary<string, string> { [GameContent.ItemsFileName] = $"{ContentTable.Header(GameContent.ItemsTable)}\n{line}\n" });

    [TestMethod]
    public void TheShippedContent_NamesOnlySpritesTheTableHolds()
    {
        var content = GameContent.Open(TestContent.Layers, TestContent.Types);

        Assert.IsEmpty(content.SpriteReferenceFailures());
        Assert.IsTrue(content.HasSprite(BuiltInSpriteIds.Goblin));
        Assert.IsFalse(content.HasSprite(NoSuchSprite));
    }

    [TestMethod]
    public void ARecordNamingASpriteNoLayerHolds_FailsAtItsFileLineAndColumn_NamingItsLayer()
    {
        var line = WithSprite(MasterLine(GameContent.ItemsFileName, BuiltInItemIds.HealthPotion), NoSuchSprite);

        var content = GameContent.Open(TestContent.Layers.With(LayerOf(line, ContentLayerKind.Mod)), TestContent.Types);

        var failure = Assert.ContainsSingle(content.SpriteReferenceFailures());
        Assert.AreEqual(GameContent.ItemsFileName, failure.File);
        Assert.AreEqual(2, failure.Line);
        Assert.AreEqual(line.IndexOf("\"sp\":", StringComparison.Ordinal) + "\"sp\":".Length + 1, failure.Column);
        Assert.AreEqual("Edited", failure.Layer);
        Assert.AreEqual(BuiltInItemIds.HealthPotion, failure.RecordId);
        StringAssert.Contains(failure.Reason, ContentGuid.Format(NoSuchSprite));
    }

    [TestMethod]
    public void AModRecordNamingASpriteNoLayerHolds_StopsTheBuild()
    {
        var line = WithSprite(MasterLine(GameContent.ItemsFileName, BuiltInItemIds.HealthPotion), NoSuchSprite);

        var thrown = Assert.ThrowsExactly<InvalidOperationException>(() => BuiltInTestModules.Build(new Map(new Engine.Math.Vector3Int(5, 5, 3)), content: TestContent.Layers.With(LayerOf(line, ContentLayerKind.Mod))));

        StringAssert.Contains(thrown.Message, ContentGuid.Format(NoSuchSprite));
    }

    [TestMethod]
    public void ADefinitionNamingASpriteNoLayerHolds_IsRefusedByTheRecordChecks()
    {
        var context = BuiltInTestModules.Build(new Map(new Engine.Math.Vector3Int(5, 5, 3))).Context;
        var checks = new ContentChecks(context.GameplayTags, context.ContentTypes.TextColorNames, context.Auras, context.Terrain, context.StatusEffectAppliers, context.Immunities, spriteExists: context.Content.HasSprite);
        var potion = TestContent.Item(BuiltInItemIds.HealthPotion);

        Assert.IsEmpty(checks.ProblemsOf(potion));
        var problem = Assert.ContainsSingle(checks.ProblemsOf(potion with { SpriteId = NoSuchSprite }));
        StringAssert.Contains(problem, ContentGuid.Format(NoSuchSprite));
    }
}
