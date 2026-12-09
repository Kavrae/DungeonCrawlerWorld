using System.Text.Json.Nodes;
using Builders.Actions;
using Builders.Auras;
using Builders.Editing;
using DungeonCrawlerWorld.Workshop;
using Engine.Content;
using Engine.Tiles;
using Game.Bootstrap;
using Game.Content;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Modules.Inventory;
using Workshop.Editing;

namespace Workshop.Tests.Editing;

/// <summary>Every aura as the Auras tab holds it, opened before the Actions and Items tables: read into a tree that decodes back to its own line, checked, counted against the game's limit, and edited -- an item naming it following the edit before anything is saved.</summary>
[TestClass]
public sealed class AurasEditingTests
{
    private static readonly Lazy<GameSession> Session = new(() => ContentSession.Build(ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));

    /// <summary>The three tables as the Workshop opens them: auras first, so an action or item decodes against the auras held, each checked through the workspace (ContentWorkspace.Checks).</summary>
    private static (ContentWorkspace Workspace, ContentEditingTable<AuraDefinition> Auras, ContentEditingTable<ItemDefinition> Items) Open()
    {
        var session = Session.Value;
        var workspace = new ContentWorkspace(session);
        var auras = new ContentEditingTable<AuraDefinition>(workspace, GameContent.AurasTable, AurasTab.TabTitle, session.Content.Auras, aura => aura.Name, _ => null, aura => workspace.Checks.ProblemsOf(aura), placeholderJsonOf: AurasTab.PlaceholderJsonOf, capacity: AuraCatalog.Capacity, treeProblemsOf: record => AurasTab.TickPlacementProblemsOf(record, workspace.Types));
        auras.EvaluateAll();
        var actions = new ContentEditingTable<ActionDefinition>(workspace, GameContent.ActionsTable, ActionsTab.TabTitle, session.Catalogs.ActionCatalog.Definitions, action => action.Name, _ => null, action => workspace.Checks.ProblemsOf(action), ActivatableAppearance.Of, ActivatableAppearance.Fields, ActionsTab.PlaceholderJsonOf);
        var items = new ContentEditingTable<ItemDefinition>(workspace, GameContent.ItemsTable, "Items", session.Catalogs.ItemCatalog.Definitions, item => item.Name, _ => null, item => workspace.Checks.ProblemsOf(item), ActivatableAppearance.Of, ActivatableAppearance.Fields);
        actions.EvaluateAll();
        items.EvaluateAll();
        return (workspace, auras, items);
    }

    private static ContentRecordDocument<AuraDefinition> AuraNamed(ContentEditingTable<AuraDefinition> auras, string name) =>
        auras.Documents.Single(document => document.Original.Name == name);

    private static ContentSchema AuraSchema(ContentWorkspace workspace) => workspace.Types.GetValueCodec(typeof(AuraDefinition)).Schema;

    private static void SetAuraField(ContentEditingTable<AuraDefinition> auras, ContentWorkspace workspace, ContentRecordDocument<AuraDefinition> document, string key, JsonNode value) =>
        auras.Apply(document, new ContentInspectorEdit($"Change {key}", record => record.SetField(ContentPath.Root, AuraSchema(workspace), key, value), key, ChangesShape: true));

    private static ContentRecordDocument<AuraDefinition> CreateAura(ContentEditingTable<AuraDefinition> auras, string name) =>
        auras.CreateNew(new JsonObject { [ContentTable.IdKey] = ContentGuid.Format(Guid.NewGuid()), [AurasTab.AuraNameKey] = name }.ToJsonString(), $"New aura {name}")!;

    [TestMethod]
    public void EveryShippedAura_OpensAsAMasterRecord_WritesBackToItsOwnLine_AndHasNoError()
    {
        var (workspace, auras, _) = Open();
        var master = File.ReadAllLines(Path.Combine(GameContent.DefaultMasterDirectory, GameContent.AurasFileName)).Skip(1)
            .Where(line => line.Length > 0)
            .ToDictionary(line => ContentTable.TryReadId(line, out var id) ? id : Guid.Empty);

        Assert.HasCount(master.Count, auras.Documents);
        foreach (var document in auras.Documents)
        {
            Assert.IsTrue(document.IsInMaster, document.Original.Name);
            Assert.AreEqual(master[document.Id], ContentTable.WriteLine(document.LastGood, workspace.Types), document.Original.Name);
            Assert.IsFalse(document.HasErrors, $"{document.Original.Name}: {string.Join("; ", document.CheckProblems)}");
        }
    }

    [TestMethod]
    public void OneFieldChanged_ChangesThatRecordsLineAlone_AtThatField()
    {
        var (workspace, auras, _) = Open();
        var poison = AuraNamed(auras, "Poison");
        var before = auras.Documents.ToDictionary(document => document.Id, document => ContentTable.WriteLine(document.LastGood, workspace.Types));

        SetAuraField(auras, workspace, poison, "gc", JsonValue.Create(4278190335u));

        foreach (var document in auras.Documents)
        {
            var line = ContentTable.WriteLine(document.LastGood, workspace.Types);
            if (document.Id == poison.Id)
            {
                Assert.AreEqual(before[document.Id].Replace("\"gc\":4278215680", "\"gc\":4278190335", StringComparison.Ordinal), line);
            }
            else
            {
                Assert.AreEqual(before[document.Id], line, document.Original.Name);
            }
        }
    }

    [TestMethod]
    public void ANewAura_DecodesWithNoProblem_AsAWhiteGlowWithNoEffects_AndIsUnused()
    {
        var (workspace, auras, _) = Open();

        var created = CreateAura(auras, "New aura");

        Assert.IsNull(created.DecodeFailure);
        Assert.IsFalse(created.HasErrors, string.Join("; ", created.CheckProblems));
        Assert.AreEqual(Microsoft.Xna.Framework.Color.White, created.LastGood.GlowColor);
        Assert.IsEmpty(created.LastGood.Effects);
        Assert.IsEmpty(workspace.RecordsNaming(GameContent.AurasTable, created.Id));
        Assert.AreEqual(AuraBrowserSections.UnusedHeading, AuraBrowserSections.HeadingOf([]));
    }

    [TestMethod]
    public void AnAurasStandIn_Decodes_KeepingItsName()
    {
        var (_, auras, _) = Open();
        var broken = EditableContentRecord.CreateNew(GameContent.AurasTable, typeof(AuraDefinition), $"{{\"id\":\"{ContentGuid.Format(Guid.NewGuid())}\",\"n\":\"Broken\",\"fo\":\"Sideways\"}}");

        var standIn = auras.Decode(AurasTab.PlaceholderJsonOf(broken), out var failure);

        Assert.IsNotNull(standIn, failure);
        Assert.AreEqual("Broken", standIn.Name);
    }

    [TestMethod]
    public void TheCount_IsEveryRecordNotDisabled_DraftsIncluded_AndAtTheLimitNewAndEnableAreRefused()
    {
        var (workspace, auras, _) = Open();
        var shipped = auras.Documents.Count;
        Assert.AreEqual(shipped, auras.CountTowardCapacity);
        Assert.IsNull(workspace.NewRefusal(auras));

        var radiantSteady = AuraNamed(auras, "Radiant Steady");
        Assert.IsNull(workspace.Disable(auras, radiantSteady.Id, replacement: null));
        Assert.AreEqual(shipped - 1, auras.CountTowardCapacity, "A disabled record doesn't count.");

        CreateAura(auras, "Draft aura");
        Assert.AreEqual(shipped, auras.CountTowardCapacity, "A draft counts.");

        for (var number = auras.CountTowardCapacity; number < AuraCatalog.Capacity; number++)
        {
            CreateAura(auras, $"Filler {number}");
        }

        Assert.AreEqual(AuraCatalog.Capacity, auras.CountTowardCapacity);
        Assert.AreEqual("The game holds at most 256 auras in a session; disable or delete one to add another.", workspace.NewRefusal(auras));
        Assert.AreEqual(workspace.NewRefusal(auras), workspace.EnableRefusal(auras, radiantSteady.Id));
        Assert.IsNotNull(workspace.Enable(auras, radiantSteady.Id));
        Assert.IsTrue(radiantSteady.IsDisabled);
    }

    [TestMethod]
    public void TablesWithNoCapacity_NeverRefuseNew()
    {
        var (workspace, _, items) = Open();

        Assert.IsNull(items.Capacity);
        Assert.IsNull(workspace.NewRefusal(items));
    }

    [TestMethod]
    public void EditingAnAurasFalloff_ShowsOnTheItemNamingIt_BeforeAnythingIsSaved_WithNoProblem()
    {
        var (workspace, auras, items) = Open();
        var poison = AuraNamed(auras, "Poison");
        var idol = items.Documents.Single(document => document.Id == BuiltInItemIds.ToxicIdol);

        SetAuraField(auras, workspace, poison, "fo", JsonValue.Create("None"));

        var grant = idol.LastGood.Effects.SelectMany(static effect => effect.Entries).OfType<AuraSourceGrant>().Single();
        Assert.AreEqual(AuraFalloff.None, grant.Aura.Falloff);
        Assert.IsFalse(idol.IsChanged, "The idol's own record is untouched: it names only its aura.");
        Assert.IsFalse(idol.HasErrors, string.Join("; ", idol.CheckProblems));

        workspace.Undo();

        Assert.AreEqual(AuraFalloff.Linear, idol.LastGood.Effects.SelectMany(static effect => effect.Entries).OfType<AuraSourceGrant>().Single().Aura.Falloff);
    }

    [TestMethod]
    public void AnAuraGivenAnAuraSourceGrant_HasErrors_SayingItsTickCantPlaceIt()
    {
        var (workspace, auras, _) = Open();
        var light = AuraNamed(auras, "Light");
        var effects = JsonNode.Parse($$"""[{"e":[{"$":"AuraSourceGrant","au":"{{ContentGuid.Format(BuiltInAuraIds.Lantern)}}","p":2,"s":2}]}]""")!;

        SetAuraField(auras, workspace, light, "fx", effects);

        Assert.IsTrue(light.HasErrors);
        var problem = Assert.ContainsSingle(light.FieldProblems.Where(each => each.Message.Contains("holds a AuraSourceGrant in its effects each tick, placed once per activation", StringComparison.Ordinal)));
        Assert.AreEqual("fx[0].e[0]", problem.Path.Text);
        Assert.IsEmpty(light.CheckProblems, "The problem shown at the entry isn't listed a second time.");
    }

    [TestMethod]
    public void ChoosingAnAuraSourceGrant_IsAnErrorAtOnce_BeforeItsAuraIsChosen()
    {
        var (workspace, auras, _) = Open();
        var light = AuraNamed(auras, "Light");

        SetAuraField(auras, workspace, light, "fx", JsonNode.Parse("""[{"e":[{"$":"AuraSourceGrant"}]}]""")!);

        Assert.IsNotNull(light.DecodeFailure, "Precondition: with no aura chosen the record doesn't decode.");
        var problem = Assert.ContainsSingle(light.FieldProblems.Where(each => each.Message.StartsWith("Aura 'Light' holds a AuraSourceGrant in its effects each tick", StringComparison.Ordinal)));
        Assert.AreEqual("fx[0].e[0]", problem.Path.Text);
        Assert.IsFalse(problem.IsWarning);
    }
}
