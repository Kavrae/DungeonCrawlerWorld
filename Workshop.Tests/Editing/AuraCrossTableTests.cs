using System.Text.Json.Nodes;
using Builders.Actions;
using Builders.Auras;
using Builders.Editing;
using Builders.Items;
using DungeonCrawlerWorld.Workshop;
using Engine.Content;
using Game.Bootstrap;
using Game.Content;
using Game.Effects;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Auras;
using Game.Modules.Inventory;
using Workshop.Editing;

namespace Workshop.Tests.Editing;

/// <summary>Auras across the Auras, Actions and Items tables, saved into a copy of master: disabling one an item grants or code radiates, a replacement followed by what names it, and "New..." on a grant's Aura row as one step.</summary>
[TestClass]
public sealed class AuraCrossTableTests
{
    private static readonly Lazy<GameSession> Session = new(() => ContentSession.Build(ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));

    private string _root = null!;
    private string _masterDirectory = null!;
    private string _draftsDirectory = null!;

    [TestInitialize]
    public void CopyMaster()
    {
        _root = Path.Combine(Path.GetTempPath(), "WorkshopAuraCrossTable", Guid.NewGuid().ToString("N"));
        _masterDirectory = Path.Combine(_root, "Master");
        _draftsDirectory = Path.Combine(_root, "Drafts");
        foreach (var path in Directory.GetFiles(TestMaster.Directory, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(_masterDirectory, Path.GetRelativePath(TestMaster.Directory, path));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(path, target);
        }
    }

    [TestCleanup]
    public void DeleteCopy()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    /// <summary>The three tables as the Workshop opens them, auras first, saving into the copy.</summary>
    private (ContentEditing Editing, ContentEditingTable<AuraDefinition> Auras, ContentEditingTable<ActionDefinition> Actions, ContentEditingTable<ItemDefinition> Items) Open()
    {
        var saving = new ContentSaving(
            new ContentSaveSource(
                table => new ContentTableFiles(table, Path.Combine(_masterDirectory, GameContent.FileNameOf(table)), Path.Combine(_draftsDirectory, GameContent.FileNameOf(table))),
                () => ContentSession.ReadMasterFiles(_masterDirectory),
                files => ContentSession.TrialBuild(files, [])),
            () => Session.Value);
        var session = Session.Value;
        var workspace = new ContentWorkspace(session, saving);
        var auras = new ContentEditingTable<AuraDefinition>(workspace, GameContent.AurasTable, AurasTab.TabTitle, session.Content.Auras, aura => aura.Name, _ => null, aura => workspace.Checks.ProblemsOf(aura), placeholderJsonOf: AurasTab.PlaceholderJsonOf, capacity: AuraCatalog.Capacity, treeProblemsOf: record => AurasTab.TickPlacementProblemsOf(record, workspace.Types), newRecords: AurasTab.NewRecords);
        auras.EvaluateAll();
        var actions = new ContentEditingTable<ActionDefinition>(workspace, GameContent.ActionsTable, ActionsTab.TabTitle, session.Catalogs.ActionCatalog.Definitions, action => action.Name, _ => null, action => workspace.Checks.ProblemsOf(action), ActivatableAppearance.Of, ActivatableAppearance.Fields, ActionsTab.PlaceholderJsonOf, newRecords: ActionsTab.NewRecords);
        var items = new ContentEditingTable<ItemDefinition>(workspace, GameContent.ItemsTable, ItemsTab.TabTitle, session.Catalogs.ItemCatalog.Definitions, item => item.Name, _ => null, item => workspace.Checks.ProblemsOf(item), ActivatableAppearance.Of, ActivatableAppearance.Fields, ItemsTab.PlaceholderJsonOf, newRecords: ItemsTab.NewRecords);
        actions.EvaluateAll();
        items.EvaluateAll();
        return (new ContentEditing(workspace), auras, actions, items);
    }

    private static ContentRecordDocument<T> Named<T>(ContentEditingTable<T> table, string name)
        where T : class =>
        table.Documents.Single(document => table.NameOf(document.Id) == name);

    private static AuraDefinition GrantedAura(ActivatableDefinition definition) =>
        definition.Effects.SelectMany(effect => effect.Entries).OfType<AuraSourceGrant>().Single().Aura;

    [TestMethod]
    public void DisablingPoison_ListsTheToxicIdol_RefusingCascadeForTheLootCodeGivesIt_AndWithToxicAsItsReplacement_TheIdolGrantsToxic_ItsLineUnchanged()
    {
        var (editing, auras, _, items) = Open();
        var poison = Named(auras, "Poison");
        var toxic = Named(auras, "Toxic");
        var idol = Named(items, "Toxic Idol");
        var idolLine = idol.MasterLine;

        var plan = editing.Workspace.PlanDisable(auras, poison.Id);

        Assert.IsTrue(plan.Direct.Any(dependent => dependent.Name == "Toxic Idol" && dependent.Table == items), string.Join(", ", plan.Direct.Select(dependent => dependent.Name)));
        StringAssert.Contains(plan.CascadeRefusal, "Blueprint", "Cascade would reach the Idol, which code gives as loot.");

        editing.Disable(auras, poison.Id, toxic.Id);

        Assert.AreSame(toxic.LastGood, GrantedAura(idol.LastGood), "The Idol follows the replacement before anything is saved.");
        Assert.IsEmpty(idol.ReferenceProblems);
        StringAssert.StartsWith(editing.PublishAll(), "Saved 1 to master");
        Assert.AreEqual(idolLine, idol.MasterLine, "The Idol names Poison's Guid; only Poison's line changes.");
    }

    [TestMethod]
    public void RingOfLavasUses_ListLavaOnce_FromItsOwnField()
    {
        var (editing, _, actions, _) = Open();
        var ringOfLava = Named(actions, "Ring of Lava");

        var lavaUses = editing.Workspace.UsesOf(actions, ringOfLava.Id).Where(use => use.Name == "Lava").ToList();

        Assert.HasCount(1, lavaUses, string.Join(", ", lavaUses.Select(use => $"{use.Name} {use.Kind} {use.Relationship}")));
    }

    [TestMethod]
    public void DisablingLavasAura_ListsLavaAsATerrainRecord_RefusingCascadeWhileNoTabEditsTerrain_AndDelete_ButTakesAReplacement()
    {
        var (editing, auras, _, _) = Open();
        var lava = Named(auras, "Lava");
        var holyGround = Named(auras, "Holy Ground");

        var plan = editing.Workspace.PlanDisable(auras, lava.Id);

        Assert.IsTrue(plan.NotEditable.Any(dependent => dependent is { Name: "Lava", Kind: "Terrain", Relationship: "radiates it", Table: null } && dependent.Id == Game.Terrain.BuiltInTerrainIds.Lava), string.Join(", ", plan.NotEditable.Select(dependent => $"{dependent.Kind} {dependent.Name} {dependent.Relationship}")));
        StringAssert.Contains(plan.CascadeRefusal, "can't be disabled here");
        Assert.IsNotNull(editing.Workspace.DeleteRefusal(auras, lava.Id));
        StringAssert.StartsWith(editing.DisableWithCascade(auras, lava.Id), "Not disabled");
        Assert.IsFalse(lava.IsDisabled);
        Assert.IsTrue(auras.ReplacementChoices(lava.Id).Any(choice => choice.Id == holyGround.Id));

        editing.Disable(auras, lava.Id, holyGround.Id);

        Assert.IsTrue(lava.IsDisabled);
        Assert.AreEqual(holyGround.Id, auras.ReplacementOf(lava.Id));
        StringAssert.StartsWith(editing.PublishAll(), "Saved 1 to master");
    }

    [TestMethod]
    public void NewOnTheTorchGrantsAuraRow_MakesAnAura_PointsTheGrantAtIt_AndUndoesBothAsOneStep()
    {
        var (editing, auras, actions, _) = Open();
        var torch = Named(actions, "Torch");
        var torchLine = torch.Record.Json;
        var auraCount = auras.Documents.Count;
        var grantPath = ContentPath.Root.Key("fx").Element(0).Key("e").Element(0);
        var grantSchema = editing.Workspace.Types.GetMember(typeof(IEffectEntry), typeof(AuraSourceGrant)).Codec.Schema;

        var refusal = editing.Workspace.CreateReferenced(actions, torch.Id, GameContent.AurasTable,
            id => record => record.SetField(grantPath, grantSchema, "au", JsonValue.Create(ContentGuid.Format(id))), grantPath.Key("au").Text, out var madeId);

        Assert.IsNull(refusal);
        var made = auras.Documents.Single(document => document.Id == madeId);
        Assert.AreEqual("New aura", auras.NameOf(madeId));
        Assert.IsFalse(made.HasErrors);
        Assert.AreSame(made.LastGood, GrantedAura(torch.LastGood), "The Torch grants the new aura before anything is saved.");
        Assert.IsTrue(editing.Workspace.RecordsNaming(GameContent.AurasTable, madeId).Any(dependent => dependent.Id == torch.Id));
        Assert.HasCount(auraCount + 1, auras.Documents);

        var undone = editing.Undo(null);

        StringAssert.Contains(undone, "1 action", undone);
        StringAssert.Contains(undone, "1 aura");
        Assert.HasCount(auraCount, auras.Documents);
        Assert.IsFalse(auras.Contains(madeId));
        Assert.AreEqual(torchLine, torch.Record.Json);
        Assert.IsFalse(torch.HasErrors);

        editing.Redo(null);

        Assert.IsTrue(auras.Contains(madeId));
        Assert.AreSame(auras.Documents.Single(document => document.Id == madeId).LastGood, GrantedAura(torch.LastGood));
    }

    [TestMethod]
    public void NewOnAnAuraRow_IsRefused_WhileTheAurasAreAtTheLimit()
    {
        var (editing, auras, actions, _) = Open();
        while (auras.CountTowardCapacity < AuraCatalog.Capacity)
        {
            var json = auras.NewRecordJson(out _, out var name);
            Assert.IsNotNull(auras.CreateNew(json, $"New aura {name}"));
        }

        var torch = Named(actions, "Torch");
        var refusal = editing.Workspace.CreateReferenced(actions, torch.Id, GameContent.AurasTable, _ => _ => Assert.Fail("Nothing is pointed at."), "fx[0].e[0].au", out _);

        StringAssert.Contains(refusal, "at most 256");
        Assert.AreEqual(AuraCatalog.Capacity, auras.CountTowardCapacity);
    }

    [TestMethod]
    public void NewWhoseFieldsDontDecode_IsRefused_LeavingTheReferenceAndTheLogAsTheyWere()
    {
        var (editing, auras, actions, _) = Open();
        var torch = Named(actions, "Torch");
        var torchLine = torch.Record.Json;
        var auraCount = auras.Documents.Count;
        var undoBefore = editing.Workspace.Log.NextUndo;

        var refusal = editing.Workspace.CreateReferenced(actions, torch.Id, GameContent.AurasTable, _ => _ => Assert.Fail("Nothing is pointed at."), "fx[0].e[0].au", out var madeId,
            static name => new JsonObject { [AurasTab.AuraNameKey] = name, ["fo"] = "NoSuchFalloff" });

        StringAssert.Contains(refusal, "doesn't decode");
        Assert.AreEqual(Guid.Empty, madeId);
        Assert.HasCount(auraCount, auras.Documents);
        Assert.AreEqual(torchLine, torch.Record.Json);
        Assert.AreSame(undoBefore, editing.Workspace.Log.NextUndo);
    }

    [TestMethod]
    public void RestoringADeletedAura_IsRefused_WhileTheAurasAreAtTheLimit_UnlessItIsDisabled()
    {
        var (editing, auras, _, _) = Open();
        var deleted = auras.CreateNew(auras.NewRecordJson(out _, out var deletedName), $"New aura {deletedName}")!;
        var versionBefore = editing.Workspace.TablesVersion;
        Assert.IsNull(editing.Workspace.Delete(auras, deleted.Id));
        Assert.AreNotEqual(versionBefore, editing.Workspace.TablesVersion, "A deletion moves the version the inspector's New... follows.");
        Assert.IsNull(editing.Workspace.RestoreRefusal(auras, isDisabled: false));

        while (auras.CountTowardCapacity < AuraCatalog.Capacity)
        {
            var json = auras.NewRecordJson(out _, out var name);
            Assert.IsNotNull(auras.CreateNew(json, $"New aura {name}"));
        }

        StringAssert.Contains(editing.Workspace.RestoreRefusal(auras, isDisabled: false), "at most 256");
        Assert.IsNull(editing.Workspace.RestoreRefusal(auras, isDisabled: true), "A disabled record doesn't count toward the limit.");
    }

    [TestMethod]
    public void NewOnAScrollsSpellRow_WithTheSpellFields_MakesASpell_AndTheScrollPassesItsChecks()
    {
        var (editing, _, actions, items) = Open();
        var scroll = Named(items, "Scroll of Healing");
        var activatorPath = ContentPath.Root.Key(ActivatableContent.ActivatorKey);
        var scrollSchema = editing.Workspace.Types.GetMember(typeof(IActionActivator), typeof(ScrollActivator)).Codec.Schema;

        var refusal = editing.Workspace.CreateReferenced(items, scroll.Id, GameContent.ActionsTable,
            id => record => record.SetField(activatorPath, scrollSchema, ActivatableContent.ScrollSpellKey, JsonValue.Create(ContentGuid.Format(id))),
            activatorPath.Key(ActivatableContent.ScrollSpellKey).Text, out var madeId, ActionsTab.NewSpellFields);

        Assert.IsNull(refusal);
        var made = actions.Documents.Single(document => document.Id == madeId);
        Assert.IsFalse(made.HasErrors);
        Assert.IsInstanceOfType<SpellActivator>(made.LastGood.Activator);
        Assert.IsFalse(scroll.HasErrors, string.Join(" | ", scroll.CheckProblems));
    }
}
