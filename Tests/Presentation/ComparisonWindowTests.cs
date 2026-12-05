using Game.Bootstrap;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules;
using Game.Modules.Actions;
using Game.Tags;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.UI;
using Presentation.UI.Chrome;
using Presentation.UI.Details;
using Presentation.UI.Inventory;
using Tests.UIEngine;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI;
using UIEngine.UI.Chrome;

namespace Tests.Presentation;

/// <summary>The Comparison window: sections lined up across both sides, the left plain and the right coloured and numbered against it, hover previewing and a click choosing, and its buttons driven through a real UiInputController.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ComparisonWindowTests
{
    private const float ColumnWidth = 460f;

    private const string EmptyText = "Hover to compare";

    private static readonly Vector2 ScreenSize = new(1600, 900);

    private static readonly KeyboardState NoKeys = new();

    private static readonly Lazy<GameBuildPassResult> Build = new(() => BuiltInTestModules.Build(GameBuildPass.CreatePlaceholderMap()));

    private static EffectTextNames NamesOf(GameModuleContext context) => new(context.GameplayTags, context.Terrain, context.StatusEffectDisplays);

    private sealed record Harness(ElementServices Services, EffectTextNames Names, UiLayerStack Layers, ComparisonWindowController Controller, ItemDetailsModeSetting ModeSetting)
    {
        public ActionDetailsContent ContentOf(ActionDefinition definition)
        {
            var content = new ActionDetailsContent(Services, Names, activationPreviews: null, user: null);
            content.Configure(definition);
            return content;
        }
    }

    private static Harness CreateHarness()
    {
        var context = Build.Value.Context;
        var fontService = TestFonts.Shared;
        var elementPool = TestElementPoolServiceFactory.Create(fontService);
        _ = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        var names = NamesOf(context);

        elementPool.RegisterFactory(() => new TextDivider(TestElementServices.For(elementPool, fontService)));
        elementPool.RegisterFactory(() => new global::Presentation.UI.Targeting.TargetSchematicElement(TestElementServices.For(elementPool, fontService)));
        elementPool.RegisterFactory(() => new ComparisonWindow(TestElementServices.For(elementPool, fontService), names));

        var layers = new UiLayerStack();
        var modeSetting = new ItemDetailsModeSetting();
        var controller = new ComparisonWindowController(elementPool, () => ScreenSize, modeSetting);
        controller.Initialize(layers);
        return new Harness(TestElementServices.For(elementPool, fontService), names, layers, controller, modeSetting);
    }

    private static ActionDefinition FireDamage(short amount) =>
        TestActivatables.Action() with { Effects = [new Effect([new DirectDamage(GameTags.DamageFire, amount, amount)])] };

    private static Window CreateGridWindow(Harness harness, Vector2 position, Vector2 size)
    {
        var window = harness.Services.ElementPoolService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = true, ShowBorder = true, CanUserMove = true, CanUserResize = true },
        });
        window.Initialize();
        harness.Layers.Add(UiLayer.Base, window);
        return window;
    }

    /// <summary>The window's section rows -- every child after the top row -- each as its left and right column.</summary>
    private static List<(Element Left, Element Right)> SectionRows(ComparisonWindow window) =>
        window.ChildElements.Skip(1).Select(static row => (row.ChildElements[0], row.ChildElements[1])).ToList();

    private static List<TextWindow> TextWindowsIn(Element element)
    {
        var found = new List<TextWindow>();
        foreach (var child in element.ChildElements)
        {
            if (child is TextWindow textWindow)
            {
                found.Add(textWindow);
            }

            found.AddRange(TextWindowsIn(child));
        }

        return found;
    }

    private static List<string> TextsIn(Element element) => TextWindowsIn(element).Select(static line => line.OriginalText).ToList();

    private static MouseState MouseAt(Point position, ButtonState leftButton) =>
        new(position.X, position.Y, 0, leftButton, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);

    private static void Click(UiInputController input, Point position)
    {
        input.Update(NoKeys, MouseAt(position, ButtonState.Released));
        input.Update(NoKeys, MouseAt(position, ButtonState.Pressed));
        input.Update(NoKeys, MouseAt(position, ButtonState.Released));
    }

    private static Button ButtonLabelled(Element element, string label) =>
        DescendantsOf(element).OfType<Button>().Single(button => TextsIn(button).Contains(label) || button.ChildElements.OfType<Label>().Any(text => text.Text == label));

    private static IEnumerable<Element> DescendantsOf(Element element)
    {
        foreach (var child in element.ChildElements)
        {
            yield return child;
            foreach (var descendant in DescendantsOf(child))
            {
                yield return descendant;
            }
        }
    }

    [TestMethod]
    public void EverySection_StartsAtTheSameHeight_OnBothSides_AndOnlySectionsEitherSideHasTakeARow()
    {
        var harness = CreateHarness();
        var window = harness.Controller.Open(harness.ContentOf(TestContent.Action(BuiltInActionIds.Fireball)), ColumnWidth, EmptyText, []);
        harness.Controller.Choose(harness.ContentOf(TestContent.Action(BuiltInActionIds.QuickAttack)));

        var rows = SectionRows(window);

        Assert.IsGreaterThan(3, rows.Count);
        foreach (var (left, right) in rows)
        {
            Assert.IsTrue(left.ChildElements.Count > 0 || right.ChildElements.Count > 0, "A row neither side fills is left out.");
            Assert.AreEqual(left.AbsolutePosition.Y, right.AbsolutePosition.Y, "Both halves of a section start together.");
            Assert.AreEqual(left.AbsolutePosition.X + ColumnWidth + ComparisonWindow.MarkColumnWidth, right.AbsolutePosition.X, "The right side always starts a column and the mark column across.");
        }

        for (var index = 1; index < rows.Count; index++)
        {
            var previous = rows[index - 1];
            var tallerBottom = System.Math.Max(previous.Left.AbsolutePosition.Y + previous.Left.CurrentSize.Y, previous.Right.AbsolutePosition.Y + previous.Right.CurrentSize.Y);
            Assert.IsGreaterThanOrEqualTo(tallerBottom, rows[index].Left.AbsolutePosition.Y, "Each section starts below the taller side of the one before it.");
        }
    }

    [TestMethod]
    public void TheLeftIsPlain_AndTheRightIsNumberedAgainstIt_InBothDirections()
    {
        var harness = CreateHarness();
        var window = harness.Controller.Open(harness.ContentOf(FireDamage(10)), ColumnWidth, EmptyText, []);

        harness.Controller.Choose(harness.ContentOf(FireDamage(25)));
        var leftTexts = SectionRows(window).SelectMany(row => TextsIn(row.Left)).ToList();
        var rightTexts = SectionRows(window).SelectMany(row => TextsIn(row.Right)).ToList();

        Assert.IsTrue(rightTexts.Any(static text => text.EndsWith("(+15)", StringComparison.Ordinal)), $"Right: [{string.Join(" | ", rightTexts)}]");
        Assert.IsFalse(leftTexts.Any(static text => text.Contains("(+", StringComparison.Ordinal) || text.Contains("(-", StringComparison.Ordinal)), $"Left: [{string.Join(" | ", leftTexts)}]");

        harness.Controller.Choose(harness.ContentOf(FireDamage(4)));
        rightTexts = SectionRows(window).SelectMany(row => TextsIn(row.Right)).ToList();

        Assert.IsTrue(rightTexts.Any(static text => text.EndsWith("(-6)", StringComparison.Ordinal)), $"Right: [{string.Join(" | ", rightTexts)}]");
    }

    [TestMethod]
    public void TheMiddleColumn_MarksEachBetterOrWorseLineOnTheRight_AndNothingEqualOrOnTheLeft()
    {
        var harness = CreateHarness();
        var window = harness.Controller.Open(harness.ContentOf(FireDamage(10)), ColumnWidth, EmptyText, []);

        harness.Controller.Choose(harness.ContentOf(FireDamage(25)));
        var damageMark = window.Marks.Single();
        Assert.AreEqual(ComparisonMark.Better, damageMark.Mark);
        StringAssert.EndsWith(((TextWindow)damageMark.Line).OriginalText, "(+15)");
        Assert.AreEqual(ActivatableDetailsSections.BodyTextColor, ((TextWindow)damageMark.Line).TextColor, "The line keeps its own colours.");
        Assert.IsTrue(SectionRows(window).Any(row => DescendantsOf(row.Right).Contains(damageMark.Line)));

        harness.Controller.Choose(harness.ContentOf(FireDamage(4)));
        Assert.AreEqual(ComparisonMark.Worse, window.Marks.Single().Mark);

        harness.Controller.Choose(harness.ContentOf(FireDamage(10)));
        Assert.IsEmpty(window.Marks);
    }

    [TestMethod]
    public void NothingCompared_TheRightSaysHowToChoose()
    {
        var harness = CreateHarness();
        var window = harness.Controller.Open(harness.ContentOf(FireDamage(10)), ColumnWidth, EmptyText, []);

        CollectionAssert.Contains(TextsIn(SectionRows(window)[0].Right), EmptyText);
        Assert.IsNull(window.Compared);
    }

    [TestMethod]
    public void AHoverPreviews_AClickChooses_AndLeavingTheHoverPutsTheChosenOneBack()
    {
        var harness = CreateHarness();
        var window = harness.Controller.Open(harness.ContentOf(FireDamage(10)), ColumnWidth, EmptyText, []);
        var hovered = harness.ContentOf(FireDamage(20));
        var chosen = harness.ContentOf(FireDamage(30));

        harness.Controller.Preview(hovered);
        Assert.AreSame(hovered, window.Compared);

        harness.Controller.EndPreview();
        Assert.IsNull(window.Compared, "Nothing was chosen yet.");

        harness.Controller.Choose(chosen);
        harness.Controller.Preview(hovered);
        Assert.AreSame(hovered, window.Compared);

        harness.Controller.EndPreview();
        Assert.AreSame(chosen, window.Compared);
        Assert.AreSame(chosen, harness.Controller.Chosen);
    }

    [TestMethod]
    public void WithNoGridWindows_TheWindowIsCentredAcrossTheScreen_AtTheTopOfTheUsableArea()
    {
        var harness = CreateHarness();
        var window = harness.Controller.Open(harness.ContentOf(FireDamage(10)), ColumnWidth, EmptyText, []);

        Assert.AreEqual(ComparisonChrome.UsableArea(ScreenSize).Top, window.AbsolutePosition.Y);
        Assert.AreEqual(ScreenSize.X / 2f, window.AbsolutePosition.X + window.CurrentSize.X / 2f, 1f);
    }

    [TestMethod]
    public void AGridWindow_IsShrunkAlongTheTop_AndLocked_WithTheWindowBelowIt_ThenPutBackExactlyOnClose()
    {
        var harness = CreateHarness();
        var grid = CreateGridWindow(harness, new Vector2(500, 300), new Vector2(613, 455));
        var before = grid.CapturePlacement();

        var window = harness.Controller.Open(harness.ContentOf(FireDamage(10)), ColumnWidth, EmptyText, [grid]);

        Assert.AreEqual(ComparisonChrome.UsableArea(ScreenSize).Top, grid.AbsolutePosition.Y);
        Assert.AreEqual(ComparisonChrome.GridWindowHeight(ComparisonChrome.MinimumGridRows), grid.CurrentSize.Y, 1f);
        Assert.AreEqual(613f, grid.CurrentSize.X);
        Assert.AreEqual(ScreenSize.X / 2f, grid.AbsolutePosition.X + grid.CurrentSize.X / 2f, 1f);
        Assert.IsFalse(grid.CanUserMove);
        Assert.IsFalse(grid.CanUserResize);
        Assert.AreEqual(grid.AbsolutePosition.Y + grid.CurrentSize.Y + ComparisonChrome.Gap, window.AbsolutePosition.Y, 1f);

        harness.Controller.Close();

        Assert.AreEqual(before, grid.CapturePlacement());
        Assert.AreEqual(new Vector2(500, 300), grid.AbsolutePosition);
        Assert.AreEqual(new Vector2(613, 455), grid.CurrentSize);
    }

    [TestMethod]
    public void AGridWindowWhoseItemsNoLongerFit_Scrolls_AndIsWidenedByItsScrollbar_WithTheRowPlannedAroundIt()
    {
        var harness = CreateHarness();
        var full = CreateGridWindow(harness, new Vector2(100, 300), new Vector2(400, 455));
        var filling = harness.Services.ElementPoolService.CreateElement<Window>(full, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = full.ContentSize, DisplayMode = ElementDisplayMode.Fixed },
        });
        full.AddChild(filling);
        var empty = CreateGridWindow(harness, new Vector2(600, 300), new Vector2(300, 455));

        harness.Controller.Open(harness.ContentOf(FireDamage(10)), ColumnWidth, EmptyText, [full, empty]);

        Assert.IsTrue(full.ShowVerticalScrollbar);
        Assert.AreEqual(400f + WindowChrome.ScrollbarThickness, full.CurrentSize.X, 1f);
        Assert.IsFalse(empty.ShowVerticalScrollbar);
        Assert.AreEqual(300f, empty.CurrentSize.X);
        Assert.AreEqual(full.AbsolutePosition.X + full.CurrentSize.X + ComparisonChrome.Gap, empty.AbsolutePosition.X, 1f);

        harness.Controller.Close();

        Assert.AreEqual(new Vector2(400, 455), full.CurrentSize);
        Assert.IsFalse(full.ShowVerticalScrollbar);
        Assert.IsFalse(full.CanUserScrollVertical);
    }

    [TestMethod]
    public void AGridWindowClosedDuringTheComparison_IsLetGo()
    {
        var harness = CreateHarness();
        var grid = CreateGridWindow(harness, new Vector2(500, 300), new Vector2(613, 455));
        harness.Controller.Open(harness.ContentOf(FireDamage(10)), ColumnWidth, EmptyText, [grid]);

        grid.Close();
        var reused = CreateGridWindow(harness, new Vector2(40, 40), new Vector2(300, 200));
        harness.Controller.Close();

        Assert.IsFalse(harness.Controller.IsOpen);
        Assert.AreEqual(new Vector2(300, 200), reused.CurrentSize);
        Assert.IsTrue(reused.CanUserMove);
    }

    [TestMethod]
    public void StopComparison_ClickedThroughTheInput_ClosesTheWindow()
    {
        var harness = CreateHarness();
        var window = harness.Controller.Open(harness.ContentOf(FireDamage(10)), ColumnWidth, EmptyText, []);
        var closed = false;
        harness.Controller.OnClosed = () => closed = true;
        var input = new UiInputController(harness.Layers, ScreenSize, new PointerState(), [], []);

        Click(input, ButtonLabelled(window, ComparisonWindow.StopComparisonLabel).Rectangle.Center);

        Assert.IsFalse(harness.Controller.IsOpen);
        Assert.IsTrue(closed);
        Assert.IsFalse(harness.Layers[UiLayer.DynamicHud].Contains(window));
    }

    [TestMethod]
    public void TheModeButton_ClickedThroughTheInput_SwitchesBothSides()
    {
        var harness = CreateHarness();
        var window = harness.Controller.Open(harness.ContentOf(FireDamage(10)), ColumnWidth, EmptyText, []);
        harness.Controller.Choose(harness.ContentOf(FireDamage(25)));
        var input = new UiInputController(harness.Layers, ScreenSize, new PointerState(), [], []);
        Assert.AreEqual(DetailsMode.Simple, harness.ModeSetting.Chosen);

        Click(input, ButtonLabelled(window, ItemDetailsWindow.ModeButtonLabel(DetailsMode.Simple)).Rectangle.Center);
        window.Update(new GameTime());

        Assert.AreEqual(DetailsMode.Advanced, harness.ModeSetting.Chosen);
        Assert.AreEqual(DetailsMode.Advanced, window.ShownMode);
        Assert.IsNotNull(ButtonLabelled(window, ItemDetailsWindow.ModeButtonLabel(DetailsMode.Advanced)));
    }

    private static ComparisonWindow OpenColumns(Harness harness, ComparisonColumn baseline, IReadOnlyList<ComparisonColumn> compared)
    {
        var window = harness.Services.ElementPoolService.CreateElement<ComparisonWindow>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { DisplayMode = ElementDisplayMode.WrapContent },
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = "Compare Previews", ShowBorder = true },
        });
        window.ShowsTopRow = false;
        window.Configure(baseline, compared, ColumnWidth);
        window.Initialize();
        return window;
    }

    [TestMethod]
    public void SeveralComparedColumns_EachStartAColumnAndAMarkColumnAcross_UnderTheirTitles_WithTheirSectionsLinedUp()
    {
        var harness = CreateHarness();
        var window = OpenColumns(
            harness,
            new ComparisonColumn(harness.ContentOf(FireDamage(10)), "Master"),
            [new ComparisonColumn(harness.ContentOf(FireDamage(25)), "Draft"), new ComparisonColumn(harness.ContentOf(FireDamage(4)), "Unsaved")]);
        var columnStep = ColumnWidth + ComparisonWindow.MarkColumnWidth;

        var titleRow = window.ChildElements[0];
        CollectionAssert.AreEqual(new[] { "Master", "Draft", "Unsaved" }, titleRow.ChildElements.Select(column => TextsIn(column).Single()).ToList());
        foreach (var row in window.ChildElements)
        {
            Assert.HasCount(3, row.ChildElements);
            for (var index = 0; index < 3; index++)
            {
                Assert.AreEqual(row.ChildElements[0].AbsolutePosition.X + index * columnStep, row.ChildElements[index].AbsolutePosition.X);
                Assert.AreEqual(row.ChildElements[0].AbsolutePosition.Y, row.ChildElements[index].AbsolutePosition.Y);
            }
        }

        Assert.AreEqual(ComparisonWindow.ContentWidthFor(ColumnWidth, 2), ColumnWidth * 3 + ComparisonWindow.MarkColumnWidth * 2);
        Assert.HasCount(2, window.Marks);
        var better = window.Marks.Single(mark => mark.Mark == ComparisonMark.Better);
        var worse = window.Marks.Single(mark => mark.Mark == ComparisonMark.Worse);
        Assert.AreEqual(columnStep - ComparisonWindow.MarkColumnWidth / 2f, better.CenterX);
        Assert.AreEqual(2 * columnStep - ComparisonWindow.MarkColumnWidth / 2f, worse.CenterX);
        StringAssert.EndsWith(((TextWindow)better.Line).OriginalText, "(+15)");
        StringAssert.EndsWith(((TextWindow)worse.Line).OriginalText, "(-6)");
    }

    [TestMethod]
    public void AColumnWithNoContent_ShowsItsMessage_AndWithNoBaselineNothingIsNumberedOrMarked()
    {
        var harness = CreateHarness();
        var window = OpenColumns(
            harness,
            new ComparisonColumn(null, "Master", "Not in master."),
            [new ComparisonColumn(null, "Draft", "No saved draft."), new ComparisonColumn(harness.ContentOf(FireDamage(25)), "Unsaved")]);

        var texts = TextsIn(window);
        CollectionAssert.Contains(texts, "Not in master.");
        CollectionAssert.Contains(texts, "No saved draft.");
        Assert.IsEmpty(window.Marks);
        Assert.IsFalse(texts.Any(static text => text.EndsWith(')') && text.Contains("(+", StringComparison.Ordinal)), "Nothing is numbered against a baseline that isn't there.");
    }
}
