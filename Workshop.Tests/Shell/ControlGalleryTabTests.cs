using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Bootstrap;
using UIEngine.Fonts;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI;
using UIEngine.TileMaps;
using UIEngine.UI.Trees;

namespace Workshop.Tests.Shell;

[TestClass]
[DoNotParallelize]
public sealed class ControlGalleryTabTests
{
    private static readonly Vector2 ScreenSize = new(1600, 900);

    private static readonly FontService SharedFonts = TestFonts.Shared;

    private sealed class RecordingStatus : IWorkshopStatus
    {
        public List<string> Messages { get; } = [];

        public void Show(string message) => Messages.Add(message);
    }

    private sealed class Harness
    {
        private MouseState _mouse;

        /// <param name="tabHeight">How tall the gallery's tab is: less, with the Workshop's bottom panel open.</param>
        public Harness(int tabHeight = 870)
        {
            var render = new UiRenderService();
            var pool = new ElementPoolService();
            var sprites = new SpriteSheetService(null, "Spritesheets", SpriteManifestResolver.Load(TestMaster.PathOf(SpriteFormat.SpriteManifest.FileName), global::Presentation.MapRendering.GameMapView.PlacementRules));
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

            Tab.Open(new WorkshopTabContext(uiEngine, Layers, contextMenus, Status, Input, navigator, bottomPanel, pointerState), new Rectangle(0, 30, (int)ScreenSize.X, tabHeight));
            Frame();
        }

        public ControlGalleryTab Tab { get; } = new();

        public RecordingStatus Status { get; } = new();

        public UiLayerStack Layers { get; }

        public UiInputController Input { get; }

        public Window Gallery => Layers[UiLayer.Base].OfType<Window>().Single(window => window.TitleText == ControlGalleryTab.TabTitle);

        public void Frame()
        {
            Input.Update(new KeyboardState(), _mouse);
            foreach (var layer in UiLayerStack.LayersAscending())
            {
                foreach (var element in Layers[layer].ToArray())
                {
                    element.Update(new GameTime());
                }
            }
        }

        public void Hover(Point position)
        {
            _mouse = new MouseState(position.X, position.Y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
            Frame();
        }

        public void Press(params Keys[] keys)
        {
            Input.Update(new KeyboardState(keys), _mouse);
            Frame();
        }

        public void Click(Point position)
        {
            Hover(position);
            _mouse = new MouseState(position.X, position.Y, 0, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
            Frame();
            _mouse = new MouseState(position.X, position.Y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
            Frame();
        }

        public void RightClick(Point position)
        {
            Hover(position);
            _mouse = new MouseState(position.X, position.Y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Pressed, ButtonState.Released, ButtonState.Released);
            Frame();
            Hover(position);
        }

        /// <summary>Clicks the row labelled label in the deepest open menu that has one.</summary>
        public void ChooseMenuRow(string label) =>
            Click(Layers[UiLayer.ContextMenu].Where(static menu => menu.IsVisible).SelectMany(static menu => menu.ChildElements).Last(row => row.ChildElements.OfType<Label>().Any(text => text.Text == label)).Rectangle.Center);

        /// <summary>The gallery's tab stops, in the order Tab walks them.</summary>
        public List<Element> TabStops()
        {
            var tabStops = new List<Element>();
            Gallery.CollectTabStops(tabStops);
            return tabStops;
        }

        /// <summary>The control in the row captioned caption, scrolled into view.</summary>
        public Element ControlCaptioned(string caption)
        {
            var captionLabel = Gallery.ChildElements.OfType<Label>().Single(label => label.Text == caption);
            var control = Gallery.ChildElements.First(element => element is not Label && element.Rectangle.Top == captionLabel.Rectangle.Top);
            control.BringIntoView();
            return control;
        }
    }

    [TestMethod]
    public void Open_HeadsEveryGroup()
    {
        var harness = new Harness();

        var headingCount = harness.Gallery.ChildElements.OfType<TextDivider>().Count();

        Assert.AreEqual(11, headingCount, "nine group headings, the Text divider row and the Styled divider row");
    }

    /// <summary>The pointer on the cut label finds it, through the real input, with its whole text as its tooltip -- whether or not the gallery was laid out again after the label was added, which is when its scrollbar appears.</summary>
    [TestMethod]
    [DataRow(870)]
    [DataRow(600)]
    [DataRow(400)]
    public void CutShort_Hovered_HasItsWholeTextAsItsTooltip(int tabHeight)
    {
        var harness = new Harness(tabHeight);
        var caption = harness.Gallery.ChildElements.OfType<Label>().Single(label => label.Text == "Cut short");
        var cutLabel = harness.Gallery.ChildElements.OfType<Label>().Single(label => label != caption && label.Rectangle.Top == caption.Rectangle.Top);
        cutLabel.BringIntoView();

        harness.Hover(cutLabel.Rectangle.Center);

        Assert.IsTrue(cutLabel.IsCut);
        Assert.IsTrue(cutLabel.IsPointerOver);
        Assert.AreEqual(cutLabel.FormattedText, cutLabel.TooltipText);
    }

    [TestMethod]
    public void IconsCutShort_KeepTheirIconsInTheTooltip()
    {
        var harness = new Harness();
        var caption = harness.Gallery.ChildElements.OfType<Label>().Single(label => label.Text == "Icons, cut short");
        var cutLabel = harness.Gallery.ChildElements.OfType<Label>().Single(label => label != caption && label.Rectangle.Top == caption.Rectangle.Top);

        Assert.IsTrue(cutLabel.IsCut);
        Assert.AreEqual(cutLabel.FormattedText, cutLabel.TooltipText);
        Assert.IsTrue(cutLabel.TooltipText!.Value.StyleRanges.ToArray().Any(static range => range.Style.Icon is not null));
    }

    /// <summary>A mistake in markup is shown as written, so the gallery's own text must show no tag but in the row that means to.</summary>
    [TestMethod]
    public void FormattedText_ShowsNoTagsButWhereItMeansTo()
    {
        var harness = new Harness();

        var textsShowingTags = DescendantsOf(harness.Gallery)
            .Select(element => element switch
            {
                Label label => label.Text,
                TextWindow textWindow => textWindow.OriginalText,
                _ => string.Empty,
            })
            .Where(text => text.Contains("[/", StringComparison.Ordinal))
            .ToArray();

        CollectionAssert.AreEqual(new[] { "[b]A string is never read as markup[/b]" }, textsShowingTags);
    }

    [TestMethod]
    public void StyledTextBoxes_ShowTheirFormatting_WithinTheirRows()
    {
        var harness = new Harness();

        foreach (var caption in new[] { "Styled text box", "Styled, too long", "Styled multiline", "Styled read-only" })
        {
            Assert.IsTrue(((TextBox)harness.ControlCaptioned(caption)).FormattedText.HasFormatting, caption);
        }

        var multiline = harness.ControlCaptioned("Styled multiline");
        var below = harness.ControlCaptioned("Styled read-only");
        Assert.IsLessThanOrEqualTo(below.Rectangle.Top, multiline.Rectangle.Bottom, "The multiline box fits above the row below it.");
    }

    /// <summary>Each popup is opened by the button in its row, through the real input.</summary>
    [TestMethod]
    public void StyledTitleAndRows_Clicked_ShowsThenHidesATooltipWithATitle()
    {
        var harness = new Harness();
        var button = harness.ControlCaptioned("Styled title and rows");
        var tooltip = harness.Layers[UiLayer.Tooltip].OfType<Tooltip>().Single();

        harness.Click(button.Rectangle.Center);

        Assert.IsTrue(tooltip.IsVisible);
        Assert.IsTrue(tooltip.TitleText.HasFormatting);
        Assert.IsTrue(tooltip.FormattedText.HasFormatting);

        harness.Click(button.Rectangle.Center);

        Assert.IsFalse(tooltip.IsVisible);
    }

    [TestMethod]
    public void StyledDialog_Clicked_OpensADialogWithAFormattedTitle()
    {
        var harness = new Harness();

        harness.Click(harness.ControlCaptioned("Styled dialog").Rectangle.Center);

        var dialog = harness.Layers[UiLayer.DynamicHud].OfType<ModalDialog>().Single();
        Assert.AreEqual("Disable Fireball?", dialog.TitleText.Text);
        Assert.IsTrue(dialog.TitleText.HasFormatting);
    }

    [TestMethod]
    public void Close_TakesItsPopupsAwayToo()
    {
        var harness = new Harness();

        harness.Tab.Close();

        Assert.IsFalse(harness.Layers[UiLayer.Base].OfType<Window>().Any(window => window.TitleText == ControlGalleryTab.TabTitle));
        Assert.IsFalse(harness.Layers[UiLayer.Tooltip].OfType<Tooltip>().Any());
        Assert.IsFalse(harness.Layers[UiLayer.User].Any());
    }

    [TestMethod]
    [DataRow("Tree, several")]
    [DataRow("Tree, one")]
    public void ATree_ChoosingANode_NamesItOnTheStatusLine(string caption)
    {
        var harness = new Harness();
        var tree = (TreeView)harness.ControlCaptioned(caption);

        harness.Click(tree.RowOf(2).Rectangle.Center);

        StringAssert.StartsWith(harness.Status.Messages[^1], $"{caption}: ");
        StringAssert.Contains(harness.Status.Messages[^1], "Animals.Birds.Owl");
    }

    [TestMethod]
    [DataRow("Tree field, several")]
    [DataRow("Tree field, one")]
    public void ATreeField_ChoosingInItsPopup_NamesItOnTheStatusLine(string caption)
    {
        var harness = new Harness();
        var field = (TreeChoiceField)harness.ControlCaptioned(caption);
        harness.Click(field.Rectangle.Center);

        var row = field.Popup!.Tree.RowOf(1);
        row.BringIntoView();
        harness.Click(row.Rectangle.Center);

        StringAssert.StartsWith(harness.Status.Messages[^1], $"{caption}: ");
        StringAssert.Contains(harness.Status.Messages[^1], "Animals.Birds");
    }

    private static IEnumerable<Element> DescendantsOf(Element element) =>
        element.ChildElements.SelectMany(child => DescendantsOf(child).Prepend(child));

    [TestMethod]
    [DataRow("Button", "Button: pressed", DisplayName = "Button_Click_ShowsOnTheStatusLine")]
    [DataRow("Toggle", "Toggle: off", DisplayName = "Toggle_Click_ShowsItsNewStateOnTheStatusLine")]
    public void AControl_Click_ShowsWhatHappenedOnTheStatusLine(string caption, string expectedMessage)
    {
        var harness = new Harness();

        harness.Click(harness.ControlCaptioned(caption).Rectangle.Center);

        CollectionAssert.Contains(harness.Status.Messages, expectedMessage);
    }

    /// <summary>Where a click focuses control itself: its middle, but a list editor's first row handle, since its rows hold controls of their own.</summary>
    private static Point FocusingPointOf(Element control) =>
        control is ListEditor { RowCount: > 0 } editor ? editor.RowHandles.First().Rectangle.Center : control.Rectangle.Center;

    /// <summary>Every tab stop that a click focuses is clicked in turn: Tab goes to the next one, and Shift+Tab twice from there to the one before.</summary>
    /// <remarks>A tree field hands focus to its popup, and has it back once Escape closes that.</remarks>
    [TestMethod]
    public void Tab_FromAClickedControl_GoesToTheNextOne_AndShiftTabToTheOneBefore()
    {
        var harness = new Harness();
        var tabStops = harness.TabStops();
        var clickedCount = 0;

        for (var index = 0; index < tabStops.Count; index++)
        {
            var clicked = tabStops[index];
            if (clicked is Button || !clicked.CanUserFocus)
            {
                continue;
            }

            clicked.BringIntoView();
            harness.Click(FocusingPointOf(clicked));
            if (clicked is TreeChoiceField { Popup: { } popup })
            {
                Assert.AreSame(popup.SearchBox, harness.Input.FocusedElement);
                harness.Press(Keys.Escape);
            }

            Assert.AreSame(clicked, harness.Input.FocusedElement, $"Control {index}, a {clicked.GetType().Name}, is focused by a click.");
            clickedCount++;

            harness.Press(Keys.Tab);
            Assert.AreSame(tabStops[(index + 1) % tabStops.Count], harness.Input.FocusedElement, $"Tab from control {index}, a {clicked.GetType().Name}.");

            harness.Press(Keys.Tab, Keys.LeftShift);
            harness.Press(Keys.Tab, Keys.LeftShift);
            Assert.AreSame(tabStops[(index - 1 + tabStops.Count) % tabStops.Count], harness.Input.FocusedElement, $"Shift+Tab from control {index}, a {clicked.GetType().Name}.");
        }

        Assert.IsGreaterThan(20, clickedCount);
        CollectionAssert.AreEqual(tabStops, harness.TabStops(), "Clicking never changes the order Tab walks.");
    }

    [TestMethod]
    public void Tab_Repeated_ReachesEveryControlInOrder_AndWraps()
    {
        var harness = new Harness();
        var tabStops = harness.TabStops();
        harness.Input.FocusElement(tabStops[0]);

        foreach (var expected in tabStops.Skip(1).Append(tabStops[0]))
        {
            harness.Press(Keys.Tab);
            Assert.AreSame(expected, harness.Input.FocusedElement);
        }
    }

    [TestMethod]
    [DataRow("Read-only text box")]
    [DataRow("Styled read-only")]
    [DataRow("List view")]
    public void Tab_FromAControlItDoesNotStopAt_GoesToItsNeighbours(string caption)
    {
        var harness = new Harness();
        var control = harness.ControlCaptioned(caption);
        var elements = DescendantsOf(harness.Gallery).ToList();
        var position = elements.IndexOf(control);
        var before = elements.Take(position).Last(element => element.IsTabStop);
        var after = elements.Skip(position).First(element => element.IsTabStop);
        Assert.IsFalse(control.IsTabStop);

        harness.Click(control.Rectangle.Center);
        Assert.AreSame(control, harness.Input.FocusedElement);
        harness.Press(Keys.Tab);
        Assert.AreSame(after, harness.Input.FocusedElement);

        control.BringIntoView();
        harness.Click(control.Rectangle.Center);
        harness.Press(Keys.Tab, Keys.LeftShift);
        Assert.AreSame(before, harness.Input.FocusedElement);
    }

    [TestMethod]
    public void Tab_WithNothingFocused_GoesToTheFirstControl_NotACaption()
    {
        var harness = new Harness();

        harness.Press(Keys.Tab);

        Assert.AreSame(harness.TabStops()[0], harness.Input.FocusedElement);
    }

    [TestMethod]
    public void ToggleInAToggleList_Click_FocusesIt()
    {
        var harness = new Harness();
        var toggle = harness.ControlCaptioned("Toggle list").ChildElements.OfType<Toggle>().ElementAt(1);

        harness.Click(toggle.Rectangle.Center);

        Assert.AreSame(toggle, harness.Input.FocusedElement);
    }

    [TestMethod]
    public void RadioGroup_ClickOnAnOption_ShowsItOnTheStatusLine()
    {
        var harness = new Harness();
        var option = ((RadioGroup)harness.ControlCaptioned("Radio group")).OptionButton(1);

        harness.Click(option.Rectangle.Center);

        Assert.AreSame(option, harness.Input.FocusedElement);
        CollectionAssert.Contains(harness.Status.Messages, "Radio group: List");
    }

    [TestMethod]
    public void DisabledToggle_Click_ShowsNothing()
    {
        var harness = new Harness();

        harness.Click(harness.ControlCaptioned("Disabled toggle").Rectangle.Center);

        Assert.IsEmpty(harness.Status.Messages);
    }

    /// <summary>The folder sample through the real menus and dialog: a new folder made from an item's menu holds it, and the closed folder hides it.</summary>
    [TestMethod]
    public void ListInFolders_NewFromAnItemsMenu_MakesAFolderHoldingIt()
    {
        var harness = new Harness();
        var list = harness.ControlCaptioned("List in folders");
        harness.Frame();
        Element? RowOf(string fruit) => list.ChildElements.FirstOrDefault(row => row is Window && row.ChildElements.OfType<Label>().Any(label => label.Text == fruit));

        harness.RightClick(RowOf("Apple")!.Rectangle.Center);
        harness.ChooseMenuRow("Add to folder...");
        harness.ChooseMenuRow("New...");
        foreach (var character in "Orchard")
        {
            harness.Input.OnTextInput(character);
        }

        harness.Frame();
        harness.Press(Keys.Enter);
        harness.Tab.Update(new GameTime());

        var headings = list.ChildElements.OfType<UIEngine.UI.Folders.ListFolderHeader>().Select(static header => $"{header.Folder.Name} {header.CountText}").ToArray();
        CollectionAssert.AreEqual(new[] { "Berries (3)", "Citrus (3)", "Orchard (1)", "Stone fruit (5)" }, headings);
        Assert.IsNull(RowOf("Apple"));
        Assert.AreEqual("List in folders: made Orchard with 1 in it", harness.Status.Messages[^1]);
    }
}
