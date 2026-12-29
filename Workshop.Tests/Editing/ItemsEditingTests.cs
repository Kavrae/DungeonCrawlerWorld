using System.Text.Json;
using System.Text.Json.Nodes;
using Builders.Editing;
using DungeonCrawlerWorld.Workshop;
using Engine.Content;
using Game.Bootstrap;
using Game.Content;
using Game.Modules.Inventory;
using Workshop.Editing;

namespace Workshop.Tests.Editing;

/// <summary>Every built-in item as the Items tab holds it: read into a tree that decodes back to its own line, checked and decoded as one, and edited and undone through the workspace.</summary>
[TestClass]
public sealed class ItemsEditingTests
{
    private static readonly Lazy<GameSession> Session = new(() => ContentSession.Build(ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));

    private static (ContentEditing Editing, ContentEditingTable<ItemDefinition> Items) Open()
    {
        var session = Session.Value;
        var workspace = new ContentWorkspace(session);
        var items = new ContentEditingTable<ItemDefinition>(workspace, GameContent.ItemsTable, "Items", session.Catalogs.ItemCatalog.Definitions, item => item.Name, _ => null, session.ContentChecks.ProblemsOf, ActivatableAppearance.Of, ActivatableAppearance.Fields);
        items.EvaluateAll();
        return (new ContentEditing(workspace), items);
    }

    private static ContentRecordDocument<ItemDefinition> Named(ContentEditingTable<ItemDefinition> items, string name) =>
        items.Documents.Single(document => document.Original.Name == name);

    private static IReadOnlyDictionary<Guid, string> MasterLines() =>
        File.ReadAllLines(TestMaster.PathOf(GameContent.ItemsFileName)).Skip(1)
            .Where(line => line.Length > 0 && !line.Contains("\"off\":true", StringComparison.Ordinal))
            .ToDictionary(line => ContentTable.TryReadId(line, out var id) ? id : Guid.Empty);

    private static ContentSchema SchemaOf(Type type) => Session.Value.Catalogs.ContentTypes.GetValueCodec(type).Schema;

    [TestMethod]
    public void EveryBuiltInItem_DecodesFromItsTree_AndWritesBackToItsOwnLine()
    {
        var (editing, items) = Open();
        var master = MasterLines();

        Assert.HasCount(master.Count, items.Documents);
        foreach (var document in items.Documents)
        {
            Assert.IsNull(document.DecodeFailure, document.Original.Name);
            Assert.AreEqual(master[document.Id], ContentTable.WriteLine(document.LastGood, editing.Workspace.Types), document.Original.Name);
        }
    }

    [TestMethod]
    public void EveryBuiltInItem_HasNoError_AtAnyLayer()
    {
        var (_, items) = Open();

        foreach (var document in items.Documents)
        {
            var errors = document.FieldProblems.Where(problem => !problem.IsWarning).ToList();
            Assert.IsEmpty(errors, $"{document.Original.Name}: {string.Join("; ", errors.Select(problem => $"{problem.Path}: {problem.Message}"))}");
            Assert.IsEmpty(document.CheckProblems, document.Original.Name);
            Assert.IsFalse(document.HasErrors, document.Original.Name);
        }

        Assert.IsEmpty(items.Problems().Where(problem => problem.Severity == WorkshopProblemSeverity.Error).ToList());
    }

    [TestMethod]
    public void AScrollNamingASpellNoActionHas_DoesNotDecode()
    {
        var (editing, items) = Open();
        var torch = Named(items, "Scroll of Torch");
        Assert.IsTrue(editing.Workspace.Types.TryGetMember(typeof(Game.Modules.Actions.IActionActivator), "Scroll", out var scrollCodec));

        items.Apply(torch, new ContentInspectorEdit("Change Spell", record => record.SetField(ContentPath.Root.Key("ac"), scrollCodec.Schema, "sp", JsonValue.Create(ContentGuid.Format(Guid.NewGuid()))), "ac.sp", ChangesShape: false));

        StringAssert.Contains(torch.DecodeFailure, "which no ActionDefinition has");
        Assert.IsTrue(torch.HasErrors);
    }

    [TestMethod]
    public void AProblemAtAFieldChangedFromMaster_SaysSoInTheErrorList_AndOneAtAnUnchangedFieldDoesNot()
    {
        var (_, items) = Open();
        var potion = Named(items, "Health Potion");
        var torch = Named(items, "Scroll of Torch");

        items.Apply(potion, new ContentInspectorEdit("Change Gold value", record => record.SetField(ContentPath.Root, SchemaOf(typeof(ItemDefinition)), "gv", JsonValue.Create("lots")), "gv", ChangesShape: false));

        var potionProblem = items.Problems().First(problem => problem.RecordId == potion.Id && problem.FieldPath == "gv");
        StringAssert.EndsWith(potionProblem.Description, "(changed from master)");
        Assert.IsTrue(items.Problems().Where(problem => problem.RecordId == torch.Id).All(problem => !problem.Description.EndsWith("(changed from master)", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void EveryMarkupMistake_IsOneErrorAtItsField_SayingWhereInTheTextItIs()
    {
        var (_, items) = Open();
        var potion = Named(items, "Health Potion");

        SetText(items, potion, "d", "Tastes of [color=Fier]fire[/color]\nand [b]smoke");

        var errors = items.Problems().Where(problem => problem.RecordId == potion.Id && problem.Severity == WorkshopProblemSeverity.Error).ToList();
        Assert.HasCount(2, errors);
        Assert.IsTrue(errors.All(static error => error.FieldPath == "d" && error.Description.StartsWith("Health Potion: Description: ", StringComparison.Ordinal)));
        StringAssert.Contains(errors[0].Description, "line 1, character 11: No colour is named \"Fier\"");
        StringAssert.Contains(errors[1].Description, "line 2, character 5: [b] is never closed");
        Assert.IsTrue(potion.HasErrors);

        SetText(items, potion, "d", "Tastes of [color=Fire]fire[/color]\nand [b]smoke[/b]");

        Assert.IsFalse(potion.HasErrors);
        Assert.AreEqual("Tastes of [color=Fire]fire[/color]\nand [b]smoke[/b]", potion.LastGood.Description);
    }

    private static void SetText(ContentEditingTable<ItemDefinition> items, ContentRecordDocument<ItemDefinition> document, string key, string text) =>
        items.Apply(document, new ContentInspectorEdit($"Change {key}", record => record.SetField(ContentPath.Root, SchemaOf(typeof(ItemDefinition)), key, JsonValue.Create(text)), key, ChangesShape: false));

    [TestMethod]
    public void ADescription_IsEditedOnSeveralLines_AndASummaryOnOne()
    {
        var schema = SchemaOf(typeof(ItemDefinition));

        Assert.AreEqual(global::UIEngine.UI.Fields.FieldValueKind.MultilineText, KindOf(schema.FieldOf("d")));
        Assert.AreEqual(global::UIEngine.UI.Fields.FieldValueKind.Text, KindOf(schema.FieldOf("su")));

        static global::UIEngine.UI.Fields.FieldValueKind KindOf(ContentField field) => ContentFieldValues.For(field, field.Kind, null, [], []).Kind;
    }

    [TestMethod]
    public void AVersionOfARecord_DecodesThroughTheTable_OrSaysWhyItDoesNot()
    {
        var (_, items) = Open();
        var potion = Named(items, "Health Potion");

        Assert.AreEqual("Health Potion", items.Decode(potion.MasterLine!, out var noFailure)!.Name);
        Assert.IsNull(noFailure);
        Assert.IsNull(items.Decode(potion.MasterLine!.Replace("\"gv\":5", "\"gv\":\"lots\"", StringComparison.Ordinal), out var failure));
        Assert.IsFalse(string.IsNullOrEmpty(failure));
    }

    [TestMethod]
    public void WhatTheSchemaCheckRefuses_TheDecodeRefusesToo()
    {
        var (editing, items) = Open();
        var wand = Named(items, "Wand of Fireball");
        (string Key, string Value)[] mutations =
        [
            ("zz", "1"),
            ("gv", "\"lots\""),
            ("t", "[\"No.Such.Tag\"]"),
            ("tr", "3"),
            ("ac", "{\"$\":\"NoSuchActivator\"}"),
        ];

        foreach (var (key, value) in mutations)
        {
            var mutation = $"{key}: {value}";
            var record = new EditableContentRecord(GameContent.ItemsTable, typeof(ItemDefinition), wand.Record.Json);
            record.SetField(ContentPath.Root, SchemaOf(typeof(ItemDefinition)), key, JsonNode.Parse(value));

            Assert.IsNotEmpty(ContentSchemaValidation.Validate(record, editing.Workspace.Types, editing.Workspace), mutation);
            using var document = JsonDocument.Parse(record.Json);
            Assert.ThrowsExactly<ContentFormatException>(() => ContentObject.Read<ItemDefinition>(document.RootElement, editing.Workspace.Types, editing.Workspace), mutation);
        }
    }

    [TestMethod]
    public void MakingAPotionAScroll_DropsItsTargetingAndTiming_AndWantsASpell_ThenNoEffectsOfItsOwn()
    {
        var (editing, items) = Open();
        var potion = Named(items, "Health Potion");
        var itemSchema = SchemaOf(typeof(ItemDefinition));
        Assert.IsTrue(editing.Workspace.Types.TryGetMember(typeof(Game.Modules.Actions.IActionActivator), "Potion", out var potionCodec));
        Assert.IsTrue(editing.Workspace.Types.TryGetMember(typeof(Game.Modules.Actions.IActionActivator), "Scroll", out var scrollCodec));

        items.Apply(potion, new ContentInspectorEdit("Make Activator Scroll", record => record.ChangeType(ContentPath.Root, itemSchema, "ac", "Scroll", potionCodec.Schema, scrollCodec.Schema), null, ChangesShape: true));

        var activator = (JsonObject)potion.Record.Find(ContentPath.Root.Key("ac"))!;
        CollectionAssert.AreEqual(new[] { "$" }, activator.Select(property => property.Key).ToArray(), "A scroll's targeting and timing are its spell's.");
        Assert.AreEqual("ac.sp", potion.SchemaProblems.Single(problem => !problem.IsWarning).Path.Text);
        Assert.Contains("ac.sp", potion.NotFilledInYet);
        Assert.IsFalse(potion.FieldProblems.Any(problem => !problem.IsWarning));
        Assert.IsNotNull(potion.DecodeFailure);
        Assert.IsTrue(potion.HasErrors);
        Assert.AreEqual("Health Potion", potion.LastGood.Name);
        Assert.IsFalse(items.Problems().Any(problem => problem.RecordId == potion.Id && problem.Severity == WorkshopProblemSeverity.Error));

        var heal = Session.Value.Catalogs.ActionCatalog.Definitions.Single(action => action.Name == "Heal");
        items.Apply(potion, new ContentInspectorEdit("Change Spell", record => record.SetField(ContentPath.Root.Key("ac"), scrollCodec.Schema, "sp", JsonValue.Create(ContentGuid.Format(heal.Id))), "ac.sp", ChangesShape: false));

        StringAssert.Contains(potion.DecodeFailure, "A scroll's effects are its spell's");

        items.Apply(potion, new ContentInspectorEdit("Remove Effects", record => record.RemoveField(ContentPath.Root, "fx"), "fx", ChangesShape: true));

        Assert.IsFalse(potion.HasErrors, string.Join("; ", potion.FieldProblems.Select(problem => problem.Message)) + potion.DecodeFailure);
        var scroll = (Game.Modules.Actions.Activators.ScrollActivator)potion.LastGood.Activator!;
        Assert.AreSame(heal.Effects, potion.LastGood.Effects);
        Assert.AreEqual(heal.Activator.Targeting, scroll.Targeting);
    }

    [TestMethod]
    public void UndoAndRedo_PutTheExactJsonBack_AndARunOfOneFieldIsOneStep()
    {
        var (editing, items) = Open();
        var wand = Named(items, "Wand of Fireball");
        var original = wand.Record.Json;
        var itemSchema = SchemaOf(typeof(ItemDefinition));
        ContentInspectorEdit SetGold(long value) => new("Change Gold value", record => record.SetField(ContentPath.Root, itemSchema, "gv", JsonValue.Create(value)), "gv", ChangesShape: false);

        items.Apply(wand, SetGold(101));
        items.Apply(wand, SetGold(102));
        items.Apply(wand, SetGold(103));
        var edited = wand.Record.Json;

        Assert.IsTrue(items.HasChanges);
        Assert.AreEqual(103, wand.LastGood.GoldValue);

        StringAssert.StartsWith(editing.Undo(null), "Undid Change Gold value: 1 item");
        Assert.AreEqual(original, wand.Record.Json);
        Assert.AreEqual(wand.Original.GoldValue, wand.LastGood.GoldValue);
        Assert.IsFalse(items.HasChanges);
        Assert.AreEqual("Nothing to undo.", editing.Undo(null));

        editing.Redo(null);
        Assert.AreEqual(edited, wand.Record.Json);
    }

    [TestMethod]
    public void UndoAndRedo_InTheOpenTab_FocusTheFieldTheStepChanged()
    {
        var (editing, items) = Open();
        var view = new RecordingTableView(GameContent.ItemsTable, isOpen: true);
        editing.RegisterView(view);
        var wand = Named(items, "Wand of Fireball");
        items.Apply(wand, new ContentInspectorEdit("Change Gold value", record => record.SetField(ContentPath.Root, SchemaOf(typeof(ItemDefinition)), "gv", JsonValue.Create(5L)), "gv", ChangesShape: false));
        items.Apply(wand, new ContentInspectorEdit("Unset Summary", record => record.RemoveField(ContentPath.Root, "su"), null, ChangesShape: true) { FieldPath = "su" });

        editing.Undo(null);
        Assert.AreEqual((wand.Id, "su"), (view.ShownRecordId, view.FocusedFieldPath));

        editing.Undo(null);
        Assert.AreEqual("gv", view.FocusedFieldPath);

        editing.Redo(null);
        Assert.AreEqual("gv", view.FocusedFieldPath);

        editing.Disable(items, wand.Id, replacement: null);
        editing.Undo(null);
        Assert.AreEqual("off", view.FocusedFieldPath);
    }

    [TestMethod]
    public void RedoingAStepThatMadeSeveralRecords_SelectsThemAllInTheOpenTab()
    {
        var (editing, items) = Open();
        var view = new RecordingTableView(GameContent.ItemsTable, isOpen: true);
        editing.RegisterView(view);
        var wand = Named(items, "Wand of Fireball");
        string CopyNamed(string name)
        {
            var copy = (JsonObject)JsonNode.Parse(wand.Record.Json)!;
            copy[ContentTable.IdKey] = ContentGuid.Format(Guid.NewGuid());
            copy["n"] = name;
            return copy.ToJsonString();
        }

        var made = items.CreateNew([CopyNamed("Wand A"), CopyNamed("Wand B")], "Paste 2 items");
        editing.Undo(null);
        editing.Redo(null);

        CollectionAssert.AreEquivalent(made.Select(static document => document.Id).ToArray(), view.ShownRecordIds.ToArray());
    }

    [TestMethod]
    public void UndoOnAnotherTab_OpensTheItemsTab_AndFocusesTheFieldTheStepChanged()
    {
        var (editing, items) = Open();
        editing.RegisterView(new RecordingTableView(GameContent.ItemsTable, isOpen: false));
        var wand = Named(items, "Wand of Fireball");
        items.Apply(wand, new ContentInspectorEdit("Change Gold value", record => record.SetField(ContentPath.Root, SchemaOf(typeof(ItemDefinition)), "gv", JsonValue.Create(5L)), "gv", ChangesShape: false));
        var itemsTab = new RecordingEditingTab("Items");
        var navigator = new TabNavigator([itemsTab], _ => { }, new SilentStatus());

        editing.Undo(navigator);
        Assert.IsTrue(navigator.ProcessPendingRequest());

        Assert.AreEqual((wand.Id, "gv"), (itemsTab.SelectedRecordId, itemsTab.FocusedFieldPath));
    }

    [TestMethod]
    public void UndoFirstPutsBackTypedText_AndTakesNothingFromTheLog()
    {
        var (editing, items) = Open();
        var wand = Named(items, "Wand of Fireball");
        items.Apply(wand, new ContentInspectorEdit("Change Name", record => record.SetField(ContentPath.Root, SchemaOf(typeof(ItemDefinition)), "n", JsonValue.Create("Wand")), "n", ChangesShape: false));
        editing.AttachFieldText(new TypedText());

        Assert.AreEqual("Put back what was typed.", editing.Undo(null));
        Assert.IsTrue(editing.Workspace.Log.CanUndo);
    }

    [TestMethod]
    public void ClearingARequiredName_IsAnErrorAtTheName()
    {
        var (_, items) = Open();
        var wand = Named(items, "Wand of Fireball");

        items.Apply(wand, new ContentInspectorEdit("Change Name", record => record.SetField(ContentPath.Root, SchemaOf(typeof(ItemDefinition)), "n", JsonValue.Create(string.Empty)), "n", ChangesShape: false));

        Assert.AreEqual("n", Assert.ContainsSingle(wand.SchemaProblems).Path.Text);
        Assert.IsTrue(wand.HasErrors);
    }

    [TestMethod]
    public void AFailedCheck_IsLocatedAtTheFieldItsMessageNames()
    {
        var (_, items) = Open();
        var potion = Named(items, "Health Potion");
        var targeting = SchemaOf(typeof(Game.Modules.Actions.TargetingSpec));

        items.Apply(potion, new ContentInspectorEdit("Change Wall bounce count", record => record.SetField(ContentPath.Root.Key("ac").Key("tg"), targeting, "wb", JsonValue.Create(8L)), "ac.tg.wb", ChangesShape: false));

        var check = Assert.ContainsSingle(items.Problems().Where(problem => problem.RecordId == potion.Id && problem.Severity == WorkshopProblemSeverity.Error));
        StringAssert.Contains(check.Description, "wall bounce count");
        Assert.AreEqual("ac.tg.wb", check.FieldPath);
    }

    [TestMethod]
    public void ANewItem_IsChangedFromTheStart_AndUndoTakesItAway_AndRedoBringsItBack()
    {
        var (editing, items) = Open();
        var count = items.Documents.Count;
        var id = Guid.NewGuid();

        var created = items.CreateNew($"{{\"id\":\"{ContentGuid.Format(id)}\",\"n\":\"New item\",\"g\":\"?\"}}", "New item New item");

        Assert.IsNotNull(created);
        Assert.IsTrue(created.IsChanged);
        Assert.IsFalse(created.HasErrors);
        Assert.HasCount(count + 1, items.Documents);

        StringAssert.StartsWith(editing.Undo(null), "Undid New item");
        Assert.HasCount(count, items.Documents);
        Assert.IsNull(items.Find(id));

        editing.Redo(null);
        Assert.AreEqual("New item", items.Find(id)!.LastGood.Name);
    }

    [TestMethod]
    public void TwoItemsSharingASprite_AreBothWarned_AtTheSprite_AndAChangeClearsBoth()
    {
        var (_, items) = Open();
        var health = Named(items, "Cure Poison Potion");
        var mana = Named(items, "Hotkey Expansion Potion");
        Assert.AreEqual(health.LastGood.SpriteId, mana.LastGood.SpriteId);

        Assert.IsTrue(health.AppearanceProblems.Any(problem => problem.Path.Text == "sp" && problem.IsWarning));
        Assert.IsTrue(mana.AppearanceProblems.Any(problem => problem.Path.Text == "sp" && problem.IsWarning));
        Assert.IsFalse(health.HasErrors);

        var sharers = items.Documents.Where(document => document != mana && document.LastGood.SpriteId == mana.LastGood.SpriteId).ToList();
        items.Apply(mana, new ContentInspectorEdit("Change Sprite", record => record.SetField(ContentPath.Root, SchemaOf(typeof(ItemDefinition)), "sp", JsonValue.Create(Engine.Content.ContentGuid.Format(Game.Content.BuiltInSpriteIds.Goblin))), "sp", ChangesShape: false));

        Assert.IsFalse(mana.AppearanceProblems.Any(problem => problem.Path.Text == "sp"));
        if (sharers.Count == 1)
        {
            Assert.IsFalse(health.AppearanceProblems.Any(problem => problem.Path.Text == "sp"));
        }
    }

    private static ContentInspectorEdit MapSpriteEdit(Guid spriteId) =>
        new("Change Map sprite", record => record.SetField(ContentPath.Root, SchemaOf(typeof(ItemDefinition)), ItemContent.MapSpriteKey, JsonValue.Create(ContentGuid.Format(spriteId))), ItemContent.MapSpriteKey, ChangesShape: false);

    [TestMethod]
    public void SettingAMapSprite_IsOneStep_AndClearingItLeavesTheRecordAsItWas()
    {
        var (editing, items) = Open();
        var potion = Named(items, "Health Potion");
        var original = ContentTable.WriteLine(potion.LastGood, editing.Workspace.Types);

        items.Apply(potion, MapSpriteEdit(BuiltInSpriteIds.Chest));
        Assert.AreEqual(BuiltInSpriteIds.Chest, potion.LastGood.MapSpriteId);
        Assert.IsFalse(potion.HasErrors);

        editing.Undo(null);
        Assert.IsNull(potion.LastGood.MapSpriteId);
        editing.Redo(null);
        Assert.AreEqual(BuiltInSpriteIds.Chest, potion.LastGood.MapSpriteId);

        items.Apply(potion, new ContentInspectorEdit("Remove Map sprite", record => record.RemoveField(ContentPath.Root, ItemContent.MapSpriteKey), ItemContent.MapSpriteKey, ChangesShape: true));
        Assert.IsNull(potion.LastGood.MapSpriteId);
        Assert.AreEqual(original, ContentTable.WriteLine(potion.LastGood, editing.Workspace.Types));
    }

    [TestMethod]
    public void TwoItemsSharingAMapSprite_AreNotWarned_AndBothCountAsItsUsers()
    {
        var (editing, items) = Open();
        var health = Named(items, "Health Potion");
        var mana = Named(items, "Regular Mana Potion");
        var warningsBefore = health.AppearanceProblems.Count;

        items.Apply(health, MapSpriteEdit(BuiltInSpriteIds.Chest));
        items.Apply(mana, MapSpriteEdit(BuiltInSpriteIds.Chest));

        Assert.HasCount(warningsBefore, health.AppearanceProblems);
        var users = editing.Workspace.UsedByOf(GameContent.SpritesTable, BuiltInSpriteIds.Chest).Select(user => user.Name).ToList();
        CollectionAssert.IsSubsetOf(new[] { "Health Potion", "Regular Mana Potion" }, users, string.Join(", ", users));
    }

    [TestMethod]
    public void AnItemsMapSprite_IsShownRightBelowItsSprite()
    {
        var source = new GameInspectorSource(new ContentWorkspace(Session.Value), new UIEngine.UI.ElementPoolService());

        var keys = source.FieldsInDisplayOrder(SchemaOf(typeof(ItemDefinition))).Select(field => field.Key).ToList();

        Assert.AreEqual(keys.IndexOf("sp") + 1, keys.IndexOf(ItemContent.MapSpriteKey));
        Assert.HasCount(SchemaOf(typeof(ItemDefinition)).Fields.Count, keys.Distinct().ToList());
    }

    [TestMethod]
    public void MakingAWandAPotion_StartsItThrown_AndPassesThePotionRules()
    {
        var (editing, items) = Open();
        var wand = items.Documents.First(document => document.LastGood.Activator is Game.Modules.Actions.Activators.WandActivator);
        var itemSchema = SchemaOf(typeof(ItemDefinition));
        var source = new GameInspectorSource(editing.Workspace, new UIEngine.UI.ElementPoolService());
        Assert.IsTrue(itemSchema.TryGetField("ac", out var activatorField));
        Assert.IsTrue(editing.Workspace.Types.TryGetMember(typeof(Game.Modules.Actions.IActionActivator), "Wand", out var wandCodec));
        Assert.IsTrue(editing.Workspace.Types.TryGetMember(typeof(Game.Modules.Actions.IActionActivator), "Potion", out var potionCodec));

        items.Apply(wand, new ContentInspectorEdit("Make Activator Potion", record => record.ChangeType(ContentPath.Root, itemSchema, "ac", "Potion", wandCodec.Schema, potionCodec.Schema, source.MemberStart(itemSchema, activatorField, "Potion")), null, ChangesShape: true));

        Assert.IsNull(wand.DecodeFailure);
        var potion = (Game.Modules.Actions.Activators.PotionActivator)wand.LastGood.Activator!;
        Assert.AreEqual(Engine.Tiles.TargetPath.Lobbed, potion.Targeting.Path);
        Assert.AreEqual(0, potion.Targeting.MinimumRange);
        Assert.IsNull(source.MemberStart(itemSchema, activatorField, "Wand"));
    }

    [TestMethod]
    public void AHitsPortion_OffersOnlyTheDamageTypes_AndAnImmunityGrant_TheImmunitiesByName()
    {
        var types = Session.Value.Catalogs.ContentTypes;
        Assert.IsTrue(SchemaOf(typeof(Game.Effects.Entries.DamagePortion)).TryGetField("ty", out var portionType));
        Assert.IsTrue(types.TryGetMember(typeof(Game.Effects.IEffectEntry), nameof(Game.Effects.Entries.ImmunityGrant), out var immunityGrant));
        Assert.IsTrue(immunityGrant.Schema.TryGetField("im", out var immunity));
        var source = new GameInspectorSource(new ContentWorkspace(Session.Value), new UIEngine.UI.ElementPoolService());

        var typeNames = ContentSchemas.TagNames(types, portionType.TagDomain);
        CollectionAssert.IsSubsetOf(Game.Tags.GameTags.DamageTypes.Select(static type => type.Name).ToArray(), typeNames.ToArray());
        Assert.IsTrue(typeNames.All(static name => Game.Tags.GameTags.DamageTypes.Any(type => Engine.Tags.GameplayTag.Get(name).IsSelfOrDescendantOf(type))), string.Join(", ", typeNames));
        CollectionAssert.IsSubsetOf(new[] { "Electrical", "Energy", "Fire", "Physical", "Toxic" }, source.ReferenceChoices(immunity.ReferencedTable!).Select(static choice => choice.Label).ToArray());
    }

    [TestMethod]
    public void AnItemsSprite_IsAReference_OfferingTheSpritesTablesSpritesByName_AndExistsOnlyWhenTheTableHoldsIt()
    {
        Assert.IsTrue(SchemaOf(typeof(ItemDefinition)).TryGetField("sp", out var sprite));
        var workspace = new ContentWorkspace(Session.Value);
        _ = new ContentEditingTable<SpriteFormat.SpriteManifestEntry>(workspace, Game.Content.GameContent.SpritesTable, Builders.Sprites.SpritesTab.TabTitle,
            [new SpriteFormat.SpriteManifestEntry("Goblin", [TestSpriteSheets.Cell("sheet.png", 0, 0)]) { Id = Game.Content.BuiltInSpriteIds.Goblin }],
            static entry => entry.Name, static _ => null, static _ => [], newRecords: Builders.Sprites.SpritesTab.NewRecords, offersCascade: false);
        var source = new GameInspectorSource(workspace, new UIEngine.UI.ElementPoolService());

        Assert.AreEqual(Game.Content.GameContent.SpritesTable, sprite.ReferencedTable);
        CollectionAssert.AreEqual(new[] { new ContentReferenceChoice(Game.Content.BuiltInSpriteIds.Goblin, "Goblin") }, source.ReferenceChoices(sprite.ReferencedTable!).ToArray());
        Assert.IsTrue(workspace.Exists(Game.Content.GameContent.SpritesTable, Game.Content.BuiltInSpriteIds.Goblin));
        Assert.IsFalse(workspace.Exists(Game.Content.GameContent.SpritesTable, Guid.NewGuid()));
    }

    [TestMethod]
    public void ChangingAnItemsActivator_AsksFirst_WhileOtherTypeChangesDoNot()
    {
        var itemSchema = SchemaOf(typeof(ItemDefinition));
        var source = new GameInspectorSource(new ContentWorkspace(Session.Value), new UIEngine.UI.ElementPoolService());
        Assert.IsTrue(itemSchema.TryGetField("ac", out var activator));
        Assert.IsTrue(itemSchema.TryGetField("ct", out var contents));

        Assert.IsNotNull(source.TypeChangeConfirmation(itemSchema, activator));
        Assert.IsNull(source.TypeChangeConfirmation(itemSchema, contents));
    }

    [TestMethod]
    public void ARequiredEnumLeftOut_HasNoValue_WhileAnOptionalOneShowsItsDefault()
    {
        var types = Session.Value.Catalogs.ContentTypes;
        Assert.IsTrue(types.TryGetMember(typeof(Game.Effects.IEffectEntry), "StatusEffectRemoval", out var removal));
        Assert.IsTrue(removal.Schema.TryGetField("ty", out var statusEffect));
        Assert.IsTrue(SchemaOf(typeof(Game.Modules.Actions.ActionTiming)).TryGetField("c", out var category));

        Assert.AreEqual(-1, ContentFieldValues.For(statusEffect, statusEffect.Kind, null, [], []).ValueOf(null).ChoiceIndex);
        var categoryValues = ContentFieldValues.For(category, category.Kind, null, [], []);
        Assert.AreEqual(categoryValues.ChoiceLabels.ToList().IndexOf(category.Default!.ToString()!), categoryValues.ValueOf(null).ChoiceIndex);
        CollectionAssert.AreEqual(categoryValues.ChoiceLabels.Order(StringComparer.OrdinalIgnoreCase).ToList(), categoryValues.ChoiceLabels.ToList(), "Listed alphabetically.");
    }

    [TestMethod]
    public void EveryFieldOfEveryRegisteredSchema_HasAnEditor()
    {
        var types = Session.Value.Catalogs.ContentTypes;
        var schemas = types.ValueTypes.Select(type => types.GetValueCodec(type).Schema)
            .Concat(types.PolymorphicBaseTypes.SelectMany(baseType => types.MembersOf(baseType).Select(member => member.Codec.Schema)));

        foreach (var schema in schemas)
        {
            foreach (var field in schema.Fields)
            {
                var kind = field.Kind == ContentFieldKind.List ? field.ElementKind!.Value : field.Kind;
                if (kind is ContentFieldKind.Object or ContentFieldKind.Polymorphic)
                {
                    Assert.IsNotNull(field.ValueType, $"{schema.TypeName}.{field.Key}");
                    continue;
                }

                var editor = ContentFieldValues.For(field, kind, null, [], []).Kind;
                Assert.IsTrue(editor != UIEngine.UI.Fields.FieldValueKind.ReadOnlyText || kind == ContentFieldKind.Guid, $"{schema.TypeName}.{field.Key} has no editor for {kind}");
            }
        }
    }
}

/// <summary>An inspector holding text typed and not yet committed.</summary>
internal sealed class TypedText : IUncommittedFieldText
{
    public bool RevertUncommitted() => true;

    public bool CommitUncommitted() => true;

    public bool IsFieldFocused => true;
}

/// <summary>A table's tab, recording which record it was asked to show and which field to focus.</summary>
internal sealed class RecordingTableView(string tableName, bool isOpen) : IContentTableView
{
    public string TableName { get; } = tableName;

    public bool IsOpen { get; } = isOpen;

    public Guid? ShownRecordId { get; private set; }

    public string? FocusedFieldPath { get; private set; }

    public IReadOnlyList<Guid> ShownRecordIds { get; private set; } = [];

    public void ShowRecord(Guid id, bool rebuildInspector)
    {
        ShownRecordId = id;
        ShownRecordIds = [id];
    }

    public void ShowRecords(IReadOnlyList<Guid> ids, Guid focused, bool rebuildInspector)
    {
        ShownRecordId = focused;
        ShownRecordIds = ids;
    }

    public void FocusField(string fieldPath) => FocusedFieldPath = fieldPath;
}

/// <summary>An editing tab the navigator opens, recording the record it selects and the field it focuses.</summary>
internal sealed class RecordingEditingTab(string title) : IWorkshopEditingTab
{
    public string Title { get; } = title;

    public Guid? SelectedRecordId { get; private set; }

    public string? FocusedFieldPath { get; private set; }

    public bool HasUnsavedChanges => false;

    public IReadOnlyList<WorkshopProblem> Problems => [];

    public int ProblemsVersion => 0;

    public IReadOnlyList<WorkshopPendingRecord> PendingPublish => [];

    public void Open(WorkshopTabContext context, Microsoft.Xna.Framework.Rectangle area) { }

    public void Resize(Microsoft.Xna.Framework.Rectangle area) { }

    public void Close() { }

    public bool TrySelectRecord(Guid recordId)
    {
        SelectedRecordId = recordId;
        return true;
    }

    public void FocusField(string fieldPath) => FocusedFieldPath = fieldPath;
}

internal sealed class SilentStatus : IWorkshopStatus
{
    public void Show(string message) { }
}
