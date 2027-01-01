using System.Text.Json.Nodes;
using DungeonCrawlerWorld.Workshop;
using Engine.Content;
using Game.Bootstrap;
using Game.Content;
using Game.Modules.Inventory;
using Workshop.Editing;
using static Cadence.Tests.WorkshopTests.Editing.ContentRecordDiffTestKit;

namespace Workshop.Tests.Editing;

/// <summary>The field diff over the game's own item records.</summary>
[TestClass]
public sealed class GameContentRecordDiffTests
{
    private static readonly Lazy<GameSession> Session = new(() => ContentSession.Build(ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));

    private static IReadOnlyList<string> MasterItemLines() =>
        [.. File.ReadAllLines(TestMaster.PathOf(GameContent.ItemsFileName)).Skip(1).Where(line => line.Length > 0)];

    private static IReadOnlyList<ContentFieldDifference> CompareItems(string baseline, string current) =>
        ContentRecordDiff.Compare(baseline, current, typeof(ItemDefinition), Session.Value.Catalogs.ContentTypes);

    [TestMethod]
    public void AHealthPotionGivenADirectDamage_ThenLosingItsDirectHeal_HasTheHealRemoved_AndTheDamageAdded()
    {
        var potion = MasterItemLines().Single(line => line.Contains("\"n\":\"Health Potion\"", StringComparison.Ordinal));
        var record = new EditableContentRecord(GameContent.ItemsTable, typeof(ItemDefinition), potion);
        var entries = ContentPath.Root.Key("fx").Element(0);
        var effectSchema = Session.Value.Catalogs.ContentTypes.GetValueCodec(typeof(Game.Effects.Effect)).Schema;
        record.InsertElement(entries, effectSchema, "e", -1, new JsonObject { ["$"] = "DirectDamage" });
        record.RemoveElement(entries, "e", 0);

        var differences = CompareItems(potion, record.Json).ToList();

        Assert.HasCount(2, differences, record.Json);
        Assert.AreEqual(ContentDifferenceKind.Added, differences[0].Kind);
        Assert.AreEqual("fx[0].e[0]", differences[0].CurrentPath!.Text);
        Assert.AreEqual(ContentDifferenceKind.Removed, differences[1].Kind);
        Assert.AreEqual("fx[0].e[0]", differences[1].BaselinePath!.Text);
        Assert.AreEqual("fx[0].e", differences[1].RemovedFrom!.Text);
    }

    [TestMethod]
    public void AMasterItem_EditedInsideItsEffects_RevertsDifferenceByDifference_BackToItsLine()
    {
        var types = Session.Value.Catalogs.ContentTypes;
        var potion = MasterItemLines().Single(line => line.Contains("\"n\":\"Health Potion\"", StringComparison.Ordinal));
        var edited = potion
            .Replace("\"pct\":0.5", "\"pct\":0.75", StringComparison.Ordinal)
            .Replace("\"gv\":5", "\"gv\":9", StringComparison.Ordinal)
            .Replace("[{\"$\":\"DirectHeal\"", "[{\"$\":\"DirectHeal\",\"pct\":0.1},{\"$\":\"DirectHeal\"", StringComparison.Ordinal);
        var record = new EditableContentRecord(GameContent.ItemsTable, typeof(ItemDefinition), edited);

        Assert.HasCount(3, CompareItems(potion, edited));
        RevertOneByOne(record, potion, types);
    }

    [TestMethod]
    public void AHealthPotionsOnlyEffectEntryDeleted_IsOneRemovedElement_TakenFromItsEffectsEntryList()
    {
        var potion = MasterItemLines().Single(line => line.Contains("\"n\":\"Health Potion\"", StringComparison.Ordinal));
        var record = new EditableContentRecord(GameContent.ItemsTable, typeof(ItemDefinition), potion);
        record.RemoveElement(ContentPath.Root.Key("fx").Element(0), "e", 0);

        var difference = CompareItems(potion, record.Json).Single();

        Assert.AreEqual(ContentDifferenceKind.Removed, difference.Kind, record.Json);
        Assert.AreEqual("fx[0].e[0]", difference.BaselinePath!.Text);
        Assert.AreEqual("fx[0].e", difference.RemovedFrom!.Text);
    }

    [TestMethod]
    public void EveryMasterItem_ComparedWithItself_OrRewrittenWithItsKeysReversed_HasNoDifference()
    {
        foreach (var line in MasterItemLines())
        {
            var reversed = new JsonObject(((JsonObject)JsonNode.Parse(line)!).Reverse().Select(property => KeyValuePair.Create(property.Key, property.Value?.DeepClone()))).ToJsonString();

            Assert.IsEmpty(CompareItems(line, line), line);
            Assert.IsEmpty(CompareItems(line, reversed), line);
        }
    }

    [TestMethod]
    public void AHealthPotionsHealChanged_IsNamedInsideItsEffectEntry()
    {
        var potion = MasterItemLines().Single(line => line.Contains("\"n\":\"Health Potion\"", StringComparison.Ordinal));
        var stronger = potion.Replace("\"pct\":0.5", "\"pct\":0.75", StringComparison.Ordinal);

        var difference = CompareItems(potion, stronger).Single();

        Assert.AreEqual(ContentDifferenceKind.Changed, difference.Kind);
        Assert.AreEqual("fx[0].e[0].pct", difference.Path.Text);
        Assert.AreEqual("0.5", difference.BaselineJson);
        Assert.AreEqual("0.75", difference.CurrentJson);
    }
}
