using System.Text.Json.Nodes;
using Builders.Editing;
using DungeonCrawlerWorld.Workshop;
using Engine.Content;
using Game.Bootstrap;
using Game.Content;
using Game.Modules.Inventory;
using Workshop.Editing;

namespace Workshop.Tests.Editing;

/// <summary>Copy puts records on the clipboard as a table excerpt; Paste makes copies of them under new Guids and names, one step, refused as a whole for another table's records or a line that doesn't decode.</summary>
[TestClass]
public sealed class CopyPasteEditingTests
{
    private static readonly Lazy<GameSession> Session = new(() => ContentSession.Build(ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));

    private const string NameKey = "n";
    private const string CopySuffix = " copy";

    private static (ContentWorkspace Workspace, ContentEditingTable<ItemDefinition> Items) Open()
    {
        var session = Session.Value;
        var workspace = new ContentWorkspace(session);
        var items = new ContentEditingTable<ItemDefinition>(workspace, GameContent.ItemsTable, "Items", session.Catalogs.ItemCatalog.Definitions, item => item.Name, _ => null, session.ContentChecks.ProblemsOf, ActivatableAppearance.Of, ActivatableAppearance.Fields);
        items.EvaluateAll();
        workspace.Register(items);
        return (workspace, items);
    }

    private static ContentRecordDocument<ItemDefinition> Named(ContentEditingTable<ItemDefinition> items, string name) =>
        items.Documents.Single(document => document.Original.Name == name);

    [TestMethod]
    public void CopiedRecords_AreAHeaderThenTheirLines_InFileOrder()
    {
        var (_, items) = Open();
        var chosen = new[] { Named(items, "Wand of Fireball"), Named(items, "Health Potion") };

        var lines = items.CopyText([.. chosen.Select(static document => document.Id)]).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.HasCount(3, lines);
        var header = (JsonObject)JsonNode.Parse(lines[0])!;
        Assert.AreEqual(GameContent.ItemsTable, header[ContentTable.TableKey]!.GetValue<string>());
        var ids = lines.Skip(1).Select(line => ContentTable.TryReadId(line, out var id) ? id : Guid.Empty).ToList();
        CollectionAssert.AreEqual(ids.Order(ContentGuid.FileOrder).ToList(), ids);
        CollectionAssert.AreEquivalent(chosen.Select(static document => document.Id).ToList(), ids);
    }

    [TestMethod]
    public void PastingCopiedRecords_MakesCopiesUnderNewGuidsAndNames_AsOneStep()
    {
        var (workspace, items) = Open();
        var wand = Named(items, "Wand of Fireball");
        var potion = Named(items, "Health Potion");
        var text = items.CopyText([wand.Id, potion.Id]);

        Assert.IsNull(workspace.Paste(items, text, NameKey, CopySuffix, out var made));

        Assert.HasCount(2, made);
        CollectionAssert.AreEquivalent(new[] { "Wand of Fireball copy", "Health Potion copy" }, made.Select(document => items.NameOf(document.Id)).ToArray());
        Assert.IsFalse(made.Any(document => document.Id == wand.Id || document.Id == potion.Id));

        Assert.IsNotNull(workspace.Undo());
        Assert.IsFalse(made.Any(document => items.Contains(document.Id)), "One undo takes both away.");
    }

    [TestMethod]
    public void PastingTheSameRecordTwice_GivesEachCopyANameOfItsOwn()
    {
        var (workspace, items) = Open();
        var wand = Named(items, "Wand of Fireball");
        var line = wand.Record.Json;

        Assert.IsNull(workspace.Paste(items, line + "\n" + line, NameKey, CopySuffix, out var made));

        CollectionAssert.AreEquivalent(new[] { "Wand of Fireball copy", "Wand of Fireball copy 2" }, made.Select(document => items.NameOf(document.Id)).ToArray());
    }

    [TestMethod]
    public void AnotherTablesRecords_AreRefused_NamingIt()
    {
        var (workspace, items) = Open();
        var text = ContentTable.Header(GameContent.AurasTable) + "\n" + Named(items, "Wand of Fireball").Record.Json;

        var refusal = workspace.Paste(items, text, NameKey, CopySuffix, out var made);

        Assert.IsNotNull(refusal);
        StringAssert.Contains(refusal, GameContent.AurasTable);
        Assert.IsEmpty(made);
    }

    [TestMethod]
    public void LinesWithNoHeader_ArePasted_WhenEachDecodes()
    {
        var (workspace, items) = Open();

        Assert.IsNull(workspace.Paste(items, Named(items, "Health Potion").Record.Json, NameKey, CopySuffix, out var made));

        Assert.AreEqual("Health Potion copy", items.NameOf(Assert.ContainsSingle(made).Id));
    }

    [TestMethod]
    public void ALineThatDoesntDecode_RefusesThePaste_NamingTheLine()
    {
        var (workspace, items) = Open();
        var count = items.Documents.Count;
        var good = Named(items, "Health Potion").Record.Json;

        var notJson = workspace.Paste(items, good + "\nnot a record", NameKey, CopySuffix, out _);
        var unknownKey = workspace.Paste(items, good + "\n" + good.Replace("{", "{\"zzUnknown\":1,", StringComparison.Ordinal), NameKey, CopySuffix, out _);

        StringAssert.Contains(notJson, "Line 2");
        StringAssert.Contains(unknownKey, "Line 2");
        Assert.HasCount(count, items.Documents, "Nothing is pasted.");
    }

    [TestMethod]
    public void ALineThatDecodesButFailsItsChecks_IsPasted_WithItsProblem()
    {
        var (workspace, items) = Open();
        var good = Named(items, "Health Potion").Record.Json;
        var failing = (JsonObject)JsonNode.Parse(good)!;
        failing["ac"]!["tg"]!["wb"] = 8;

        Assert.IsNull(workspace.Paste(items, good + "\n" + failing.ToJsonString(), NameKey, CopySuffix, out var made));

        Assert.HasCount(2, made);
        var pastedGood = Assert.ContainsSingle(made.Where(document => items.NameOf(document.Id) == "Health Potion copy"));
        var pastedFailing = Assert.ContainsSingle(made.Where(document => items.NameOf(document.Id) == "Health Potion copy 2"));
        Assert.IsFalse(pastedGood.HasErrors, "Only the failing line has a problem.");
        Assert.IsNull(pastedFailing.DecodeFailure);
        Assert.IsNotEmpty(pastedFailing.CheckProblems);
        var error = Assert.ContainsSingle(items.Problems().Where(problem => problem.RecordId == pastedFailing.Id && problem.Severity == WorkshopProblemSeverity.Error));
        Assert.AreEqual("ac.tg.wb", error.FieldPath);

        Assert.IsNotNull(workspace.Undo());
        Assert.IsFalse(made.Any(document => items.Contains(document.Id)), "One undo takes both away.");
    }

    [TestMethod]
    public void AnEmptyClipboard_PastesNothing()
    {
        var (workspace, items) = Open();

        Assert.IsNotNull(workspace.Paste(items, ContentTable.Header(GameContent.ItemsTable) + "\n", NameKey, CopySuffix, out var made));
        Assert.IsEmpty(made);
    }
}
