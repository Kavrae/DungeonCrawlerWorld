using System.Text.Json;
using Engine.Content;
using Game.Content;
using Game.Modules.Inventory;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI;
using UIEngine.UI.Fields;
using UIEngine.UI.Trees;
using Workshop.Editing;
using static Cadence.Tests.WorkshopTests.Editing.ContentInspectorTestKit;
using static Cadence.Tests.WorkshopTests.Editing.EditingTestSchema;

namespace Workshop.Tests.Editing;

/// <summary>The content inspector over the game's own records and rules.</summary>
[TestClass]
[DoNotParallelize]
public sealed class GameContentInspectorTests
{
    private static readonly Lazy<Game.Bootstrap.GameSession> ItemSession = new(() => DungeonCrawlerWorld.Workshop.ContentSession.Build(DungeonCrawlerWorld.Workshop.ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));

    private sealed class OffersNewAuras(string? refusal) : IContentInspectorSource
    {
        public IReadOnlyList<ContentReferenceChoice> ReferenceChoices(string tableName) => [];

        public IReadOnlyList<string>? TextChoices(ContentSchema schema, ContentField field) => null;

        public string? NoteFor(ContentSchema schema, ContentField field, EditableContentRecord record) => null;

        public ContentInspectorDecoration? DecorationFor(ContentSchema schema) => null;

        public string? Refusal { get; set; } = refusal;

        public int NewRecordOffersVersion { get; set; }

        public ContentInspectorNewOffer? NewRecordOffer(ContentSchema schema, ContentField field) => field.ReferencedTable == GameContent.AurasTable ? new ContentInspectorNewOffer("Make a new aura", Refusal) : null;
    }

    private static (Harness Harness, EditableContentRecord Record, List<ContentInspectorNewReference> Requests) ShowTorch(string? refusal) =>
        ShowTorch(new OffersNewAuras(refusal));

    private static (Harness Harness, EditableContentRecord Record, List<ContentInspectorNewReference> Requests) ShowTorch(OffersNewAuras source)
    {
        var types = ItemSession.Value.Catalogs.ContentTypes;
        var torch = File.ReadAllLines(TestMaster.PathOf(GameContent.ActionsFileName)).Single(line => line.Contains("\"n\":\"Torch\"", StringComparison.Ordinal));
        var harness = new Harness(types, source);
        var record = new EditableContentRecord(GameContent.ActionsTable, typeof(Game.Modules.Actions.ActionDefinition), torch);
        var requests = new List<ContentInspectorNewReference>();
        harness.Inspector.NewReferenceRequested += requests.Add;
        harness.Inspector.Show(record, []);
        return (harness, record, requests);
    }

    private sealed class OffersSelectOfSprites : IContentInspectorSource
    {
        public IReadOnlyList<ContentReferenceChoice> ReferenceChoices(string tableName) => [];

        public IReadOnlyList<string>? TextChoices(ContentSchema schema, ContentField field) => null;

        public string? NoteFor(ContentSchema schema, ContentField field, EditableContentRecord record) => null;

        public ContentInspectorDecoration? DecorationFor(ContentSchema schema) => null;

        public ContentInspectorNewOffer? NewRecordOffer(ContentSchema schema, ContentField field) => field.ReferencedTable == GameContent.SpritesTable ? new ContentInspectorNewOffer("Make a new sprite", null) : null;

        public Engine.Text.FormattedText? SelectRecordOffer(ContentSchema schema, ContentField field) => field.ReferencedTable == GameContent.SpritesTable ? "Choose it on the Sprites tab" : null;
    }

    private const string TagsKey = "t";

    private static string AuraWith(string fields) => $"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Glow\"{fields}}}";

    /// <summary>An aura holding fields, in the inspector as the Workshop shows one, less its previews.</summary>
    private static (Harness Harness, EditableContentRecord Record) ShowAura(string fields)
    {
        var session = ItemSession.Value;
        var source = new WithoutPreviews(new Builders.Editing.GameInspectorSource(new Builders.Editing.ContentWorkspace(session), new ElementPoolService()));
        return ShowEdited(AuraWith(fields), source, session.Catalogs.ContentTypes, GameContent.AurasTable, typeof(Game.Modules.Auras.AuraDefinition));
    }

    private static TreeChoiceField TagField(Harness harness, string label) => (TreeChoiceField)harness.Row(label).Editor;

    private static string[] TagsOf(EditableContentRecord record) => [.. record.Root[TagsKey]!.AsArray().Select(static tag => tag!.GetValue<string>())];

    /// <summary>Clicks tagName's row in the tree of the field labelled label, opening it first when it is closed.</summary>
    private static void ClickTag(Harness harness, string label, string tagName)
    {
        var field = TagField(harness, label);
        if (!field.IsListOpen)
        {
            harness.Click(field.Rectangle.Center);
        }

        var nodes = harness.Row(label).Description.ChoiceTree!;
        var row = field.Popup!.Tree.RowOf(Enumerable.Range(0, nodes.Count).Single(index => nodes[index].FullName.Text == tagName));
        row.BringIntoView();
        harness.Frame();
        harness.Click(row.Rectangle.Center);
    }

    private static TreeChoiceNode? NodeOf(Harness harness, string label, string tagName) =>
        harness.Row(label).Description.ChoiceTree!.SingleOrDefault(node => node.FullName.Text == tagName);

    private static (Harness Harness, EditableContentRecord Record) ShowTiming(string timing)
    {
        var session = ItemSession.Value;
        var source = new WithoutPreviews(new Builders.Editing.GameInspectorSource(new Builders.Editing.ContentWorkspace(session), new ElementPoolService()));
        var json = $"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Wand\",\"g\":\"?\",\"ac\":{{\"$\":\"Wand\",\"tm\":{timing}}}}}";
        return ShowEdited(json, source, session.Catalogs.ContentTypes, GameContent.ItemsTable, typeof(Game.Modules.Inventory.ItemDefinition));
    }

    private static bool Shows(Harness harness, string label) => harness.FieldRows.Any(row => row.Description.Label == label);

    private static readonly string[] ProjectileLabels = ["Projectile path end", "Projectile hit count", "Path walls"];

    private static (Harness Harness, EditableContentRecord Record) ShowGameRecord(string tableName, Type recordType, string fields)
    {
        var session = ItemSession.Value;
        var source = new WithoutPreviews(new Builders.Editing.GameInspectorSource(new Builders.Editing.ContentWorkspace(session), new ElementPoolService()));
        return ShowEdited($"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Test\",\"g\":\"?\",{fields}}}", source, session.Catalogs.ContentTypes, tableName, recordType);
    }

    private static void ClickRemove(Harness harness, string label)
    {
        var remove = Assert.ContainsSingle(harness.Row(label).ActionButtons);
        remove.BringIntoView();
        harness.Frame();
        harness.Click(remove.Rectangle.Center);
        harness.Frame();
    }

    private static bool ShowsHeader(Harness harness, string label) => harness.Headers.Any(header => header.Title == label);

    [TestMethod]
    public void TheHealthPotionsOnlyEffectEntry_Deleted_LeavesADimmedRowInItsPlace()
    {
        var types = ItemSession.Value.Catalogs.ContentTypes;
        var potion = File.ReadAllLines(TestMaster.PathOf(GameContent.ItemsFileName)).Single(line => line.Contains("\"n\":\"Health Potion\"", StringComparison.Ordinal));
        var harness = new Harness(types);
        var record = new EditableContentRecord(GameContent.ItemsTable, typeof(ItemDefinition), potion);
        harness.Inspector.ComparisonOf = shown => new ContentComparison("Master", ContentRecordDiff.Compare(potion, shown.Json, typeof(ItemDefinition), types));
        harness.Inspector.EditRequested += edit =>
        {
            edit.Apply(record);
            harness.Inspector.RequestRebuild([]);
        };
        harness.Inspector.Show(record, []);
        var directHeal = harness.Headers.Single(header => header.Title == "[0] DirectHeal");

        harness.Click(directHeal.Buttons[2].Rectangle.Center);

        Assert.AreEqual("Remove Entries[0]", harness.Edits[^1].Description, record.Json);
        var titles = string.Join(" | ", harness.Host.ChildElements.Select(child => child switch { FieldSectionHeader header => header.DrawnTitle, FieldRow row => row.Description.Label, _ => child.GetType().Name }));
        Assert.IsTrue(harness.FieldRows.Any(row => row.Description.Label == "[0] DirectHeal (removed)"), titles);
    }

    [TestMethod]
    public void AnAurasLightExtension_IsShownOnlyWhileItEmitsLight_AndEmittingLightBuildsTheRowsAgain()
    {
        const string LightExtensionLabel = "Light extension";
        var session = ItemSession.Value;
        var harness = new Harness(session.Catalogs.ContentTypes, new Builders.Editing.GameInspectorSource(new Builders.Editing.ContentWorkspace(session), new ElementPoolService()));
        var record = new EditableContentRecord(GameContent.AurasTable, typeof(Game.Modules.Auras.AuraDefinition), $"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Glow\"}}");
        harness.Inspector.EditRequested += edit =>
        {
            edit.Apply(record);
            if (edit.ChangesShape)
            {
                harness.Inspector.RequestRebuild([]);
            }
            else
            {
                harness.Inspector.Refresh([]);
            }
        };
        harness.Inspector.Show(record, []);
        harness.Frame();
        Assert.IsFalse(harness.FieldRows.Any(row => row.Description.Label == LightExtensionLabel));

        harness.Click(harness.Row("Emits light").Editor.Rectangle.Center);
        harness.Frame();
        Assert.IsTrue(harness.FieldRows.Any(row => row.Description.Label == LightExtensionLabel), string.Join(" | ", harness.FieldRows.Select(row => row.Description.Label.Text)));

        harness.Click(harness.Row("Emits light").Editor.Rectangle.Center);
        harness.Frame();
        Assert.IsFalse(harness.FieldRows.Any(row => row.Description.Label == LightExtensionLabel));
    }

    [TestMethod]
    public void ASpriteRow_OffersNewThenSelect_AndSelectAsksForTheSpriteTable_FromTheSpriteItNames()
    {
        var types = ItemSession.Value.Catalogs.ContentTypes;
        var torch = File.ReadAllLines(TestMaster.PathOf(GameContent.ActionsFileName)).Single(line => line.Contains("\"n\":\"Torch\"", StringComparison.Ordinal));
        var harness = new Harness(types, new OffersSelectOfSprites());
        var named = Guid.NewGuid();
        var record = new EditableContentRecord(GameContent.ActionsTable, typeof(Game.Modules.Actions.ActionDefinition), torch);
        record.SetField(ContentPath.Root, types.GetValueCodec(typeof(Game.Modules.Actions.ActionDefinition)).Schema, "sp", System.Text.Json.Nodes.JsonValue.Create(ContentGuid.Format(named)));
        var requests = new List<ContentInspectorSelectReference>();
        harness.Inspector.SelectReferenceRequested += requests.Add;
        harness.Inspector.Show(record, []);
        var spriteRow = harness.Row("Sprite");

        CollectionAssert.AreEqual(new[] { ContentInspector.NewReferenceLabel, ContentInspector.SelectReferenceLabel }, spriteRow.ActionButtons.Select(static button => button.Text).ToArray());
        Assert.IsLessThan(spriteRow.ActionButtons[1].Rectangle.Left, spriteRow.ActionButtons[0].Rectangle.Right, "New... comes first, Select... after it.");
        Assert.IsLessThan(spriteRow.RevertButton.Rectangle.Left, spriteRow.ActionButtons[1].Rectangle.Right, "Both sit before the revert button's place.");

        harness.Click(spriteRow.ActionButtons[1].Rectangle.Center);

        var request = Assert.ContainsSingle(requests);
        Assert.AreEqual(GameContent.SpritesTable, request.TableName);
        Assert.AreEqual(named, request.Current);
        Assert.AreEqual("sp", request.FieldPath);
        var chosen = Guid.NewGuid();
        request.PointAt(chosen)(record);
        StringAssert.Contains(record.Json, $"\"sp\":\"{ContentGuid.Format(chosen)}\"");
    }

    [TestMethod]
    public void TheTorchGrantsAuraRow_OffersNew_WhichAsksForAnAura_AndPointsTheGrantAtIt()
    {
        var (harness, record, requests) = ShowTorch(refusal: null);
        var auraRow = harness.Row("Aura");
        var newButton = auraRow.ActionButtons.SingleOrDefault();
        Assert.IsNotNull(newButton);
        Assert.AreEqual(ContentInspector.NewReferenceLabel, newButton.Text);
        Assert.IsTrue(newButton.Enabled);
        Assert.IsLessThan(auraRow.RevertButton.Rectangle.Left, newButton.Rectangle.Right, "New... sits before the revert button's place.");
        Assert.IsLessThanOrEqualTo(newButton.Rectangle.Left, auraRow.Editor.Rectangle.Right, "The picker ends before New....");
        Assert.IsTrue(harness.FieldRows.Where(row => row != auraRow).All(row => row.ActionButtons.Count == 0), "Only a reference to a table that makes records offers New....");

        harness.Click(newButton.Rectangle.Center);

        var request = Assert.ContainsSingle(requests);
        Assert.AreEqual(GameContent.AurasTable, request.TableName);
        Assert.AreEqual("fx[0].e[0].au", request.FieldPath);
        Assert.IsEmpty(harness.Edits);
        var made = Guid.NewGuid();
        request.PointAt(made)(record);
        StringAssert.Contains(record.Json, $"\"au\":\"{ContentGuid.Format(made)}\"");
    }

    [TestMethod]
    public void NewRefused_IsADisabledButton_SayingWhy_AndAPressOnItAsksForNothing()
    {
        var (harness, _, requests) = ShowTorch(refusal: "The game holds at most 256 auras");
        var newButton = harness.Row("Aura").ActionButtons[0];

        Assert.IsFalse(newButton.Enabled);
        Assert.AreEqual("The game holds at most 256 auras", newButton.TooltipText?.Text);

        harness.Click(newButton.Rectangle.Center);

        Assert.IsEmpty(requests);
    }

    [TestMethod]
    public void NewRefused_ThenAllowedOnceTheSourcesVersionMoves_IsEnabledWithItsTooltip_WithoutTheRowsRebuilt()
    {
        var source = new OffersNewAuras("The game holds at most 256 auras");
        var (harness, _, _) = ShowTorch(source);
        var auraRow = harness.Row("Aura");
        var newButton = auraRow.ActionButtons[0];

        source.Refusal = null;
        harness.Inspector.Update();

        Assert.IsFalse(newButton.Enabled, "Nothing is asked again until the version moves.");

        source.NewRecordOffersVersion++;
        harness.Inspector.Update();

        Assert.AreSame(auraRow, harness.Row("Aura"));
        Assert.IsTrue(newButton.Enabled);
        Assert.AreEqual("Make a new aura", newButton.TooltipText?.Text);

        source.Refusal = "The game holds at most 256 auras";
        source.NewRecordOffersVersion++;
        harness.Inspector.Update();

        Assert.IsFalse(newButton.Enabled);
        Assert.AreEqual("The game holds at most 256 auras", newButton.TooltipText?.Text);
    }

    [TestMethod]
    public void TheHealthPotionGivenASecondEntry_ThenLosingItsFirst_ShowsTheFirstDimmed_AndTheSecondAdded()
    {
        var types = ItemSession.Value.Catalogs.ContentTypes;
        var potion = File.ReadAllLines(TestMaster.PathOf(GameContent.ItemsFileName)).Single(line => line.Contains("\"n\":\"Health Potion\"", StringComparison.Ordinal));
        var harness = new Harness(types);
        var record = new EditableContentRecord(GameContent.ItemsTable, typeof(ItemDefinition), potion);
        harness.Inspector.ComparisonOf = shown => new ContentComparison("Master", ContentRecordDiff.Compare(potion, shown.Json, typeof(ItemDefinition), types));
        harness.Inspector.EditRequested += edit =>
        {
            edit.Apply(record);
            harness.Inspector.RequestRebuild([]);
        };
        harness.Inspector.Show(record, []);

        harness.Click(harness.Headers.Single(header => header.Title == "Entries (1)").Buttons[0].Rectangle.Center);
        var added = harness.Headers.Single(header => header.Title.StartsWith("[1] ", StringComparison.Ordinal));
        Assert.AreNotEqual("[1] DirectHeal", added.Title);
        harness.Host.ScrollTo(Vector2.Zero);
        harness.Click(harness.Headers.Single(header => header.Title == "[0] DirectHeal").Buttons[2].Rectangle.Center);

        var removed = harness.Row("[0] DirectHeal (removed)");
        Assert.IsTrue(removed.IsChangeMarked);
        var remaining = harness.Headers.Single(header => header.Title.StartsWith("[0] ", StringComparison.Ordinal));
        StringAssert.Contains(remaining.TooltipText?.Text, "Added: Master doesn't have it");
        var order = harness.Host.ChildElements.ToList();
        Assert.IsLessThan(order.IndexOf(remaining), order.IndexOf(removed));
    }

    [TestMethod]
    [DataRow(false, 1)]
    [DataRow(true, 2)]
    public void AnItemsAppearancePreview_ShowsItsMapSpriteBesideItsIcon_OnlyWhenItHasOne(bool hasMapSprite, int expectedIcons)
    {
        var session = ItemSession.Value;
        var harness = new Harness(session.Catalogs.ContentTypes, new Builders.Editing.GameInspectorSource(new Builders.Editing.ContentWorkspace(session), new ElementPoolService()));
        var source = new Builders.Editing.GameInspectorSource(new Builders.Editing.ContentWorkspace(session), harness.Pool);
        var item = session.Catalogs.ItemCatalog.Get(Game.Modules.Inventory.BuiltInItemIds.HealthPotion) with { MapSpriteId = hasMapSprite ? Game.Content.BuiltInSpriteIds.Chest : null };
        using var json = JsonDocument.Parse(ContentTable.WriteLine(item, session.Catalogs.ContentTypes));
        var host = harness.Pool.CreateElement<Window>(null, new ElementOptions { Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Floating }, Layout = new ElementLayoutOptions { Size = new Vector2(200f, 40f), DisplayMode = ElementDisplayMode.Fixed } });

        source.DecorationFor(session.Catalogs.ContentTypes.GetValueCodec(typeof(Game.Modules.Inventory.ItemDefinition)).Schema)!.Fill(host, json.RootElement, 200f);

        var icons = host.ChildElements.OfType<IconElement>().ToList();
        Assert.HasCount(expectedIcons, icons);
        Assert.HasCount(expectedIcons, icons.Select(icon => icon.RelativePosition.X).Distinct().ToList());
    }

    [TestMethod]
    public void UntickingARefusedTag_KeepsTheTreeOpen_AndTheTagOnlyGroupsOnceClosed()
    {
        var (harness, record) = ShowAura(",\"t\":[\"Damage\"]");
        Assert.IsTrue(NodeOf(harness, "Tags", "Damage")!.IsChoice);

        ClickTag(harness, "Tags", "Damage");

        Assert.IsEmpty(TagsOf(record));
        Assert.IsTrue(TagField(harness, "Tags").IsListOpen);
        Assert.IsTrue(NodeOf(harness, "Tags", "Damage")!.IsChoice);

        harness.Press(Keys.Escape);
        harness.Frame();

        Assert.IsFalse(NodeOf(harness, "Tags", "Damage")!.IsChoice);
        Assert.IsTrue(TagField(harness, "Tags").IsFocused);
    }

    [TestMethod]
    public void ATagNoRecordCanHold_HasNoRow()
    {
        var (harness, _) = ShowAura(string.Empty);

        Assert.IsNull(NodeOf(harness, "Tags", Game.Tags.GameTags.ItemJunk.Name));
        Assert.IsNotNull(NodeOf(harness, "Tags", Game.Tags.GameTags.ItemWand.Name));
    }

    [TestMethod]
    public void EachTick_IsOneEdit_AndAParentReplacesWhatIsUnderIt()
    {
        var (harness, record) = ShowAura(",\"t\":[\"Delivery.Melee.Unarmed\",\"Delivery.Ranged\"]");

        ClickTag(harness, "Tags", "Magic");
        CollectionAssert.AreEqual(new[] { "Delivery.Melee.Unarmed", "Delivery.Ranged", "Magic" }, TagsOf(record));
        ClickTag(harness, "Tags", "Delivery");
        CollectionAssert.AreEqual(new[] { "Delivery", "Magic" }, TagsOf(record));

        Assert.HasCount(2, harness.Edits);
        Assert.IsTrue(harness.Edits.All(static edit => !edit.ChangesShape));
    }

    [TestMethod]
    public void Undo_TakesBackOneTick()
    {
        var session = ItemSession.Value;
        var workspace = new Builders.Editing.ContentWorkspace(session);
        var auras = new ContentEditingTable<Game.Modules.Auras.AuraDefinition>(workspace, GameContent.AurasTable, "Auras", session.Content.Auras, static aura => aura.Name, static _ => null, static _ => []);
        var aura = auras.CreateNew(AuraWith(string.Empty), "New aura")!;
        var harness = new Harness(session.Catalogs.ContentTypes, new WithoutPreviews(new Builders.Editing.GameInspectorSource(workspace, new ElementPoolService())));
        harness.Inspector.EditRequested += edit =>
        {
            auras.Apply(aura, edit);
            harness.Inspector.Refresh([]);
        };
        harness.Inspector.Show(aura.Record, []);
        harness.Frame();
        ClickTag(harness, "Tags", "Magic");
        ClickTag(harness, "Tags", "Spell");
        CollectionAssert.AreEqual(new[] { "Magic", "Spell" }, TagsOf(aura.Record));

        workspace.Undo();

        CollectionAssert.AreEqual(new[] { "Magic" }, TagsOf(aura.Record));
    }

    [TestMethod]
    public void ATagTheFieldDoesNotAccept_StaysShown_ThroughAChangeToTheRest_UntilUnticked()
    {
        var (harness, record) = ShowAura(",\"t\":[\"Missing.Mod\"]");

        ClickTag(harness, "Tags", "Magic");
        CollectionAssert.AreEqual(new[] { "Magic", "Missing.Mod" }, TagsOf(record));

        ClickTag(harness, "Tags", "Missing.Mod");
        CollectionAssert.AreEqual(new[] { "Magic" }, TagsOf(record));

        harness.Press(Keys.Escape);
        harness.Frame();
        Assert.IsNull(NodeOf(harness, "Tags", "Missing"));
    }

    [TestMethod]
    [DataRow("StatModifierGrant", "Condition tag", "Magic", DisplayName = "A condition tag")]
    [DataRow("DirectDamage", "Damage type", "Damage.Fire", DisplayName = "A damage type")]
    public void AFieldOfOneTag_TakesTheOneChosen_AndCloses(string entryType, string label, string tagName)
    {
        var portion = entryType == "DirectDamage" ? ",\"p\":[{\"mn\":3}]" : string.Empty;
        var (harness, record) = ShowAura($",\"fx\":[{{\"e\":[{{\"$\":\"{entryType}\"{portion}}}]}}]");

        ClickTag(harness, label, tagName);
        harness.Frame();

        Assert.IsFalse(TagField(harness, label).IsListOpen);
        Assert.HasCount(1, harness.Edits);
        StringAssert.Contains(record.Json, $"\"{tagName}\"");
        Assert.IsFalse(NodeOf(harness, label, "Damage")!.IsChoice);
    }

    [TestMethod]
    public void AFieldOfOneTag_HoldingOneItDoesNotAccept_ShowsIt()
    {
        var (harness, _) = ShowAura(",\"fx\":[{\"e\":[{\"$\":\"StatModifierGrant\",\"ct\":\"Missing.Mod\"}]}]");

        Assert.AreEqual("Missing.Mod", TagField(harness, "Condition tag").ChildElements.OfType<Label>().Single().Text);
    }

    [TestMethod]
    public void ChoosingAPath_ChangesWhatTheFieldsThatFollowItOffer_AndLeavesTheirValues()
    {
        var session = ItemSession.Value;
        var source = new WithoutPreviews(new Builders.Editing.GameInspectorSource(new Builders.Editing.ContentWorkspace(session), new ElementPoolService()));
        var json = $"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Bolt\",\"g\":\"?\",\"ac\":{{\"$\":\"Direct\",\"tg\":{{\"sh\":\"SingleTarget\",\"r\":5,\"an\":\"Caster\"}},\"tm\":{{}}}}}}";
        var (harness, record) = ShowEdited(json, source, session.Catalogs.ContentTypes, GameContent.ActionsTable, typeof(Game.Modules.Actions.ActionDefinition));

        CollectionAssert.AreEqual(new[] { "Direct", "Spell" }, ChoicesOf(harness, "Activator"));
        CollectionAssert.AreEqual(new[] { "Caster", "PathEnd" }, ChoicesOf(harness, "Anchor"), "The refused anchor it holds stays listed.");
        Assert.IsFalse(Shows(harness, "Path walls"), "Nothing travels, so nothing reaches a wall.");

        harness.Row("Path").Editor.BringIntoView();
        harness.Frame();
        Choose(harness, "Path", "Projectile");
        harness.Frame();

        Assert.HasCount(3, ChoicesOf(harness, "Path walls"));
        Assert.AreEqual("Caster", record.Root["ac"]!["tg"]!["an"]!.GetValue<string>());
    }

    [TestMethod]
    [DataRow("Scroll")]
    [DataRow("Wand")]
    public void AHeldSpell_ListsOnlyWhatItCanCast_AndTheOneItHolds_AndSelectCarriesTheRefusal(string activatorName)
    {
        var session = ItemSession.Value;
        var workspace = new Builders.Editing.ContentWorkspace(session);
        _ = new ContentEditingTable<Game.Modules.Actions.ActionDefinition>(workspace, GameContent.ActionsTable, "Actions", session.Catalogs.ActionCatalog.Definitions, static action => action.Name, static _ => null, action => workspace.Checks.ProblemsOf(action), Builders.Editing.ActivatableAppearance.Of, Builders.Editing.ActivatableAppearance.Fields, Builders.Actions.ActionsTab.PlaceholderJsonOf, newRecords: Builders.Actions.ActionsTab.NewRecords);
        var source = new WithoutPreviews(new Builders.Editing.GameInspectorSource(workspace, new ElementPoolService()));
        var actions = session.Catalogs.ActionCatalog.Definitions;
        var refused = actions.Where(static action => action.Activator is not Game.Modules.Actions.Activators.SpellActivator || action.Toggle is not null).ToList();
        var held = refused[0];
        var castable = actions.Except(refused).Select(static action => action.Name).ToList();
        var json = $"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Holder\",\"g\":\"?\",\"ac\":{{\"$\":\"{activatorName}\",\"{Game.Modules.Actions.ActivatableContent.HeldSpellKey}\":\"{ContentGuid.Format(held.Id)}\"}}}}";
        var (harness, _) = ShowEdited(json, source, session.Catalogs.ContentTypes, GameContent.ItemsTable, typeof(Game.Modules.Inventory.ItemDefinition));
        var requests = new List<ContentInspectorSelectReference>();
        harness.Inspector.SelectReferenceRequested += requests.Add;

        CollectionAssert.AreEquivalent(castable.Append(held.Name).ToList(), ChoicesOf(harness, "Spell"));

        var select = harness.Row("Spell").ActionButtons[^1];
        select.BringIntoView();
        harness.Frame();
        harness.Click(select.Rectangle.Center);

        Assert.HasCount(1, requests);
        StringAssert.Contains(requests[0].RefusalOf(held.Id), held.Name);
        Assert.IsNull(requests[0].RefusalOf(actions.First(action => action.Name == castable[0]).Id));
    }

    [TestMethod]
    public void AFieldReadOnlyBesideAChoice_IsShownWithIt_AndHiddenWithout()
    {
        var (harness, record) = ShowTiming("{\"c\":\"FreeCast\"}");
        Assert.IsFalse(Shows(harness, "Cooldown in frames"));

        Choose(harness, "Cooldown", "NumberOfFrames");
        harness.Frame();
        Assert.IsTrue(Shows(harness, "Cooldown in frames"));
        Assert.IsNull(record.Find(ContentPath.Root.Key("ac").Key("tm").Key("cd")), "The number is left for the user to fill in.");

        Choose(harness, "Cooldown", "CostsMovement");
        harness.Frame();
        Assert.IsFalse(Shows(harness, "Cooldown in frames"));
    }

    [TestMethod]
    public void AValueNothingReadsAnyMore_KeepsItsRow_UntilItsRemoveTakesItOut()
    {
        var (harness, record) = ShowTiming("{\"ck\":\"NumberOfFrames\",\"cd\":60}");
        Assert.IsEmpty(harness.Row("Cooldown in frames").ActionButtons);

        Choose(harness, "Cooldown", "None");
        harness.Frame();
        Assert.AreEqual(60, record.Root["ac"]!["tm"]!["cd"]!.GetValue<int>());

        var remove = Assert.ContainsSingle(harness.Row("Cooldown in frames").ActionButtons);
        remove.BringIntoView();
        harness.Frame();
        harness.Click(remove.Rectangle.Center);
        harness.Frame();

        Assert.IsFalse(Shows(harness, "Cooldown in frames"));
        Assert.IsFalse(record.Root["ac"]!["tm"]!.AsObject().ContainsKey("cd"));
    }

    [TestMethod]
    [DataRow("{\"ck\":\"NumberOfFrames\"}", true)]
    [DataRow("{\"cd\":60}", false)]
    public void AFieldItsChoiceAsksFor_IsMissing_AndOneItLeavesUnread_IsWrong_EachAtTheField(string timing, bool isMissing)
    {
        var types = ItemSession.Value.Catalogs.ContentTypes;
        var record = new EditableContentRecord(GameContent.ItemsTable, typeof(Game.Modules.Inventory.ItemDefinition), $"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Wand\",\"g\":\"?\",\"ac\":{{\"$\":\"ToggleItem\",\"tm\":{timing}}}}}");

        var problem = Assert.ContainsSingle(ContentSchemaValidation.Validate(record, types, new Builders.Editing.ContentWorkspace(ItemSession.Value)));

        Assert.AreEqual("ac.tm.cd", problem.Path.Text);
        Assert.AreEqual(isMissing, problem.IsMissing);
    }

    [TestMethod]
    public void ASelfActionsTargeting_ShowsNoRangeOrPathFields_UntilItsPathIsAProjectile_AndAHitCountLeftBehindStaysUntilRemoved()
    {
        var (harness, record) = ShowGameRecord(GameContent.ActionsTable, typeof(Game.Modules.Actions.ActionDefinition), "\"ac\":{\"$\":\"Direct\",\"tg\":{\"sh\":\"Self\",\"an\":\"Caster\"},\"tm\":{}}");
        foreach (var label in (string[])["Maximum range", "Minimum range", "Area size", "Wall bounce count", .. ProjectileLabels])
        {
            Assert.IsFalse(Shows(harness, label), label);
        }

        var labels = harness.FieldRows.Select(static row => row.Description.Label.Text).ToList();
        Assert.IsLessThan(labels.IndexOf("Shape"), labels.IndexOf("Path"));
        Assert.IsLessThan(labels.IndexOf("Anchor"), labels.IndexOf("Shape"));

        var schema = ItemSession.Value.Catalogs.ContentTypes.GetValueCodec(typeof(Game.Modules.Actions.TargetingSpec)).Schema;
        var targeting = ContentPath.Root.Key("ac").Key("tg");
        SetAndRefresh("Projectile");
        foreach (var label in ProjectileLabels)
        {
            Assert.IsTrue(Shows(harness, label), label);
            Assert.IsEmpty(harness.Row(label).ActionButtons, label);
        }

        record.SetField(targeting, schema, "ph", System.Text.Json.Nodes.JsonValue.Create(2));
        SetAndRefresh("Placed");
        Assert.IsTrue(Shows(harness, "Projectile hit count"));
        Assert.IsFalse(Shows(harness, "Path walls"));

        ClickRemove(harness, "Projectile hit count");
        Assert.IsFalse(Shows(harness, "Projectile hit count"));
        Assert.IsNull(record.Find(targeting.Key("ph")));

        void SetAndRefresh(string path)
        {
            record.SetField(targeting, schema, "pa", System.Text.Json.Nodes.JsonValue.Create(path));
            harness.Inspector.Refresh([]);
            harness.Frame();
        }
    }

    [TestMethod]
    [DataRow("Wand", false, false)]
    [DataRow("Scroll", false, false)]
    [DataRow("Potion", true, false)]
    [DataRow("ToggleItem", true, true)]
    public void AnItemsEffectsAndToggle_AreShownOnlyForAnActivatorThatUsesThem(string activatorName, bool showsEffects, bool showsToggle)
    {
        var (harness, _) = ShowGameRecord(GameContent.ItemsTable, typeof(Game.Modules.Inventory.ItemDefinition), $"\"ac\":{{\"$\":\"{activatorName}\"}}");

        Assert.AreEqual(showsEffects, ShowsHeader(harness, "Effects (0)"));
        Assert.AreEqual(showsToggle, harness.Headers.Any(static header => header.Title.StartsWith("Toggle", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void AShownObjectThatBecomesSomethingElse_IsRefreshedAndRebuilt_AndBackAgain()
    {
        var (harness, record) = ShowGameRecord(GameContent.ItemsTable, typeof(Game.Modules.Inventory.ItemDefinition), "\"ac\":{\"$\":\"ToggleItem\",\"tm\":{}}");
        var types = ItemSession.Value.Catalogs.ContentTypes;
        var activatorPath = ContentPath.Root.Key("ac");
        var activatorSchema = types.GetMember(typeof(Game.Modules.Actions.IActionActivator), typeof(Game.Modules.Actions.Activators.ToggleItemActivator)).Codec.Schema;
        Assert.IsTrue(Shows(harness, "Cooldown"));

        SetTiming(System.Text.Json.Nodes.JsonValue.Create(5));
        Assert.IsFalse(Shows(harness, "Cooldown"));

        SetTiming(new System.Text.Json.Nodes.JsonObject());
        Assert.IsTrue(Shows(harness, "Cooldown"));

        void SetTiming(System.Text.Json.Nodes.JsonNode timing)
        {
            record.SetField(activatorPath, activatorSchema, "tm", timing);
            harness.Inspector.RequestRebuild([]);
            harness.Inspector.Refresh([]);
            harness.Frame();
        }
    }

    [TestMethod]
    public void AWandsOwnEffects_StayShown_UntilRemovedWhole()
    {
        var (harness, record) = ShowGameRecord(GameContent.ItemsTable, typeof(Game.Modules.Inventory.ItemDefinition), "\"fx\":[{}],\"ac\":{\"$\":\"Wand\"}".Replace("fx", Game.Modules.Actions.ActivatableContent.EffectsKey, StringComparison.Ordinal));
        var problem = Assert.ContainsSingle(Builders.Editing.ActivatableRecordRules.ProblemsOf(record, ItemSession.Value.Catalogs.ContentTypes));
        Assert.AreEqual(Game.Modules.Actions.ActivatableContent.EffectsKey, problem.Path.Text);

        var header = harness.Headers.Single(static header => header.Title == "Effects (1)");
        header.BringIntoView();
        harness.Frame();
        harness.Click(Assert.ContainsSingle(header.Buttons).Rectangle.Center);
        harness.Frame();

        Assert.IsFalse(ShowsHeader(harness, "Effects (0)"));
        Assert.IsNull(record.Root[Game.Modules.Actions.ActivatableContent.EffectsKey]);
    }
}
