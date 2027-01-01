using Engine.ECS.Components;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Game.Blueprints;
using Game.Modules.Auras;
using Game.Modules.Burning;
using Game.Modules.Burning.Components;
using Game.Modules.Health.Components;
using Game.Modules.Inventory;
using Game.Modules.Paralysis.Components;
using Game.Modules.Poison;
using Game.Modules.Poison.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Modules.StatusEffects;
using Game.Terrain;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.UI;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.Chrome;

namespace Tests.Presentation;

/// <summary>The Health window as its menu command opens and closes it (HealthWindowController.ToggleHealthWindow), and its rows and menus through the real input controller.</summary>
[TestClass]
[DoNotParallelize]
public sealed class HealthWindowControllerTests
{
    private const int PlayerEntityId = 1;

    private sealed record Harness(
        HealthWindowController Health,
        UiLayerStack Layers,
        ComponentManager ComponentManager,
        UiInputController Input,
        TerrainRegistry Terrain,
        AuraCatalog Auras,
        ElementPoolService Pool,
        ContextMenuController ContextMenus,
        SimulationClock Clock);

    private static (HealthWindowController Health, UiLayerStack Layers) Build()
    {
        var harness = BuildHarness();
        return (harness.Health, harness.Layers);
    }

    private static Harness BuildHarness()
    {
        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(20, 20, 1)), playerEntityId: PlayerEntityId);
        var fontService = TestFonts.Shared;
        var layers = new UiLayerStack();
        var pool = TestGameElementPools.Create(fontService);

        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(20, 10));

        componentManager.Keys.Issue(PlayerEntityId);
        componentManager.Merge(PlayerEntityId, new SimpleHealthComponent(50, 100));

        var statusEffectDisplays = new StatusEffectDisplayRegistry();
        statusEffectDisplays.Register(new TimerBasedStatusEffectDisplay<PoisonTimerComponent>(StatusEffectType.Poison, PoisonEffects.MaxStacks, componentManager.GetPackedPool<PoisonTimerComponent>(),
            (poison, now) => TimedStatusEffectStacks.RemainingFrames(poison, now, PoisonEffects.TickIntervalFrames)));
        statusEffectDisplays.Register(new BurningDisplay(componentManager.GetPackedPool<BurningTimerComponent>(), componentManager.GetMultiPool<BodyPartBurningTimerComponent>()));
        statusEffectDisplays.Register(new TimerBasedStatusEffectDisplay<ParalysisTimerComponent>(StatusEffectType.Paralysis, maxStacks: 1, componentManager.GetPackedPool<ParalysisTimerComponent>(),
            (paralysis, now) => FrameDeadline.Remaining(paralysis.ExpiresAtFrame, now)));

        var itemCatalog = new ItemCatalog();
        var terrain = new TerrainRegistry();
        var auras = new AuraCatalog();
        var pointerState = new PointerState();

        pool.RegisterFactory<Tooltip>(() => new Tooltip(TestElementServices.For(pool, fontService)));
        var tooltipController = new TooltipController { ScreenBoundsOverrideForTests = new Rectangle(0, 0, 2000, 2000) };
        tooltipController.Initialize(pool, layers);

        var clock = new SimulationClock();
        pool.RegisterFactory<HealthWindow>(() => new HealthWindow(TestElementServices.For(pool, fontService), new HealthView(componentManager, BodyPartTestWorld.PartsOf(componentManager), TestContent.Immunities), new StatModifierView(componentManager), TestActionStateViews.Over(componentManager), BodyPartTestWorld.PartsOf(componentManager), statusEffectDisplays, itemCatalog, TestGameplayTags.BuiltIn, simulationClock: clock,
            TestActionSources.Naming(terrain, auras, componentManager.Keys), tooltipController));
        pool.RegisterFactory<TextDivider>(() => new TextDivider(TestElementServices.For(pool, fontService)));
        pool.RegisterFactory<FractionBarElement>(() => new FractionBarElement(TestElementServices.For(pool, fontService)));

        var contextMenuController = TestElementPoolServiceFactory.CreateContextMenuController(pool, layers);
        var health = new HealthWindowController(pool, world, contextMenuController, TestPlayerSettings.NewPlacedWindows());
        health.Initialize(layers);

        var input = TestUiInputController.Create(layers, new Vector2(2000, 2000), componentManager, world, new EventBus(), itemCatalog, pointerState: pointerState, contextMenuController: contextMenuController);

        return new Harness(health, layers, componentManager, input, terrain, auras, pool, contextMenuController, clock);
    }

    private static MouseState MouseAt(Point position) =>
        new(position.X, position.Y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);

    /// <summary>Holds the cursor at position for frameCount frames: the input controller publishes it, then the window reads it.</summary>
    private static void HoverFor(Harness harness, HealthWindow window, Point position, int frameCount)
    {
        for (var frame = 0; frame < frameCount; frame++)
        {
            harness.Input.Update(default, MouseAt(position));
            window.Update(new GameTime());
        }
    }

    private static HealthWindow OpenWindow(Harness harness)
    {
        harness.Health.ToggleHealthWindow();
        return FindWindow(harness.Layers)!;
    }

    private static Tooltip FindTooltip(UiLayerStack layers) => layers[UiLayer.Tooltip].OfType<Tooltip>().Single();

    private static TextWindow FindRow(HealthWindow window, string textFragment) =>
        SelfAndDescendants(window).OfType<TextWindow>().Last(row => row.OriginalText.Contains(textFragment));

    [TestMethod]
    public void TheWindow_OpensWhereItWasLeft()
    {
        var harness = BuildHarness();

        TestWindowPlaces.AssertOpensWhereItWasLeft(harness.Health.ToggleHealthWindow, () => harness.Health.Window);
    }

    [TestMethod]
    public void ResetPlacement_PutsTheWindowBackWhereItOpened()
    {
        var harness = BuildHarness();

        TestWindowPlaces.AssertResetsToWhereItOpened(OpenWindow(harness), harness.ContextMenus);
    }

    [TestMethod]
    public void HoveringATerrainSourcedModifierRow_ShowsItsTitledTooltip_AndMovingOffHidesIt()
    {
        var harness = BuildHarness();
        var holyGroundId = harness.Terrain.Register(TestTerrain.Define("test:holy", "Holy Ground", "", ".", default));
        harness.ComponentManager.GetMultiPool<StatModifierComponent>().Add(PlayerEntityId, new StatModifierComponent(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff,
            canModify: true, magnitude: -0.5f, expiresAtFrame: FrameDeadline.Never, ActionSource.FromTerrain(holyGroundId)));
        var window = OpenWindow(harness);
        var row = FindRow(window, "Resist");
        var tooltip = FindTooltip(harness.Layers);

        HoverFor(harness, window, row.Rectangle.Center, 1);
        Assert.AreEqual(global::UIEngine.UI.ColorPalettes.WindowPalette.HighlightColor, row.ContentColor);

        HoverFor(harness, window, row.Rectangle.Center, HoverDelays.FramesFor(HoverActionDelay.Immediate) - 2);
        Assert.IsFalse(tooltip.IsVisible);

        HoverFor(harness, window, row.Rectangle.Center, 1);
        Assert.IsTrue(tooltip.IsVisible);
        Assert.AreEqual("50% 🛡 Damage Resist", tooltip.TitleText.Text);
        Assert.AreEqual("Takes less damage, including status effects (min 1).\nPermanent\n", tooltip.OriginalText);

        HoverFor(harness, window, new Point(1999, 1999), 1);
        Assert.IsFalse(tooltip.IsVisible);
        Assert.AreEqual(Color.Transparent, row.ContentColor);
    }

    [TestMethod]
    public void HoveringAModifierRow_ShowsTheWiderSourcePopup()
    {
        var harness = BuildHarness();
        var selfSource = ActionSource.FromEntity(harness.ComponentManager, harness.ComponentManager.Keys, PlayerEntityId, TestSources.NamingIn(harness.ComponentManager), new SourceCause(SourceCauseKind.Class, "Tank"));
        harness.ComponentManager.GetMultiPool<StatModifierComponent>().Add(PlayerEntityId, new StatModifierComponent(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff,
            canModify: true, magnitude: -0.5f, expiresAtFrame: FrameDeadline.Never, selfSource));
        var window = OpenWindow(harness);

        HoverFor(harness, window, FindRow(window, "Resist").Rectangle.Center, HoverDelays.FramesFor(HoverActionDelay.Immediate));

        var tooltip = FindTooltip(harness.Layers);
        Assert.IsTrue(tooltip.IsVisible);
        Assert.AreEqual(ModifierDisplayFormatting.SourcePopupMaximumSize.X, tooltip.CurrentSize.X);
    }


    [TestMethod]
    public void HoveringAnImmunityHeldFromTwoSources_ListsEach_AndCountsTheTimedOneDown()
    {
        var harness = BuildHarness();
        var immunities = harness.ComponentManager.GetMultiPool<Game.Modules.Immunity.Components.ImmunityComponent>();
        var fireId = TestImmunities.Catalog.GetId(Game.Modules.Immunity.BuiltInImmunityIds.Fire);
        var framesPerSecond = Game.GameFrameRate.FramesPerSecond;
        Game.Modules.Immunity.Immunities.GrantPermanent(immunities, TestImmunities.Catalog, PlayerEntityId, fireId, ActionSource.Admin, Guid.NewGuid());
        Game.Modules.Immunity.Immunities.Grant(immunities, TestImmunities.Catalog, PlayerEntityId, fireId, expiresAtFrame: (uint)(10 * framesPerSecond), ActionSource.AI, Guid.NewGuid());
        var window = OpenWindow(harness);
        var row = FindRow(window, "Immunity");

        HoverFor(harness, window, row.Rectangle.Center, HoverDelays.FramesFor(HoverActionDelay.Immediate));

        var tooltip = FindTooltip(harness.Layers);
        Assert.IsTrue(tooltip.IsVisible);
        Assert.HasCount(2, tooltip.Rows);
        Assert.AreEqual(ModifierDisplayFormatting.FormatDuration(null), tooltip.Rows[0].RightText.Text);
        Assert.AreEqual(ModifierDisplayFormatting.FormatDuration(10 * framesPerSecond), tooltip.Rows[1].RightText.Text);

        harness.Clock.Advance(3 * framesPerSecond);
        HoverFor(harness, window, row.Rectangle.Center, 1);

        Assert.AreEqual(ModifierDisplayFormatting.FormatDuration(7 * framesPerSecond), tooltip.Rows[1].RightText.Text);
    }
    [TestMethod]
    public void HoveringAnAuraSourcedBodyPartBurn_ShowsItsTitledTooltip_AndMovingOffHidesIt()
    {
        var harness = BuildHarness();
        var auraId = harness.Auras.Register(new AuraDefinition(new Guid("00000000-0000-0000-0000-00000000b002"), "Lava", Color.OrangeRed));
        harness.ComponentManager.GetMultiPool<BodyPartBurningTimerComponent>().Add(PlayerEntityId, new BodyPartBurningTimerComponent(partId: 0, stackCount: 3, nextTickFrame: 60, ActionSource.FromAura(auraId)));
        var window = OpenWindow(harness);
        var bodyPartBurningRow = FindRow(window, "Burning");
        var tooltip = FindTooltip(harness.Layers);

        HoverFor(harness, window, bodyPartBurningRow.Rectangle.Center, HoverDelays.FramesFor(HoverActionDelay.Immediate));
        Assert.IsTrue(tooltip.IsVisible);
        Assert.AreEqual("3 🔥 Burning", tooltip.TitleText.Text);
        StringAssert.StartsWith(tooltip.OriginalText, EffectFormatting.DescribeStatusEffect(StatusEffectType.Burning).Text);

        HoverFor(harness, window, new Point(1999, 1999), 1);
        Assert.IsFalse(tooltip.IsVisible);
    }

    [TestMethod]
    public void ABodyPartsBurningLine_StartsItsGlyphAtItsBarsLeftEdge()
    {
        var harness = BuildHarness();
        harness.ComponentManager.GetMultiPool<BodyPartBurningTimerComponent>().Add(PlayerEntityId, new BodyPartBurningTimerComponent(partId: 0, stackCount: 3, nextTickFrame: 60, ActionSource.Admin));
        var window = OpenWindow(harness);
        var bodyPartBurningRow = SelfAndDescendants(window).OfType<TextWindow>().First(row => row.OriginalText.Contains("Burning"));
        var bar = SelfAndDescendants(window).OfType<FractionBarElement>().First();

        Assert.AreEqual(bar.AbsolutePosition.X, bodyPartBurningRow.AbsolutePosition.X + global::UIEngine.UI.Chrome.WindowChrome.ControlTextInset, 0.01f);
    }

    [TestMethod]
    public void ClosingTheWindowMidHover_HidesThePopup()
    {
        var harness = BuildHarness();
        harness.ComponentManager.GetMultiPool<StatModifierComponent>().Add(PlayerEntityId, new StatModifierComponent(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff,
            canModify: true, magnitude: -0.5f, expiresAtFrame: FrameDeadline.Never, ActionSource.Admin));
        var window = OpenWindow(harness);
        var tooltip = FindTooltip(harness.Layers);
        HoverFor(harness, window, FindRow(window, "Resist").Rectangle.Center, HoverDelays.FramesFor(HoverActionDelay.Immediate));
        Assert.IsTrue(tooltip.IsVisible);

        harness.Health.ToggleHealthWindow();

        Assert.IsFalse(tooltip.IsVisible);
    }

    private static StatModifierComponent PermanentModifier(StatModifierTarget target, StatModifierPolarity polarity) =>
        new(target, StatModifierOperation.Multiplicative, polarity, canModify: true, magnitude: -0.5f, expiresAtFrame: FrameDeadline.Never, ActionSource.Admin);

    [TestMethod]
    public void ReopeningTheWindowUnderAStillPointer_WaitsTheWholeDelayAgain()
    {
        var harness = BuildHarness();
        harness.ComponentManager.GetMultiPool<StatModifierComponent>().Add(PlayerEntityId, PermanentModifier(StatModifierTarget.IncomingDamage, StatModifierPolarity.Buff));
        var window = OpenWindow(harness);
        var tooltip = FindTooltip(harness.Layers);
        var overRow = FindRow(window, "Resist").Rectangle.Center;
        HoverFor(harness, window, overRow, HoverDelays.FramesFor(HoverActionDelay.Immediate));
        Assert.IsTrue(tooltip.IsVisible);

        harness.Health.ToggleHealthWindow();
        window = OpenWindow(harness);

        HoverFor(harness, window, overRow, HoverDelays.FramesFor(HoverActionDelay.Immediate) - 1);
        Assert.IsFalse(tooltip.IsVisible);
        HoverFor(harness, window, overRow, 1);
        Assert.IsTrue(tooltip.IsVisible);
    }

    [TestMethod]
    public void RowsRebuiltUnderAStillPointer_KeepThePopupUp()
    {
        var harness = BuildHarness();
        var modifiers = harness.ComponentManager.GetMultiPool<StatModifierComponent>();
        modifiers.Add(PlayerEntityId, PermanentModifier(StatModifierTarget.IncomingDamage, StatModifierPolarity.Buff));
        var window = OpenWindow(harness);
        var tooltip = FindTooltip(harness.Layers);
        var row = FindRow(window, "Resist");
        var overRow = row.Rectangle.Center;
        HoverFor(harness, window, overRow, HoverDelays.FramesFor(HoverActionDelay.Immediate));
        Assert.IsTrue(tooltip.IsVisible);
        var title = tooltip.TitleText.Text;
        var poolReturnsBefore = row.PoolReturnCount;

        modifiers.Add(PlayerEntityId, PermanentModifier(StatModifierTarget.IncomingHealing, StatModifierPolarity.Debuff));

        for (var frame = 0; frame < 3; frame++)
        {
            HoverFor(harness, window, overRow, 1);
            Assert.IsTrue(tooltip.IsVisible, $"Hidden on update {frame} after the change.");
            Assert.AreEqual(title, tooltip.TitleText.Text);
        }

        Assert.AreNotEqual(poolReturnsBefore, row.PoolReturnCount, "Sanity check: the rows were rebuilt.");
    }

    private static Window OpenOtherDynamicHudWindow(Harness harness)
    {
        var otherWindow = harness.Pool.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(1500, 1500), Size = new Vector2(100, 100), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { CanUserClose = true },
        });
        otherWindow.Initialize();
        otherWindow.Closed += _ => harness.Layers.Remove(UiLayer.DynamicHud, otherWindow);
        harness.Layers.Add(UiLayer.DynamicHud, otherWindow);
        return otherWindow;
    }

    private static void ClickRight(Harness harness, Point position)
    {
        harness.Input.Update(default, new MouseState(position.X, position.Y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Pressed, ButtonState.Released, ButtonState.Released));
        harness.Input.Update(default, MouseAt(position));
    }

    private static void ClickLeft(Harness harness, Point position)
    {
        harness.Input.Update(default, new MouseState(position.X, position.Y, 0, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released));
        harness.Input.Update(default, MouseAt(position));
    }

    private static Button MenuRow(Harness harness, string label) =>
        harness.ContextMenus.Dropdowns.Menu.ChildElements.OfType<Button>().Single(row => MenuRows.LabelOf(row) == label);

    [TestMethod]
    public void RightClickingTheWindow_Close_ClosesOnlyTheHealthWindow()
    {
        var harness = BuildHarness();
        var otherWindow = OpenOtherDynamicHudWindow(harness);
        var window = OpenWindow(harness);

        ClickRight(harness, window.Rectangle.Center);
        Assert.IsTrue(harness.ContextMenus.Dropdowns.IsOpen, "Right-clicking the Health window must open its Close/Close All menu.");
        ClickLeft(harness, MenuRow(harness, "Close").Rectangle.Center);

        Assert.IsNull(FindWindow(harness.Layers));
        CollectionAssert.Contains(harness.Layers[UiLayer.DynamicHud].ToList(), otherWindow, "Close must leave the other DynamicHud windows open.");
    }

    [TestMethod]
    public void RightClickingTheWindow_CloseAll_ClosesEveryDynamicHudWindow()
    {
        var harness = BuildHarness();
        var otherWindow = OpenOtherDynamicHudWindow(harness);
        var window = OpenWindow(harness);

        ClickRight(harness, window.Rectangle.Center);
        ClickLeft(harness, MenuRow(harness, "Close All").Rectangle.Center);

        Assert.IsNull(FindWindow(harness.Layers));
        CollectionAssert.DoesNotContain(harness.Layers[UiLayer.DynamicHud].ToList(), otherWindow);
    }

    private static HealthWindow? FindWindow(UiLayerStack layers) => layers[UiLayer.DynamicHud].OfType<HealthWindow>().SingleOrDefault();

    [TestMethod]
    public void TogglingTwice_ClosesTheHealthWindow()
    {
        var (health, layers) = Build();

        health.ToggleHealthWindow();
        Assert.IsNotNull(FindWindow(layers));

        health.ToggleHealthWindow();

        Assert.IsNull(FindWindow(layers));
    }

    private static IEnumerable<Element> SelfAndDescendants(Element element) =>
        element.ChildElements.SelectMany(SelfAndDescendants).Prepend(element);

    [TestMethod]
    public void Toggling_OpensTheHealthWindow_BodyPartBarShowsCurrentOverMaximum()
    {
        var (health, layers) = Build();

        health.ToggleHealthWindow();

        var bar = SelfAndDescendants(FindWindow(layers)!).OfType<FractionBarElement>().Single();
        Assert.AreEqual("50 / 100", bar.ValueText);
    }
}
