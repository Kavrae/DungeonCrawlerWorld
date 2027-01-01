using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI;
using UIEngine.UI.Folders;

namespace Cadence.Tests.UIEngine;

[TestClass]
[DoNotParallelize]
public sealed class FolderedListTests
{
    private const float RowHeight = 24f;

    private sealed class Host
    {
        public Host(params string[] items)
        {
            Harness.Pool.RegisterFactory(() => new TextDivider(TestElementServices.For(Harness.Pool, TestFonts.Shared)));
            Edits = new DirectListFolderEdits<string>(Folders);
            Window = Harness.Pool.CreateElement<Window>(null, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
                Layout = new ElementLayoutOptions { RelativePosition = new Vector2(100, 100), Size = new Vector2(300, 200), MaximumSize = new Vector2(300, 200), DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserScrollVertical = true },
            });
            Window.ContentPadding = Vector2.Zero;
            Window.Initialize();
            Harness.Layers.Add(UiLayer.DynamicHud, Window);
            List = new FolderedList<string, string>(Harness.Pool, Window, Folders, static item => item, (parent, item, width, indent) =>
            {
                Indents[item] = indent;
                return Harness.Pool.CreateElement<Window>(parent, new ElementOptions
                {
                    Layout = new ElementLayoutOptions { Size = new Vector2(width, RowHeight), DisplayMode = ElementDisplayMode.Fixed },
                    Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
                });
            });
            List.SetItems(items);
        }

        public ControlTestHarness Harness { get; } = new();

        public ListFolders<string> Folders { get; } = new();

        public DirectListFolderEdits<string> Edits { get; }

        public Window Window { get; }

        public FolderedList<string, string> List { get; }

        public Dictionary<string, float> Indents { get; } = [];

        public string[] Shown => [.. List.ShownItems];

        public void ClickHeader(Guid folderId)
        {
            Harness.Click(List.HeaderOf(folderId)!);
            List.Update();
        }

        public string[] Headings => [.. Window.ChildElements.OfType<ListFolderHeader>().Select(static header => $"{(header.IsOpen ? "-" : "+")} {header.Folder.Name} {header.CountText}")];
    }

    [TestMethod]
    public void Folders_AreListedByName_EmptyOnesToo_WithTheOtherItemsBelow()
    {
        var host = new Host("a", "b", "c", "d");
        var second = host.Edits.Create("Second", ["c", "a"]);
        host.Edits.Create("Empty", []);
        host.List.SetOpen(second, true);
        host.List.Update();

        CollectionAssert.AreEqual(new[] { "+ Empty (0)", "- Second (2)" }, host.Headings);
        CollectionAssert.AreEqual(new[] { "a", "c", "b", "d" }, host.Shown, "In the list's own order, not the order they were added in.");
        Assert.IsGreaterThan(host.List.RowOf("c")!.Rectangle.Top, host.List.RowOf("b")!.Rectangle.Top);
        Assert.AreEqual(FolderedList<string, string>.FolderIndent, host.Indents["a"]);
        Assert.AreEqual(0f, host.Indents["b"]);
        Assert.HasCount(1, host.Window.ChildElements.OfType<TextDivider>().ToList());
    }

    [TestMethod]
    public void AListWithNoFolders_HasNoHeadingOrLine()
    {
        var host = new Host("a", "b");
        host.List.Update();

        Assert.HasCount(2, host.Window.ChildElements);
    }

    [TestMethod]
    public void ClickingAHeadingsName_OpensAndClosesIt()
    {
        var host = new Host("a", "b");
        var folder = host.Edits.Create("Folder", ["a"]);
        host.List.Update();
        CollectionAssert.AreEqual(new[] { "b" }, host.Shown);
        Assert.IsNull(host.List.RowOf("a"));

        host.ClickHeader(folder);
        CollectionAssert.AreEqual(new[] { "a", "b" }, host.Shown);
        Assert.IsNotNull(host.List.RowOf("a"));

        host.ClickHeader(folder);
        CollectionAssert.AreEqual(new[] { "b" }, host.Shown);
    }

    [TestMethod]
    public void OpeningAFolder_KeepsItsHeadingWhereItWas()
    {
        var items = Enumerable.Range(0, 60).Select(static index => $"item {index:00}").ToArray();
        var host = new Host(items);
        host.Edits.Create("A", items[..30]);
        var second = host.Edits.Create("B", items[30..]);
        host.List.OpenAll();
        host.List.SetOpen(second, false);
        host.List.Update();
        host.List.RevealFolder(second);
        host.List.Update();
        var top = host.List.HeaderOf(second)!.Rectangle.Top;
        Assert.IsGreaterThan(0f, host.Window.ScrollOffset.Y);

        host.ClickHeader(second);

        Assert.IsTrue(host.List.IsOpen(second));
        Assert.AreEqual(top, host.List.HeaderOf(second)!.Rectangle.Top);
    }

    [TestMethod]
    public void Rows_AreAsWideAsTheListLeavesThem_OnceItScrolls()
    {
        var host = new Host([.. Enumerable.Range(0, 40).Select(static index => $"item {index}")]);
        host.List.Update();
        host.List.Update();

        Assert.IsLessThan(300f, host.Window.ContentSize.X);
        Assert.AreEqual(host.Window.ContentSize.X, host.List.RowOf("item 0")!.CurrentSize.X);
    }

    [TestMethod]
    public void WhileNarrowed_FoldersWithAMatchAreOpen_AndWhatWasOpenComesBack()
    {
        var host = new Host("apple", "avocado", "banana", "cherry");
        var first = host.Edits.Create("First", ["apple", "banana"]);
        var second = host.Edits.Create("Second", ["cherry"]);
        host.List.SetOpen(second, true);

        host.List.SetItems(["apple", "avocado", "banana", "cherry"], static item => item.StartsWith('a'));
        host.List.Update();
        CollectionAssert.AreEqual(new[] { "- First (1 of 2)" }, host.Headings);
        CollectionAssert.AreEqual(new[] { "apple", "avocado" }, host.Shown);

        host.ClickHeader(first);
        CollectionAssert.AreEqual(new[] { "avocado" }, host.Shown, "A folder can be closed while the list is narrowed.");

        host.List.SetItems(["apple", "avocado", "banana", "cherry"]);
        host.List.Update();
        CollectionAssert.AreEqual(new[] { "+ First (2)", "- Second (1)" }, host.Headings);
    }

    [TestMethod]
    public void WhetherAnyFolderIsOpenOrClosed_FollowsTheFoldersShown()
    {
        var host = new Host("a", "b");
        Assert.IsFalse(host.List.HasClosedFolder || host.List.HasOpenFolder);

        var first = host.Edits.Create("First", ["a"]);
        host.Edits.Create("Second", ["b"]);
        Assert.IsTrue(host.List.HasClosedFolder && !host.List.HasOpenFolder);
        host.List.SetOpen(first, true);
        Assert.IsTrue(host.List.HasClosedFolder && host.List.HasOpenFolder);
        host.List.OpenAll();
        Assert.IsTrue(!host.List.HasClosedFolder && host.List.HasOpenFolder);
    }

    [TestMethod]
    public void ItemsMovedOrFoldersDeleted_AreListedOnTheNextUpdate_AndAnUndoneFolderIsStillOpen()
    {
        var host = new Host("a", "b");
        var folder = host.Edits.Create("Folder", ["a"]);
        host.List.OpenAll();
        host.List.Update();

        host.Edits.Delete(folder);
        host.List.Update();
        Assert.IsEmpty(host.Headings);
        CollectionAssert.AreEqual(new[] { "a", "b" }, host.Shown);

        host.Folders.Put(new ListFolder(folder, "Folder"));
        host.Folders.Assign("b", folder);
        host.List.Update();
        CollectionAssert.AreEqual(new[] { "- Folder (1)" }, host.Headings);
        CollectionAssert.AreEqual(new[] { "b", "a" }, host.Shown);
    }
}

[TestClass]
public sealed class ListFolderMenuTests
{
    private sealed class View : IFolderedListView
    {
        public List<Guid> Revealed { get; } = [];

        public bool HasClosedFolder { get; set; } = true;

        public bool HasOpenFolder { get; set; } = true;

        public void OpenAll() { }

        public void CloseAll() { }

        public void RevealFolder(Guid folderId) => Revealed.Add(folderId);
    }

    private readonly ListFolders<string> _folders = new();
    private readonly View _view = new();
    private readonly DirectListFolderEdits<string> _edits;
    private readonly ListFolderMenu<string> _menu;
    private (TextEntryRequest Request, Action<string> Saved)? _asked;

    public ListFolderMenuTests()
    {
        _edits = new DirectListFolderEdits<string>(_folders);
        _menu = new ListFolderMenu<string>(_folders, _edits, _view, (request, saved) => _asked = (request, saved));
    }

    private static string[] Labels(IEnumerable<DropdownOption> options) => [.. options.Select(static option => option.Label.Text)];

    [TestMethod]
    public void AnItemInNoFolder_IsAdded_WithNewFirst()
    {
        var walls = _edits.Create("Walls", []);
        _edits.Create("Floors", []);

        var options = _menu.OptionsForItems(["a"]);

        CollectionAssert.AreEqual(new[] { "Add to folder..." }, Labels(options));
        CollectionAssert.AreEqual(new[] { "New...", "Floors", "Walls" }, Labels(options[0].Submenu!));
        options[0].Submenu![2].OnSelect();
        Assert.AreEqual(walls, _folders.FolderOf("a")?.Id);
    }

    [TestMethod]
    public void AnItemInAFolder_IsMovedOrRemoved_AndNotToWhereItIs()
    {
        _edits.Create("Walls", ["a"]);
        _edits.Create("Floors", []);

        var options = _menu.OptionsForItems(["a"]);

        CollectionAssert.AreEqual(new[] { "Move to folder...", "Remove from Walls" }, Labels(options));
        CollectionAssert.AreEqual(new[] { "New...", "Floors" }, Labels(options[0].Submenu!.Where(static option => option.Enabled)));
        options[1].OnSelect();
        Assert.IsNull(_folders.FolderOf("a"));
    }

    [TestMethod]
    [DataRow(new[] { "a", "b" }, "Remove from folders", 3)]
    [DataRow(new[] { "a", "loose" }, "Remove from Walls", 3)]
    [DataRow(new[] { "a", "c" }, "Remove from Walls", 2)]
    public void SeveralItems_AreActedOnTogether(string[] keys, string removeLabel, int enabledDestinations)
    {
        _edits.Create("Walls", ["a", "c"]);
        _edits.Create("Floors", ["b"]);

        var options = _menu.OptionsForItems(keys);

        CollectionAssert.AreEqual(new[] { "Move to folder...", removeLabel }, Labels(options));
        Assert.AreEqual(enabledDestinations, options[0].Submenu!.Count(static option => option.Enabled));
        options[1].OnSelect();
        Assert.IsTrue(keys.All(key => _folders.FolderOf(key) is null));
    }

    [TestMethod]
    [DataRow(true, false, new[] { "New Folder...", "Open All" })]
    [DataRow(false, true, new[] { "New Folder...", "Close All" })]
    [DataRow(false, false, new[] { "New Folder..." })]
    public void OpenAllAndCloseAll_AreOfferedOnlyWhenTheyWouldDoSomething(bool hasClosed, bool hasOpen, string[] expected)
    {
        (_view.HasClosedFolder, _view.HasOpenFolder) = (hasClosed, hasOpen);

        CollectionAssert.AreEqual(expected, Labels(_menu.OptionsForEmptySpace()));
    }

    [TestMethod]
    public void New_AsksForAName_ThenPutsTheItemsInTheNewFolder()
    {
        _edits.Create("Walls", ["a"]);

        _menu.OptionsForItems(["a", "b"])[0].Submenu![0].OnSelect();
        var (request, saved) = _asked!.Value;
        Assert.IsTrue(request.IsSingleLine);
        Assert.IsNotNull(request.ProblemOf!("walls"));
        Assert.IsNull(request.ProblemOf("Doors"));
        saved(" Doors ");

        Assert.AreEqual("Doors", _folders.FolderOf("a")?.Name);
        Assert.AreEqual("Doors", _folders.FolderOf("b")?.Name);
        CollectionAssert.AreEqual(new[] { _folders.FolderOf("a")!.Id }, _view.Revealed);
    }

    [TestMethod]
    public void AHeading_OffersRenameAndDelete_AndEmptySpaceDoesnt()
    {
        var walls = _edits.Create("Walls", ["a"]);

        var options = _menu.OptionsForHeading(walls);
        CollectionAssert.AreEqual(new[] { "New Folder...", "Rename...", "Delete", "Open All", "Close All" }, Labels(options));
        CollectionAssert.AreEqual(new[] { "New Folder...", "Open All", "Close All" }, Labels(_menu.OptionsForEmptySpace()));

        options[1].OnSelect();
        Assert.AreEqual("Walls", _asked!.Value.Request.InitialText);
        Assert.IsNull(_asked.Value.Request.ProblemOf!("walls"), "Its own name in another case is allowed.");
        _asked.Value.Saved("Doors");
        Assert.AreEqual("Doors", _folders.Find(walls)?.Name);

        options[2].OnSelect();
        Assert.IsNull(_folders.FolderOf("a"));
        Assert.IsEmpty(_folders.InNameOrder);
    }
}

[TestClass]
[DoNotParallelize]
public sealed class TextEntryDialogNameTests
{
    [TestMethod]
    public void ARefusedText_DisablesSaveAndEnter_AndSaysWhyOnceTyped()
    {
        var harness = new ControlTestHarness();
        string? saved = null;
        var box = TextEntryDialog.Show(harness.Pool, harness.Layers, ControlTestHarness.ScreenBounds,
            new TextEntryRequest("New folder", "Name") { IsSingleLine = true, ProblemOf = static text => text.Length == 0 ? "Blank." : text == "Walls" ? "Taken." : null }, text => saved = text);
        harness.Input.FocusElement(box);
        harness.Frame();
        var dialog = harness.Layers[UiLayer.DynamicHud].OfType<ModalDialog>().Single();
        string Problem() => dialog.Body.ChildElements.OfType<Label>().Last().Text;

        Assert.IsFalse(dialog.Buttons[0].Enabled);
        Assert.AreEqual("", Problem(), "An empty dialog doesn't open complaining.");

        harness.Type("Walls");
        Assert.AreEqual("Taken.", Problem());
        harness.Press(Keys.Enter);
        Assert.IsNull(saved);
        Assert.IsTrue(harness.Layers[UiLayer.DynamicHud].Contains(dialog));

        harness.Type("2");
        Assert.AreEqual("", Problem());
        Assert.IsTrue(dialog.Buttons[0].Enabled);
        harness.Press(Keys.Enter);
        Assert.AreEqual("Walls2", saved);
        Assert.IsFalse(harness.Layers[UiLayer.DynamicHud].Contains(dialog));
    }

    [TestMethod]
    public void ATextRefusedOnlySinceItWasTyped_IsntSavedByTheButton()
    {
        var harness = new ControlTestHarness();
        string? saved = null;
        var isTaken = false;
        var box = TextEntryDialog.Show(harness.Pool, harness.Layers, ControlTestHarness.ScreenBounds,
            new TextEntryRequest("New folder", "Name") { IsSingleLine = true, ProblemOf = _ => isTaken ? "Taken." : null }, text => saved = text);
        harness.Input.FocusElement(box);
        harness.Frame();
        harness.Type("Walls");
        var dialog = harness.Layers[UiLayer.DynamicHud].OfType<ModalDialog>().Single();
        Assert.IsTrue(dialog.Buttons[0].Enabled);

        isTaken = true;
        harness.Click(dialog.Buttons[0]);

        Assert.IsNull(saved);
        Assert.IsTrue(harness.Layers[UiLayer.DynamicHud].Contains(dialog));
        Assert.AreEqual("Taken.", dialog.Body.ChildElements.OfType<Label>().Last().Text);
        Assert.IsFalse(dialog.Buttons[0].Enabled);
    }
}
