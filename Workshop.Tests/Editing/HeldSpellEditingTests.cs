using System.Text.Json.Nodes;
using Builders.Actions;
using Builders.Editing;
using Builders.Items;
using DungeonCrawlerWorld.Workshop;
using Engine.Content;
using Game.Bootstrap;
using Game.Content;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Inventory;
using Workshop.Editing;

namespace Workshop.Tests.Editing;

/// <summary>The spell a scroll or wand holds, in the Items tab: edited, made, chosen and noted alike for both, and what changing an activator to or from Wand leaves.</summary>
[TestClass]
public sealed class HeldSpellEditingTests
{
    private const string ScrollName = "Scroll of Healing";
    private const string WandName = "Wand of Fireball";

    private static readonly Lazy<GameSession> Session = new(() => ContentSession.Build(ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));

    private static readonly ContentPath ActivatorPath = ContentPath.Root.Key(ActivatableContent.ActivatorKey);
    private static readonly ContentPath SpellPath = ActivatorPath.Key(ActivatableContent.HeldSpellKey);

    private static (ContentWorkspace Workspace, ContentEditingTable<ActionDefinition> Actions, ContentEditingTable<ItemDefinition> Items) Open()
    {
        var session = Session.Value;
        var workspace = new ContentWorkspace(session);
        var actions = new ContentEditingTable<ActionDefinition>(workspace, GameContent.ActionsTable, ActionsTab.TabTitle, session.Catalogs.ActionCatalog.Definitions, action => action.Name, _ => null, action => workspace.Checks.ProblemsOf(action), ActivatableAppearance.Of, ActivatableAppearance.Fields, ActionsTab.PlaceholderJsonOf, newRecords: ActionsTab.NewRecords);
        var items = new ContentEditingTable<ItemDefinition>(workspace, GameContent.ItemsTable, ItemsTab.TabTitle, session.Catalogs.ItemCatalog.Definitions, item => item.Name, _ => null, item => workspace.Checks.ProblemsOf(item), ActivatableAppearance.Of, ActivatableAppearance.Fields, ItemsTab.PlaceholderJsonOf, newRecords: ItemsTab.NewRecords);
        actions.EvaluateAll();
        items.EvaluateAll();
        return (workspace, actions, items);
    }

    private static ContentRecordDocument<T> Named<T>(ContentEditingTable<T> table, string name)
        where T : ActivatableDefinition =>
        table.Documents.Single(document => document.Original.Name == name);

    private static ContentSchema ItemSchema => Session.Value.Catalogs.ContentTypes.GetValueCodec(typeof(ItemDefinition)).Schema;

    private static ContentSchema ActivatorSchemaOf(ContentRecordDocument<ItemDefinition> holder) =>
        Session.Value.Catalogs.ContentTypes.GetMember(typeof(IActionActivator), holder.Original.Activator!.GetType()).Codec.Schema;

    private static ContentSchema ActivatorSchemaNamed(string memberName)
    {
        Assert.IsTrue(Session.Value.Catalogs.ContentTypes.TryGetMember(typeof(IActionActivator), memberName, out var codec), memberName);
        return codec.Schema;
    }

    private static GameInspectorSource SourceOver(ContentWorkspace workspace) => new(workspace, new UIEngine.UI.ElementPoolService());

    private static Func<Guid, Action<EditableContentRecord>> PointSpellOf(ContentRecordDocument<ItemDefinition> holder)
    {
        var schema = ActivatorSchemaOf(holder);
        return id => record => record.SetField(ActivatorPath, schema, ActivatableContent.HeldSpellKey, JsonValue.Create(ContentGuid.Format(id)));
    }

    private static Func<Guid, string?> RefusalFor(ContentWorkspace workspace, ContentRecordDocument<ItemDefinition> holder)
    {
        var schema = ActivatorSchemaOf(holder);
        Assert.IsTrue(schema.TryGetField(ActivatableContent.HeldSpellKey, out var spellField));
        return id => SourceOver(workspace).ReferenceRefusal(new ContentInspectorPlace(holder.Record, ActivatorPath, schema, spellField), id);
    }

    private static Action<EditableContentRecord> ChangeActivator(string from, string to, JsonObject? start = null) =>
        record => record.ChangeType(ContentPath.Root, ItemSchema, ActivatableContent.ActivatorKey, to, ActivatorSchemaNamed(from), ActivatorSchemaNamed(to), start);

    [TestMethod]
    public void EditingASpell_ShowsOnTheWandOfIt_BeforeAnythingIsSaved_AndUndoPutsItBack()
    {
        var (workspace, actions, items) = Open();
        var wand = Named(items, WandName);
        var spell = actions.Documents.Single(document => document.Id == ((WandActivator)wand.LastGood.Activator!).SpellId);
        var areaBefore = wand.LastGood.Activator!.Targeting.AreaSize;
        var targetingSchema = Session.Value.Catalogs.ContentTypes.GetValueCodec(typeof(TargetingSpec)).Schema;

        actions.Apply(spell, new ContentInspectorEdit("Change Area", record => record.SetField(ActivatorPath.Key("tg"), targetingSchema, "a", JsonValue.Create(areaBefore + 2)), "ac.tg.a", ChangesShape: false));

        Assert.AreEqual(areaBefore + 2, wand.LastGood.Activator!.Targeting.AreaSize);
        Assert.IsFalse(wand.IsChanged, "The wand's own record is untouched: it names only its spell.");

        workspace.Undo();

        Assert.AreEqual(areaBefore, wand.LastGood.Activator!.Targeting.AreaSize);
    }

    [TestMethod]
    [DataRow(ScrollName)]
    [DataRow(WandName)]
    public void AHeldSpell_OffersNewStartingAsASpell_AndSelectOnTheActionsTab(string holderName)
    {
        var (workspace, _, items) = Open();
        var schema = ActivatorSchemaOf(Named(items, holderName));
        Assert.IsTrue(schema.TryGetField(ActivatableContent.HeldSpellKey, out var spellField));
        var source = SourceOver(workspace);

        Assert.IsNotNull(source.NewRecordOffer(schema, spellField)?.FieldsOf);
        StringAssert.Contains(source.SelectRecordOffer(schema, spellField)!.Value.Text, $"Opens the {ActionsTab.TabTitle} tab to choose a spell.");
    }

    [TestMethod]
    public void NewOnAWandsSpellRow_MakesASpell_AndTheWandPassesItsChecks()
    {
        var (workspace, actions, items) = Open();
        var wand = Named(items, WandName);

        var refusal = workspace.CreateReferenced(items, wand.Id, GameContent.ActionsTable, PointSpellOf(wand), SpellPath.Text, out var madeId, ActionsTab.NewSpellFields);

        Assert.IsNull(refusal);
        Assert.IsInstanceOfType<SpellActivator>(actions.Documents.Single(document => document.Id == madeId).LastGood.Activator);
        Assert.AreEqual(madeId, ((WandActivator)wand.LastGood.Activator!).SpellId);
        Assert.IsFalse(wand.HasErrors, string.Join(" | ", wand.CheckProblems));
    }

    [TestMethod]
    [DataRow(ScrollName)]
    [DataRow(WandName)]
    public void SelectingAnotherSpell_IsOneStep_AndWhatIsntASpell_IsRefused_ButReportedWhenWrittenAnyway(string holderName)
    {
        var (workspace, actions, items) = Open();
        var holder = Named(items, holderName);
        var before = holder.Record.Json;
        var magicMissile = Named(actions, "Magic Missile");
        var quickAttack = Named(actions, "Quick Attack");

        Assert.IsNull(workspace.SelectReferenced(items, holder.Id, actions, magicMissile.Id, PointSpellOf(holder)(magicMissile.Id), SpellPath.Text));

        Assert.AreSame(magicMissile.LastGood, ((ISpellHoldingActivator)holder.LastGood.Activator!).Spell);
        Assert.IsFalse(holder.HasErrors, string.Join(" | ", holder.CheckProblems));

        var afterSelect = holder.Record.Json;
        var refusal = workspace.SelectReferenced(items, holder.Id, actions, quickAttack.Id, PointSpellOf(holder)(quickAttack.Id), SpellPath.Text, RefusalFor(workspace, holder));

        StringAssert.Contains(refusal, "Quick Attack isn't a spell");
        Assert.AreEqual(afterSelect, holder.Record.Json);

        items.Apply(holder, new ContentInspectorEdit("Change Spell", PointSpellOf(holder)(quickAttack.Id), SpellPath.Text, ChangesShape: false));

        Assert.IsTrue(holder.CheckProblems.Any(problem => problem.Contains("isn't a spell", StringComparison.Ordinal)), string.Join(" | ", holder.CheckProblems));

        workspace.Undo();
        workspace.Undo();
        Assert.AreEqual(before, holder.Record.Json);
    }

    [TestMethod]
    [DataRow(ScrollName)]
    [DataRow(WandName)]
    public void AHeldSpell_OffersExactlyTheActionsItsChecksAccept(string holderName)
    {
        var (workspace, actions, items) = Open();
        var holder = Named(items, holderName);
        var refusalOf = RefusalFor(workspace, holder);
        var refused = 0;

        foreach (var action in actions.Documents)
        {
            items.Apply(holder, new ContentInspectorEdit("Change Spell", PointSpellOf(holder)(action.Id), SpellPath.Text, ChangesShape: false));
            Assert.AreEqual(holder.HasErrors, refusalOf(action.Id) is not null, $"{action.Original.Name}: {string.Join(" | ", holder.CheckProblems)}");
            refused += holder.HasErrors ? 1 : 0;
        }

        Assert.IsGreaterThan(0, refused);
        Assert.IsLessThan(actions.Documents.Count, refused);
    }

    [TestMethod]
    [DataRow(ScrollName)]
    [DataRow(WandName)]
    public void AnActionThatDoesntDecode_IsRefusedNothing_UntilItDoes(string holderName)
    {
        var (workspace, actions, items) = Open();
        var refusalOf = RefusalFor(workspace, Named(items, holderName));
        var action = Named(actions, "Quick Attack");
        Assert.IsNotNull(refusalOf(action.Id));

        var actionSchema = Session.Value.Catalogs.ContentTypes.GetValueCodec(typeof(ActionDefinition)).Schema;
        actions.Apply(action, new ContentInspectorEdit("Break Activator", record => record.SetField(ContentPath.Root, actionSchema, ActivatableContent.ActivatorKey, JsonValue.Create(5)), ActivatableContent.ActivatorKey, ChangesShape: true));
        Assert.IsNotNull(action.DecodeFailure);
        Assert.IsNull(refusalOf(action.Id));

        workspace.Undo();
        Assert.IsNotNull(refusalOf(action.Id));
    }

    [TestMethod]
    [DataRow(ScrollName)]
    [DataRow(WandName)]
    public void MakingAHeldSpellAToggle_RefusesItAtOnce_AndTheHolderSaysWhy(string holderName)
    {
        var (workspace, actions, items) = Open();
        var holder = Named(items, holderName);
        var spell = actions.Documents.Single(document => document.Id == ((ISpellHoldingActivator)holder.LastGood.Activator!).Spell.Id);
        var refusalOf = RefusalFor(workspace, holder);
        Assert.IsNull(refusalOf(spell.Id));

        var toggle = actions.Documents.First(document => document.Original.Toggle is not null).Record.Find(ContentPath.Root.Key(ActivatableContent.ToggleKey))!;
        var actionSchema = Session.Value.Catalogs.ContentTypes.GetValueCodec(typeof(ActionDefinition)).Schema;
        actions.Apply(spell, new ContentInspectorEdit("Add Toggle", record => record.SetField(ContentPath.Root, actionSchema, ActivatableContent.ToggleKey, toggle.DeepClone()), ActivatableContent.ToggleKey, ChangesShape: true));

        StringAssert.Contains(refusalOf(spell.Id), "is a toggle");
        Assert.IsTrue(holder.CheckProblems.Any(problem => problem.Contains("is a toggle", StringComparison.Ordinal)), string.Join(" | ", holder.CheckProblems));
    }

    [TestMethod]
    public void TheNoteUnderAWandsSpell_GivesItsShapeAndWaivedCost_AndSaysTheTimingIsTheWands()
    {
        var (workspace, actions, items) = Open();
        var wand = Named(items, WandName);
        var schema = ActivatorSchemaOf(wand);
        Assert.IsTrue(schema.TryGetField(ActivatableContent.HeldSpellKey, out var spellField));
        var spell = actions.Documents.Single(document => document.Id == ((WandActivator)wand.LastGood.Activator!).SpellId).LastGood;

        var note = SourceOver(workspace).NoteFor(schema, spellField, wand.Record)!;

        StringAssert.StartsWith(note, $"Casts {spell.Name}: {spell.Activator.Targeting.Shape}, without its {ActivationCosts.Declared(spell).Mana:0.##} mana.");
        StringAssert.Contains(note, "The timing is the wand's own, and Intelligence doesn't scale it");
        Assert.DoesNotContain(spell.Activator.Timing.Category.ToString(), note, "The spell's timing isn't the wand's.");
    }

    [TestMethod]
    public void MakingAPotionAWand_KeepsItsTiming_WantsASpell_ThenNoEffectsOfItsOwn()
    {
        var (_, actions, items) = Open();
        var item = Named(items, "Health Potion");
        var magicMissile = Named(actions, "Magic Missile");

        items.Apply(item, new ContentInspectorEdit("Make Activator Wand", ChangeActivator("Potion", "Wand"), null, ChangesShape: true));

        var activator = (JsonObject)item.Record.Find(ActivatorPath)!;
        Assert.IsTrue(activator.ContainsKey("tm"));
        Assert.IsFalse(activator.ContainsKey("tg"), "A wand's targeting is its spell's.");
        Assert.Contains(SpellPath.Text, item.NotFilledInYet);

        items.Apply(item, new ContentInspectorEdit("Change Spell", record => record.SetField(ActivatorPath, ActivatorSchemaNamed("Wand"), ActivatableContent.HeldSpellKey, JsonValue.Create(ContentGuid.Format(magicMissile.Id))), SpellPath.Text, ChangesShape: false));

        StringAssert.Contains(item.DecodeFailure, "A wand's effects are its spell's");

        items.Apply(item, new ContentInspectorEdit("Remove Effects", record => record.RemoveField(ContentPath.Root, ActivatableContent.EffectsKey), ActivatableContent.EffectsKey, ChangesShape: true));

        Assert.IsFalse(item.HasErrors, item.DecodeFailure + string.Join(" | ", item.CheckProblems));
        Assert.AreSame(magicMissile.LastGood.Effects, item.LastGood.Effects);
    }

    [TestMethod]
    [DataRow("Consumable")]
    [DataRow("Potion")]
    [DataRow("Scroll")]
    [DataRow("ToggleItem")]
    public void ChangingAWandsActivator_LeavesNothingWrong_ButWhatIsStillToFillIn(string memberName)
    {
        var (workspace, _, items) = Open();
        var wand = Named(items, WandName);
        Assert.IsTrue(ItemSchema.TryGetField(ActivatableContent.ActivatorKey, out var activatorField));

        items.Apply(wand, new ContentInspectorEdit($"Make Activator {memberName}", ChangeActivator("Wand", memberName, SourceOver(workspace).MemberStart(ItemSchema, activatorField, memberName)), null, ChangesShape: true));

        Assert.IsFalse(wand.FieldProblems.Any(problem => !problem.IsWarning), string.Join(" | ", wand.FieldProblems.Select(problem => problem.Message)));
        Assert.IsTrue(wand.DecodeFailure is null || wand.HasValuesNotFilledInYet, wand.DecodeFailure);
    }
}
