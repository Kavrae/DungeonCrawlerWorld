using Builders.Browsing;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Bootstrap;
using UIEngine.Fonts;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI;
using UIEngine.UI.Folders;
using UIEngine.TileMaps;

namespace Workshop.Tests.Browsing;

[TestClass]
[DoNotParallelize]
public sealed partial class RecordBrowserKeysTests
{
    private static readonly Vector2 ScreenSize = new(1600, 900);

    private static readonly FontService SharedFonts = TestFonts.Shared;

    private const float PreviewContentHeight = 600f;

    private sealed class TestRecord(string name)
    {
        public Guid Id { get; } = Guid.NewGuid();

        public string Name { get; } = name;

        public bool CanDelete { get; init; } = true;
    }

    /// <summary>A browser over two headed sections, with an inspector holding three tab stops, a Delete command refused for a record that can't be deleted, and New.</summary>
    private sealed class TestTab : RecordBrowserTab<TestRecord, Window>
    {
        public List<TestRecord> Records { get; } =
        [
            new("Alpha"), new("Beta"), new("Gamma") { CanDelete = false },
            new("Delta"), new("Epsilon"),
        ];

        public List<TestRecord> Deleted { get; } = [];

        public List<TestRecord> Copied { get; } = [];

        public List<Element> InspectorTabStops { get; } = [];

        public override string Title => "Things";

        protected override string BrowserTitle => $"Things ({Records.Count})";

        protected override string SearchGhostText => "Search";

        protected override string PreviewTitle => "Preview";

        protected override bool HasInspector => true;

        protected override string? NewRecordLabel => "New";

        protected override IEnumerable<TestRecord> AllRecords => Records;

        protected override Guid IdOf(TestRecord record) => record.Id;

        public TestRecord? Selected => SelectedRecord;

        public IReadOnlyList<TestRecord> SelectedAll => SelectedRecords;

        public TestRecord? InspectorRecord { get; private set; }

        public bool OneAtATime { get; set; }

        public bool OffersSetCommands { get; set; } = true;

        public ListFolders<Guid>? InFolders { get; set; }

        protected override RecordBrowserFolders? Folders => InFolders is { } folders ? new RecordBrowserFolders(folders, new DirectListFolderEdits<Guid>(folders)) : null;

        public HashSet<string> HiddenNames { get; } = [];

        public void Relist() => RefreshRows();

        public void OpenAgain() => Reopen();

        protected override bool SelectsOneRecord => OneAtATime;

        protected override IReadOnlyList<RecordCommand> CommandsFor(IReadOnlyList<TestRecord> records) =>
            !OffersSetCommands ? []
            : [new RecordCommand("Delete", $"Delete {records.Count}.", records.All(static record => record.CanDelete), () =>
            {
                Deleted.AddRange(records);
                Records.RemoveAll(records.Contains);
                RefreshRows();
            }) { Key = Keys.Delete }];

        protected override IReadOnlyList<RecordBrowserSection<TestRecord>> BuildSections(string search) =>
        [
            new("First", [.. Records.Take(3).Where(record => IsListed(record, search))]),
            new("Second", [.. Records.Skip(3).Where(record => IsListed(record, search))]),
        ];

        private bool IsListed(TestRecord record, string search) =>
            !HiddenNames.Contains(record.Name) && record.Name.Contains(search, StringComparison.OrdinalIgnoreCase);

        protected override RecordRowAppearance AppearanceOf(TestRecord record) => new(record.Name, null, "?", Color.White);

        protected override void ShowInPreview(Window preview, TestRecord record, float contentWidth)
        {
            var pool = Context.UiEngine.ElementPoolService;
            pool.CloseAllChildren(preview);
            var tallContent = pool.CreateElement<Window>(preview, new ElementOptions
            {
                Layout = new ElementLayoutOptions { Size = new Vector2(contentWidth - 40, PreviewContentHeight), DisplayMode = ElementDisplayMode.Fixed },
            });
            preview.AddChild(tallContent);
        }

        protected override TestRecord? CreateNewRecord()
        {
            var created = new TestRecord("New");
            Records.Add(created);
            return created;
        }

        protected override IReadOnlyList<RecordCommand> CommandsFor(TestRecord record) =>
        [
            new RecordCommand("Duplicate", "Copy it.", true, () => { }),
            new RecordCommand("Copy", "Copy it to the clipboard.", true, () => Copied.Add(record)) { Key = Keys.C, KeyModifiers = KeyModifiers.Control },
            new RecordCommand("Delete", record.CanDelete ? "Delete it." : "Can't delete: something names it", record.CanDelete, () =>
            {
                Deleted.Add(record);
                Records.Remove(record);
                RefreshRows();
            }) { Key = Keys.Delete },
        ];

        protected override void ShowInInspector(Window inspector, TestRecord record)
        {
            InspectorRecord = record;
            var pool = Context.UiEngine.ElementPoolService;
            pool.CloseAllChildren(inspector);
            InspectorTabStops.Clear();
            InspectorTabStops.Add(Add<TextBox>(inspector, pool));
            InspectorTabStops.Add(Add<Toggle>(inspector, pool));
            InspectorTabStops.Add(Add<TextBox>(inspector, pool));
        }

        private static T Add<T>(Window inspector, ElementPoolService pool)
            where T : Element
        {
            var control = pool.CreateElement<T>(inspector, new ElementOptions
            {
                Layout = new ElementLayoutOptions { Size = new Vector2(200, 24), DisplayMode = ElementDisplayMode.Fixed },
            });
            inspector.AddChild(control);
            return control;
        }
    }

    private sealed class RecordingStatus : IWorkshopStatus
    {
        public List<string> Messages { get; } = [];

        public void Show(string message) => Messages.Add(message);
    }

    private sealed class Harness
    {
        private KeyboardState _keyboard;
        private MouseState _mouse;

        public Harness(Action<TestTab>? prepare = null)
        {
            prepare?.Invoke(Tab);
            var render = new UiRenderService();
            var pool = new ElementPoolService();
            var sprites = new SpriteSheetService(null, "Spritesheets", SpriteManifestResolver.Load(Path.Combine(AppContext.BaseDirectory, "Definitions", "Master", SpriteFormat.SpriteManifest.FileName), global::Presentation.MapRendering.GameMapView.PlacementRules));
            var uiEngine = new UiEngineContext(SharedFonts, TestTextColors.Empty, null!, null!, render, sprites, pool);
            Layers = new UiLayerStack();
            var dropdowns = new DropdownController(pool, render) { ScreenBoundsOverrideForTests = new Rectangle(0, 0, (int)ScreenSize.X, (int)ScreenSize.Y) };
            var contextMenus = new ContextMenuController(dropdowns);
            uiEngine.RegisterFrameworkElementFactories(contextMenus);
            dropdowns.Initialize(Layers);
            pool.RegisterFactory(() => new WorkshopBottomPanel(uiEngine.ElementServices));
            var pointerState = new PointerState();
            Input = new UiInputController(Layers, ScreenSize, pointerState, [], [], dropdowns) { StartTextInput = static () => { }, StopTextInput = static () => { } };

            var navigator = new TabNavigator([Tab], _ => { }, Status);
            var bottomPanel = pool.CreateElement<WorkshopBottomPanel>(null, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
                Layout = new ElementLayoutOptions { Size = new Vector2(800, 200), DisplayMode = ElementDisplayMode.Fixed },
            });
            bottomPanel.Configure(navigator, contextMenus);
            bottomPanel.Initialize();

            Tab.Open(new WorkshopTabContext(uiEngine, Layers, contextMenus, Status, Input, navigator, bottomPanel, pointerState), new Rectangle(0, 30, (int)ScreenSize.X, (int)ScreenSize.Y - 30));
            Frame();
        }

        public TestTab Tab { get; } = new();

        public RecordingStatus Status { get; } = new();

        public UiLayerStack Layers { get; }

        public UiInputController Input { get; }

        public void Frame()
        {
            Input.Update(_keyboard, _mouse);
            foreach (var layer in UiLayerStack.LayersAscending())
            {
                foreach (var element in Layers[layer].ToArray())
                {
                    element.Update(new GameTime());
                }
            }

            Tab.Update(new GameTime());
        }

        public void Press(params Keys[] keys)
        {
            _keyboard = new KeyboardState(keys);
            Frame();
            _keyboard = new KeyboardState();
            Frame();
        }

        /// <summary>Clicks at position with heldKeys down from before the press until after the release.</summary>
        public void Click(Point position, params Keys[] heldKeys)
        {
            _keyboard = new KeyboardState(heldKeys);
            _mouse = new MouseState(position.X, position.Y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
            Frame();
            _mouse = new MouseState(position.X, position.Y, 0, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
            Frame();
            _mouse = new MouseState(position.X, position.Y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
            Frame();
            _keyboard = new KeyboardState();
            Frame();
        }

        /// <summary>Holds the button from one place to the other long enough for the drag to begin, then lets go.</summary>
        public void Drag(Point from, Point to)
        {
            _mouse = new MouseState(from.X, from.Y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
            Frame();
            _mouse = new MouseState(from.X, from.Y, 0, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
            Frame();
            _mouse = new MouseState(to.X, to.Y, 0, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
            for (var frame = 0; frame < 30; frame++)
            {
                Frame();
            }

            _mouse = new MouseState(to.X, to.Y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
            Frame();
            Frame();
        }

        public void RightClick(Point position)
        {
            _mouse = new MouseState(position.X, position.Y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
            Frame();
            _mouse = new MouseState(position.X, position.Y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Pressed, ButtonState.Released, ButtonState.Released);
            Frame();
            _mouse = new MouseState(position.X, position.Y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
            Frame();
        }

        /// <summary>The labels of the command bar's buttons, left to right.</summary>
        public string[] CommandLabels => [.. CommandButtons.Select(static button => button.ChildElements.OfType<Label>().Single().Text.ToString())];

        public IEnumerable<Button> CommandButtons => Layers[UiLayer.Base].OfType<Window>()
            .Where(window => window.ChildElements.OfType<Button>().Any() && window.TitleText.Text.Length == 0)
            .SelectMany(window => window.ChildElements.OfType<Button>());

        public string[] EnabledCommandLabels => [.. CommandButtons.Where(static button => button.Enabled).Select(static button => button.ChildElements.OfType<Label>().Single().Text.ToString())];

        public Window Browser => Layers[UiLayer.Base].OfType<Window>().First(window => window.TitleText.Text.StartsWith("Things", StringComparison.Ordinal));

        public Window Preview => Layers[UiLayer.Base].OfType<Window>().First(window => window.TitleText == "Preview");

        public Window Inspector => Layers[UiLayer.Base].OfType<Window>().First(window => window.TitleText == "Inspector");

        /// <summary>The browser's row showing name.</summary>
        public Element RowOf(string name) => Browser.ChildElements.Last().ChildElements.First(row => row.ChildElements.OfType<Label>().Any(label => label.Text == name));

        public TextBox SearchBox => Browser.ChildElements.OfType<TextBox>().Single();

        public void ClickRow(string name, params Keys[] heldKeys) => Click(RowOf(name).Rectangle.Center, heldKeys);

        public string[] SelectedNames => [.. Tab.SelectedAll.Select(static record => record.Name)];
    }

    [TestMethod]
    public void ShiftClickThenControlClick_SelectsTheExpectedRows_AndTheFocusedOneIsShown()
    {
        var harness = new Harness();
        harness.ClickRow("Alpha");
        harness.ClickRow("Delta", Keys.LeftShift);
        CollectionAssert.AreEqual(new[] { "Alpha", "Beta", "Gamma", "Delta" }, harness.SelectedNames, "The range crosses the heading between sections.");

        harness.ClickRow("Beta", Keys.LeftControl);

        CollectionAssert.AreEqual(new[] { "Alpha", "Gamma", "Delta" }, harness.SelectedNames);
        Assert.AreEqual("Beta", harness.Tab.InspectorRecord?.Name, "The inspector shows the focused record, selected or not.");
        StringAssert.EndsWith(harness.Browser.TitleText.Text, " -- 3 selected");
    }

    [TestMethod]
    public void ShiftExtends_ControlMovesTheFocus_ControlSpaceToggles_ControlASelectsAll_EscapeKeepsOne()
    {
        var harness = new Harness();
        harness.ClickRow("Beta");

        harness.Press(Keys.LeftShift, Keys.Down);
        harness.Press(Keys.LeftShift, Keys.Down);
        CollectionAssert.AreEqual(new[] { "Beta", "Gamma", "Delta" }, harness.SelectedNames);

        harness.Press(Keys.LeftControl, Keys.Down);
        Assert.AreEqual("Epsilon", harness.Tab.Selected?.Name);
        Assert.AreEqual("Epsilon", harness.Tab.InspectorRecord?.Name);
        CollectionAssert.AreEqual(new[] { "Beta", "Gamma", "Delta" }, harness.SelectedNames, "Ctrl moves the focus only.");

        harness.Press(Keys.LeftControl, Keys.Space);
        CollectionAssert.AreEqual(new[] { "Beta", "Gamma", "Delta", "Epsilon" }, harness.SelectedNames);

        harness.Press(Keys.LeftControl, Keys.A);
        Assert.HasCount(5, harness.Tab.SelectedAll);

        harness.Press(Keys.Escape);
        CollectionAssert.AreEqual(new[] { "Epsilon" }, harness.SelectedNames);
    }

    [TestMethod]
    public void ASelectedRecordTheListHides_StaysSelected_AndIsCountedHidden_AndOnlyTheFocusedOneIsPinned()
    {
        var harness = new Harness();
        harness.ClickRow("Alpha");
        harness.ClickRow("Gamma", Keys.LeftShift);

        harness.Tab.HiddenNames.Add("Beta");
        harness.Tab.Relist();

        StringAssert.EndsWith(harness.Browser.TitleText.Text, " -- 3 selected, 1 hidden");
        CollectionAssert.AreEqual(new[] { "Alpha", "Gamma", "Beta" }, harness.SelectedNames, "Hidden ones come last.");
        Assert.IsFalse(harness.Browser.ChildElements.Last().ChildElements.Any(row => row.ChildElements.OfType<Label>().Any(label => label.Text == "Beta")), "Beta isn't focused, so it isn't pinned.");

        harness.Tab.HiddenNames.Add("Gamma");
        harness.Tab.Relist();

        Assert.IsNotNull(harness.RowOf("Gamma"), "The focused record is pinned above the list.");
        StringAssert.EndsWith(harness.Browser.TitleText.Text, " -- 3 selected, 2 hidden");
    }

    [TestMethod]
    public void WhileSeveralAreSelected_TheBarAndDeleteActOnThemAll()
    {
        var harness = new Harness();
        harness.ClickRow("Delta");
        harness.ClickRow("Epsilon", Keys.LeftShift);

        CollectionAssert.AreEqual(new[] { "Delete", "Duplicate", "Copy" }, harness.CommandLabels, "The set's commands first, then each the set has none of.");
        CollectionAssert.AreEqual(new[] { "Delete" }, harness.EnabledCommandLabels, "Duplicate acts on one record, so it is disabled.");

        harness.Press(Keys.Delete);

        CollectionAssert.AreEquivalent(new[] { "Delta", "Epsilon" }, harness.Tab.Deleted.Select(static record => record.Name).ToArray());
    }

    [TestMethod]
    public void AFocusThatIsntSelected_IsNeverActedOn()
    {
        var harness = new Harness();
        harness.ClickRow("Alpha");
        harness.Press(Keys.LeftControl, Keys.Down);
        Assert.AreEqual("Beta", harness.Tab.Selected?.Name);

        harness.Press(Keys.Delete);
        CollectionAssert.AreEqual(new[] { "Alpha" }, harness.Tab.Deleted.Select(static record => record.Name).ToArray(), "Delete acts on the one selected, not the focus.");

        harness.ClickRow("Delta");
        harness.ClickRow("Delta", Keys.LeftControl);
        Assert.IsEmpty(harness.SelectedNames);
        Assert.IsEmpty(harness.EnabledCommandLabels, "With nothing selected, nothing can be acted on.");

        harness.Press(Keys.Delete);
        Assert.HasCount(1, harness.Tab.Deleted);
    }

    [TestMethod]
    public void SelectedRecordsTheTabNoLongerHolds_AreLetGo_TheFocusStayingPinned()
    {
        var harness = new Harness();
        harness.ClickRow("Delta");
        harness.ClickRow("Epsilon", Keys.LeftShift);

        harness.Tab.Records.RemoveAll(static record => record.Name is "Delta" or "Epsilon");
        harness.Tab.Relist();

        Assert.IsEmpty(harness.SelectedNames);
        Assert.AreEqual("Epsilon", harness.Tab.Selected?.Name);
        Assert.IsNotNull(harness.RowOf("Epsilon"), "The focused record stays pinned.");

        harness.Press(Keys.LeftControl, Keys.A);
        CollectionAssert.AreEqual(new[] { "Alpha", "Beta", "Gamma" }, harness.SelectedNames);
    }

    [TestMethod]
    public void ATabDoingNothingToSeveral_ShowsTheFocusedRecordsCommandsDisabled()
    {
        var harness = new Harness();
        harness.Tab.OffersSetCommands = false;
        harness.ClickRow("Delta");
        harness.ClickRow("Epsilon", Keys.LeftShift);

        CollectionAssert.AreEqual(new[] { "Duplicate", "Copy", "Delete" }, harness.CommandLabels);
        Assert.IsEmpty(harness.EnabledCommandLabels);

        harness.Press(Keys.Delete);
        Assert.IsEmpty(harness.Tab.Deleted, "Delete acts on every selected record or none.");
    }

    [TestMethod]
    public void ARightClick_KeepsASelectedRowsSelection_AndSelectsAnyOtherAlone()
    {
        var harness = new Harness();
        harness.ClickRow("Alpha");
        harness.ClickRow("Gamma", Keys.LeftShift);

        harness.RightClick(harness.RowOf("Beta").Rectangle.Center);
        CollectionAssert.AreEqual(new[] { "Alpha", "Beta", "Gamma" }, harness.SelectedNames);
        Assert.AreEqual("Beta", harness.Tab.Selected?.Name);

        harness.Press(Keys.Escape);
        harness.RightClick(harness.RowOf("Epsilon").Rectangle.Center);
        CollectionAssert.AreEqual(new[] { "Epsilon" }, harness.SelectedNames);
    }

    [TestMethod]
    public void ATabSelectingOneAtATime_IgnoresControlAndShift()
    {
        var harness = new Harness();
        harness.Tab.OneAtATime = true;
        harness.Frame();
        harness.ClickRow("Alpha");
        harness.ClickRow("Delta", Keys.LeftShift);
        harness.ClickRow("Beta", Keys.LeftControl);

        CollectionAssert.AreEqual(new[] { "Beta" }, harness.SelectedNames);
    }

    [TestMethod]
    public void ShrinkingTheTabArea_ShrinksThePreviewToFit_AndGrowingItBackRestoresIt()
    {
        var harness = new Harness();
        harness.ClickRow("Alpha");
        var fullHeight = harness.Preview.CurrentSize.Y;
        Assert.IsGreaterThan(PreviewContentHeight, fullHeight);

        harness.Tab.Resize(new Rectangle(0, 30, (int)ScreenSize.X, 300));
        Assert.IsLessThanOrEqualTo(300f, harness.Preview.CurrentSize.Y, "The preview follows the shorter tab area, as the browser and inspector do.");

        harness.Tab.Resize(new Rectangle(0, 30, (int)ScreenSize.X, (int)ScreenSize.Y - 30));
        Assert.AreEqual(fullHeight, harness.Preview.CurrentSize.Y);
    }

    [TestMethod]
    public void UpAndDown_StepThroughTheListedRecords_SkippingHeadings_AndStopAtTheEnds()
    {
        var harness = new Harness();
        harness.ClickRow("Beta");

        harness.Press(Keys.Down);
        Assert.AreEqual("Gamma", harness.Tab.Selected?.Name);
        harness.Press(Keys.Down);
        Assert.AreEqual("Delta", harness.Tab.Selected?.Name, "The heading between them is skipped.");
        harness.Press(Keys.Up);
        harness.Press(Keys.Up);
        harness.Press(Keys.Up);
        harness.Press(Keys.Up);
        Assert.AreEqual("Alpha", harness.Tab.Selected?.Name);
        harness.Press(Keys.PageDown);
        Assert.AreNotEqual("Alpha", harness.Tab.Selected?.Name);
        harness.Press(Keys.End);
        Assert.AreEqual("Epsilon", harness.Tab.Selected?.Name);
    }

    [TestMethod]
    public void Delete_RunsTheDeleteCommand_OrSaysWhyItCant()
    {
        var harness = new Harness();
        harness.ClickRow("Gamma");

        harness.Press(Keys.Delete);
        Assert.IsEmpty(harness.Tab.Deleted);
        CollectionAssert.Contains(harness.Status.Messages, "Can't delete: something names it");

        harness.Press(Keys.Down);
        harness.Press(Keys.Delete);
        Assert.AreEqual("Delta", harness.Tab.Deleted.Single().Name);
    }

    [TestMethod]
    public void ACommandsKeyWithControl_RunsOnlyWithControlHeld()
    {
        var harness = new Harness();
        harness.ClickRow("Alpha");

        harness.Press(Keys.C);
        Assert.IsEmpty(harness.Tab.Copied);

        harness.Press(Keys.LeftControl, Keys.C);
        Assert.AreEqual("Alpha", Assert.ContainsSingle(harness.Tab.Copied).Name);
    }

    [TestMethod]
    public void Insert_MakesANewRecord_AsNewDoes()
    {
        var harness = new Harness();
        harness.ClickRow("Alpha");

        harness.Press(Keys.Insert);

        Assert.AreEqual("New", harness.Tab.Selected?.Name);
        Assert.HasCount(6, harness.Tab.Records);
    }

    [TestMethod]
    public void TheSearchBox_KeepsItsKeys()
    {
        var harness = new Harness();
        harness.ClickRow("Alpha");
        harness.Input.FocusElement(harness.SearchBox);

        harness.Press(Keys.Down);
        harness.Press(Keys.Delete);
        harness.Press(Keys.Insert);

        Assert.AreEqual("Alpha", harness.Tab.Selected?.Name);
        Assert.IsEmpty(harness.Tab.Deleted);
        Assert.HasCount(5, harness.Tab.Records);
    }

    [TestMethod]
    public void HomeAndEnd_InTheInspector_FocusItsFirstAndLastTabStops()
    {
        var harness = new Harness();
        harness.ClickRow("Alpha");
        var stops = harness.Tab.InspectorTabStops;
        harness.Input.FocusElement(stops[1]);

        harness.Press(Keys.End);
        Assert.IsTrue(stops[2].IsFocused);

        harness.Input.FocusElement(stops[1]);
        harness.Press(Keys.Home);
        Assert.IsTrue(stops[0].IsFocused);
        Assert.AreEqual("Alpha", harness.Tab.Selected?.Name, "The inspector's keys never reach the list.");
    }
}
