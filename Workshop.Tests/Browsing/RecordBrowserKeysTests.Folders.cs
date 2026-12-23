using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI;
using UIEngine.UI.Folders;

namespace Workshop.Tests.Browsing;

/// <summary>A browser listing its records in folders: Alpha and Beta in First, Delta and Epsilon in Second, Gamma in none.</summary>
public sealed partial class RecordBrowserKeysTests
{
    private static readonly Guid FirstFolderId = Guid.NewGuid();
    private static readonly Guid SecondFolderId = Guid.NewGuid();

    private static Harness InFolders() => new(static tab =>
    {
        var folders = new ListFolders<Guid>();
        folders.Put(new ListFolder(FirstFolderId, "First folder"));
        folders.Put(new ListFolder(SecondFolderId, "Second folder"));
        foreach (var (name, folderId) in new[] { ("Alpha", FirstFolderId), ("Beta", FirstFolderId), ("Delta", SecondFolderId), ("Epsilon", SecondFolderId) })
        {
            folders.Assign(tab.Records.Single(record => record.Name == name).Id, folderId);
        }

        tab.InFolders = folders;
    });

    /// <summary>The list top to bottom: a heading with its count, a record by name, "|" for the line above those outside folders.</summary>
    private static string[] Listed(Harness harness) => [.. harness.Browser.ChildElements.Last().ChildElements.Select(static row => row switch
    {
        ListFolderHeader header => $"{header.Folder.Name} {header.CountText.Text}",
        TextDivider => "|",
        _ => row.ChildElements.OfType<Label>().Last(static label => label.FillsRemaining).Text,
    })];

    private static ListFolderHeader Heading(Harness harness, Guid folderId) =>
        harness.Browser.ChildElements.Last().ChildElements.OfType<ListFolderHeader>().Single(header => header.Folder.Id == folderId);

    private static TestRecord Record(Harness harness, string name) => harness.Tab.Records.Single(record => record.Name == name);

    private static void Search(Harness harness, string text)
    {
        harness.SearchBox.SetText(text);
        for (var frame = 0; frame < 60; frame++)
        {
            harness.Frame();
        }
    }

    [TestMethod]
    public void WithFolders_TheFirstOpen_ShowsTheFirstFolderOpen_AndItsFirstRecordSelected()
    {
        var harness = InFolders();

        CollectionAssert.AreEqual(new[] { "First folder (2)", "Alpha", "Beta", "Second folder (2)", "|", "Gamma" }, Listed(harness));
        Assert.AreEqual("Alpha", harness.Tab.Selected?.Name);
        Assert.AreEqual("Things (5)", harness.Browser.TitleText.Text, "A closed folder's records count.");
    }

    [TestMethod]
    public void WithFolders_TheKeysAndControlA_PassOverClosedFolders()
    {
        var harness = InFolders();
        harness.ClickRow("Beta");

        harness.Press(Keys.Down);
        Assert.AreEqual("Gamma", harness.Tab.Selected?.Name);

        harness.Press(Keys.LeftControl, Keys.A);
        CollectionAssert.AreEqual(new[] { "Alpha", "Beta", "Gamma" }, harness.SelectedNames);
    }

    [TestMethod]
    public void WithFolders_GoingToARecord_OpensItsFolder_WithNoRowPinned()
    {
        var harness = InFolders();

        Assert.IsTrue(harness.Tab.TrySelectRecord(Record(harness, "Epsilon").Id));
        harness.Frame();

        CollectionAssert.AreEqual(new[] { "First folder (2)", "Alpha", "Beta", "Second folder (2)", "Delta", "Epsilon", "|", "Gamma" }, Listed(harness));
        Assert.AreEqual("Epsilon", harness.Tab.Selected?.Name);
    }

    [TestMethod]
    public void WithFolders_GoingToThePinnedRecord_ScrollsToItsRow()
    {
        var harness = InFolders();
        var filler = Enumerable.Range(0, 80).Select(static index => new TestRecord($"Filler {index}")).ToList();
        harness.Tab.Records.AddRange(filler);
        foreach (var record in filler)
        {
            harness.Tab.InFolders!.Assign(record.Id, SecondFolderId);
        }

        harness.ClickRow("Beta");
        harness.Tab.TrySelectRecord(filler[^1].Id);
        harness.Frame();
        harness.Press(Keys.Left);
        Assert.AreEqual(filler[^1].Name, Listed(harness)[0], "Pinned above its closed folder.");

        harness.Tab.TrySelectRecord(filler[^1].Id);
        harness.Frame();

        var list = harness.Browser.ChildElements.Last();
        var row = harness.RowOf(filler[^1].Name).Rectangle;
        Assert.IsTrue(row.Top >= list.Rectangle.Top && row.Bottom <= list.Rectangle.Bottom, $"The row {row} shows in the list {list.Rectangle}.");
    }

    [TestMethod]
    public void WithFolders_ClosingTheSelectedRecordsFolder_PinsIt_AndLeftAndRightCloseAndOpenIt()
    {
        var harness = InFolders();
        harness.ClickRow("Beta");

        harness.Press(Keys.Left);
        CollectionAssert.AreEqual(new[] { "Beta", "First folder (2)", "Second folder (2)", "|", "Gamma" }, Listed(harness));
        Assert.AreEqual("Beta", harness.Tab.Selected?.Name);

        harness.Press(Keys.Right);
        CollectionAssert.AreEqual(new[] { "First folder (2)", "Alpha", "Beta", "Second folder (2)", "|", "Gamma" }, Listed(harness));

        harness.Click(Heading(harness, FirstFolderId).Rectangle.Center);
        CollectionAssert.AreEqual(new[] { "Beta", "First folder (2)", "Second folder (2)", "|", "Gamma" }, Listed(harness));
    }

    [TestMethod]
    public void WithFolders_ASearchOpensThoseWithAMatch_AndClearingItOpensTheSelectedRecordsFolder()
    {
        var harness = InFolders();

        Search(harness, "psil");
        CollectionAssert.AreEqual(new[] { "Alpha", "Second folder (1 of 2)", "Epsilon" }, Listed(harness));
        StringAssert.StartsWith(harness.Browser.TitleText.Text, "Things (1 of 5)");

        harness.ClickRow("Epsilon");
        harness.Click(Heading(harness, SecondFolderId).Rectangle.Center);
        CollectionAssert.AreEqual(new[] { "Epsilon", "Second folder (1 of 2)" }, Listed(harness), "Closed by hand while narrowed.");
        StringAssert.StartsWith(harness.Browser.TitleText.Text, "Things (1 of 5)");

        Search(harness, string.Empty);
        CollectionAssert.AreEqual(new[] { "First folder (2)", "Alpha", "Beta", "Second folder (2)", "Delta", "Epsilon", "|", "Gamma" }, Listed(harness));
    }

    [TestMethod]
    public void WithFolders_ClosingAndOpeningTheTab_KeepsTheOpenFolders()
    {
        var harness = InFolders();
        harness.Tab.TrySelectRecord(Record(harness, "Delta").Id);
        harness.Frame();
        harness.Click(Heading(harness, FirstFolderId).Rectangle.Center);

        harness.Tab.OpenAgain();
        harness.Frame();

        CollectionAssert.AreEqual(new[] { "First folder (2)", "Second folder (2)", "Delta", "Epsilon", "|", "Gamma" }, Listed(harness));
        Assert.AreEqual("Delta", harness.Tab.Selected?.Name);
    }

    [TestMethod]
    public void WithFolders_AFolderChangedElsewhere_ShowsOnTheNextUpdate()
    {
        var harness = InFolders();

        harness.Tab.InFolders!.Assign(Record(harness, "Gamma").Id, FirstFolderId);
        harness.Frame();

        CollectionAssert.AreEqual(new[] { "First folder (3)", "Alpha", "Beta", "Gamma", "Second folder (2)" }, Listed(harness));
    }

    [TestMethod]
    public void WithFolders_ARowDraggedOntoAHeading_MovesThere()
    {
        var harness = InFolders();

        harness.Drag(harness.RowOf("Gamma").Rectangle.Center, Heading(harness, SecondFolderId).Rectangle.Center);

        Assert.AreEqual(SecondFolderId, harness.Tab.InFolders!.FolderOf(Record(harness, "Gamma").Id)?.Id);
        Assert.AreEqual("Gamma", harness.Tab.Selected?.Name);
    }

    [TestMethod]
    public void WithFolders_ARowsMenu_EndsWithTheFolderOptions()
    {
        var harness = InFolders();

        harness.RightClick(harness.RowOf("Alpha").Rectangle.Center);
        var labels = harness.Layers[UiLayer.ContextMenu].SelectMany(LabelsIn).ToList();

        CollectionAssert.Contains(labels, "Delete");
        CollectionAssert.Contains(labels, "Move to folder...");
        CollectionAssert.Contains(labels, "Remove from First folder");
    }

    private static IEnumerable<string> LabelsIn(Element element) =>
        element.ChildElements.SelectMany(static child => child is Label label ? [label.Text] : LabelsIn(child));
}
