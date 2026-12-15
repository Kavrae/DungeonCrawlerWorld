using System.Text.Json.Nodes;
using Builders.Editing;
using DungeonCrawlerWorld.Workshop;
using Engine.Content;
using Game.Bootstrap;
using Game.Content;
using Game.Modules.Inventory;
using Workshop.Editing;

namespace Workshop.Tests.Editing;

/// <summary>Commands on several records at once: each one step, undone in one, and refused as a whole when any record refuses, naming it.</summary>
[TestClass]
public sealed class SetEditingTests
{
    private static readonly Lazy<GameSession> Session = new(() => ContentSession.Build(ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));

    private static (ContentEditing Editing, ContentEditingTable<ItemDefinition> Items) Open()
    {
        var session = Session.Value;
        var workspace = new ContentWorkspace(session);
        var items = new ContentEditingTable<ItemDefinition>(workspace, GameContent.ItemsTable, "Items", session.Catalogs.ItemCatalog.Definitions, item => item.Name, _ => null, session.ContentChecks.ProblemsOf, ActivatableAppearance.Of, ActivatableAppearance.Fields);
        items.EvaluateAll();
        workspace.Register(items);
        return (new ContentEditing(workspace), items);
    }

    private static ContentRecordDocument<ItemDefinition> Named(ContentEditingTable<ItemDefinition> items, string name) =>
        items.Documents.Single(document => document.Original.Name == name);

    private static IReadOnlyList<Guid> Drafts(ContentEditingTable<ItemDefinition> items, params string[] names)
    {
        var wand = Named(items, "Wand of Fireball");
        string CopyNamed(string name)
        {
            var copy = (JsonObject)JsonNode.Parse(wand.Record.Json)!;
            copy[ContentTable.IdKey] = ContentGuid.Format(Guid.NewGuid());
            copy["n"] = name;
            return copy.ToJsonString();
        }

        return [.. items.CreateNew([.. names.Select(CopyNamed)], "Make drafts").Select(static document => document.Id)];
    }

    /// <summary>Published items nothing names, so they may be deleted or disabled.</summary>
    private static IReadOnlyList<Guid> UnnamedPublished(ContentEditing editing, ContentEditingTable<ItemDefinition> items, int count) =>
        [.. items.Documents
            .Where(document => document.IsInMaster && !document.IsDisabled && editing.Workspace.RecordsNaming(GameContent.ItemsTable, document.Id).Count == 0)
            .Take(count)
            .Select(static document => document.Id)];

    [TestMethod]
    public void DeletingSeveral_IsOneStep_AndOneUndoBringsThemAllBack()
    {
        var (editing, items) = Open();
        var drafts = Drafts(items, "Draft A", "Draft B", "Draft C");

        Assert.IsNull(editing.Workspace.Delete(items, drafts));
        Assert.IsTrue(drafts.All(id => !items.Contains(id)));

        Assert.IsNotNull(editing.Workspace.Undo());
        Assert.IsTrue(drafts.All(items.Contains), "One undo brings back all three.");
    }

    [TestMethod]
    public void DeletingSeveral_IsRefusedAsAWhole_WhenAnyIsNamedFromOutside_NamingIt()
    {
        var (editing, items) = Open();
        var named = items.Documents.First(document => document.IsInMaster && editing.Workspace.RecordsNaming(GameContent.ItemsTable, document.Id).Count > 0);
        var drafts = Drafts(items, "Draft A");

        var refusal = editing.Workspace.Delete(items, [drafts[0], named.Id]);

        Assert.IsNotNull(refusal);
        StringAssert.Contains(refusal, items.NameOf(named.Id));
        Assert.IsTrue(items.Contains(drafts[0]) && items.Contains(named.Id), "Nothing is deleted.");
    }

    [TestMethod]
    public void RestoringSeveral_IsOneStep()
    {
        var (editing, items) = Open();
        var published = UnnamedPublished(editing, items, 2);
        var documents = published.Select(id => items.Find(id)!).ToList();
        Assert.IsNull(editing.Workspace.Delete(items, published));
        Assert.IsTrue(published.All(items.IsDeleted));

        Assert.IsTrue(items.RestoreDeleted(documents, "Restore 2 items"));
        Assert.IsTrue(published.All(items.Contains));

        Assert.IsNotNull(editing.Workspace.Undo());
        Assert.IsTrue(published.All(items.IsDeleted), "One undo deletes both again.");
    }

    [TestMethod]
    public void DisablingAndEnablingSeveral_AreEachOneStep()
    {
        var (editing, items) = Open();
        var published = UnnamedPublished(editing, items, 2);

        Assert.IsNull(editing.Workspace.Disable(items, published));
        Assert.IsTrue(published.All(items.IsDisabled));

        Assert.IsNull(editing.Workspace.Enable(items, published));
        Assert.IsFalse(published.Any(items.IsDisabled));

        Assert.IsNotNull(editing.Workspace.Undo());
        Assert.IsTrue(published.All(items.IsDisabled), "One undo disables both again.");
        Assert.IsNotNull(editing.Workspace.Undo());
        Assert.IsFalse(published.Any(items.IsDisabled));
    }

    [TestMethod]
    public void DisablingSeveral_IsRefusedAsAWhole_WhenOneIsADraft_NamingIt()
    {
        var (editing, items) = Open();
        var published = UnnamedPublished(editing, items, 1);
        var drafts = Drafts(items, "Draft A");

        var refusal = editing.Workspace.Disable(items, [published[0], drafts[0]]);

        Assert.IsNotNull(refusal);
        StringAssert.Contains(refusal, "Draft A");
        Assert.IsFalse(items.IsDisabled(published[0]));
    }

    [TestMethod]
    public void EnablingSeveral_IsRefusedWhenOneIsntDisabled()
    {
        var (editing, items) = Open();
        var published = UnnamedPublished(editing, items, 2);
        Assert.IsNull(editing.Workspace.Disable(items, [published[0]]));

        Assert.IsNotNull(editing.Workspace.Enable(items, published));
        Assert.IsTrue(items.IsDisabled(published[0]));
    }

    [TestMethod]
    public void RevertingSeveralToMaster_IsOneStep()
    {
        var (editing, items) = Open();
        var wand = Named(items, "Wand of Fireball");
        var potion = Named(items, "Health Potion");
        foreach (var document in new[] { wand, potion })
        {
            items.Apply(document, new ContentInspectorEdit("Change Gold value", record => record.SetField(ContentPath.Root, editing.Workspace.Types.GetValueCodec(typeof(ItemDefinition)).Schema, "gv", JsonValue.Create(12345L)), "gv", ChangesShape: false));
        }

        Assert.AreEqual(2, editing.Workspace.RevertToMaster(items, [(wand.Id, wand.MasterLine!), (potion.Id, potion.MasterLine!)]));
        Assert.IsFalse(wand.IsChanged || potion.IsChanged);

        Assert.IsNotNull(editing.Workspace.Undo());
        Assert.IsTrue(wand.IsChanged && potion.IsChanged, "One undo puts both edits back.");
    }

    [TestMethod]
    public void RefusalsText_NamesFive_ThenCountsTheRest()
    {
        var refusals = Enumerable.Range(1, 7).Select(number => new ContentRefusal($"Item {number}", "It is in use.")).ToList();

        var text = ContentWorkspace.RefusalsText(refusals);

        StringAssert.Contains(text, "Item 5: It is in use.");
        Assert.DoesNotContain("Item 6", text);
        StringAssert.EndsWith(text, "And 2 more.");
    }
}
