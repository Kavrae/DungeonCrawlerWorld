using Engine.Math;
using Game.Modules.Actions;
using Game.Modules.Containers.Components;
using Game.Modules.Core.Components;
using Game.Modules.Currency.Components;
using Game.Modules.Death.Components;
using Game.Modules.Inventory;
using Game.Modules.ItemPiles;
using Game.Modules.Movement.Components;
using Game.Modules.Shops.Components;
using Microsoft.Xna.Framework;
using Presentation.Input;
using Presentation.MapRendering;
using Presentation.UI;
using Tests.UIEngine;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.Content;

namespace Tests.Presentation;

/// <summary>The word at the cursor for what a left click on the map would do, through a real MapWindow, and that the click then does it.</summary>
[TestClass]
[DoNotParallelize]
public sealed class MapClickCursorTextTests
{
    private const int TargetEntityId = 10;
    private const int LootOwnerEntityId = 7;
    private const KeyModifiers NoKeys = KeyModifiers.None;

    private static readonly GameTime OneFrame = new(TimeSpan.Zero, TimeSpan.FromSeconds(1 / 60.0));
    private static readonly Vector3Int PlayerPosition = new(100, 100, 0);
    private static readonly Vector3Int BesidePlayer = new(101, 100, 0);
    private static readonly Vector3Int FarFromPlayer = new(105, 100, 0);
    private static readonly Guid PotionItemId = Guid.NewGuid();

    public enum Target
    {
        Ground,
        Creature,
        Chest,
        ItemPile,
        Corpse,
        Shop,
        DestroyedShop,
    }

    private sealed class OpenPopup : ILightDismissable
    {
        public bool IsOpen { get; set; } = true;

        public bool CountsAsInside(Element element) => false;

        public void Dismiss() => IsOpen = false;
    }

    private sealed record Fixture(TestMapWindows.MapWindowHarness Map, CursorTextContent CursorText, MapClickCursorText ClickText, UiLayerStack Layers, List<int> Opened)
    {
        public Point CursorAt(Vector3Int tile)
        {
            var onScreen = Map.Camera.TileToScreen(new Vector2(tile.X + 0.5f, tile.Y + 0.5f)) + Map.MapWindow.ContentAbsolutePosition;
            return new Point((int)onScreen.X, (int)onScreen.Y);
        }

        public string Hover(Vector3Int tile, KeyModifiers modifiers = NoKeys)
        {
            Map.PointerState.CursorPosition = CursorAt(tile);
            Map.PointerState.HeldModifiers = modifiers;
            Map.MapWindow.IsPointerOver = true;
            return NextFrame();
        }

        public string NextFrame()
        {
            Map.MapWindow.Update(OneFrame);
            ClickText.Update();
            CursorText.Update(OneFrame);
            return CursorText.ShownText;
        }
    }

    private static Fixture Build(IMapSight? sight = null)
    {
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(PotionItemId, "Test Potion", null, "p", Color.White, Tags: [], Effects: []));
        var map = TestMapWindows.Create(300, 300, 1, PlayerPosition, itemCatalog: itemCatalog, sight: sight);
        var opened = new List<int>();
        map.MapWindow.OnOpenContainerRequested = (entityId, _) => opened.Add(entityId);
        var cursorText = new CursorTextContent(map.PointerState, TestFonts.Shared);
        var layers = new UiLayerStack();
        var fixture = new Fixture(map, cursorText, new MapClickCursorText(cursorText, map.MapWindow, layers), layers, opened);
        map.MapWindow.Update(OneFrame);
        return fixture;
    }

    private static void Place(Fixture fixture, Target target, Vector3Int position)
    {
        if (target == Target.Ground)
        {
            return;
        }

        var components = fixture.Map.ComponentManager;
        var world = fixture.Map.World;
        var transform = new TransformComponent(position, new Vector2Byte(1, 1));
        components.Merge(TargetEntityId, transform);
        world.PlaceEntityOnMap(TargetEntityId, position, ref transform);
        world.EntityKeys.Issue(TargetEntityId);
        components.Merge(TargetEntityId, new CurrencyComponent(5, 0));

        if (target is Target.ItemPile)
        {
            components.GetMultiPool<NonBlockingComponent>().Add(TargetEntityId, new NonBlockingComponent(NonBlockingKind.None));
            world.ConvertToNonBlocking(TargetEntityId, ref transform);
        }

        if (target is Target.Chest or Target.ItemPile or Target.Shop or Target.DestroyedShop)
        {
            components.Merge(TargetEntityId, new ContainerComponent());
        }

        if (target is Target.Shop or Target.DestroyedShop)
        {
            components.Merge(TargetEntityId, new ShopComponent(acceptedItems: null, buyMultiplier: 1.2f, sellMultiplier: 0.8f));
        }

        if (target is Target.Corpse or Target.DestroyedShop)
        {
            components.Merge(TargetEntityId, new DeadComponent(KilledBy: Game.World.ActionSource.Admin, DiedAtFrame: 0));
        }
    }

    private static void SetLootOwner(Fixture fixture, Engine.ECS.Entities.EntityKey ownerKey)
    {
        var dead = fixture.Map.ComponentManager.GetPackedPool<DeadComponent>();
        dead.TrySet(TargetEntityId, dead.GetReadonly(TargetEntityId) with { LootOwnerEntityKey = ownerKey });
    }

    private static Vector3Int? WalkDestination(Fixture fixture) =>
        fixture.Map.ComponentManager.GetPackedPool<MovementComponent>().GetReadonly(TestMapWindows.PlayerEntityId).TargetMapPosition;

    [TestMethod]
    [DataRow(Target.Ground, NoKeys, "")]
    [DataRow(Target.Creature, NoKeys, "")]
    [DataRow(Target.Chest, NoKeys, "Open")]
    [DataRow(Target.ItemPile, NoKeys, "Open")]
    [DataRow(Target.DestroyedShop, NoKeys, "Open")]
    [DataRow(Target.Corpse, NoKeys, "Loot")]
    [DataRow(Target.Shop, NoKeys, "Trade")]
    [DataRow(Target.Ground, KeyModifiers.Control, "Inspect")]
    [DataRow(Target.Chest, KeyModifiers.Control, "Inspect")]
    [DataRow(Target.Chest, KeyModifiers.Control | KeyModifiers.Shift, "Inspect")]
    [DataRow(Target.Chest, KeyModifiers.Control | KeyModifiers.Alt, "Inspect")]
    [DataRow(Target.Ground, KeyModifiers.Shift, "")]
    [DataRow(Target.Chest, KeyModifiers.Shift, "")]
    [DataRow(Target.Creature, KeyModifiers.Shift, "")]
    [DataRow(Target.Ground, KeyModifiers.Alt, "Force Move")]
    [DataRow(Target.Chest, KeyModifiers.Alt, "Force Move")]
    [DataRow(Target.Ground, KeyModifiers.Shift | KeyModifiers.Alt, "")]
    public void TheWordSaysWhatTheClickDoes_NearAndFar(Target target, KeyModifiers modifiers, string expected)
    {
        foreach (var position in new[] { BesidePlayer, FarFromPlayer })
        {
            var fixture = Build();
            Place(fixture, target, position);

            Assert.AreEqual(expected, fixture.Hover(position, modifiers), $"{target} at {position}");
        }
    }

    [TestMethod]
    [DataRow(Target.Chest)]
    [DataRow(Target.ItemPile)]
    [DataRow(Target.Corpse)]
    [DataRow(Target.Shop)]
    [DataRow(Target.DestroyedShop)]
    public void PressingWhereAWordNamesAContainer_OpensIt_OrWalksToItUnderTheSameWord(Target target)
    {
        var near = Build();
        Place(near, target, BesidePlayer);
        Assert.AreNotEqual(string.Empty, near.Hover(BesidePlayer));
        near.Map.MapWindow.HandlePress(near.CursorAt(BesidePlayer), NoKeys);
        CollectionAssert.AreEqual(new[] { TargetEntityId }, near.Opened);

        var far = Build();
        Place(far, target, FarFromPlayer);
        var word = far.Hover(FarFromPlayer);
        far.Map.MapWindow.HandlePress(far.CursorAt(FarFromPlayer), NoKeys);
        Assert.IsEmpty(far.Opened);
        Assert.AreEqual(FarFromPlayer, WalkDestination(far));
        Assert.AreEqual(word, far.Map.PlayerMovement.ArrivalLabel);
    }

    [TestMethod]
    public void ForceMoveWalks_AndInspectSelects_WhereTheyAreShown()
    {
        var fixture = Build();
        Place(fixture, Target.Chest, FarFromPlayer);

        Assert.AreEqual("Inspect", fixture.Hover(FarFromPlayer, KeyModifiers.Control));
        Assert.IsFalse(fixture.Map.MapWindow.HandlePress(fixture.CursorAt(FarFromPlayer), KeyModifiers.Control));
        fixture.Map.MapWindow.HandleClick(fixture.CursorAt(FarFromPlayer), KeyModifiers.Control);
        Assert.AreEqual(new Point(FarFromPlayer.X, FarFromPlayer.Y), fixture.Map.MapViewState.SelectedMapNodePosition);
        Assert.IsNull(WalkDestination(fixture));

        Assert.AreEqual("Force Move", fixture.Hover(FarFromPlayer, KeyModifiers.Alt));
        Assert.IsTrue(fixture.Map.MapWindow.HandlePress(fixture.CursorAt(FarFromPlayer), KeyModifiers.Alt));
        Assert.IsTrue(fixture.Map.PlayerMovement.Walk!.Target.IsForceMove);
    }

    [TestMethod]
    public void OverThePlayer_CtrlInspects_AndAPlainClickHasNoWord()
    {
        var fixture = Build();

        Assert.AreEqual(string.Empty, fixture.Hover(PlayerPosition));
        Assert.AreEqual("Inspect", fixture.Hover(PlayerPosition, KeyModifiers.Control));
    }

    [TestMethod]
    public void AltOnAnItemLabel_SaysWhatItsEntityDoes()
    {
        var fixture = Build();
        Place(fixture, Target.ItemPile, BesidePlayer);
        fixture.Hover(FarFromPlayer, KeyModifiers.Alt);
        var label = fixture.Map.MapWindow.ItemLabels.Labels.Single();
        var origin = fixture.Map.MapWindow.ContentAbsolutePosition;

        fixture.Map.PointerState.CursorPosition = new Point((int)origin.X + label.Area.Center.X, (int)origin.Y + label.Area.Center.Y);

        Assert.AreEqual("Open", fixture.NextFrame());
    }

    [TestMethod]
    public void WithADropArmed_TheMapSaysNothingOfItsOwn_AndTheWordReturnsAfter()
    {
        var fixture = Build();
        Place(fixture, Target.Chest, BesidePlayer);
        Assert.AreEqual("Open", fixture.Hover(BesidePlayer));
        var stackInstanceId = InventoryActions.AddItem(fixture.Map.ComponentManager, TestMapWindows.PlayerEntityId, PotionItemId, quantity: 1);
        _ = new DropCursorText(fixture.CursorText, fixture.Map.ActionTargetingController);

        fixture.Map.ActionTargetingController.ArmDrop(ItemDrop.WholeStackOf(stackInstanceId));

        Assert.AreEqual(DropCursorText.DropText, fixture.NextFrame());
        Assert.AreEqual(MapClickKind.None, fixture.Map.MapWindow.DecideClick(fixture.CursorAt(BesidePlayer), KeyModifiers.Control).Kind);

        fixture.Map.MapWindow.HandleEscape();
        Assert.AreEqual("Open", fixture.NextFrame());
    }

    [TestMethod]
    [DataRow(Target.Corpse, "Loot")]
    [DataRow(Target.DestroyedShop, "Open")]
    public void ReservedLoot_SaysSo_UntilTheReservationEnds_WithTheMouseStill(Target target, string word)
    {
        var fixture = Build();
        Place(fixture, target, BesidePlayer);
        SetLootOwner(fixture, fixture.Map.World.EntityKeys.Issue(LootOwnerEntityId));
        Assert.AreEqual($"{word} (reserved)", fixture.Hover(BesidePlayer));

        AdminMode.IsOn = true;
        try
        {
            Assert.AreEqual(word, fixture.NextFrame());
        }
        finally
        {
            AdminMode.IsOn = false;
        }

        Assert.AreEqual($"{word} (reserved)", fixture.NextFrame());
        SetLootOwner(fixture, default);
        Assert.AreEqual(word, fixture.NextFrame());
    }

    [TestMethod]
    public void AContainerThePlayerCannotSee_IsNotNamed()
    {
        var fixture = Build(new TestMapSight([TestMapWindows.PlayerEntityId]));
        Place(fixture, Target.Chest, BesidePlayer);

        Assert.AreEqual(string.Empty, fixture.Hover(BesidePlayer));
    }

    [TestMethod]
    public void TheWordHides_OffTheMap_WhileDragging_WithAButtonDown_AndUnderAPopup_ThenReturns()
    {
        var fixture = Build();
        Place(fixture, Target.Chest, BesidePlayer);
        var mapWindow = fixture.Map.MapWindow;
        var pointer = fixture.Map.PointerState;
        var popup = new OpenPopup();
        Assert.AreEqual("Open", fixture.Hover(BesidePlayer));

        AssertHiddenWhile("off the map", () => mapWindow.IsPointerOver = false, () => mapWindow.IsPointerOver = true);
        AssertHiddenWhile("dragging", () => pointer.ContentDrag = new ContentDragState(true, null, Vector2.One, pointer.CursorPosition), () => pointer.ContentDrag = default);
        AssertHiddenWhile("a button down", () => pointer.IsButtonHeld = true, () => pointer.IsButtonHeld = false);
        AssertHiddenWhile("a popup open", () => fixture.Layers.OpenLightDismiss(popup), () => fixture.Layers.CloseLightDismiss(popup));

        void AssertHiddenWhile(string reason, Action begin, Action end)
        {
            begin();
            Assert.AreEqual(string.Empty, fixture.NextFrame(), reason);
            end();
            Assert.AreEqual("Open", fixture.NextFrame(), $"After {reason}.");
        }
    }

    [TestMethod]
    public void WhilePaused_TheWordStillShows()
    {
        var fixture = Build();
        Place(fixture, Target.Chest, BesidePlayer);
        fixture.Map.MapViewState.IsPausedByPlayer = true;

        Assert.AreEqual("Open", fixture.Hover(BesidePlayer));
    }

    [TestMethod]
    public void AltOverABlockedTile_IsRefused_AndSoIsTheClick()
    {
        var fixture = Build();
        var world = fixture.Map.World;
        var wall = world.Terrain.Register(TestTerrain.Define("test:wall", "Wall", "", "#", Color.Gray, BlocksMovement: true));
        world.SetStructure(FarFromPlayer, new Game.Terrain.TerrainCell(wall));
        var refusals = new List<string>();
        fixture.Map.PlayerMovement.WalkRefused += refusals.Add;
        var refusalCursor = new MapClickRefusalInputHandler(fixture.ClickText);

        Assert.AreEqual(PlayerMovementController.TileBlockedText, fixture.Hover(FarFromPlayer, KeyModifiers.Alt));
        Assert.IsTrue(refusalCursor.IsInputRefusedAt(fixture.Map.MapWindow, Point.Zero));
        Assert.IsFalse(refusalCursor.IsInputRefusedAt(null, Point.Zero));

        fixture.Map.MapWindow.HandlePress(fixture.CursorAt(FarFromPlayer), KeyModifiers.Alt);
        CollectionAssert.AreEqual(new[] { PlayerMovementController.TileBlockedText }, refusals);
        Assert.AreEqual(FarFromPlayer, fixture.Map.PlayerMovement.RefusedMark!.Value.Tile);
        Assert.IsNull(WalkDestination(fixture));

        var popup = new OpenPopup();
        fixture.Layers.OpenLightDismiss(popup);
        fixture.NextFrame();
        Assert.IsFalse(fixture.ClickText.IsRefused, "Under a popup the next press only closes it.");
        fixture.Layers.CloseLightDismiss(popup);

        Assert.AreEqual(string.Empty, fixture.Hover(FarFromPlayer), "Without Alt it walks as near as it can.");
        Assert.IsFalse(fixture.ClickText.IsRefused);
    }

    [TestMethod]
    public void TheMenu_MarksOnlyTheOptionAPlainClickTakes()
    {
        var fixture = Build();
        Place(fixture, Target.ItemPile, BesidePlayer);
        const int OtherPileEntityId = 11;
        var transform = new TransformComponent(BesidePlayer, new Vector2Byte(1, 1));
        fixture.Map.ComponentManager.Merge(OtherPileEntityId, transform);
        fixture.Map.ComponentManager.GetMultiPool<NonBlockingComponent>().Add(OtherPileEntityId, new NonBlockingComponent(NonBlockingKind.None));
        fixture.Map.World.PlaceEntityOnMap(OtherPileEntityId, BesidePlayer, ref transform);
        fixture.Map.ComponentManager.Merge(OtherPileEntityId, new ContainerComponent());

        fixture.Map.MapWindow.TryOpenEntityContextMenuAt(fixture.CursorAt(BesidePlayer));
        var labels = fixture.Map.MapWindow.ContextMenuController.Menu.ChildElements.OfType<Button>().Select(MenuRows.LabelOf).ToArray();

        Assert.AreEqual(1, labels.Count(static label => label == "Open *"));
        Assert.AreEqual(1, labels.Count(static label => label == "Open"));
        Assert.AreEqual(1, labels.Count(static label => label.EndsWith('*')), string.Join(", ", labels));
    }

    [TestMethod]
    public void WalkHere_IsMarkedOnOpenGround_AndNotOfferedOnAWall_AndUnmarkedBesideAnOpenableThing()
    {
        var fixture = Build();
        static string[] LabelsAt(Fixture fixture, Vector3Int tile)
        {
            fixture.Map.MapWindow.TryOpenEntityContextMenuAt(fixture.CursorAt(tile));
            return fixture.Map.MapWindow.ContextMenuController.Menu.ChildElements.OfType<Button>().Select(MenuRows.LabelOf).ToArray();
        }

        Assert.Contains("Walk here *", LabelsAt(fixture, FarFromPlayer));

        Place(fixture, Target.ItemPile, BesidePlayer);
        Assert.Contains("Walk here", LabelsAt(fixture, BesidePlayer), "A plain click opens the pile.");

        var blocked = Build();
        Place(blocked, Target.Shop, FarFromPlayer);
        var world = blocked.Map.World;
        var wall = world.Terrain.Register(TestTerrain.Define("test:wall", "Test Wall", "", "#", Color.Gray, BlocksMovement: true));
        world.SetStructure(FarFromPlayer, new Game.Terrain.TerrainCell(wall));
        var labels = LabelsAt(blocked, FarFromPlayer);
        Assert.Contains("Trade *", labels);
        Assert.IsFalse(labels.Any(static label => label.StartsWith("Walk here", StringComparison.Ordinal)), string.Join(", ", labels));
    }
}
