using System.Text.Json.Nodes;
using Builders.Actions;
using Builders.Auras;
using Builders.Editing;
using Builders.Terrain;
using DungeonCrawlerWorld.Workshop;
using Engine.Content;
using Engine.Tiles;
using Game.Bootstrap;
using Game.Content;
using Game.Effects;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Modules.Inventory;
using Game.Terrain;
using Presentation.UI.Details;
using Workshop.Editing;

namespace Workshop.Tests.Editing;

/// <summary>Every terrain as the Terrain tab holds it, opened after the Auras table and before Actions and Items: read into a tree that decodes back to its own line, checked, edited -- following an aura edit before anything is saved -- named by a new action, and disabled.</summary>
[TestClass]
public sealed class TerrainEditingTests
{
    private static readonly Lazy<GameSession> Session = new(() => ContentSession.Build(ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));

    /// <summary>The four tables in the Workshop's order: auras, terrain, then actions and items, each checked through the workspace.</summary>
    private static (ContentEditing Editing, ContentEditingTable<AuraDefinition> Auras, ContentEditingTable<TerrainDefinition> Terrain, ContentEditingTable<ActionDefinition> Actions) Open()
    {
        var session = Session.Value;
        var workspace = new ContentWorkspace(session);
        var auras = new ContentEditingTable<AuraDefinition>(workspace, GameContent.AurasTable, AurasTab.TabTitle, session.Content.Auras, aura => aura.Name, _ => null, aura => workspace.Checks.ProblemsOf(aura), placeholderJsonOf: AurasTab.PlaceholderJsonOf, capacity: AuraCatalog.Capacity, treeProblemsOf: record => AurasTab.TickPlacementProblemsOf(record, workspace.Types), newRecords: AurasTab.NewRecords);
        auras.EvaluateAll();
        var terrain = new ContentEditingTable<TerrainDefinition>(workspace, GameContent.TerrainTable, TerrainTab.TabTitle, session.Content.Terrain.Select(static located => located.Value), definition => definition.Name, _ => null, definition => workspace.Checks.ProblemsOf(definition), TerrainAppearance.Of, TerrainAppearance.Fields, TerrainTab.PlaceholderJsonOf, treeProblemsOf: record => TerrainTab.EntryTypeProblemsOf(record, workspace.Types), newRecords: TerrainTab.NewRecords);
        terrain.EvaluateAll();
        var actions = new ContentEditingTable<ActionDefinition>(workspace, GameContent.ActionsTable, ActionsTab.TabTitle, session.Catalogs.ActionCatalog.Definitions, action => action.Name, _ => null, action => workspace.Checks.ProblemsOf(action), ActivatableAppearance.Of, ActivatableAppearance.Fields, ActionsTab.PlaceholderJsonOf, newRecords: ActionsTab.NewRecords);
        var items = new ContentEditingTable<ItemDefinition>(workspace, GameContent.ItemsTable, "Items", session.Catalogs.ItemCatalog.Definitions, item => item.Name, _ => null, item => workspace.Checks.ProblemsOf(item), ActivatableAppearance.Of, ActivatableAppearance.Fields);
        actions.EvaluateAll();
        items.EvaluateAll();
        return (new ContentEditing(workspace), auras, terrain, actions);
    }

    private static ContentRecordDocument<T> Named<T>(ContentEditingTable<T> table, string name)
        where T : class =>
        table.Documents.Single(document => table.NameOf(document.Id) == name);

    private static void SetField<T>(ContentEditingTable<T> table, ContentWorkspace workspace, ContentRecordDocument<T> document, string key, JsonNode value)
        where T : class
    {
        var schema = workspace.Types.GetValueCodec(typeof(T)).Schema;
        table.Apply(document, new ContentInspectorEdit($"Change {key}", record => record.SetField(ContentPath.Root, schema, key, value), key, ChangesShape: true));
    }

    [TestMethod]
    public void EveryShippedTerrain_OpensAsAMasterRecord_WritesBackToItsOwnLine_AndHasNoError()
    {
        var (editing, _, terrain, _) = Open();
        var master = File.ReadAllLines(Path.Combine(GameContent.DefaultMasterDirectory, GameContent.TerrainFileName)).Skip(1)
            .Where(line => line.Length > 0)
            .ToDictionary(line => ContentTable.TryReadId(line, out var id) ? id : Guid.Empty);

        Assert.HasCount(master.Count, terrain.Documents);
        foreach (var document in terrain.Documents)
        {
            Assert.IsTrue(document.IsInMaster, document.Original.Name);
            Assert.AreEqual(master[document.Id], ContentTable.WriteLine(document.LastGood, editing.Workspace.Types), document.Original.Name);
            Assert.IsFalse(document.HasErrors, $"{document.Original.Name}: {string.Join("; ", document.CheckProblems)}");
        }
    }

    [TestMethod]
    public void TheSections_PutWallsUnderStructures_AndFloorsUnderFloors_AndTheFilterNamesWhatTheEffectsHold()
    {
        var (_, _, terrain, _) = Open();

        Assert.AreEqual(TerrainTab.StructuresHeading, TerrainTab.HeadingOf(Named(terrain, "Wall").LastGood));
        Assert.AreEqual(TerrainTab.FloorsHeading, TerrainTab.HeadingOf(Named(terrain, "Lava").LastGood));
        Assert.AreEqual(TerrainTab.ContactsAndAurasChoice, TerrainTab.EffectChoiceOf(Named(terrain, "Lava").LastGood));
        Assert.AreEqual(TerrainTab.NeitherChoice, TerrainTab.EffectChoiceOf(Named(terrain, "Grass").LastGood));
    }

    [TestMethod]
    public void ChangingLavasBurnStacks_ChangesLavasLineAlone_AndItsContact()
    {
        var (editing, _, terrain, _) = Open();
        var lava = Named(terrain, "Lava");
        var before = terrain.Documents.ToDictionary(document => document.Id, document => ContentTable.WriteLine(document.LastGood, editing.Workspace.Types));
        var effects = JsonNode.Parse(lava.Record.Json)!["fx"]!.DeepClone();
        effects[0]!["e"]![1]!["c"] = 12;

        SetField(terrain, editing.Workspace, lava, "fx", effects);

        Assert.IsFalse(lava.HasErrors, string.Join("; ", lava.CheckProblems));
        Assert.AreEqual(12, lava.LastGood.Effects.SelectMany(static effect => effect.Entries).OfType<Game.Effects.Entries.StatusEffectGrant>().Single().StackCount);
        foreach (var document in terrain.Documents.Where(document => document.Id != lava.Id))
        {
            Assert.AreEqual(before[document.Id], ContentTable.WriteLine(document.LastGood, editing.Workspace.Types), document.Original.Name);
        }
    }

    [TestMethod]
    public void HolyGroundGivenASecondAura_RadiatesBoth_WithNoProblem_AndItsDetailsListBoth()
    {
        var (editing, _, terrain, _) = Open();
        var holyGround = Named(terrain, "Holy Ground");
        var effects = JsonNode.Parse(holyGround.Record.Json)!["fx"]!.AsArray().DeepClone().AsArray();
        effects.Add(JsonNode.Parse($$"""{"e":[{"$":"AuraSourceGrant","au":"{{ContentGuid.Format(BuiltInAuraIds.TorchLight)}}","p":4,"s":2}]}"""));

        SetField(terrain, editing.Workspace, holyGround, "fx", effects);

        Assert.IsFalse(holyGround.HasErrors, string.Join("; ", holyGround.CheckProblems));
        CollectionAssert.AreEquivalent(new[] { BuiltInAuraIds.HolyGround, BuiltInAuraIds.TorchLight }, holyGround.LastGood.Auras.Select(static grant => grant.Aura.Id).ToArray());
        Assert.HasCount(2, TerrainDetailsContent.AuraEffectsOf(holyGround.LastGood).Single().Entries);
        Assert.IsTrue(editing.Workspace.RecordsNaming(GameContent.AurasTable, BuiltInAuraIds.TorchLight).Any(dependent => dependent.Id == holyGround.Id), "Torch Light's Used By lists Holy Ground before anything is saved.");
    }

    [TestMethod]
    public void EditingLavasAura_ShowsOnLavaTerrain_BeforeAnythingIsSaved()
    {
        var (editing, auras, terrain, _) = Open();
        var lavaAura = Named(auras, "Lava");
        var lava = Named(terrain, "Lava");

        SetField(auras, editing.Workspace, lavaAura, "fo", JsonValue.Create("None"));

        Assert.AreEqual(AuraFalloff.None, lava.LastGood.Auras.Single().Aura.Falloff);
        Assert.IsFalse(lava.IsChanged, "Lava's own record is untouched: it names only its aura.");
        Assert.IsFalse(lava.HasErrors, string.Join("; ", lava.CheckProblems));
    }

    [TestMethod]
    public void ChoosingATerrainChangeInATerrain_IsAnErrorAtTheEntryAtOnce()
    {
        var (editing, _, terrain, _) = Open();
        var grass = Named(terrain, "Grass");

        SetField(terrain, editing.Workspace, grass, "fx", JsonNode.Parse("""[{"e":[{"$":"TerrainChange"}]}]""")!);

        var problem = Assert.ContainsSingle(grass.FieldProblems.Where(each => each.Message.StartsWith("Terrain 'Grass' holds a TerrainChange, which lands once or per tile", StringComparison.Ordinal)));
        Assert.AreEqual("fx[0].e[0]", problem.Path.Text);
        Assert.IsFalse(problem.IsWarning);
    }

    [TestMethod]
    public void NewOnRingOfLavasTerrain_MakesATerrain_PointsTheChangeAtIt_WithNoProblem_AndUndoesBothAsOneStep()
    {
        var (editing, _, terrain, actions) = Open();
        var ringOfLava = Named(actions, "Ring of Lava");
        var terrainCount = terrain.Documents.Count;
        var changePath = ContentPath.Root.Key("fx").Element(0).Key("e").Element(0);
        var changeSchema = editing.Workspace.Types.GetMember(typeof(IEffectEntry), typeof(Game.Effects.Entries.TerrainChange)).Codec.Schema;

        var refusal = editing.Workspace.CreateReferenced(actions, ringOfLava.Id, GameContent.TerrainTable,
            id => record => record.SetField(changePath, changeSchema, "tr", JsonValue.Create(ContentGuid.Format(id))), changePath.Key("tr").Text, out var madeId);

        Assert.IsNull(refusal);
        var made = terrain.Documents.Single(document => document.Id == madeId);
        Assert.IsFalse(made.HasErrors, string.Join("; ", made.CheckProblems));
        Assert.AreEqual(madeId, ringOfLava.LastGood.Effects.SelectMany(static effect => effect.Entries).OfType<Game.Effects.Entries.TerrainChange>().Single().TerrainId);
        Assert.IsFalse(ringOfLava.HasErrors, $"A terrain held here and not yet published is one Ring of Lava may name: {string.Join("; ", ringOfLava.CheckProblems)}");
        Assert.HasCount(terrainCount + 1, terrain.Documents);

        editing.Undo(null);

        Assert.HasCount(terrainCount, terrain.Documents);
        Assert.AreEqual(BuiltInTerrainIds.Lava, ringOfLava.LastGood.Effects.SelectMany(static effect => effect.Entries).OfType<Game.Effects.Entries.TerrainChange>().Single().TerrainId);
    }

    [TestMethod]
    public void DisablingLava_ListsRingOfLava_AndWorldGeneration_RefusingCascadeAndDelete_ButTakesAReplacement()
    {
        var (editing, _, terrain, actions) = Open();
        var lava = Named(terrain, "Lava");
        var dirt = Named(terrain, "Dirt");
        var ringOfLava = Named(actions, "Ring of Lava");

        var plan = editing.Workspace.PlanDisable(terrain, lava.Id);

        Assert.IsTrue(plan.Direct.Any(dependent => dependent.Id == ringOfLava.Id && dependent.Table == actions), string.Join(", ", plan.Direct.Select(dependent => dependent.Name)));
        Assert.IsTrue(plan.NotEditable.Any(dependent => dependent is { Name: "World generation", Kind: "Code", Relationship: "lays it, in code" }), string.Join(", ", plan.NotEditable.Select(dependent => $"{dependent.Kind} {dependent.Name}")));
        StringAssert.Contains(plan.CascadeRefusal, "World generation");
        Assert.IsNotNull(editing.Workspace.DeleteRefusal(terrain, lava.Id));
        Assert.IsTrue(terrain.ReplacementChoices(lava.Id).Any(choice => choice.Id == dirt.Id));

        editing.Disable(terrain, lava.Id, dirt.Id);

        Assert.IsTrue(lava.IsDisabled);
        Assert.AreEqual(dirt.Id, terrain.ReplacementOf(lava.Id));
        Assert.IsFalse(ringOfLava.HasErrors, $"Ring of Lava still names Lava, which now lays Dirt: {string.Join("; ", ringOfLava.CheckProblems)}");
    }

    [TestMethod]
    public void DisablingLavasAura_ListsLavaAsAHeldTerrain_AndCascadeReachesWorldGeneration_WhichRefusesIt()
    {
        var (editing, auras, terrain, _) = Open();
        var lavaAura = Named(auras, "Lava");
        var lava = Named(terrain, "Lava");

        var plan = editing.Workspace.PlanDisable(auras, lavaAura.Id);

        Assert.IsTrue(plan.Direct.Any(dependent => dependent.Id == lava.Id && dependent.Table == terrain), string.Join(", ", plan.Direct.Select(dependent => $"{dependent.Kind} {dependent.Name}")));
        Assert.IsTrue(plan.Cascaded.Any(dependent => dependent.Id == lava.Id));
        Assert.IsTrue(plan.NotEditable.Any(dependent => dependent.Name == "World generation"));
        StringAssert.Contains(plan.CascadeRefusal, "World generation");
    }
}
