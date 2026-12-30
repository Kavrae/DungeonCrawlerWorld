using UIEngine.Input;
using UIEngine.TileMaps;
using Tests.UIEngine;
using Engine.ECS.Components;
using Engine.Math;
using Presentation.Input;
using Engine.Tiles;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Components;
using Game.Modules.Containers;
using Game.Modules.Core.Components;
using Game.Modules.Death.Components;
using Game.Modules.Health.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Movement.Components;
using Game.Modules.Shops.Components;
using Game.Tags;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.MapRendering;
using Presentation.UI;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>
/// Regression coverage for SelectMapNodes indexing off the map: _tileColumns/_tileRows are
/// sized off the visible viewport (see MapWindow's background/glyph resolution), which can
/// be larger than the actual map, so a click can land inside the viewport but past the
/// map's real edge. SelectMapNodes must reject that rather than handing SelectionWindowContent
/// an out-of-bounds SelectedMapNodePosition (which crashed with an IndexOutOfRangeException
/// on Map.MapNodes before this fix).
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class MapWindowTests
{
    private const int PlayerEntityId = TestMapWindows.PlayerEntityId;

    /// <summary>Mirrors ThreeQuarterTestView.TileScale -- kept as its own constant here so every tile-size-derived literal below is computed from one place instead of a second hand-copied magic number.</summary>
    private const int TileSizePixels = 36;

    /// <summary>
    /// Visible column/row count ThreeQuarterProjection computes for BuildMapWindowCore's fixed
    /// 1256x776 content size at the game's scale -- floor(contentSize / TileSizePixels) + 2, see that
    /// method's own margin comment. Verified against the real camera rather than re-derived by
    /// hand in each test that needs it.
    /// </summary>
    private const int ViewportColumns = 36;

    private const int ViewportRows = 23;

    /// <summary>Column/row the camera centers a followed player on -- the tile under the middle of the 1256x776 content, verified against the real camera's initial CenterCameraOn.</summary>
    private const int ScreenCenterColumn = 17;

    private const int ScreenCenterRow = 10;

    private static (Game.World.World World, MapViewState MapViewState, MapWindow MapWindow) BuildMapWindow(int mapSizeX, int mapSizeY, int mapSizeZ)
    {
        var (world, mapViewState, mapWindow, _) = BuildMapWindowCore(mapSizeX, mapSizeY, mapSizeZ, playerPosition: null);
        return (world, mapViewState, mapWindow);
    }

    /// <summary>Same as BuildMapWindow, plus a player entity at playerPosition -- for exercising WASD movement/camera-follow, which need World.PlayerEntityId wired to something real.</summary>
    private static (Game.World.World World, MapViewState MapViewState, MapWindow MapWindow, ComponentManager ComponentManager) BuildMapWindowWithPlayer(int mapSizeX, int mapSizeY, int mapSizeZ, Vector3Int playerPosition) =>
        BuildMapWindowCore(mapSizeX, mapSizeY, mapSizeZ, playerPosition);

    /// <summary>Gives the player an ActionLockComponent that has already cleared -- PlayerCommands only writes a command once ActionLockGate reads the player as free, and a missing component reads as locked.</summary>
    private static void UnlockPlayer(ComponentManager componentManager) =>
        componentManager.Merge(PlayerEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

    /// <summary>Same as BuildMapWindowWithPlayer, but also hands back the ActionCatalog MapWindow was built with -- for hotkey/action tests that need to register a test ActionDefinition before pressing anything.</summary>
    private static (Game.World.World World, MapViewState MapViewState, MapWindow MapWindow, ComponentManager ComponentManager, ActionCatalog ActionCatalog) BuildMapWindowWithPlayerAndActions(int mapSizeX, int mapSizeY, int mapSizeZ, Vector3Int playerPosition)
    {
        var actionCatalog = new ActionCatalog();
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowCore(mapSizeX, mapSizeY, mapSizeZ, playerPosition, actionCatalog);
        UnlockPlayer(componentManager);
        return (world, mapViewState, mapWindow, componentManager, actionCatalog);
    }

    /// <summary>Same as BuildMapWindowWithPlayerAndActions, but hands back the ItemCatalog instead -- for hotkey/item tests that need to register a test ItemDefinition before pressing anything.</summary>
    private static (Game.World.World World, MapViewState MapViewState, MapWindow MapWindow, ComponentManager ComponentManager, ItemCatalog ItemCatalog) BuildMapWindowWithPlayerAndItems(int mapSizeX, int mapSizeY, int mapSizeZ, Vector3Int playerPosition)
    {
        var itemCatalog = new ItemCatalog();
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowCore(mapSizeX, mapSizeY, mapSizeZ, playerPosition, itemCatalog: itemCatalog);
        UnlockPlayer(componentManager);
        return (world, mapViewState, mapWindow, componentManager, itemCatalog);
    }

    private static (Game.World.World World, MapViewState MapViewState, MapWindow MapWindow, ComponentManager ComponentManager) BuildMapWindowCore(int mapSizeX, int mapSizeY, int mapSizeZ, Vector3Int? playerPosition, ActionCatalog? actionCatalog = null, ItemCatalog? itemCatalog = null)
    {
        var harness = TestMapWindows.Create(mapSizeX, mapSizeY, mapSizeZ, playerPosition, actionCatalog, itemCatalog);
        HotbarKeysByMapWindow.AddOrUpdate(harness.MapWindow, new HotbarKeyInputHandler(harness.ActionTargetingController));
        return (harness.World, harness.MapViewState, harness.MapWindow, harness.ComponentManager);
    }

    /// <summary>The hotbar's keys for each map window built here: the input controller offers a key to them as well as to the focused map.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MapWindow, HotbarKeyInputHandler> HotbarKeysByMapWindow = [];

    private static void InAdminMode(Action test)
    {
        AdminMode.IsOn = true;
        try
        {
            test();
        }
        finally
        {
            AdminMode.IsOn = false;
        }
    }

    /// <summary>A key press as the input controller hands it out with the map focused: to the map's own keys and to the hotbar's.</summary>
    private static void PressKeys(MapWindow mapWindow, KeyboardState current, KeyboardState previous)
    {
        var keys = mapWindow.KeyboardFrame(current, previous);
        if (HotbarKeysByMapWindow.TryGetValue(mapWindow, out var hotbarKeys))
        {
            hotbarKeys.HandleKeys(keys);
        }
    }

    [TestMethod]
    public void SelectMapNodes_ClickWithinViewportButPastMapEdge_DoesNotThrowAndLeavesSelectionUnset()
    {
        var (_, mapViewState, mapWindow) = BuildMapWindow(5, 5, 1);

        // Team zoom = 36px tiles; the viewport (1256px content / 36 + 2 = 36 columns) is
        // far larger than this 5-wide map, so tile column 10 is visible but off the map.
        mapWindow.SelectMapNodes(new Point(10 * TileSizePixels + 1, 1));

        Assert.IsNull(mapViewState.SelectedMapNodePosition);
    }

    [TestMethod]
    public void HandlePress_OnFloor_WalksThePlayerThere()
    {
        var (_, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        UnlockPlayer(componentManager);
        var pressPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(104, 100, 0));
        mapViewState.SelectedMapNodePosition = null;

        Assert.IsTrue(mapWindow.HandlePress(pressPosition, global::UIEngine.Input.KeyModifiers.None));

        var movement = componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(new Vector3Int(104, 100, 0), movement.TargetMapPosition);
        Assert.AreEqual(new Vector3Int(101, 100, 0), movement.NextMapPosition);
        Assert.IsNull(mapViewState.SelectedMapNodePosition, "A press walks; it never selects.");
    }

    [TestMethod]
    public void HandlePress_WithCtrl_IsLeftToTheClick_WhichSelectsTheTile()
    {
        var (_, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        var clickPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(104, 100, 0));
        mapViewState.SelectedMapNodePosition = null;

        Assert.IsFalse(mapWindow.HandlePress(clickPosition, global::UIEngine.Input.KeyModifiers.Control));
        mapWindow.HandleClick(clickPosition, global::UIEngine.Input.KeyModifiers.Control);

        Assert.AreEqual(new Point(104, 100), mapViewState.SelectedMapNodePosition);
        Assert.IsNull(componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition);
    }

    [TestMethod]
    public void HandleClick_WithoutCtrl_SelectsNothing()
    {
        var (_, mapViewState, mapWindow, _) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        var clickPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(104, 100, 0));
        mapViewState.SelectedMapNodePosition = null;

        mapWindow.HandleClick(clickPosition);

        Assert.IsNull(mapViewState.SelectedMapNodePosition);
    }

    [TestMethod]
    public void HandlePress_WhileSomethingIsArmed_IsLeftToTheClick()
    {
        var (_, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        var pressPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(104, 100, 0));
        mapViewState.ArmedActionId = Guid.NewGuid();

        Assert.IsFalse(mapWindow.HandlePress(pressPosition, global::UIEngine.Input.KeyModifiers.None));
        Assert.IsNull(componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition);
    }

    [TestMethod]
    public void HandlePress_WhilePaused_QueuesTheWalk_WhichGoesOnlyOnceTheGameRuns()
    {
        var (_, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        UnlockPlayer(componentManager);
        var pressPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(104, 100, 0));
        mapViewState.IsPausedByPlayer = true;

        mapWindow.HandlePress(pressPosition, global::UIEngine.Input.KeyModifiers.None);

        Assert.AreEqual(new Vector3Int(104, 100, 0), componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition, "The destination and path are set while paused.");
        Assert.AreEqual(new Vector3Int(100, 100, 0), componentManager.GetDirectPool<TransformComponent>().GetReadonly(PlayerEntityId).Position, "Nothing moves until the game runs.");
    }

    [TestMethod]
    public void SelectMapNodes_ClickOnMap_SetsSelection()
    {
        var (_, mapViewState, mapWindow) = BuildMapWindow(5, 5, 1);

        mapWindow.SelectMapNodes(new Point(1 * TileSizePixels + 1, 1 * TileSizePixels + 1));

        Assert.AreEqual(new Point(1, 1), mapViewState.SelectedMapNodePosition);
    }

    /// <summary>
    /// Regression test: Initialize called UpdateMaxScrollPosition before UpdateTileSizes, so
    /// max scroll was computed against a still-zero visible tile count -- the bound ended up
    /// as the full map width/height instead of (map size - visible tiles), letting the map
    /// scroll a whole extra viewport past its real edge (reported as "scrolls too far").
    /// With a 200-wide map and ViewportColumns visible columns at Team zoom (1256px content /
    /// 36px tiles + 2 -- see UpdateTileSizes' own margin comment), the correct max scroll is
    /// 200 - ViewportColumns = 164, which puts the map's last column (199) at the window's
    /// rightmost visible column (index ViewportColumns - 1 = 35).
    /// </summary>
    [TestMethod]
    public void UpdateScrollPosition_ScrollingPastMax_StopsWithMapsLastColumnAtWindowsRightEdge()
    {
        var (_, mapViewState, mapWindow) = BuildMapWindow(200, 5, 1);

        mapWindow.UpdateScrollPosition(new Point(100_000, 0));
        mapWindow.SelectMapNodes(new Point((ViewportColumns - 3) * TileSizePixels + 1, 1));

        Assert.AreEqual(new Point(199, 0), mapViewState.SelectedMapNodePosition);
    }

    [TestMethod]
    public void ChangeLayer_ClampsToValidRange()
    {
        // 3-deep map (UnderGround/Ground/Flying) -- MapWindow starts on Ground (index 1).
        // CurrentMapLayer lives on MapViewState (shared with SelectionWindowContent), not MapWindow.
        var (_, mapViewState, mapWindow) = BuildMapWindow(5, 5, 3);
        Assert.AreEqual(1, mapViewState.CurrentMapLayer);

        mapWindow.ChangeLayer(1);
        Assert.AreEqual(2, mapViewState.CurrentMapLayer);

        mapWindow.ChangeLayer(1);
        Assert.AreEqual(2, mapViewState.CurrentMapLayer, "Already at the topmost layer -- must not go past it.");

        mapWindow.ChangeLayer(-1);
        mapWindow.ChangeLayer(-1);
        Assert.AreEqual(0, mapViewState.CurrentMapLayer);

        mapWindow.ChangeLayer(-1);
        Assert.AreEqual(0, mapViewState.CurrentMapLayer, "Already at the bottommost layer -- must not go below it.");
    }

    /// <summary>
    /// MapWindow's own hotkeys (see OnKeyPressAction) -- UiInputController only ever routes
    /// the whole keyboard state to whichever window is focused (see
    /// UiInputControllerTests.HotkeysAreRoutedToTheFocusedWindow), so these are tested
    /// directly against the window rather than through a real UiInputController.
    /// </summary>
    [TestMethod]
    public void Keys_PressingSpace_TogglesIsPaused()
    {
        var (_, _, mapWindow) = BuildMapWindow(5, 5, 1);
        Assert.IsFalse(mapWindow.IsPaused);

        PressKeys(mapWindow, new KeyboardState(Keys.Space), new KeyboardState());
        Assert.IsTrue(mapWindow.IsPaused);

        PressKeys(mapWindow, new KeyboardState(), new KeyboardState(Keys.Space));
        Assert.IsTrue(mapWindow.IsPaused, "Releasing Space must not toggle pause again.");

        PressKeys(mapWindow, new KeyboardState(Keys.Space), new KeyboardState());
        Assert.IsFalse(mapWindow.IsPaused);
    }

    [TestMethod]
    public void TheInspectorsEditMode_HoldsThePause_AndLeavesThePlayersOwnPauseAsItWas()
    {
        var (_, mapViewState, mapWindow) = BuildMapWindow(5, 5, 1);

        mapViewState.IsEditingComponents = true;
        Assert.IsTrue(mapWindow.IsPaused);

        PressKeys(mapWindow, new KeyboardState(Keys.Space), new KeyboardState());
        mapViewState.IsEditingComponents = false;
        Assert.IsTrue(mapWindow.IsPaused, "Space pressed while editing pauses for the player once editing ends.");

        PressKeys(mapWindow, new KeyboardState(), new KeyboardState(Keys.Space));
        PressKeys(mapWindow, new KeyboardState(Keys.Space), new KeyboardState());
        mapViewState.IsEditingComponents = true;
        mapViewState.IsEditingComponents = false;
        Assert.IsFalse(mapWindow.IsPaused);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AMovementKeyTypedIntoAMenu_MovesNothing(bool isTyped)
    {
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0));
        UnlockPlayer(harness.ComponentManager);
        var keys = new FrameKeys();
        keys.Begin(new KeyboardState(Keys.D), new KeyboardState());
        if (isTyped)
        {
            keys.MarkUsed(0, KeyPressState.Typing);
        }

        harness.MapWindow.HandleKeysHeld(keys);

        var nextPosition = harness.ComponentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).NextMapPosition;
        Assert.AreEqual(isTyped, nextPosition != new Vector3Int(101, 100, 0));
    }

    /// <summary>
    /// WASD moves the player character (through MovementComponent.NextMapPosition, like any
    /// other entity -- see PlayerCommands.Flush), not the camera. A fresh press moves
    /// immediately (no initial delay), but the camera must not follow until the queued move
    /// actually lands -- MovementSystem applies it later (possibly much later, if the player's
    /// action lock is still counting down from a previous move) -- and then only after its pause.
    /// </summary>
    [TestMethod]
    public void Keys_PressingD_MovesPlayerImmediatelyButCameraWaitsForTheActualMove()
    {
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0));
        var (mapViewState, mapWindow, componentManager) = (harness.MapViewState, harness.MapWindow, harness.ComponentManager);
        UnlockPlayer(componentManager);
        var movementPool = componentManager.GetPackedPool<MovementComponent>();
        var transformPool = componentManager.GetDirectPool<TransformComponent>();

        // Team zoom = 36px tiles, viewport is ViewportColumns x ViewportRows; ScreenCenterColumn/
        // ScreenCenterRow is screen-center, so clicking there resolves to the player's own
        // position once the camera starts centered on them (see MapWindow.Initialize's initial
        // CenterCameraOn).
        mapWindow.SelectMapNodes(new Point(ScreenCenterColumn * TileSizePixels + 1, ScreenCenterRow * TileSizePixels + 1));
        Assert.AreEqual(new Point(100, 100), mapViewState.SelectedMapNodePosition, "Camera should start centered on the player.");

        PressKeys(mapWindow, new KeyboardState(Keys.D), new KeyboardState());
        Assert.AreEqual(new Vector3Int(101, 100, 0), movementPool.GetReadonly(PlayerEntityId).NextMapPosition, "A fresh press while unlocked must be written immediately.");

        mapWindow.SelectMapNodes(new Point(ScreenCenterColumn * TileSizePixels + 1, ScreenCenterRow * TileSizePixels + 1));
        Assert.AreEqual(new Point(100, 100), mapViewState.SelectedMapNodePosition, "Camera must not follow a merely-queued target -- MovementSystem hasn't moved the entity yet.");

        // Simulate MovementSystem actually applying the move (e.g. once the action lock clears).
        transformPool.TrySet(PlayerEntityId, transformPool.GetReadonly(PlayerEntityId) with { Position = new Vector3Int(101, 100, 0) });
        UpdateFrames(harness, 1);
        Assert.AreEqual(new Vector2(100, 100), harness.Camera.CenterPosition, "The camera pauses before it follows.");

        UpdateFrames(harness, 60);
        mapWindow.SelectMapNodes(new Point(ScreenCenterColumn * TileSizePixels + 1, ScreenCenterRow * TileSizePixels + 1));
        Assert.AreEqual(new Point(101, 100), mapViewState.SelectedMapNodePosition, "Camera should follow once the entity's own position actually changes.");
    }

    private static readonly GameTime OneFrame = new(TimeSpan.Zero, TimeSpan.FromSeconds(1 / 60d));

    private static void UpdateFrames(TestMapWindows.MapWindowHarness harness, int frames)
    {
        for (var frame = 0; frame < frames; frame++)
        {
            harness.Steps.Advance();
            harness.MapWindow.Update(OneFrame);
        }
    }

    private static void StepPlayerTo(TestMapWindows.MapWindowHarness harness, int x, int y) =>
        TestTransforms.Set(harness.ComponentManager, PlayerEntityId, new TransformComponent(new Vector3Int(x, y, 0), new Vector2Byte(1, 1)));

    [TestMethod]
    public void TheRingUnderAnInspectedEntity_SlidesWithIt_WhileTheTileStays()
    {
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0));
        harness.MapViewState.InspectionMode = InspectionMode.Detail;
        harness.MapViewState.InspectedEntityId = PlayerEntityId;
        harness.Steps.Advance(TestEntitySteps.Move(PlayerEntityId, 99, 100, 100, 100));
        harness.MapWindow.Update(OneFrame);
        var marks = new List<MapGroundMark>();

        harness.Overlay.CollectGroundMarks(marks);

        var ring = marks.Single(mark => mark.Shape == MapGroundMarkShape.Ring);
        Assert.AreEqual(new Point(100, 100), ring.Position);
        Assert.AreEqual(-0.9f, ring.SlideOffset.X, 0.001f);
    }

    [TestMethod]
    public void APressThatStartsNoWalk_HoldsTheCameraUntilItsRelease()
    {
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0));
        var pressPosition = ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, new Vector3Int(104, 100, 0));

        Assert.IsFalse(harness.MapWindow.HandlePress(pressPosition, global::UIEngine.Input.KeyModifiers.Control));
        harness.PointerState.IsButtonHeld = true;
        StepPlayerTo(harness, 101, 100);
        UpdateFrames(harness, 120);
        Assert.AreEqual(new Vector2(100, 100), harness.Camera.CenterPosition, "Held, however long.");

        harness.PointerState.IsButtonHeld = false;
        UpdateFrames(harness, 60);
        Assert.AreEqual(new Vector2(101, 100), harness.Camera.CenterPosition);
    }

    [TestMethod]
    public void APressThatWalks_NeverHoldsTheCamera()
    {
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0));
        UnlockPlayer(harness.ComponentManager);
        var pressPosition = ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, new Vector3Int(104, 100, 0));

        Assert.IsTrue(harness.MapWindow.HandlePress(pressPosition, global::UIEngine.Input.KeyModifiers.None));
        harness.PointerState.IsButtonHeld = true;
        StepPlayerTo(harness, 101, 100);
        UpdateFrames(harness, 60);

        Assert.AreEqual(new Vector2(101, 100), harness.Camera.CenterPosition);
    }

    [TestMethod]
    public void AJumpOfMoreThanATile_CentresTheCameraAtOnce()
    {
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0));

        StepPlayerTo(harness, 120, 130);
        UpdateFrames(harness, 1);

        Assert.AreEqual(new Vector2(120, 130), harness.Camera.CenterPosition);
    }

    [TestMethod]
    public void WhilePaused_TheCameraStandsStill()
    {
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0));
        StepPlayerTo(harness, 101, 100);
        UpdateFrames(harness, 15);
        var center = harness.Camera.CenterPosition;

        for (var frame = 0; frame < 60; frame++)
        {
            harness.MapWindow.Update(OneFrame);
        }

        Assert.AreEqual(center, harness.Camera.CenterPosition);
    }

    /// <summary>Each fresh press replaces a step MovementSystem hasn't taken yet -- the action lock MovementSystem sets on the step itself is what paces movement.</summary>
    [TestMethod]
    public void Keys_AlternatingDirectionsBeforeTheStepLands_NewestPressWins()
    {
        var (_, _, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        UnlockPlayer(componentManager);
        var movementPool = componentManager.GetPackedPool<MovementComponent>();

        PressKeys(mapWindow, new KeyboardState(Keys.D), new KeyboardState());
        PressKeys(mapWindow, new KeyboardState(Keys.W), new KeyboardState());
        PressKeys(mapWindow, new KeyboardState(Keys.A), new KeyboardState(Keys.W));
        PressKeys(mapWindow, new KeyboardState(Keys.S), new KeyboardState(Keys.A));

        Assert.AreEqual(new Vector3Int(100, 101, 0), movementPool.GetReadonly(PlayerEntityId).NextMapPosition);
    }

    /// <summary>A held direction steps again as soon as the player is at rest and unlocked, with no repeat delay of its own.</summary>
    [TestMethod]
    public void Keys_HoldingD_StepsAgainOnceTheFirstStepHasLanded()
    {
        var (_, _, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        UnlockPlayer(componentManager);
        var movementPool = componentManager.GetPackedPool<MovementComponent>();
        var transformPool = componentManager.GetDirectPool<TransformComponent>();

        PressKeys(mapWindow, new KeyboardState(Keys.D), new KeyboardState());
        PressKeys(mapWindow, new KeyboardState(Keys.D), new KeyboardState(Keys.D));
        Assert.AreEqual(new Vector3Int(101, 100, 0), movementPool.GetReadonly(PlayerEntityId).NextMapPosition, "A held key must not replace a step that hasn't landed yet.");

        using (var transform = transformPool.Write(PlayerEntityId))
        {
            transform.Value.Position = new Vector3Int(101, 100, 0);
        }

        PressKeys(mapWindow, new KeyboardState(Keys.D), new KeyboardState(Keys.D));

        Assert.AreEqual(new Vector3Int(102, 100, 0), movementPool.GetReadonly(PlayerEntityId).NextMapPosition);
    }

    /// <summary>MovementSystem's TryMoveToNextMapPosition never re-validates bounds/occupancy for the player -- PlayerCommands must reject an off-map candidate itself before ever writing NextMapPosition.</summary>
    [TestMethod]
    public void Keys_PressingA_AtMapEdge_DoesNotQueueAnOffMapMove()
    {
        var (_, _, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(0, 100, 0));
        UnlockPlayer(componentManager);
        var movementPool = componentManager.GetPackedPool<MovementComponent>();

        PressKeys(mapWindow, new KeyboardState(Keys.A), new KeyboardState());

        Assert.IsNull(movementPool.GetReadonly(PlayerEntityId).NextMapPosition);
    }

    [TestMethod]
    public void SwitchingAdminModeOff_HomesTheCameraOnThePlayer()
    {
        var (_, mapViewState, mapWindow, _) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        var centerOfScreen = new Point(ScreenCenterColumn * TileSizePixels + 1, ScreenCenterRow * TileSizePixels + 1);
        AdminMode.IsOn = true;
        try
        {
            mapWindow.Update(new GameTime());
            mapWindow.HandleRightDragStart();
            mapWindow.HandleRightDrag(new Vector2(-3 * TileSizePixels, 0));
            mapWindow.SelectMapNodes(centerOfScreen);
            Assert.AreNotEqual(new Point(100, 100), mapViewState.SelectedMapNodePosition);
        }
        finally
        {
            AdminMode.IsOn = false;
        }

        mapWindow.Update(new GameTime());
        mapWindow.SelectMapNodes(centerOfScreen);

        Assert.AreEqual(new Point(100, 100), mapViewState.SelectedMapNodePosition);
    }

    [TestMethod]
    public void OutsideAdminMode_ARightDrag_MovesNothing_AndTheCameraKeepsFollowing()
    {
        var (_, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        var centerOfScreen = new Point(ScreenCenterColumn * TileSizePixels + 1, ScreenCenterRow * TileSizePixels + 1);

        mapWindow.HandleRightDragStart();
        mapWindow.HandleRightDrag(new Vector2(-3 * TileSizePixels, 0));
        mapWindow.HandleRightDragEnd();
        mapWindow.SelectMapNodes(centerOfScreen);
        Assert.AreEqual(new Point(100, 100), mapViewState.SelectedMapNodePosition);

        TestTransforms.Set(componentManager, PlayerEntityId, new TransformComponent(new Vector3Int(104, 100, 0), new Vector2Byte(1, 1)));
        mapWindow.Update(new GameTime());
        mapWindow.SelectMapNodes(centerOfScreen);
        Assert.AreEqual(new Point(104, 100), mapViewState.SelectedMapNodePosition);
    }

    /// <summary>
    /// In Admin Mode, a right-mouse-drag pans the camera directly (not through the player) and decouples it
    /// from following the player until HOME re-centers/re-couples.
    /// </summary>
    [TestMethod]
    public void InAdminMode_RightMouseDrag_DecouplesCameraFromPlayer_UntilHomeRecouples()
    {
        InAdminMode(() =>
        {
            var (_, mapViewState, mapWindow, _) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));

            // Team zoom = 36px tiles; drag left by 3 tiles' worth of pixels.
            mapWindow.HandleRightDragStart();
            mapWindow.HandleRightDrag(new Vector2(-3 * TileSizePixels, 0));

            PressKeys(mapWindow, new KeyboardState(Keys.D), new KeyboardState());

            mapWindow.SelectMapNodes(new Point(ScreenCenterColumn * TileSizePixels + 1, ScreenCenterRow * TileSizePixels + 1));
            Assert.AreNotEqual(new Point(101, 100), mapViewState.SelectedMapNodePosition, "Camera must not follow the player once right-drag has decoupled it.");

            PressKeys(mapWindow, new KeyboardState(Keys.Home), new KeyboardState());
            mapWindow.SelectMapNodes(new Point(ScreenCenterColumn * TileSizePixels + 1, ScreenCenterRow * TileSizePixels + 1));

            // Centers on the player's actual TransformComponent.Position (100,100) -- there's no
            // MovementSystem running in this MapWindow-level test to ever apply the queued
            // NextMapPosition (101,100), which is exactly why HOME must read the real transform
            // rather than assuming whatever was last queued.
            Assert.AreEqual(new Point(100, 100), mapViewState.SelectedMapNodePosition, "HOME must re-center on the player's actual position.");
        });
    }

    /// <summary>
    /// The whole point of the smooth-scroll rework: the drag is measured from a fixed start
    /// anchor (not accumulated per frame), and every pixel of movement immediately shifts
    /// rendering (see OnRightDragAction's _renderPixelOffset) -- not just once a whole tile has
    /// accumulated, which is what made panning feel jittery before. A mere 1px drag already
    /// moves the boundary between which screen pixel resolves to which map column.
    /// </summary>
    [TestMethod]
    public void OnRightDragAction_SubTileOffset_ShiftsWhichColumnAClickResolvesTo()
    {
        InAdminMode(() =>
        {
            var (_, mapViewState, mapWindow, _) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));

            // Without any drag, a click 1px before ScreenCenterColumn's left edge resolves to the
            // column before it.
            mapWindow.SelectMapNodes(new Point(ScreenCenterColumn * TileSizePixels - 1, ScreenCenterRow * TileSizePixels + 1));
            Assert.AreEqual(new Point(99, 100), mapViewState.SelectedMapNodePosition);

            mapWindow.HandleRightDragStart();

            // Team zoom = 36px tiles; 1px is nowhere near a whole tile, but must already shift
            // rendering by exactly that much.
            mapWindow.HandleRightDrag(new Vector2(-1, 0));

            mapWindow.SelectMapNodes(new Point(ScreenCenterColumn * TileSizePixels - 1, ScreenCenterRow * TileSizePixels + 1));
            Assert.AreEqual(new Point(100, 100), mapViewState.SelectedMapNodePosition, "A 1px drag must already shift rendering by 1px, not wait for a whole tile to accumulate.");
        });
    }

    /// <summary>
    /// The underlying tile grid (_currentScrollPosition/the background cache) only ever
    /// commits whole-tile steps -- a drag under a full tile leaves it untouched; only the
    /// render-time offset moves. The grid isn't "snapped to" (settled with zero offset) until
    /// the drag ends -- see OnRightDragEndAction's own tests below.
    /// </summary>
    [TestMethod]
    public void OnRightDragAction_MidDrag_DoesNotCommitUntilAFullTileIsCrossed()
    {
        var (_, mapViewState, mapWindow, _) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));

        mapWindow.HandleRightDragStart();

        // Team zoom = 36px tiles; 10px is comfortably short of a whole tile (unlike a value
        // near 36, this can't also tip the click's own resolved column over a boundary).
        mapWindow.HandleRightDrag(new Vector2(-10, 0));

        mapWindow.SelectMapNodes(new Point(ScreenCenterColumn * TileSizePixels + 1, ScreenCenterRow * TileSizePixels + 1));
        Assert.AreEqual(new Point(100, 100), mapViewState.SelectedMapNodePosition, "A drag under a full tile must not commit a grid scroll while still in progress.");
    }

    /// <summary>
    /// Regression test: _tileColumns/_tileRows originally had only a single extra tile of
    /// margin beyond the minimum needed to cover the content area (enough for a partial tile
    /// sitting at the edge when _renderPixelOffset is always 0). Once dragging could shift
    /// rendering by up to a whole tile, that single tile of margin ran out partway through a
    /// drag, leaving the right/bottom edge with no tile rendered there at all until the next
    /// whole-tile commit -- visible as that edge's tiles flickering in and out (see
    /// UpdateTileSizes' own margin comment for why a second extra tile fixes this). A click
    /// right at the window's actual content edge, during a near-full-tile drag, is exactly
    /// the scenario that starves without that second tile of margin.
    /// </summary>
    [TestMethod]
    public void OnRightDragAction_NearFullTileDrag_StillResolvesAClickAtTheContentsFarEdge()
    {
        var (_, mapViewState, mapWindow, _) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));

        mapWindow.HandleRightDragStart();

        // Team zoom = 36px tiles; TileSizePixels - 1 (35px) is as close to a full tile as
        // possible without crossing it -- the worst case for how far the render offset can eat
        // into the margin.
        mapWindow.HandleRightDrag(new Vector2(-(TileSizePixels - 1), 0));

        // 2px inside the window's actual content edge (1256px) -- must still resolve to a
        // real, on-map position, not be silently rejected for landing past _tileColumns.
        mapWindow.SelectMapNodes(new Point(1254, ScreenCenterRow * TileSizePixels + 1));
        Assert.IsNotNull(mapViewState.SelectedMapNodePosition, "The window's far edge must still resolve correctly during a near-full-tile drag.");
    }

    /// <summary>Ending the drag settles whatever sub-tile remainder is left onto the nearest whole tile -- past the halfway point rounds up to the next one.</summary>
    [TestMethod]
    public void OnRightDragEndAction_SnapsRemainderPastHalfATile_ToTheNextTile()
    {
        InAdminMode(() =>
        {
            var (_, mapViewState, mapWindow, _) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));

            mapWindow.HandleRightDragStart();

            // Team zoom = 36px tiles; 19px is just past half a tile (18px).
            mapWindow.HandleRightDrag(new Vector2(-19, 0));
            mapWindow.HandleRightDragEnd();

            mapWindow.SelectMapNodes(new Point(ScreenCenterColumn * TileSizePixels + 1, ScreenCenterRow * TileSizePixels + 1));
            Assert.AreEqual(new Point(101, 100), mapViewState.SelectedMapNodePosition, "Ending the drag must snap a past-half-tile remainder up to the next tile.");
        });
    }

    /// <summary>The other side of the rounding threshold -- an under-half-tile remainder settles back onto the current tile, not the next one.</summary>
    [TestMethod]
    public void OnRightDragEndAction_SnapsRemainderUnderHalfATile_BackToTheCurrentTile()
    {
        var (_, mapViewState, mapWindow, _) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));

        mapWindow.HandleRightDragStart();

        // Team zoom = 36px tiles; 17px is just under half a tile (18px).
        mapWindow.HandleRightDrag(new Vector2(-17, 0));
        mapWindow.HandleRightDragEnd();

        mapWindow.SelectMapNodes(new Point(ScreenCenterColumn * TileSizePixels + 1, ScreenCenterRow * TileSizePixels + 1));
        Assert.AreEqual(new Point(100, 100), mapViewState.SelectedMapNodePosition, "Ending the drag must settle an under-half-tile remainder back onto the current tile, not advance it.");
    }

    /// <summary>HOME must center on the player, but never scroll past the map's borders even when that means the player isn't exactly centered.</summary>
    [TestMethod]
    public void Keys_PressingHome_ClampsToMapBounds()
    {
        var (_, mapViewState, mapWindow, _) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(2, 2, 0));

        PressKeys(mapWindow, new KeyboardState(Keys.Home), new KeyboardState());

        mapWindow.SelectMapNodes(new Point(1, 1));
        Assert.AreEqual(new Point(0, 0), mapViewState.SelectedMapNodePosition, "Centering on (2,2) would want a negative scroll -- must clamp to 0, not go out of bounds.");
    }

    /// <summary>
    /// Page Up/Down can leave the viewed layer arbitrarily far from whatever layer the player
    /// actually occupies, with no way back except manually paging back -- HOME (and initial
    /// startup) must switch the viewed layer back to the player's own, not just recenter X/Y.
    /// </summary>
    [TestMethod]
    public void Initialize_AndKeys_PressingHome_SyncViewedLayerToThePlayers()
    {
        InAdminMode(() =>
        {
            var (_, mapViewState, mapWindow, _) = BuildMapWindowWithPlayer(300, 300, 3, new Vector3Int(100, 100, 0));

            Assert.AreEqual(0, mapViewState.CurrentMapLayer, "Should start viewing the player's own layer (UnderGround), not the default Ground.");

            mapWindow.ChangeLayer(2);
            Assert.AreEqual(2, mapViewState.CurrentMapLayer, "Sanity check -- now viewing Flying, away from the player.");

            PressKeys(mapWindow, new KeyboardState(Keys.Home), new KeyboardState());

            Assert.AreEqual(0, mapViewState.CurrentMapLayer, "HOME must switch back to the layer the player actually occupies.");
        });
    }

    [TestMethod]
    public void Keys_PressingPageUp_ChangesLayer()
    {
        var (_, mapViewState, mapWindow) = BuildMapWindow(5, 5, 3);
        Assert.AreEqual(1, mapViewState.CurrentMapLayer);

        PressKeys(mapWindow, new KeyboardState(Keys.PageUp), new KeyboardState());

        Assert.AreEqual(2, mapViewState.CurrentMapLayer);
    }

    private static readonly Guid TestActionId = new("99999999-9999-9999-9999-999999999999");

    private static void RegisterTestAdjacentAction(ActionCatalog actionCatalog) =>
        actionCatalog.Register(new ActionDefinition(
            TestActionId, "Test Adjacent", null, "#", default, [],
            Effects: [Effect.None],
            Activator: new DirectAction(new TargetingSpec(TargetShape.Adjacent, MaximumRange: 0, Anchor: TargetAnchor.Caster), new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));

    [TestMethod]
    public void AnArmedAdjacentSwing_ClickedOnAFarCreature_WalksUpToIt_InsteadOfSwingingInPlace()
    {
        var (world, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestAdjacentAction(actionCatalog);
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(TestActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, TestActionId));
        var creaturePosition = new Vector3Int(106, 100, 0);
        var transform = new TransformComponent(creaturePosition, new Vector2Byte(1, 1));
        componentManager.Merge(CorpseEntityId, transform);
        world.PlaceEntityOnMap(CorpseEntityId, creaturePosition, ref transform);
        world.EntityKeys.Issue(CorpseEntityId);
        PressKeys(mapWindow, new KeyboardState(Keys.D4), new KeyboardState());
        var screenPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, creaturePosition);
        mapWindow.UpdateHoveredTile(screenPosition);

        mapWindow.HandleClick(screenPosition);

        Assert.IsFalse(componentManager.GetPackedPool<PendingActionActivationComponent>().Has(PlayerEntityId), "Nothing swings in place.");
        Assert.AreEqual(creaturePosition, componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition);
        Assert.IsNull(mapViewState.ArmedActionId, "The walk carries the swing now: arming is free for something else.");
    }

    private static readonly Guid SecondTestActionId = new("88888888-8888-8888-8888-888888888888");

    [TestMethod]
    public void ArmingSomethingElseDuringAWalkIntoRange_LeavesTheWalk_WhichUsesWhatWasAimed_OnArrival()
    {
        var actionCatalog = new ActionCatalog();
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0), actionCatalog);
        HotbarKeysByMapWindow.AddOrUpdate(harness.MapWindow, new HotbarKeyInputHandler(harness.ActionTargetingController));
        UnlockPlayer(harness.ComponentManager);
        RegisterTestAdjacentAction(actionCatalog);
        actionCatalog.Register(new ActionDefinition(
            SecondTestActionId, "Second Test Adjacent", null, "#", default, [],
            Effects: [Effect.None],
            Activator: new DirectAction(new TargetingSpec(TargetShape.Adjacent, MaximumRange: 0, Anchor: TargetAnchor.Caster), new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));
        harness.ComponentManager.Merge(PlayerEntityId, new ActionInstanceComponent(TestActionId, overrideDefinition: null));
        harness.ComponentManager.Merge(PlayerEntityId, new ActionInstanceComponent(SecondTestActionId, overrideDefinition: null));
        harness.ComponentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, TestActionId));
        harness.ComponentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot5, SecondTestActionId));
        var creaturePosition = new Vector3Int(106, 100, 0);
        var creatureTransform = new TransformComponent(creaturePosition, new Vector2Byte(1, 1));
        harness.ComponentManager.Merge(CorpseEntityId, creatureTransform);
        harness.World.PlaceEntityOnMap(CorpseEntityId, creaturePosition, ref creatureTransform);
        harness.World.EntityKeys.Issue(CorpseEntityId);
        PressKeys(harness.MapWindow, new KeyboardState(Keys.D4), new KeyboardState());
        var screenPosition = ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, creaturePosition);
        harness.MapWindow.UpdateHoveredTile(screenPosition);
        harness.MapWindow.HandleClick(screenPosition);

        PressKeys(harness.MapWindow, new KeyboardState(Keys.D5), new KeyboardState());
        Assert.AreEqual(SecondTestActionId, harness.MapViewState.ArmedActionId);
        Assert.IsTrue(harness.PlayerMovement.Walk!.IsWalking, "Arming only shows the second action's reach; the walk goes on.");

        var transforms = harness.ComponentManager.GetDirectPool<TransformComponent>();
        var playerTransform = transforms.GetReadonly(PlayerEntityId);
        var besideTheCreature = new Vector3Int(105, 100, 0);
        harness.World.MoveEntity(PlayerEntityId, besideTheCreature, playerTransform);
        TestTransforms.Set(harness.ComponentManager, PlayerEntityId, playerTransform with { Position = besideTheCreature });
        var movements = harness.ComponentManager.GetPackedPool<MovementComponent>();
        movements.TrySet(PlayerEntityId, movements.GetReadonly(PlayerEntityId) with { NextMapPosition = null });
        harness.ActionTargetingController.FlushBufferedActivation();

        var pendingActivations = harness.ComponentManager.GetPackedPool<PendingActionActivationComponent>();
        Assert.IsTrue(pendingActivations.Has(PlayerEntityId), "Arrived, the walk uses what it was walking to use.");
        Assert.AreEqual(TestActionId, pendingActivations.GetReadonly(PlayerEntityId).ActionId);
        Assert.AreEqual(SecondTestActionId, harness.MapViewState.ArmedActionId, "What was armed on the way stays armed.");
    }

    [TestMethod]
    public void AWalkIntoRange_ThatCantUseItsActionOnArrival_SaysWhy_AndArmsNothing()
    {
        var actionCatalog = new ActionCatalog();
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0), actionCatalog);
        HotbarKeysByMapWindow.AddOrUpdate(harness.MapWindow, new HotbarKeyInputHandler(harness.ActionTargetingController));
        UnlockPlayer(harness.ComponentManager);
        RegisterTestAdjacentAction(actionCatalog);
        harness.ComponentManager.Merge(PlayerEntityId, new ActionInstanceComponent(TestActionId, overrideDefinition: null));
        harness.ComponentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, TestActionId));
        var creaturePosition = new Vector3Int(106, 100, 0);
        var creatureTransform = new TransformComponent(creaturePosition, new Vector2Byte(1, 1));
        harness.ComponentManager.Merge(CorpseEntityId, creatureTransform);
        harness.World.PlaceEntityOnMap(CorpseEntityId, creaturePosition, ref creatureTransform);
        harness.World.EntityKeys.Issue(CorpseEntityId);
        PressKeys(harness.MapWindow, new KeyboardState(Keys.D4), new KeyboardState());
        var screenPosition = ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, creaturePosition);
        harness.MapWindow.UpdateHoveredTile(screenPosition);
        harness.MapWindow.HandleClick(screenPosition);
        var refusals = new List<string>();
        harness.PlayerMovement.WalkRefused += refusals.Add;

        harness.ComponentManager.GetMultiPool<ActionInstanceComponent>().Remove(PlayerEntityId);
        var playerTransform = harness.ComponentManager.GetDirectPool<TransformComponent>().GetReadonly(PlayerEntityId);
        var besideTheCreature = new Vector3Int(105, 100, 0);
        harness.World.MoveEntity(PlayerEntityId, besideTheCreature, playerTransform);
        TestTransforms.Set(harness.ComponentManager, PlayerEntityId, playerTransform with { Position = besideTheCreature });
        var movements = harness.ComponentManager.GetPackedPool<MovementComponent>();
        movements.TrySet(PlayerEntityId, movements.GetReadonly(PlayerEntityId) with { NextMapPosition = null });
        harness.ActionTargetingController.FlushBufferedActivation();

        Assert.IsFalse(harness.ComponentManager.GetPackedPool<PendingActionActivationComponent>().Has(PlayerEntityId));
        CollectionAssert.AreEqual(new[] { ActionTargetingController.NothingToUseText }, refusals);
        Assert.IsNull(harness.MapViewState.ArmedActionId, "Nothing is armed again: it could override something armed on the way.");
    }

    [TestMethod]
    [DataRow(global::UIEngine.Input.KeyModifiers.None, false)]
    [DataRow(global::UIEngine.Input.KeyModifiers.Alt, true)]
    public void AnArmedClickOutOfRange_WalksIntoRange_AsAForceMove_OnlyWithAlt(global::UIEngine.Input.KeyModifiers modifiers, bool isForceMove)
    {
        var actionCatalog = new ActionCatalog();
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0), actionCatalog);
        HotbarKeysByMapWindow.AddOrUpdate(harness.MapWindow, new HotbarKeyInputHandler(harness.ActionTargetingController));
        UnlockPlayer(harness.ComponentManager);
        RegisterTestAdjacentAction(actionCatalog);
        harness.ComponentManager.Merge(PlayerEntityId, new ActionInstanceComponent(TestActionId, overrideDefinition: null));
        harness.ComponentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, TestActionId));
        var creaturePosition = new Vector3Int(106, 100, 0);
        var transform = new TransformComponent(creaturePosition, new Vector2Byte(1, 1));
        harness.ComponentManager.Merge(CorpseEntityId, transform);
        harness.World.PlaceEntityOnMap(CorpseEntityId, creaturePosition, ref transform);
        harness.World.EntityKeys.Issue(CorpseEntityId);
        PressKeys(harness.MapWindow, new KeyboardState(Keys.D4), new KeyboardState());
        var screenPosition = ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, creaturePosition);
        harness.MapWindow.UpdateHoveredTile(screenPosition);

        harness.MapWindow.HandleClick(screenPosition, modifiers);

        var walk = harness.PlayerMovement.Walk!;
        Assert.IsTrue(walk.IsWalking);
        Assert.AreEqual(Game.Modules.Actions.PlayerWalkTargetKind.Aim, walk.Target.Kind, "It walks into range to use what is armed, not merely to the tile.");
        Assert.AreEqual(isForceMove, walk.Target.IsForceMove);
        Assert.IsNull(harness.MapViewState.ArmedActionId, "The walk carries what was armed now.");
    }

    [TestMethod]
    public void Keys_PressingBoundSlot_ArmsIt()
    {
        var (_, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestAdjacentAction(actionCatalog);
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(TestActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, TestActionId));

        PressKeys(mapWindow, new KeyboardState(Keys.D4), new KeyboardState());

        Assert.AreEqual(TestActionId, mapViewState.ArmedActionId);
        Assert.AreEqual(HotkeySlot.Slot4, mapViewState.ArmedSlot);
    }

    /// <summary>An Adjacent shape needs no aim: a re-press lands around the caster wherever the cursor is, and disarms.</summary>
    [TestMethod]
    public void Keys_PressingArmedAdjacentSlotAgain_ActivatesAroundTheCaster_AndDisarms()
    {
        var (_, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestAdjacentAction(actionCatalog);
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(TestActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, TestActionId));

        PressKeys(mapWindow, new KeyboardState(Keys.D4), new KeyboardState());
        Assert.IsNotNull(mapViewState.ArmedActionId);

        mapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(101, 100, 0)));
        PressKeys(mapWindow, new KeyboardState(Keys.D4), new KeyboardState());

        var pendingActivations = componentManager.GetPackedPool<PendingActionActivationComponent>();
        Assert.IsTrue(pendingActivations.Has(PlayerEntityId));
        var pending = pendingActivations.GetReadonly(PlayerEntityId);
        Assert.AreEqual(TestActionId, pending.ActionId);
        Assert.AreEqual(new Vector3Int(100, 100, 0), pending.Selection.AimedTile, "Adjacent needs no aim: the caster's own tile, around which Game resolves the ring.");
        Assert.IsNull(mapViewState.ArmedActionId);
        Assert.IsNull(mapViewState.ArmedSlot);
    }

    [TestMethod]
    public void Keys_PressingUnboundSlot_DoesNothing()
    {
        var (_, mapViewState, mapWindow, _, _) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));

        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        Assert.IsNull(mapViewState.ArmedActionId);
        Assert.IsNull(mapViewState.ArmedSlot);
    }

    private static Guid RegisterTestRangedAction(ActionCatalog actionCatalog, ComponentManager componentManager, HotkeySlot slot, int maximumRange = 10)
    {
        var rangedActionId = Guid.NewGuid();
        actionCatalog.Register(new ActionDefinition(
            rangedActionId, "Test Ranged", null, "*", default, [],
            Effects: [Effect.None],
            Activator: new DirectAction(new TargetingSpec(TargetShape.SingleTarget, MaximumRange: maximumRange), new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(rangedActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(slot, rangedActionId));
        return rangedActionId;
    }

    private static void PlaceTestTarget(Game.World.World world, ComponentManager componentManager, int entityId, Vector3Int position)
    {
        world.EntityKeys.Issue(entityId);
        var transform = new TransformComponent(position, new Vector2Byte(1, 1));
        componentManager.Merge(entityId, transform);
        world.PlaceEntityOnMap(entityId, position, ref transform);
        componentManager.Merge(entityId, new SimpleHealthComponent(100, 100));
    }

    /// <summary>In Target mode with the cursor on the map but no target under it, a re-press picks the target nearest the cursor.</summary>
    [TestMethod]
    public void Keys_PressingArmedSlotAgainInTargetMode_WithNoHoveredTarget_PicksTheTargetNearestTheCursor()
    {
        var (world, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        mapViewState.TargetingMode = TargetingMode.Target;
        var rangedActionId = RegisterTestRangedAction(actionCatalog, componentManager, HotkeySlot.Slot5);
        PlaceTestTarget(world, componentManager, entityId: 2, new Vector3Int(105, 100, 0));
        PlaceTestTarget(world, componentManager, entityId: 3, new Vector3Int(97, 100, 0));

        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());
        mapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(104, 101, 0)));
        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());

        var pending = componentManager.GetPackedPool<PendingActionActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(rangedActionId, pending.ActionId);
        Assert.AreEqual(new Vector3Int(105, 100, 0), pending.Selection.AimedTile, "Nearest the cursor, not the player.");
        Assert.AreEqual(world.EntityKeys.GetKey(2), pending.Selection.MarkedEntity);
        Assert.IsNull(mapViewState.ArmedActionId);
    }

    /// <summary>A missed aim with two targets equally near the cursor marks the one Target mode prefers on a single tile -- a Blocking one over a Tiny one -- even when the Tiny one is nearer the player.</summary>
    [TestMethod]
    public void Keys_PressingArmedSlotAgainInTargetMode_WithTargetsEquallyNearTheCursor_PrefersTheBlockingOne()
    {
        var (world, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        mapViewState.TargetingMode = TargetingMode.Target;
        RegisterTestRangedAction(actionCatalog, componentManager, HotkeySlot.Slot5);
        PlaceTestTarget(world, componentManager, entityId: 2, new Vector3Int(104, 100, 0));
        componentManager.GetMultiPool<NonBlockingComponent>().Add(2, new NonBlockingComponent(NonBlockingKind.Tiny));
        var tinyTransform = componentManager.GetDirectPool<TransformComponent>().GetReadonly(2);
        world.ConvertToNonBlocking(2, ref tinyTransform);
        PlaceTestTarget(world, componentManager, entityId: 3, new Vector3Int(104, 102, 0));

        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());
        mapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(104, 101, 0)));
        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());

        var pending = componentManager.GetPackedPool<PendingActionActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(new Vector3Int(104, 102, 0), pending.Selection.AimedTile, "Blocking before Tiny, before nearness to the player.");
        Assert.AreEqual(world.EntityKeys.GetKey(3), pending.Selection.MarkedEntity);
    }

    /// <summary>In Target mode with the cursor off the map (or over another window, such as the hotbar), a re-press picks the target nearest the player.</summary>
    [TestMethod]
    public void Keys_PressingArmedSlotAgainInTargetMode_WithTheCursorOffTheMap_PicksTheTargetNearestThePlayer()
    {
        var (world, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        mapViewState.TargetingMode = TargetingMode.Target;
        RegisterTestRangedAction(actionCatalog, componentManager, HotkeySlot.Slot5);
        PlaceTestTarget(world, componentManager, entityId: 2, new Vector3Int(105, 100, 0));
        PlaceTestTarget(world, componentManager, entityId: 3, new Vector3Int(98, 100, 0));

        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());
        mapWindow.UpdateHoveredTile(null);
        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());

        var pending = componentManager.GetPackedPool<PendingActionActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(new Vector3Int(98, 100, 0), pending.Selection.AimedTile, "Nearest the player.");
        Assert.AreEqual(world.EntityKeys.GetKey(3), pending.Selection.MarkedEntity);
    }

    /// <summary>The search for a target near the cursor reaches only TargetSearchDistanceTiles (2) from it, even with a target in range of the action.</summary>
    [TestMethod]
    public void Keys_PressingArmedSlotAgainInTargetMode_WithTheOnlyTargetBeyondTheSearchDistanceOfTheCursor_StaysArmed()
    {
        var (world, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        mapViewState.TargetingMode = TargetingMode.Target;
        RegisterTestRangedAction(actionCatalog, componentManager, HotkeySlot.Slot5);
        PlaceTestTarget(world, componentManager, entityId: 2, new Vector3Int(105, 100, 0));

        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());
        mapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(102, 100, 0)));
        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());

        Assert.IsFalse(componentManager.GetPackedPool<PendingActionActivationComponent>().Has(PlayerEntityId), "3 tiles from the cursor is past the default 2.");
        Assert.AreEqual(HotkeySlot.Slot5, mapViewState.ArmedSlot);
    }

    [TestMethod]
    public void Keys_PressingArmedSlotAgainInTargetMode_WithTheCursorOffTheMap_SearchesOnlyTheDistanceAroundThePlayer()
    {
        var (world, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        mapViewState.TargetingMode = TargetingMode.Target;
        RegisterTestRangedAction(actionCatalog, componentManager, HotkeySlot.Slot5);
        PlaceTestTarget(world, componentManager, entityId: 2, new Vector3Int(105, 100, 0));

        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());
        mapWindow.UpdateHoveredTile(null);
        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());
        Assert.IsFalse(componentManager.GetPackedPool<PendingActionActivationComponent>().Has(PlayerEntityId), "5 tiles from the player is past the default 2.");

        mapViewState.TargetSearchDistanceTiles = 5;
        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());

        var pending = componentManager.GetPackedPool<PendingActionActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(world.EntityKeys.GetKey(2), pending.Selection.MarkedEntity, "A larger search distance reaches it.");
    }

    /// <summary>The map window is under the hotbar, but a hotbar click isn't on the map: Update reads no hovered tile while another element is under the pointer.</summary>
    [TestMethod]
    public void Update_WithThePointerOverAnotherElement_LeavesNoHoveredTile()
    {
        var (_, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestRangedAction(actionCatalog, componentManager, HotkeySlot.Slot5);
        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());
        mapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(104, 102, 0)));
        Assert.IsNotNull(mapViewState.HoveredTile);

        mapWindow.Update(new GameTime());

        Assert.IsNull(mapViewState.HoveredTile, "The test's PointerState hovers nothing, so the map isn't under the pointer.");
    }

    /// <summary>A potion clicked on an ally in range in Target mode reaches the ally alone -- mode wins on a map click, while a hotkey re-press drinks it.</summary>
    [TestMethod]
    public void HandleClick_ArmedSelfPotionInTargetMode_ClickOnAnAllyInRange_MarksTheAlly()
    {
        var (world, mapViewState, mapWindow, componentManager, itemCatalog) = BuildMapWindowWithPlayerAndItems(300, 300, 1, new Vector3Int(100, 100, 0));
        mapViewState.TargetingMode = TargetingMode.Target;
        RegisterTestPotion(itemCatalog);
        var stackInstanceId = InventoryActions.AddItem(componentManager, PlayerEntityId, TestPotionId, quantity: 1);
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, stackInstanceId));
        PlaceTestTarget(world, componentManager, entityId: 2, new Vector3Int(102, 100, 0));
        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        mapWindow.HandleClick(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(102, 100, 0)));

        var pending = componentManager.GetPackedPool<PendingItemActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(TargetingMode.Target, pending.Selection.Mode);
        Assert.AreEqual(world.EntityKeys.GetKey(2), pending.Selection.MarkedEntity);
    }

    /// <summary>A potion clicked on an empty tile in Target mode is drunk, never thrown at the nearest target.</summary>
    [TestMethod]
    public void HandleClick_ArmedSelfPotionInTargetMode_ClickOnAnEmptyTile_DrinksIt()
    {
        var (world, mapViewState, mapWindow, componentManager, itemCatalog) = BuildMapWindowWithPlayerAndItems(300, 300, 1, new Vector3Int(100, 100, 0));
        mapViewState.TargetingMode = TargetingMode.Target;
        RegisterTestPotion(itemCatalog);
        var stackInstanceId = InventoryActions.AddItem(componentManager, PlayerEntityId, TestPotionId, quantity: 1);
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, stackInstanceId));
        PlaceTestTarget(world, componentManager, entityId: 2, new Vector3Int(102, 100, 0));
        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        mapWindow.HandleClick(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(101, 101, 0)));

        var pending = componentManager.GetPackedPool<PendingItemActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(world.EntityKeys.GetKey(PlayerEntityId), pending.Selection.MarkedEntity);
    }

    /// <summary>In Ground mode a potion clicked on a tile splashes there: a Ground selection, no one marked.</summary>
    [TestMethod]
    public void HandleClick_ArmedSelfPotionInGroundMode_SplashesAtTheClickedTile()
    {
        var (world, mapViewState, mapWindow, componentManager, itemCatalog) = BuildMapWindowWithPlayerAndItems(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestPotion(itemCatalog);
        var stackInstanceId = InventoryActions.AddItem(componentManager, PlayerEntityId, TestPotionId, quantity: 1);
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, stackInstanceId));
        PlaceTestTarget(world, componentManager, entityId: 2, new Vector3Int(102, 100, 0));
        mapViewState.TargetingMode = TargetingMode.Ground;
        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        mapWindow.HandleClick(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(102, 100, 0)));

        var pending = componentManager.GetPackedPool<PendingItemActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(TargetingMode.Ground, pending.Selection.Mode);
        Assert.AreEqual(new Vector3Int(102, 100, 0), pending.Selection.AimedTile);
        Assert.IsFalse(pending.Selection.HasMarkedEntity);
    }

    /// <summary>A potion's hotkey double-tapped drinks it in Ground mode too, wherever the cursor is.</summary>
    [TestMethod]
    [DataRow(102)]
    [DataRow(106)]
    public void Keys_DoubleTappingASelfPotionSlotInGroundMode_DrinksIt(int hoveredX)
    {
        var (world, mapViewState, mapWindow, componentManager, itemCatalog) = BuildMapWindowWithPlayerAndItems(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestPotion(itemCatalog);
        var stackInstanceId = InventoryActions.AddItem(componentManager, PlayerEntityId, TestPotionId, quantity: 1);
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, stackInstanceId));
        mapViewState.TargetingMode = TargetingMode.Ground;

        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());
        mapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(hoveredX, 100, 0)));
        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        var pending = componentManager.GetPackedPool<PendingItemActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(world.EntityKeys.GetKey(PlayerEntityId), pending.Selection.MarkedEntity);
    }

    [TestMethod]
    public void Keys_PressingArmedSlotAgainInTargetMode_PrefersTheHoveredTarget()
    {
        var (world, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        mapViewState.TargetingMode = TargetingMode.Target;
        RegisterTestRangedAction(actionCatalog, componentManager, HotkeySlot.Slot5);
        PlaceTestTarget(world, componentManager, entityId: 2, new Vector3Int(105, 100, 0));
        PlaceTestTarget(world, componentManager, entityId: 3, new Vector3Int(102, 100, 0));

        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());
        mapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(105, 100, 0)));
        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());

        var pending = componentManager.GetPackedPool<PendingActionActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(new Vector3Int(105, 100, 0), pending.Selection.AimedTile);
        Assert.AreEqual(world.EntityKeys.GetKey(2), pending.Selection.MarkedEntity);
    }

    [TestMethod]
    public void Keys_PressingArmedSlotAgainInTargetMode_WithNoTargetInRange_QueuesNothingAndStaysArmed()
    {
        var (_, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        mapViewState.TargetingMode = TargetingMode.Target;
        RegisterTestRangedAction(actionCatalog, componentManager, HotkeySlot.Slot5);

        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());
        mapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(103, 100, 0)));
        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());

        Assert.IsFalse(componentManager.GetPackedPool<PendingActionActivationComponent>().Has(PlayerEntityId));
        Assert.AreEqual(HotkeySlot.Slot5, mapViewState.ArmedSlot);
    }

    /// <summary>Ground mode lands on the hovered tile, even an empty one with a target nearby.</summary>
    [TestMethod]
    public void Keys_PressingArmedSlotAgainInGroundMode_ActivatesOnTheHoveredTile()
    {
        var (world, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestRangedAction(actionCatalog, componentManager, HotkeySlot.Slot5);
        PlaceTestTarget(world, componentManager, entityId: 2, new Vector3Int(102, 100, 0));
        mapViewState.TargetingMode = TargetingMode.Ground;

        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());
        mapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(104, 101, 0)));
        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());

        var pending = componentManager.GetPackedPool<PendingActionActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(TargetingMode.Ground, pending.Selection.Mode);
        Assert.AreEqual(new Vector3Int(104, 101, 0), pending.Selection.AimedTile);
        Assert.IsNull(mapViewState.ArmedActionId);
    }

    /// <summary>Ground mode has no auto-pick: with the cursor off the map there is no tile to land on, so the action stays armed.</summary>
    [TestMethod]
    public void Keys_PressingArmedSlotAgainInGroundMode_WithNoHoveredTile_QueuesNothingAndStaysArmed()
    {
        var (world, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestRangedAction(actionCatalog, componentManager, HotkeySlot.Slot5);
        PlaceTestTarget(world, componentManager, entityId: 2, new Vector3Int(102, 100, 0));
        mapViewState.TargetingMode = TargetingMode.Ground;

        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());
        mapWindow.UpdateHoveredTile(null);
        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());

        Assert.IsFalse(componentManager.GetPackedPool<PendingActionActivationComponent>().Has(PlayerEntityId));
        Assert.AreEqual(HotkeySlot.Slot5, mapViewState.ArmedSlot);
    }

    /// <summary>
    /// Screen position that resolves to targetMapPosition's X/Y. Walks outward from an anchor
    /// pixel one screen pixel at a time per axis, using SelectMapNodes/SelectedMapNodePosition
    /// (the exact same mouse-to-tile math UpdateHoveredTile itself uses) to check when the
    /// resolved tile matches -- deliberately not a pixels-per-tile ratio computed from a single
    /// probe pair, since a probe delta that isn't an exact multiple of the (unknown, not part of
    /// this class's public surface) tile size silently rounds to the wrong ratio. A pixel-walk
    /// has no such rounding error, at the cost of needing several SelectMapNodes calls instead
    /// of one. Mutates mapViewState.SelectedMapNodePosition as a side effect; harmless for hover
    /// tests, which don't assert on it.
    /// </summary>
    private static Point ComputeScreenPositionForMapPosition(MapWindow mapWindow, MapViewState mapViewState, Vector3Int targetMapPosition)
    {
        // Bounds the walk to comfortably more pixels than any window under test is wide/tall --
        // a target tile outside the visible viewport can never be reached this way (SelectMapNodes
        // silently leaves SelectedMapNodePosition stale once the walk exits the viewport, which
        // would otherwise spin the loop below forever instead of failing loudly).
        const int maxSteps = 4000;

        var screenX = 500;
        var screenY = 500;

        mapWindow.SelectMapNodes(new Point(screenX, screenY));
        var current = mapViewState.SelectedMapNodePosition!.Value;

        var steps = 0;
        while (current.X != targetMapPosition.X)
        {
            Assert.IsLessThan(maxSteps, ++steps, "targetMapPosition is likely outside the visible viewport -- pick a tile the map window can actually resolve a click against.");
            screenX += current.X < targetMapPosition.X ? 1 : -1;
            mapWindow.SelectMapNodes(new Point(screenX, screenY));
            current = mapViewState.SelectedMapNodePosition!.Value;
        }

        steps = 0;
        while (current.Y != targetMapPosition.Y)
        {
            Assert.IsLessThan(maxSteps, ++steps, "targetMapPosition is likely outside the visible viewport -- pick a tile the map window can actually resolve a click against.");
            screenY += current.Y < targetMapPosition.Y ? 1 : -1;
            mapWindow.SelectMapNodes(new Point(screenX, screenY));
            current = mapViewState.SelectedMapNodePosition!.Value;
        }

        return new Point(screenX, screenY);
    }

    [TestMethod]
    public void Keys_ArmingAdjacentAction_SetsTargetableTilesToTheFixedFootprint()
    {
        var (_, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestAdjacentAction(actionCatalog);
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(TestActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, TestActionId));

        PressKeys(mapWindow, new KeyboardState(Keys.D4), new KeyboardState());

        Assert.IsNotNull(mapViewState.TargetableTiles);
        Assert.HasCount(8, mapViewState.TargetableTiles);
        Assert.DoesNotContain(new Vector3Int(100, 100, 0), mapViewState.TargetableTiles, "The caster's own tile is no longer part of Adjacent's footprint.");
        Assert.Contains(new Vector3Int(101, 100, 0), mapViewState.TargetableTiles);
        Assert.DoesNotContain(new Vector3Int(102, 100, 0), mapViewState.TargetableTiles);
    }

    [TestMethod]
    public void Keys_ArmingRangedAction_SetsTargetableTilesToTheFullCircleWithinRange()
    {
        var (_, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        var rangedActionId = Guid.NewGuid();
        actionCatalog.Register(new ActionDefinition(rangedActionId, "Test Ranged", null, "*", default, [], Effects: [Effect.None], Activator: new DirectAction(new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 10), new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(rangedActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot5, rangedActionId));

        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());

        // Rounded circle of radius 10: every offset with x^2 + y^2 <= 10^2 + 10.
        Assert.IsNotNull(mapViewState.TargetableTiles);
        Assert.HasCount(349, mapViewState.TargetableTiles);
        Assert.Contains(new Vector3Int(110, 100, 0), mapViewState.TargetableTiles, "Exactly at range 10 must be included.");
        Assert.Contains(new Vector3Int(107, 107, 0), mapViewState.TargetableTiles, "The diagonal reaches 7 tiles out.");
        Assert.DoesNotContain(new Vector3Int(108, 107, 0), mapViewState.TargetableTiles, "Past the circle's diagonal edge must be excluded.");
        Assert.DoesNotContain(new Vector3Int(111, 100, 0), mapViewState.TargetableTiles, "Beyond range 10 must be excluded.");
    }

    /// <summary>
    /// TargetableTiles must follow the caster, not stay anchored to wherever it was standing at
    /// arm time -- Update (via ActionTargetingController.RefreshTargetableTiles) recomputes it
    /// from the caster's current TransformComponent every frame an ability stays armed.
    /// </summary>
    [TestMethod]
    public void Keys_CasterMovesWhileArmed_RecomputesTargetableTilesFromTheNewPosition()
    {
        var (_, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestAdjacentAction(actionCatalog);
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(TestActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, TestActionId));
        var transformPool = componentManager.GetDirectPool<TransformComponent>();

        PressKeys(mapWindow, new KeyboardState(Keys.D4), new KeyboardState());
        Assert.IsNotNull(mapViewState.TargetableTiles);
        Assert.Contains(new Vector3Int(101, 100, 0), mapViewState.TargetableTiles);
        Assert.DoesNotContain(new Vector3Int(105, 100, 0), mapViewState.TargetableTiles);

        // Simulate MovementSystem actually applying a move while the ability stays armed.
        transformPool.TrySet(PlayerEntityId, transformPool.GetReadonly(PlayerEntityId) with { Position = new Vector3Int(105, 100, 0) });
        mapWindow.Update(new GameTime());

        Assert.IsNotNull(mapViewState.TargetableTiles);
        Assert.HasCount(8, mapViewState.TargetableTiles);
        Assert.DoesNotContain(new Vector3Int(101, 100, 0), mapViewState.TargetableTiles, "The footprint must move with the caster, not stay anchored to the position it was armed at.");
        Assert.DoesNotContain(new Vector3Int(105, 100, 0), mapViewState.TargetableTiles, "The caster's own new tile is no longer part of Adjacent's footprint either.");
        Assert.Contains(new Vector3Int(106, 100, 0), mapViewState.TargetableTiles);
    }

    [TestMethod]
    public void Update_WallBuiltWhileArmedAndStandingStill_RecomputesTargetableTiles()
    {
        var (world, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        var sightedActionId = Guid.NewGuid();
        actionCatalog.Register(new ActionDefinition(sightedActionId, "Test Sighted", null, "*", default, [], Effects: [Effect.None], Activator: new DirectAction(new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 5, AimLineOfSight: LineOfSightRule.Required), new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(sightedActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot5, sightedActionId));
        var wall = world.Terrain.Register(TestTerrain.Define("test:wall", "Wall", "", "#", Color.Gray, BlocksMovement: true));

        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());
        Assert.IsNotNull(mapViewState.TargetableTiles);
        Assert.Contains(new Vector3Int(104, 100, 0), mapViewState.TargetableTiles);

        world.SetStructure(new Vector3Int(102, 100, 0), new Game.Terrain.TerrainCell(wall));
        mapWindow.Update(new GameTime());

        Assert.IsNotNull(mapViewState.TargetableTiles);
        Assert.DoesNotContain(new Vector3Int(104, 100, 0), mapViewState.TargetableTiles, "The new wall hides the tile behind it, though the caster never moved.");
        Assert.Contains(new Vector3Int(101, 100, 0), mapViewState.TargetableTiles);
    }

    /// <summary>Right-click/Escape is the cancel path now (see CancelArmedOrPendingAction) -- re-pressing the same hotkey confirms rather than disarms, so this exercises the actual disarm path.</summary>
    [TestMethod]
    public void HandleRightClickTap_Disarming_ClearsTargetableTiles()
    {
        var (_, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestAdjacentAction(actionCatalog);
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(TestActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, TestActionId));

        PressKeys(mapWindow, new KeyboardState(Keys.D4), new KeyboardState());
        Assert.IsNotNull(mapViewState.TargetableTiles);

        mapWindow.HandleRightClickTap(new Point(0, 0));

        Assert.IsNull(mapViewState.TargetableTiles);
    }

    [TestMethod]
    public void UpdateHoveredTile_NothingArmed_HoveredTileAndFootprintStayEmpty()
    {
        var (_, mapViewState, mapWindow, _, _) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));

        mapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(101, 100, 0)));
        mapViewState.SelectedMapNodePosition = null; // Undo the calibration probes' side effect -- this test doesn't concern SelectedMapNodePosition.

        Assert.IsNull(mapViewState.HoveredTile);
        Assert.IsEmpty(mapWindow.HoveredFootprint.ToList());
    }

    [TestMethod]
    public void UpdateHoveredTile_ArmedSingleTargetActionInGroundMode_HoveringWithinRange_SetsHoveredTileAndFootprint()
    {
        var (_, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        mapViewState.TargetingMode = TargetingMode.Ground;
        var rangedActionId = Guid.NewGuid();
        actionCatalog.Register(new ActionDefinition(rangedActionId, "Test Ranged", null, "*", default, [], Effects: [Effect.None], Activator: new DirectAction(new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 10), new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(rangedActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot5, rangedActionId));

        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());
        mapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(101, 100, 0)));

        Assert.AreEqual(new Vector3Int(101, 100, 0), mapViewState.HoveredTile);
        Assert.HasCount(1, mapWindow.HoveredFootprint);
        Assert.AreEqual(new Vector3Int(101, 100, 0), mapWindow.HoveredFootprint[0]);
    }

    [TestMethod]
    public void UpdateHoveredTile_ArmedSingleTargetAction_HoveringBeyondRange_SetsHoveredTile_ButFootprintStaysEmpty()
    {
        var (_, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        var rangedActionId = Guid.NewGuid();
        actionCatalog.Register(new ActionDefinition(rangedActionId, "Test Ranged", null, "*", default, [], Effects: [Effect.None], Activator: new DirectAction(new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 10), new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(rangedActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot5, rangedActionId));

        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());
        mapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(115, 100, 0)));

        Assert.AreEqual(new Vector3Int(115, 100, 0), mapViewState.HoveredTile);
        Assert.IsEmpty(mapWindow.HoveredFootprint.ToList());
    }

    [TestMethod]
    public void UpdateHoveredTile_MouseOffMap_SetsHoveredTileNullEvenWhileArmed()
    {
        var (_, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestAdjacentAction(actionCatalog);
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(TestActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, TestActionId));

        PressKeys(mapWindow, new KeyboardState(Keys.D4), new KeyboardState());
        mapWindow.UpdateHoveredTile(new Point(-100, -100));

        Assert.IsNull(mapViewState.HoveredTile);
        Assert.IsEmpty(mapWindow.HoveredFootprint.ToList());
    }

    [TestMethod]
    public void HandleClick_ArmedAdjacentAction_QueuesActivationAroundTheCaster_AndDisarms()
    {
        var (_, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestAdjacentAction(actionCatalog);
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(TestActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, TestActionId));
        PressKeys(mapWindow, new KeyboardState(Keys.D4), new KeyboardState());

        // One of the caster's 8 neighbors -- part of Adjacent's fixed footprint (the caster's own tile no longer is).
        var clickPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(101, 100, 0));
        mapWindow.HandleClick(clickPosition);

        var pendingActivations = componentManager.GetPackedPool<PendingActionActivationComponent>();
        Assert.IsTrue(pendingActivations.Has(PlayerEntityId));
        var pending = pendingActivations.GetReadonly(PlayerEntityId);
        Assert.AreEqual(TestActionId, pending.ActionId);
        Assert.AreEqual(new Vector3Int(100, 100, 0), pending.Selection.AimedTile, "Adjacent skips the aim: the caster's own tile, around which Game resolves the ring.");
        Assert.AreEqual(TargetingMode.Ground, pending.Selection.Mode);
        Assert.IsNull(mapViewState.ArmedActionId, "Confirming a target must disarm.");
        Assert.IsNull(mapViewState.TargetableTiles);
    }

    [TestMethod]
    public void HandleClick_ArmedActionInGroundMode_ClickOutsideTargetableTiles_WalksIntoRange_CarryingIt()
    {
        var (_, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        var burstActionId = Guid.NewGuid();
        actionCatalog.Register(new ActionDefinition(burstActionId, "Test Burst", null, "*", default, [], Effects: [Effect.None], Activator: new DirectAction(new TargetingSpec(TargetShape.Circle, MaximumRange: 3, AreaSize: 1), new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(burstActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, burstActionId));
        mapViewState.TargetingMode = TargetingMode.Ground;
        PressKeys(mapWindow, new KeyboardState(Keys.D4), new KeyboardState());

        // Outside Range 3 of (100,100), but still comfortably within the visible viewport.
        var farClickPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(105, 100, 0));
        mapWindow.HandleClick(farClickPosition);

        Assert.IsFalse(componentManager.GetPackedPool<PendingActionActivationComponent>().Has(PlayerEntityId), "Out of range, nothing lands from here.");
        Assert.IsNotNull(componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition, "It walks into range.");
        Assert.IsNull(mapViewState.ArmedActionId, "The walk carries the burst, leaving arming free to check something else's reach.");
    }

    [TestMethod]
    public void HandleClick_ArmedActionInGroundMode_ClickOnAWall_LandsOnTheNearestTileInReach_OnTheCastersSide()
    {
        var (world, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        var burstActionId = Guid.NewGuid();
        actionCatalog.Register(new ActionDefinition(burstActionId, "Test Burst", null, "*", default, [], Effects: [Effect.None], Activator: new DirectAction(new TargetingSpec(TargetShape.Circle, MaximumRange: 5, AreaSize: 1), new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(burstActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, burstActionId));
        var wall = world.Terrain.Register(TestTerrain.Define("test:wall", "Wall", "", "#", Color.Gray, BlocksMovement: true));
        world.SetStructure(new Vector3Int(103, 100, 0), new Game.Terrain.TerrainCell(wall));
        mapViewState.TargetingMode = TargetingMode.Ground;
        PressKeys(mapWindow, new KeyboardState(Keys.D4), new KeyboardState());
        Assert.IsNotNull(mapViewState.TargetableTiles);
        Assert.DoesNotContain(new Vector3Int(103, 100, 0), mapViewState.TargetableTiles, "A wall is never a tile to aim at.");

        mapWindow.HandleClick(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(103, 100, 0)));

        var pendingActivations = componentManager.GetPackedPool<PendingActionActivationComponent>();
        Assert.IsTrue(pendingActivations.Has(PlayerEntityId));
        Assert.AreEqual(new Vector3Int(102, 100, 0), pendingActivations.GetReadonly(PlayerEntityId).Selection.AimedTile, "Four tiles are one from the wall; the one nearest the caster wins.");
    }

    /// <summary>A player at (100, 100) in Ground mode with a ranged action of range 3 armed, and a wall on each of wallTiles.</summary>
    private static (TestMapWindows.MapWindowHarness Harness, Guid ActionId, List<string> Refusals) BuildArmedNearWalls(params Vector3Int[] wallTiles) =>
        BuildArmedNearUnexploredWalls([], wallTiles);

    private static (TestMapWindows.MapWindowHarness Harness, Guid ActionId, List<string> Refusals) BuildArmedNearUnexploredWalls(HashSet<Vector3Int> unexploredTiles, params Vector3Int[] wallTiles)
    {
        var actionCatalog = new ActionCatalog();
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0), actionCatalog, unexploredTiles: unexploredTiles);
        UnlockPlayer(harness.ComponentManager);
        var actionId = RegisterTestRangedAction(actionCatalog, harness.ComponentManager, HotkeySlot.Slot5, maximumRange: 3);
        var wall = harness.World.Terrain.Register(TestTerrain.Define("test:wall", "Wall", "", "#", Color.Gray, BlocksMovement: true));
        foreach (var wallTile in wallTiles)
        {
            harness.World.SetStructure(wallTile, new Game.Terrain.TerrainCell(wall));
        }

        harness.MapViewState.TargetingMode = TargetingMode.Ground;
        var refusals = new List<string>();
        harness.ActionTargetingController.AimRefused += refusals.Add;
        harness.ActionTargetingController.HandleHotkeySlotPress(HotkeySlot.Slot5);
        Assert.AreEqual(actionId, harness.MapViewState.ArmedActionId);
        LetDoubleTapWindowPass(harness);
        return (harness, actionId, refusals);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AConfirmOnAWallThePlayerHasntSeen_IsRefused_UnpaidAndStillArmed_UntilItIsExplored(bool isKeyPress)
    {
        var wallTile = new Vector3Int(102, 100, 0);
        HashSet<Vector3Int> unexploredTiles = [wallTile];
        var (harness, actionId, refusals) = BuildArmedNearUnexploredWalls(unexploredTiles, wallTile);
        var screenPosition = ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, wallTile);

        void Confirm()
        {
            harness.MapWindow.UpdateHoveredTile(screenPosition);
            LetDoubleTapWindowPass(harness);
            if (isKeyPress)
            {
                harness.ActionTargetingController.HandleHotkeySlotPress(HotkeySlot.Slot5);
            }
            else
            {
                harness.MapWindow.HandleClick(screenPosition);
            }
        }

        harness.MapWindow.UpdateHoveredTile(screenPosition);
        Assert.IsTrue(harness.MapViewState.TargetableTiles!.Contains(wallTile), "The highlight doesn't give it away.");
        Assert.IsFalse(harness.ActionTargetingController.IsArmedConfirmRefused, "Nor does the cursor.");

        Confirm();

        Assert.IsFalse(PendingActionsOf(harness).Has(PlayerEntityId));
        Assert.IsFalse(harness.PlayerMovement.Walk!.IsWalking);
        Assert.AreEqual(actionId, harness.MapViewState.ArmedActionId);
        CollectionAssert.AreEqual(new[] { ActionTargetingController.CantAimThereText }, refusals);

        unexploredTiles.Clear();
        Confirm();

        Assert.HasCount(1, refusals);
        Assert.AreEqual(new Vector3Int(101, 100, 0), PendingActionsOf(harness).GetReadonly(PlayerEntityId).Selection.AimedTile, "Known now, it stands for the floor beside it.");
    }

    /// <summary>Makes the next press of the slot pressed last a single one.</summary>
    private static void LetDoubleTapWindowPass(TestMapWindows.MapWindowHarness harness)
    {
        for (var frame = 0; frame <= global::UIEngine.Input.UiInputController.DoubleClickWindowFrames; frame++)
        {
            harness.ActionTargetingController.AdvanceInputFrame();
        }
    }

    public enum ArmedKind
    {
        Ranged,
        AdjacentSwing,
        Potion,
    }

    /// <summary>A player at (100, 100) with kind armed from Slot5, a creature at (102, 100), and the cursor on hoveredTile.</summary>
    private static TestMapWindows.MapWindowHarness BuildArmed(ArmedKind kind, TargetingMode mode, Vector3Int hoveredTile)
    {
        var actionCatalog = new ActionCatalog();
        var itemCatalog = new ItemCatalog();
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0), actionCatalog, itemCatalog);
        var components = harness.ComponentManager;
        UnlockPlayer(components);
        PlaceTestTarget(harness.World, components, entityId: 2, new Vector3Int(102, 100, 0));
        switch (kind)
        {
            case ArmedKind.Ranged:
                RegisterTestRangedAction(actionCatalog, components, HotkeySlot.Slot5, maximumRange: 3);
                break;
            case ArmedKind.AdjacentSwing:
                RegisterTestAdjacentAction(actionCatalog);
                components.Merge(PlayerEntityId, new ActionInstanceComponent(TestActionId, overrideDefinition: null));
                components.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot5, TestActionId));
                break;
            case ArmedKind.Potion:
                RegisterTestPotion(itemCatalog);
                components.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot5, InventoryActions.AddItem(components, PlayerEntityId, TestPotionId, quantity: 1)));
                break;
        }

        harness.MapViewState.TargetingMode = mode;
        harness.ActionTargetingController.HandleHotkeySlotPress(HotkeySlot.Slot5);
        Assert.AreEqual(HotkeySlot.Slot5, harness.MapViewState.ArmedSlot);
        harness.MapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, hoveredTile));
        return harness;
    }

    private static TargetSelection? QueuedSelectionOf(TestMapWindows.MapWindowHarness harness)
    {
        var items = harness.ComponentManager.GetPackedPool<PendingItemActivationComponent>();
        return PendingActionsOf(harness).Has(PlayerEntityId) ? PendingActionsOf(harness).GetReadonly(PlayerEntityId).Selection
            : items.Has(PlayerEntityId) ? items.GetReadonly(PlayerEntityId).Selection
            : null;
    }

    [TestMethod]
    [DataRow(ArmedKind.Ranged, TargetingMode.Ground)]
    [DataRow(ArmedKind.Ranged, TargetingMode.Target)]
    [DataRow(ArmedKind.AdjacentSwing, TargetingMode.Ground)]
    [DataRow(ArmedKind.AdjacentSwing, TargetingMode.Target)]
    [DataRow(ArmedKind.Potion, TargetingMode.Ground)]
    [DataRow(ArmedKind.Potion, TargetingMode.Target)]
    public void ASinglePressOfAnArmedSlot_DoesExactlyWhatAClickAtTheCursorDoes(ArmedKind kind, TargetingMode mode)
    {
        foreach (var hoveredX in new[] { 100, 101, 102, 104, 107 })
        {
            var hoveredTile = new Vector3Int(hoveredX, 100, 0);
            var clicked = BuildArmed(kind, mode, hoveredTile);
            var pressed = BuildArmed(kind, mode, hoveredTile);
            LetDoubleTapWindowPass(pressed);

            clicked.MapWindow.HandleClick(ComputeScreenPositionForMapPosition(clicked.MapWindow, clicked.MapViewState, hoveredTile));
            pressed.ActionTargetingController.HandleHotkeySlotPress(HotkeySlot.Slot5);

            Assert.AreEqual(QueuedSelectionOf(clicked), QueuedSelectionOf(pressed), $"What was used, at {hoveredX}.");
            Assert.AreEqual(clicked.PlayerMovement.Walk!.IsWalking, pressed.PlayerMovement.Walk!.IsWalking, $"Walking, at {hoveredX}.");
            Assert.AreEqual(clicked.PlayerMovement.Walk.AimedTile, pressed.PlayerMovement.Walk.AimedTile, $"The walk's aim, at {hoveredX}.");
            Assert.AreEqual(clicked.MapViewState.ArmedSlot, pressed.MapViewState.ArmedSlot, $"What stays armed, at {hoveredX}.");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void APotionUsedWithTheCursorOverThePlayer_IsDrunkInTargetMode_AndSplashesInGroundMode(bool isClick)
    {
        var playerTile = new Vector3Int(100, 100, 0);
        foreach (var mode in new[] { TargetingMode.Target, TargetingMode.Ground })
        {
            var harness = BuildArmed(ArmedKind.Potion, mode, playerTile);
            LetDoubleTapWindowPass(harness);
            if (isClick)
            {
                harness.MapWindow.HandleClick(ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, playerTile));
            }
            else
            {
                harness.ActionTargetingController.HandleHotkeySlotPress(HotkeySlot.Slot5);
            }

            var selection = QueuedSelectionOf(harness)!.Value;
            Assert.AreEqual(mode, selection.Mode);
            Assert.AreEqual(mode == TargetingMode.Target, selection.MarkedEntity == harness.World.EntityKeys.GetKey(PlayerEntityId));
            Assert.AreEqual(playerTile, selection.AimedTile);
        }
    }

    [TestMethod]
    [DataRow(TargetingMode.Ground)]
    [DataRow(TargetingMode.Target)]
    public void ADoubleTap_WithTheCursorFarAway_UsesItWhereThePlayerStands(TargetingMode mode)
    {
        var farTile = new Vector3Int(107, 100, 0);
        foreach (var kind in Enum.GetValues<ArmedKind>())
        {
            var harness = BuildArmed(kind, mode, farTile);

            harness.ActionTargetingController.HandleHotkeySlotPress(HotkeySlot.Slot5);

            var selection = QueuedSelectionOf(harness)!.Value;
            Assert.IsFalse(harness.PlayerMovement.Walk!.IsWalking, $"{kind}");
            Assert.IsNull(harness.MapViewState.ArmedSlot, $"{kind}");
            Assert.AreEqual(new Vector3Int(kind == ArmedKind.Ranged ? 103 : 100, 100, 0), selection.AimedTile, $"{kind}: on the player, or as far as it reaches toward the cursor.");
            if (kind == ArmedKind.Potion)
            {
                Assert.AreEqual(harness.World.EntityKeys.GetKey(PlayerEntityId), selection.MarkedEntity, "Drunk, whatever the mode.");
            }
        }
    }

    /// <summary>Every tile around centre out to radius, centre included.</summary>
    private static Vector3Int[] BlockAround(Vector3Int centre, int radius) =>
        [.. from x in Enumerable.Range(-radius, (2 * radius) + 1) from y in Enumerable.Range(-radius, (2 * radius) + 1) select centre + new Vector3Int(x, y, 0)];

    [TestMethod]
    public void AnArmedClickOnAWallOutOfRange_WalksIntoRangeOfTheFloorBesideIt()
    {
        var wallTile = new Vector3Int(106, 100, 0);
        var (harness, _, refusals) = BuildArmedNearWalls(wallTile);
        var screenPosition = ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, wallTile);

        harness.MapWindow.UpdateHoveredTile(screenPosition);
        Assert.AreEqual(new Vector3Int(105, 100, 0), harness.ActionTargetingController.HoveredWalkAimTile, "The highlight is on the floor that will be hit, never the wall.");
        harness.MapWindow.HandleClick(screenPosition);

        Assert.IsFalse(PendingActionsOf(harness).Has(PlayerEntityId));
        Assert.IsNotNull(harness.ComponentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition);
        Assert.AreEqual(new Vector3Int(105, 100, 0), harness.PlayerMovement.Walk?.AimedTile);
        Assert.IsNull(harness.MapViewState.ArmedActionId, "The walk carries it.");
        Assert.IsEmpty(refusals);
    }

    [TestMethod]
    public void AnArmedClickOnAWallJustPastRange_FiresAtOnceOnTheTileInReachBesideIt()
    {
        var wallTile = new Vector3Int(104, 100, 0);
        var (harness, _, _) = BuildArmedNearWalls(wallTile);
        var screenPosition = ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, wallTile);

        harness.MapWindow.UpdateHoveredTile(screenPosition);
        Assert.IsNull(harness.ActionTargetingController.HoveredWalkAimTile);
        harness.MapWindow.HandleClick(screenPosition);

        Assert.AreEqual(new Vector3Int(103, 100, 0), PendingActionsOf(harness).GetReadonly(PlayerEntityId).Selection.AimedTile);
        Assert.IsNull(harness.ComponentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition);
    }

    [TestMethod]
    public void AnArmedClickDeepInRock_StaysArmed_AndSaysWhy()
    {
        var rockCentre = new Vector3Int(108, 100, 0);
        var (harness, actionId, refusals) = BuildArmedNearWalls(BlockAround(rockCentre, radius: 3));
        var screenPosition = ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, rockCentre);

        harness.MapWindow.UpdateHoveredTile(screenPosition);
        Assert.IsNull(harness.ActionTargetingController.HoveredWalkAimTile);
        harness.MapWindow.HandleClick(screenPosition);

        Assert.IsFalse(PendingActionsOf(harness).Has(PlayerEntityId));
        Assert.IsNull(harness.ComponentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition);
        Assert.AreEqual(actionId, harness.MapViewState.ArmedActionId);
        CollectionAssert.AreEqual(new[] { ActionTargetingController.CantAimThereText }, refusals);
    }

    [TestMethod]
    public void AnArmedShiftClickOnAWallOutOfRange_LandsAsFarAsItReaches_WithoutWalking()
    {
        var wallTile = new Vector3Int(106, 100, 0);
        var (harness, _, _) = BuildArmedNearWalls(wallTile);

        harness.MapWindow.HandleClick(ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, wallTile), global::UIEngine.Input.KeyModifiers.Shift);

        Assert.AreEqual(new Vector3Int(103, 100, 0), PendingActionsOf(harness).GetReadonly(PlayerEntityId).Selection.AimedTile);
        Assert.IsNull(harness.ComponentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition);
    }

    [TestMethod]
    [DataRow(false, 106)]
    [DataRow(true, 105)]
    public void ARepressAimedPastTheRange_WalksIntoRange_AsAClickThereDoes(bool isWallHovered, int expectedAimX)
    {
        var hoveredTile = new Vector3Int(106, 100, 0);
        var (harness, _, refusals) = BuildArmedNearWalls(isWallHovered ? [hoveredTile] : []);
        harness.MapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, hoveredTile));

        harness.ActionTargetingController.HandleHotkeySlotPress(HotkeySlot.Slot5);

        Assert.IsFalse(PendingActionsOf(harness).Has(PlayerEntityId));
        Assert.IsTrue(harness.PlayerMovement.Walk!.IsWalking);
        Assert.AreEqual(new Vector3Int(expectedAimX, 100, 0), harness.PlayerMovement.Walk.AimedTile);
        Assert.AreEqual("Test Ranged", harness.PlayerMovement.ArrivalLabel);
        Assert.IsNull(harness.MapViewState.ArmedSlot, "The walk carries it.");
        Assert.IsEmpty(refusals);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WithWalkIntoRangeOff_AUseOutOfRange_LandsAsFarAsItReaches_AsThePreviewShows(bool isRepress)
    {
        var hoveredTile = new Vector3Int(106, 100, 0);
        var (harness, _, _) = BuildArmedNearWalls();
        harness.ActionTargetingController.WalksIntoRange = false;
        var screenPosition = ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, hoveredTile);
        harness.MapWindow.UpdateHoveredTile(screenPosition);
        Assert.IsNull(harness.ActionTargetingController.HoveredWalkAimTile);

        if (isRepress)
        {
            harness.ActionTargetingController.HandleHotkeySlotPress(HotkeySlot.Slot5);
        }
        else
        {
            harness.MapWindow.HandleClick(screenPosition, global::UIEngine.Input.KeyModifiers.Alt);
        }

        Assert.AreEqual(new Vector3Int(103, 100, 0), PendingActionsOf(harness).GetReadonly(PlayerEntityId).Selection.AimedTile);
        Assert.IsFalse(harness.PlayerMovement.Walk!.IsWalking);
    }

    [TestMethod]
    public void WithWalkIntoRangeOff_PressingACorpseOutOfReachWithNothingArmed_StillWalksToIt()
    {
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0));
        UnlockPlayer(harness.ComponentManager);
        harness.ActionTargetingController.WalksIntoRange = false;
        harness.MapWindow.OnOpenContainerRequested = static (_, _) => { };
        var corpsePosition = new Vector3Int(105, 100, 0);
        PlaceCorpse(harness.World, harness.ComponentManager, corpsePosition);
        harness.World.EntityKeys.Issue(CorpseEntityId);

        harness.MapWindow.HandlePress(ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, corpsePosition), global::UIEngine.Input.KeyModifiers.None);

        Assert.IsTrue(harness.PlayerMovement.Walk!.IsWalking);
    }

    [TestMethod]
    public void ARepressAimedDeepInRock_StaysArmed_AndSaysWhy()
    {
        var rockCentre = new Vector3Int(108, 100, 0);
        var (harness, _, refusals) = BuildArmedNearWalls(BlockAround(rockCentre, radius: 3));
        harness.MapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, rockCentre));

        harness.ActionTargetingController.HandleHotkeySlotPress(HotkeySlot.Slot5);

        Assert.IsFalse(harness.PlayerMovement.Walk!.IsWalking);
        Assert.AreEqual(HotkeySlot.Slot5, harness.MapViewState.ArmedSlot);
        CollectionAssert.AreEqual(new[] { ActionTargetingController.CantAimThereText }, refusals);
    }

    [TestMethod]
    public void ARepressAimedPastTheRange_WhilePaused_IsDenied_AndStaysArmed()
    {
        var (harness, _, _) = BuildArmedNearWalls();
        harness.MapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, new Vector3Int(106, 100, 0)));
        harness.MapViewState.IsPausedByPlayer = true;
        var denials = 0;
        harness.ActionTargetingController.ActivationDeniedWhilePaused += () => denials++;

        harness.ActionTargetingController.HandleHotkeySlotPress(HotkeySlot.Slot5);

        Assert.AreEqual(1, denials);
        Assert.IsFalse(harness.PlayerMovement.Walk!.IsWalking);
        Assert.AreEqual(HotkeySlot.Slot5, harness.MapViewState.ArmedSlot);
    }

    [TestMethod]
    public void APressAfterTheDoubleTapWindow_IsASinglePress_AndOneOnItsLastFrame_IsADoubleTap()
    {
        foreach (var isWithinWindow in new[] { true, false })
        {
            var harness = BuildArmed(ArmedKind.Potion, TargetingMode.Ground, new Vector3Int(102, 100, 0));
            for (var frame = 0; frame < global::UIEngine.Input.UiInputController.DoubleClickWindowFrames + (isWithinWindow ? 0 : 1); frame++)
            {
                harness.ActionTargetingController.AdvanceInputFrame();
            }

            harness.ActionTargetingController.HandleHotkeySlotPress(HotkeySlot.Slot5);

            Assert.AreEqual(isWithinWindow, QueuedSelectionOf(harness)!.Value.HasMarkedEntity, "Drunk within the window, splashed after it.");
        }
    }

    [TestMethod]
    public void HandleClick_ArmedLineAction_ClickInDirection_QueuesActivationAlongThatLine()
    {
        var (_, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        var lineActionId = Guid.NewGuid();
        actionCatalog.Register(new ActionDefinition(lineActionId, "Test Line", null, "#", default, [], Effects: [Effect.None], Activator: new DirectAction(new TargetingSpec(TargetShape.Line, MaximumRange: 2, AreaSize: 2, Anchor: TargetAnchor.Caster), new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(lineActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, lineActionId));
        mapViewState.TargetingMode = TargetingMode.Ground;
        PressKeys(mapWindow, new KeyboardState(Keys.D4), new KeyboardState());

        // Two tiles east -- within the range-2 candidate diamond ComputeTargetableTiles builds around the caster.
        var clickPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(102, 100, 0));
        mapWindow.HandleClick(clickPosition);

        var pendingActivations = componentManager.GetPackedPool<PendingActionActivationComponent>();
        Assert.IsTrue(pendingActivations.Has(PlayerEntityId));
        var pending = pendingActivations.GetReadonly(PlayerEntityId);
        Assert.AreEqual(lineActionId, pending.ActionId);
        Assert.AreEqual(new Vector3Int(102, 100, 0), pending.Selection.AimedTile, "The line runs from the caster through the clicked tile when Game resolves it.");
    }

    [TestMethod]
    public void HandleClick_ArmedBurstAction_ClickAwayFromCaster_QueuesFootprintCenteredOnClickedTile()
    {
        var (_, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        var burstActionId = Guid.NewGuid();
        actionCatalog.Register(new ActionDefinition(burstActionId, "Test Burst", null, "*", default, [], Effects: [Effect.None], Activator: new DirectAction(new TargetingSpec(TargetShape.Circle, MaximumRange: 10, AreaSize: 1), new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(burstActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot5, burstActionId));
        mapViewState.TargetingMode = TargetingMode.Ground;
        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());

        var clickedTile = new Vector3Int(105, 100, 0);
        var clickPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, clickedTile);
        mapWindow.HandleClick(clickPosition);

        var pendingActivations = componentManager.GetPackedPool<PendingActionActivationComponent>();
        Assert.IsTrue(pendingActivations.Has(PlayerEntityId));
        var pending = pendingActivations.GetReadonly(PlayerEntityId);
        Assert.AreEqual(burstActionId, pending.ActionId);
        Assert.AreEqual(clickedTile, pending.Selection.AimedTile, "Centred on the clicked tile, not the caster.");
        Assert.AreEqual(1, pending.Selection.AreaSize);
    }

    private static readonly Vector3Int NeverMarksUserPlayerPosition = new(100, 100, 0);

    /// <summary>A map in mode with an action or item that never marks its user armed by a press of its slot, after placeTargets.</summary>
    private static (TestMapWindows.MapWindowHarness Harness, Func<TargetSelection?> Queued) BuildArmedNeverMarkingUser(bool isItem, TargetingMode mode, Action<TestMapWindows.MapWindowHarness>? placeTargets = null)
    {
        var actionCatalog = new ActionCatalog();
        var itemCatalog = new ItemCatalog();
        var harness = TestMapWindows.Create(300, 300, 1, NeverMarksUserPlayerPosition, actionCatalog, itemCatalog);
        var components = harness.ComponentManager;
        UnlockPlayer(components);
        harness.MapViewState.TargetingMode = mode;
        var targeting = new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 3, NeverMarksUser: true);
        var timing = new ActionTiming(ActionTimingCategory.Immediate, 30, null);
        if (isItem)
        {
            itemCatalog.Register(new ItemDefinition(TestNonSelfPotionId, "Test Flask", null, "p", Color.Green, Tags: [], Effects: [Effect.None], Activator: new PotionActivator(targeting, timing)));
            components.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot5, InventoryActions.AddItem(components, PlayerEntityId, TestNonSelfPotionId, quantity: 1)));
        }
        else
        {
            var actionId = Guid.NewGuid();
            actionCatalog.Register(new ActionDefinition(actionId, "Test Bolt", null, "*", default, [], Effects: [Effect.None], Activator: new DirectAction(targeting, timing)));
            components.Merge(PlayerEntityId, new ActionInstanceComponent(actionId, overrideDefinition: null));
            components.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot5, actionId));
        }

        placeTargets?.Invoke(harness);
        harness.ActionTargetingController.HandleHotkeySlotPress(HotkeySlot.Slot5);
        Assert.IsTrue(harness.MapViewState.IsAnythingArmed);
        LetDoubleTapWindowPass(harness);

        return (harness, () => isItem
            ? components.GetPackedPool<PendingItemActivationComponent>().TryGetReadonly(PlayerEntityId, out var item) ? item.Selection : null
            : components.GetPackedPool<PendingActionActivationComponent>().TryGetReadonly(PlayerEntityId, out var action) ? action.Selection : null);
    }

    private static void ConfirmAt(TestMapWindows.MapWindowHarness harness, Vector3Int tile, bool isKeyPress)
    {
        var screenPosition = ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, tile);
        harness.MapWindow.UpdateHoveredTile(screenPosition);
        if (isKeyPress)
        {
            harness.ActionTargetingController.HandleHotkeySlotPress(HotkeySlot.Slot5);
            return;
        }

        harness.MapWindow.HandleClick(screenPosition);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void NeverMarksUser_ConfirmedOnThePlayerInTargetMode_MarksTheNearestTarget_AsThePreviewShows(bool isItem, bool isKeyPress)
    {
        var targetPosition = new Vector3Int(102, 100, 0);
        var (harness, queued) = BuildArmedNeverMarkingUser(isItem, TargetingMode.Target, built => PlaceTestTarget(built.World, built.ComponentManager, entityId: 2, targetPosition));

        harness.MapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, NeverMarksUserPlayerPosition));
        Assert.IsTrue(harness.ActionTargetingController.HoveredFootprintContains(targetPosition));
        Assert.IsFalse(harness.ActionTargetingController.HoveredFootprintContains(NeverMarksUserPlayerPosition));

        ConfirmAt(harness, NeverMarksUserPlayerPosition, isKeyPress);

        Assert.AreEqual(harness.World.EntityKeys.GetKey(2), queued()!.Value.MarkedEntity);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void NeverMarksUser_ConfirmedOnThePlayerWithNoTargetNear_DoesWhatAnEmptyTileDoes(bool isItem, bool isKeyPress)
    {
        (bool IsQueued, bool IsArmed, int HighlightedTiles, Vector3Int? Step) ConfirmedAt(Vector3Int tile)
        {
            var (harness, queued) = BuildArmedNeverMarkingUser(isItem, TargetingMode.Target);
            harness.MapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, tile));
            var highlightedTiles = harness.ActionTargetingController.HoveredFootprint.Count;
            ConfirmAt(harness, tile, isKeyPress);
            return (queued() is not null, harness.MapViewState.IsAnythingArmed, highlightedTiles, harness.ComponentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition);
        }

        var onPlayer = ConfirmedAt(NeverMarksUserPlayerPosition);

        Assert.IsFalse(onPlayer.IsQueued);
        Assert.AreEqual(0, onPlayer.HighlightedTiles);
        Assert.IsNull(onPlayer.Step);
        Assert.AreEqual(ConfirmedAt(new Vector3Int(101, 101, 0)), onPlayer);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NeverMarksUser_ConfirmedOnThePlayerInGroundMode_LandsThere(bool isItem)
    {
        var (harness, queued) = BuildArmedNeverMarkingUser(isItem, TargetingMode.Ground, built => PlaceTestTarget(built.World, built.ComponentManager, entityId: 2, new Vector3Int(102, 100, 0)));

        ConfirmAt(harness, NeverMarksUserPlayerPosition, isKeyPress: false);

        var selection = queued()!.Value;
        Assert.AreEqual(TargetingMode.Ground, selection.Mode);
        Assert.AreEqual(NeverMarksUserPlayerPosition, selection.AimedTile);
    }

    [TestMethod]
    public void WithoutNeverMarksUser_ConfirmedOnThePlayerInTargetMode_MarksThePlayer()
    {
        var (world, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, NeverMarksUserPlayerPosition);
        mapViewState.TargetingMode = TargetingMode.Target;
        RegisterTestRangedAction(actionCatalog, componentManager, HotkeySlot.Slot5);
        PlaceTestTarget(world, componentManager, entityId: 2, new Vector3Int(102, 100, 0));
        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());

        mapWindow.HandleClick(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, NeverMarksUserPlayerPosition));

        Assert.AreEqual(world.EntityKeys.GetKey(PlayerEntityId), componentManager.GetPackedPool<PendingActionActivationComponent>().GetReadonly(PlayerEntityId).Selection.MarkedEntity);
    }

    [TestMethod]
    public void TheNearestTargetSearch_FindsATinyCreatureOnThePlayersOwnTile()
    {
        var (world, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, NeverMarksUserPlayerPosition);
        mapViewState.TargetingMode = TargetingMode.Target;
        RegisterTestRangedAction(actionCatalog, componentManager, HotkeySlot.Slot5);
        componentManager.GetMultiPool<NonBlockingComponent>().Add(2, new NonBlockingComponent(NonBlockingKind.Tiny));
        world.NonBlockingComponents.Add(2, new NonBlockingComponent(NonBlockingKind.Tiny));
        PlaceTestTarget(world, componentManager, entityId: 2, NeverMarksUserPlayerPosition);
        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());

        mapWindow.HandleClick(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(101, 100, 0)));

        var selection = componentManager.GetPackedPool<PendingActionActivationComponent>().GetReadonly(PlayerEntityId).Selection;
        Assert.AreEqual(NeverMarksUserPlayerPosition, selection.AimedTile);
        Assert.AreEqual(world.EntityKeys.GetKey(2), selection.MarkedEntity);
    }

    /// <summary>Picks nothing, keeping what it was last asked for.</summary>
    private sealed class RecordingPicker : IMapEntityPicker
    {
        public MapPickTarget? AskedFor { get; private set; }

        public bool TryPick(Point pointerPosition, Vector2 viewPosition, int mapLayer, MapPickTarget target, out MapEntityPick pick)
        {
            AskedFor = target;
            pick = default;
            return false;
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NeverMarksUser_InTargetMode_NeverPicksThePlayersSprite(bool isItem)
    {
        var (harness, _) = BuildArmedNeverMarkingUser(isItem, TargetingMode.Target);
        var picker = new RecordingPicker();
        harness.MapViewState.EntityPicker = picker;

        harness.MapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, NeverMarksUserPlayerPosition));

        Assert.AreEqual(MapPickTarget.AnythingButPlayer, picker.AskedFor);
    }

    /// <summary>In Target mode, clicking an empty tile in range marks the target nearest the clicked tile, even with another nearer the player.</summary>
    [TestMethod]
    public void HandleClick_ArmedActionInTargetMode_ClickEmptyTile_MarksTheTargetNearestTheClick()
    {
        var (world, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        mapViewState.TargetingMode = TargetingMode.Target;
        var rangedActionId = RegisterTestRangedAction(actionCatalog, componentManager, HotkeySlot.Slot5);
        PlaceTestTarget(world, componentManager, entityId: 2, new Vector3Int(106, 100, 0));
        PlaceTestTarget(world, componentManager, entityId: 3, new Vector3Int(100, 103, 0));
        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());

        mapWindow.HandleClick(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(105, 100, 0)));

        var pending = componentManager.GetPackedPool<PendingActionActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(rangedActionId, pending.ActionId);
        Assert.AreEqual(new Vector3Int(106, 100, 0), pending.Selection.AimedTile, "Nearest the clicked tile, not the player.");
        Assert.AreEqual(world.EntityKeys.GetKey(2), pending.Selection.MarkedEntity);
        Assert.IsNull(mapViewState.ArmedActionId);
    }

    [TestMethod]
    public void HandleClick_ArmedActionInTargetMode_ClickEmptyTileWithNoTargetInRange_QueuesNothingAndStaysArmed()
    {
        var (_, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        mapViewState.TargetingMode = TargetingMode.Target;
        RegisterTestRangedAction(actionCatalog, componentManager, HotkeySlot.Slot5);
        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());

        mapWindow.HandleClick(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(105, 100, 0)));

        Assert.IsFalse(componentManager.GetPackedPool<PendingActionActivationComponent>().Has(PlayerEntityId));
        Assert.AreEqual(HotkeySlot.Slot5, mapViewState.ArmedSlot);
    }

    [TestMethod]
    public void HandleRightClickTap_ArmedAction_CancelsIt()
    {
        var (_, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestAdjacentAction(actionCatalog);
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(TestActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, TestActionId));
        PressKeys(mapWindow, new KeyboardState(Keys.D4), new KeyboardState());

        mapWindow.HandleRightClickTap(new Point(0, 0));

        Assert.IsNull(mapViewState.ArmedActionId);
        Assert.IsNull(mapViewState.ArmedSlot);
        Assert.IsNull(mapViewState.TargetableTiles);
    }

    [TestMethod]
    public void HandleEscape_ArmedAction_CancelsIt()
    {
        var (_, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestAdjacentAction(actionCatalog);
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(TestActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, TestActionId));
        PressKeys(mapWindow, new KeyboardState(Keys.D4), new KeyboardState());

        Assert.IsTrue(mapWindow.HandleEscape());

        Assert.IsNull(mapViewState.ArmedActionId);
        Assert.IsNull(mapViewState.ArmedSlot);
        Assert.IsNull(mapViewState.TargetableTiles);
    }

    [TestMethod]
    public void HandleRightClickTap_NothingArmed_PendingWindup_CancelsItAndZeroesTheActionLock()
    {
        var (_, _, mapWindow, componentManager, _) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        componentManager.Merge(PlayerEntityId, PendingWindupComponent.ForAction(TestContent.Action(BuiltInActionIds.QuickAttack), TestSelections.At(new Vector3Int(101, 100, 0)), readyAtFrame: 60));
        componentManager.Merge(PlayerEntityId, new ActionLockComponent(currentLockTotalFrames: 60, unlockedAtFrame: 45));

        mapWindow.HandleRightClickTap(new Point(0, 0));

        Assert.IsFalse(componentManager.GetPackedPool<PendingWindupComponent>().Has(PlayerEntityId));
        Assert.AreEqual(0u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(PlayerEntityId).UnlockedAtFrame);
    }

    [TestMethod]
    public void HandleEscape_NothingArmed_PendingWindup_CancelsItAndZeroesTheActionLock()
    {
        var (_, _, mapWindow, componentManager, _) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        componentManager.Merge(PlayerEntityId, PendingWindupComponent.ForAction(TestContent.Action(BuiltInActionIds.QuickAttack), TestSelections.At(new Vector3Int(101, 100, 0)), readyAtFrame: 60));
        componentManager.Merge(PlayerEntityId, new ActionLockComponent(currentLockTotalFrames: 60, unlockedAtFrame: 45));

        mapWindow.HandleEscape();

        Assert.IsFalse(componentManager.GetPackedPool<PendingWindupComponent>().Has(PlayerEntityId));
        Assert.AreEqual(0u, componentManager.GetPackedPool<ActionLockComponent>().GetReadonly(PlayerEntityId).UnlockedAtFrame);
    }

    [TestMethod]
    public void HandleRightClickTapAndEscape_NothingArmedOrPending_DoNothing()
    {
        var (_, mapViewState, mapWindow, _, _) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));

        mapWindow.HandleRightClickTap(new Point(0, 0));

        Assert.IsFalse(mapWindow.HandleEscape(), "Left for the options menu.");
        Assert.IsNull(mapViewState.ArmedActionId);
    }

    private const int CorpseEntityId = 2;

    private static void PlaceCorpse(Game.World.World world, ComponentManager componentManager, Vector3Int position, byte size = 1)
    {
        var transform = new TransformComponent(position, new Vector2Byte(size, size));
        componentManager.Merge(CorpseEntityId, transform);
        world.PlaceEntityOnMap(CorpseEntityId, position, ref transform);
        componentManager.Merge(CorpseEntityId, new DeadComponent(KilledBy: Game.World.ActionSource.Admin, DiedAtFrame: 0));
    }

    [TestMethod]
    public void AnOccupantThePlayerCannotSee_IsNeitherHitNorOffered()
    {
        var playerPosition = new Vector3Int(100, 100, 0);
        var harness = TestMapWindows.Create(300, 300, 1, playerPosition, sight: new TestMapSight([TestMapWindows.PlayerEntityId]));
        var mapWindow = harness.MapWindow;
        mapWindow.OnOpenContainerRequested = (_, _) => { };
        var corpsePosition = new Vector3Int(101, 100, 0);
        PlaceCorpse(harness.World, harness.ComponentManager, corpsePosition);
        var screenPosition = ComputeScreenPositionForMapPosition(mapWindow, harness.MapViewState, corpsePosition);

        Assert.IsTrue(mapWindow.TryGetPointerHit(screenPosition, out var hit));
        Assert.IsEmpty(hit.OccupantEntityIds);

        mapWindow.TryOpenEntityContextMenuAt(screenPosition);
        CollectionAssert.AreEqual(new[] { "Walk here *" }, mapWindow.ContextMenuController.Menu.ChildElements.OfType<Button>().Select(MenuRows.LabelOf).ToArray(), "Nothing the player can see is there, so only the tile itself is offered.");

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, harness.MapViewState, playerPosition));
        Assert.IsTrue(mapWindow.ContextMenuController.IsOpen, "The player is seen.");
    }

    [TestMethod]
    public void TryOpenEntityContextMenuAt_AdjacentCorpse_OpensMenuWithLootEnabled()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        mapWindow.OnOpenContainerRequested = (_, _) => { };
        var corpsePosition = new Vector3Int(101, 100, 0);
        PlaceCorpse(world, componentManager, corpsePosition);

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, corpsePosition));

        Assert.IsTrue(mapWindow.ContextMenuController.IsOpen);
        var rows = mapWindow.ContextMenuController.Menu.ChildElements;
        // 3, not 1 -- a read-only name header always leads each entity's own group (see
        // TryOpenEntityContextMenuAt/DropdownOption.Header), and PlaceCorpse merges
        // DeadComponent directly rather than going through DeathSystem.ConvertToNonBlocking, so
        // the corpse stays Blocking here, and "Inspect" now always accompanies "Loot" for a
        // Blocking corpse. The tile's own "Walk here" ends the menu.
        Assert.HasCount(4, rows);
        var lootButton = (Button)rows[1];
        Assert.AreEqual("Loot *", MenuRows.LabelOf(lootButton));
        Assert.IsTrue(lootButton.Enabled);
    }

    [TestMethod]
    public void TryOpenEntityContextMenuAt_PlayerAdjacentToFarFootprintTileOfLargeCorpse_LootEnabled()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        mapWindow.OnOpenContainerRequested = (_, _) => { };
        var corpseOrigin = new Vector3Int(97, 101, 0);
        PlaceCorpse(world, componentManager, corpseOrigin, size: 3);

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(99, 101, 0)));

        var lootButton = (Button)mapWindow.ContextMenuController.Menu.ChildElements[1];
        Assert.AreEqual("Loot *", MenuRows.LabelOf(lootButton));
        Assert.IsTrue(lootButton.Enabled);
    }

    [TestMethod]
    public void TryOpenEntityContextMenuAt_NonAdjacentCorpse_OffersLootThatWalksThere()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        mapWindow.OnOpenContainerRequested = (_, _) => { };
        var corpsePosition = new Vector3Int(110, 100, 0);
        PlaceCorpse(world, componentManager, corpsePosition);

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, corpsePosition));

        Assert.IsTrue(mapWindow.ContextMenuController.IsOpen);
        var lootButton = (Button)mapWindow.ContextMenuController.Menu.ChildElements[1]; // [0] is the entity's own name header.
        Assert.IsTrue(lootButton.Enabled, "Out of reach, Loot walks there and opens it on arrival.");
        Assert.AreEqual(Dropdown.HeadingIndent, lootButton.ContentIndent, "The map's menu indents each occupant's options under its name.");
    }

    private const int LootOwnerEntityId = 7;

    /// <summary>A corpse beside the player that LootOwnerEntityId, alive and loaded, dealt the most damage to a moment ago.</summary>
    private static Vector3Int PlaceCorpseReservedForAnotherEntity(Game.World.World world, ComponentManager componentManager)
    {
        var corpsePosition = new Vector3Int(101, 100, 0);
        PlaceCorpse(world, componentManager, corpsePosition);
        var lootOwnerEntityKey = world.EntityKeys.Issue(LootOwnerEntityId);
        var deadPool = componentManager.GetPackedPool<DeadComponent>();
        deadPool.TrySet(CorpseEntityId, deadPool.GetReadonly(CorpseEntityId) with { LootOwnerEntityKey = lootOwnerEntityKey });
        return corpsePosition;
    }

    [TestMethod]
    public void HandlePress_OnACorpseReservedForAnotherEntity_SaysWhyAtTheCursor()
    {
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0));
        harness.MapWindow.OnOpenContainerRequested = (_, _) => Assert.Fail("A reserved corpse doesn't open.");
        var refusals = new List<string>();
        harness.PlayerMovement.WalkRefused += refusals.Add;
        var corpsePosition = PlaceCorpseReservedForAnotherEntity(harness.World, harness.ComponentManager);

        harness.MapWindow.HandlePress(ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, corpsePosition), global::UIEngine.Input.KeyModifiers.None);

        CollectionAssert.AreEqual(new[] { DropRefusalText.LootReserved }, refusals);
    }

    [TestMethod]
    public void TryOpenEntityContextMenuAt_CorpseReservedForAnotherEntity_OffersADisabledReservedLoot()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        mapWindow.OnOpenContainerRequested = (_, _) => { };
        var corpsePosition = PlaceCorpseReservedForAnotherEntity(world, componentManager);

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, corpsePosition));

        var lootButton = (Button)mapWindow.ContextMenuController.Menu.ChildElements[1];
        Assert.AreEqual("Loot (reserved) *", MenuRows.LabelOf(lootButton));
        Assert.IsFalse(lootButton.Enabled);
    }

    [TestMethod]
    public void TryOpenEntityContextMenuAt_CorpseReservedForAnotherEntity_AdminModeLootsAnyway()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        mapWindow.OnOpenContainerRequested = (_, _) => { };
        var corpsePosition = PlaceCorpseReservedForAnotherEntity(world, componentManager);

        AdminMode.IsOn = true;
        try
        {
            mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, corpsePosition));

            var lootButton = mapWindow.ContextMenuController.Menu.ChildElements.OfType<Button>().First(button => MenuRows.LabelOf(button).StartsWith("Loot", StringComparison.Ordinal));
            Assert.AreEqual("Loot *", MenuRows.LabelOf(lootButton));
            Assert.IsTrue(lootButton.Enabled);
        }
        finally
        {
            AdminMode.IsOn = false;
        }
    }

    [TestMethod]
    public void TryOpenEntityContextMenuAt_EmptyFloor_OffersWalkHere_WhichWalksThere()
    {
        var (_, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        UnlockPlayer(componentManager);

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(105, 100, 0)));
        var walkHere = mapWindow.ContextMenuController.Menu.ChildElements.OfType<Button>().Single();
        Assert.AreEqual("Walk here *", MenuRows.LabelOf(walkHere));
        walkHere.HandleClick(walkHere.Rectangle.Center);

        Assert.AreEqual(new Vector3Int(105, 100, 0), componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition);
    }

    [TestMethod]
    public void ContextMenuLootOption_Selected_OpensTheLootWindowAndClosesMenu()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        var invokedEntityId = -1;
        var invokedKind = ContainerWindowKind.None;
        mapWindow.OnOpenContainerRequested = (entityId, kind) => (invokedEntityId, invokedKind) = (entityId, kind);
        var corpsePosition = new Vector3Int(101, 100, 0);
        PlaceCorpse(world, componentManager, corpsePosition);

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, corpsePosition));
        var menu = mapWindow.ContextMenuController.Menu;
        var lootButton = (Button)menu.ChildElements[1]; // [0] is the entity's own name header.
        lootButton.HandleClick(lootButton.Rectangle.Center);

        Assert.AreEqual(CorpseEntityId, invokedEntityId);
        Assert.AreEqual(ContainerWindowKind.Loot, invokedKind);
        Assert.IsFalse(mapWindow.ContextMenuController.IsOpen);
    }

    [TestMethod]
    public void PressingAnAdjacentCorpse_OpensItsLootAsTheMenuOptionDoes()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        var opened = new List<(int EntityId, ContainerWindowKind Kind)>();
        mapWindow.OnOpenContainerRequested = (entityId, kind) => opened.Add((entityId, kind));
        var corpsePosition = new Vector3Int(101, 100, 0);
        PlaceCorpse(world, componentManager, corpsePosition);

        Assert.IsTrue(mapWindow.HandlePress(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, corpsePosition), global::UIEngine.Input.KeyModifiers.None));

        CollectionAssert.AreEqual(new[] { (CorpseEntityId, ContainerWindowKind.Loot) }, opened);
        Assert.IsNull(componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition, "In reach, nothing walks.");
    }

    /// <summary>Walks the player from beside nothing to beside a corpse, whose last step has just begun to slide.</summary>
    private static (TestMapWindows.MapWindowHarness Harness, List<int> Opened) WalkedToACorpse_StillSliding()
    {
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0));
        UnlockPlayer(harness.ComponentManager);
        var opened = new List<int>();
        harness.MapWindow.OnOpenContainerRequested = (entityId, _) => opened.Add(entityId);
        var corpsePosition = new Vector3Int(102, 100, 0);
        PlaceCorpse(harness.World, harness.ComponentManager, corpsePosition);
        harness.World.EntityKeys.Issue(CorpseEntityId);
        harness.MapWindow.HandlePress(ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, corpsePosition), global::UIEngine.Input.KeyModifiers.None);
        Assert.IsTrue(harness.PlayerMovement.Walk!.IsWalking);

        var transform = harness.ComponentManager.GetDirectPool<TransformComponent>().GetReadonly(PlayerEntityId);
        var besideTheCorpse = new Vector3Int(101, 100, 0);
        harness.World.MoveEntity(PlayerEntityId, besideTheCorpse, transform);
        TestTransforms.Set(harness.ComponentManager, PlayerEntityId, transform with { Position = besideTheCorpse });
        harness.Steps.Advance(TestEntitySteps.Move(PlayerEntityId, 100, 100, 101, 100));
        harness.ActionTargetingController.FlushBufferedActivation();
        Assert.IsFalse(harness.PlayerMovement.Walk.IsWalking, "Precondition: the walk has arrived.");
        harness.MapWindow.Update(new GameTime());
        return (harness, opened);
    }

    [TestMethod]
    public void WalkingToACorpse_OpensItOnlyOnceTheLastStepHasSlidHome()
    {
        var (harness, opened) = WalkedToACorpse_StillSliding();
        var stoodAt = new Vector3Int(101, 100, 0);

        while (harness.MapViewState.EntityMotion.OffsetOf(PlayerEntityId, stoodAt) != Vector2.Zero)
        {
            Assert.IsEmpty(opened, "Still drawn on the way.");
            harness.Steps.Advance();
            harness.MapWindow.Update(new GameTime());
        }

        CollectionAssert.AreEqual(new[] { CorpseEntityId }, opened);
        harness.Steps.Advance();
        harness.MapWindow.Update(new GameTime());
        Assert.HasCount(1, opened);
    }

    [TestMethod]
    [DataRow("Escape")]
    [DataRow("W")]
    [DataRow("Walk")]
    public void AWaitingArrival_IsDropped_WhenThePlayerMovesOn(string how)
    {
        var (harness, opened) = WalkedToACorpse_StillSliding();

        switch (how)
        {
            case "Escape":
                harness.MapWindow.HandleEscape();
                break;
            case "W":
                harness.PlayerMovement.HandleInput(new KeyboardState(Keys.W), new KeyboardState(), new HashSet<Keys>());
                break;
            default:
                Assert.IsTrue(harness.PlayerMovement.WalkTo(new Vector3Int(95, 100, 0)));
                break;
        }

        for (var frame = 0; frame < MapEntityMotion.MaximumDodgeStepFrames + 5; frame++)
        {
            harness.Steps.Advance();
            harness.MapWindow.Update(new GameTime());
        }

        Assert.IsEmpty(opened);
    }

    private static void StepPlayer(TestMapWindows.MapWindowHarness harness, Vector3Int to, bool isDodge)
    {
        var transform = harness.ComponentManager.GetDirectPool<TransformComponent>().GetReadonly(PlayerEntityId);
        var from = transform.Position;
        harness.World.MoveEntity(PlayerEntityId, to, transform);
        TestTransforms.Set(harness.ComponentManager, PlayerEntityId, transform with { Position = to });
        harness.Steps.Dodging.Clear();
        if (isDodge)
        {
            harness.Steps.Dodging.Add(PlayerEntityId);
        }

        harness.Steps.Advance(TestEntitySteps.Move(PlayerEntityId, from.X, from.Y, to.X, to.Y));
        harness.ActionTargetingController.FlushBufferedActivation();
        harness.MapWindow.Update(new GameTime());
    }

    private static void FinishSlide(TestMapWindows.MapWindowHarness harness)
    {
        for (var frame = 0; frame < MapEntityMotion.MaximumDodgeStepFrames; frame++)
        {
            harness.Steps.Advance();
            harness.MapWindow.Update(new GameTime());
        }
    }

    [TestMethod]
    public void ADodgeAwayDuringTheLastSlide_WalksBackToTheCorpse_AndOpensIt()
    {
        var (harness, opened) = WalkedToACorpse_StillSliding();

        StepPlayer(harness, new Vector3Int(100, 100, 0), isDodge: true);
        Assert.IsTrue(harness.PlayerMovement.Walk!.IsWalking);
        Assert.AreEqual("Loot", harness.PlayerMovement.ArrivalLabel);
        Assert.IsEmpty(opened);

        StepPlayer(harness, new Vector3Int(101, 100, 0), isDodge: false);
        FinishSlide(harness);
        CollectionAssert.AreEqual(new[] { CorpseEntityId }, opened);
    }

    [TestMethod]
    public void ADodgeStillTouchingTheCorpse_OpensItWhereItLands()
    {
        var (harness, opened) = WalkedToACorpse_StillSliding();

        StepPlayer(harness, new Vector3Int(101, 101, 0), isDodge: true);
        Assert.IsFalse(harness.PlayerMovement.Walk!.IsWalking);
        Assert.IsEmpty(opened, "Still drawn on the way.");

        FinishSlide(harness);
        CollectionAssert.AreEqual(new[] { CorpseEntityId }, opened);
    }

    [TestMethod]
    public void AnOrdinaryStepAwayDuringTheLastSlide_DropsTheArrival()
    {
        var (harness, opened) = WalkedToACorpse_StillSliding();

        StepPlayer(harness, new Vector3Int(100, 100, 0), isDodge: false);
        FinishSlide(harness);

        Assert.IsFalse(harness.PlayerMovement.Walk!.IsWalking);
        Assert.IsEmpty(opened);
    }

    [TestMethod]
    public void PressingACorpseOutOfReach_WalksToIt_AndTheMenuOptionDoesTheSame()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        UnlockPlayer(componentManager);
        var opened = new List<int>();
        mapWindow.OnOpenContainerRequested = (entityId, _) => opened.Add(entityId);
        var corpsePosition = new Vector3Int(110, 100, 0);
        PlaceCorpse(world, componentManager, corpsePosition);
        world.EntityKeys.Issue(CorpseEntityId);
        var screenPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, corpsePosition);
        var movements = componentManager.GetPackedPool<MovementComponent>();

        Assert.IsTrue(mapWindow.HandlePress(screenPosition, global::UIEngine.Input.KeyModifiers.None));
        Assert.AreEqual(corpsePosition, movements.GetReadonly(PlayerEntityId).TargetMapPosition);
        Assert.IsEmpty(opened, "It opens once the footprints touch, not before.");

        Assert.IsTrue(mapWindow.HandleEscape());
        Assert.IsNull(movements.GetReadonly(PlayerEntityId).TargetMapPosition);

        mapWindow.TryOpenEntityContextMenuAt(screenPosition);
        var lootButton = (Button)mapWindow.ContextMenuController.Menu.ChildElements[1];
        lootButton.HandleClick(lootButton.Rectangle.Center);
        Assert.AreEqual(corpsePosition, movements.GetReadonly(PlayerEntityId).TargetMapPosition);
        Assert.IsEmpty(opened);
    }

    [TestMethod]
    public void ADoubleClickOnACorpse_HasNoJobOfItsOwn()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        mapWindow.OnOpenContainerRequested = (_, _) => { };
        var corpsePosition = new Vector3Int(101, 100, 0);
        PlaceCorpse(world, componentManager, corpsePosition);
        var screenPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, corpsePosition);

        mapWindow.HandleClick(screenPosition);

        Assert.IsFalse(mapWindow.HandleDoubleClick(screenPosition));
    }

    [TestMethod]
    public void PressingWithShift_StandsWhereThePlayerIs()
    {
        var (_, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        UnlockPlayer(componentManager);

        Assert.IsFalse(mapWindow.HandlePress(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(105, 100, 0)), global::UIEngine.Input.KeyModifiers.Shift));

        Assert.IsNull(componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition);
    }

    [TestMethod]
    [DataRow(TargetingMode.Ground)]
    [DataRow(TargetingMode.Target)]
    public void AnArmedShiftClickOutOfRange_UsesItAtItsMaximumRangeTowardTheClick_WithoutWalking(TargetingMode mode)
    {
        var (world, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        UnlockPlayer(componentManager);
        mapViewState.TargetingMode = mode;
        var rangedActionId = RegisterTestRangedAction(actionCatalog, componentManager, HotkeySlot.Slot5, maximumRange: 3);
        PlaceTestTarget(world, componentManager, entityId: 2, new Vector3Int(106, 100, 0));
        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());
        var screenPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(106, 100, 0));
        mapWindow.UpdateHoveredTile(screenPosition);

        mapWindow.HandleClick(screenPosition, global::UIEngine.Input.KeyModifiers.Shift);

        var pending = componentManager.GetPackedPool<PendingActionActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(rangedActionId, pending.ActionId);
        Assert.AreEqual(new Vector3Int(103, 100, 0), pending.Selection.AimedTile, "As far as its range of 3 reaches toward the click.");
        Assert.IsNull(componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition, "A Shift-click never walks.");
        Assert.IsNull(mapViewState.ArmedActionId);
    }

    [TestMethod]
    public void AnArmedShiftClickOutOfRangeInTargetMode_MarksATargetInRangeNearTheClick()
    {
        var (world, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        UnlockPlayer(componentManager);
        mapViewState.TargetingMode = TargetingMode.Target;
        RegisterTestRangedAction(actionCatalog, componentManager, HotkeySlot.Slot5, maximumRange: 3);
        PlaceTestTarget(world, componentManager, entityId: 2, new Vector3Int(102, 101, 0));
        PressKeys(mapWindow, new KeyboardState(Keys.D5), new KeyboardState());
        var screenPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(104, 101, 0));
        mapWindow.UpdateHoveredTile(screenPosition);

        mapWindow.HandleClick(screenPosition, global::UIEngine.Input.KeyModifiers.Shift);

        var pending = componentManager.GetPackedPool<PendingActionActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(new Vector3Int(102, 101, 0), pending.Selection.AimedTile, "The target in range near the click, not the empty tile at the end of the range.");
        Assert.AreEqual(world.EntityKeys.GetKey(2), pending.Selection.MarkedEntity);
        Assert.IsNull(componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition);
    }

    [TestMethod]
    public void PressingAChestWithAlt_ForceMovesTowardItsTile_AndOpensNothing()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        UnlockPlayer(componentManager);
        var opened = new List<int>();
        mapWindow.OnOpenContainerRequested = (entityId, _) => opened.Add(entityId);
        var chestPosition = new Vector3Int(105, 100, 0);
        PlaceChest(world, componentManager, chestPosition);

        Assert.IsTrue(mapWindow.HandlePress(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, chestPosition), global::UIEngine.Input.KeyModifiers.Alt));

        Assert.IsEmpty(opened);
        Assert.AreEqual(chestPosition, componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition);
    }

    [TestMethod]
    public void PressingACreature_WalksUpToIt()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        UnlockPlayer(componentManager);
        var creaturePosition = new Vector3Int(106, 100, 0);
        var transform = new TransformComponent(creaturePosition, new Vector2Byte(1, 1));
        componentManager.Merge(CorpseEntityId, transform);
        world.PlaceEntityOnMap(CorpseEntityId, creaturePosition, ref transform);
        world.EntityKeys.Issue(CorpseEntityId);

        Assert.IsTrue(mapWindow.HandlePress(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, creaturePosition), global::UIEngine.Input.KeyModifiers.None));

        var movement = componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(creaturePosition, movement.TargetMapPosition, "The walk names the creature's tile; it stops beside it.");
        Assert.AreEqual(new Vector3Int(101, 100, 0), movement.NextMapPosition);
    }

    private static (TestMapWindows.MapWindowHarness Harness, Guid AttackId, Point ScreenPosition) BuildDefaultAttackScene(Vector3Int creaturePosition, TargetingMode mode = TargetingMode.Ground, bool isBound = true)
    {
        var actionCatalog = new ActionCatalog();
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0), actionCatalog);
        HotbarKeysByMapWindow.AddOrUpdate(harness.MapWindow, new HotbarKeyInputHandler(harness.ActionTargetingController));
        UnlockPlayer(harness.ComponentManager);
        harness.MapViewState.TargetingMode = mode;
        var attackId = RegisterTestRangedAction(actionCatalog, harness.ComponentManager, isBound ? HotkeySlot.DefaultAttack : HotkeySlot.Slot5, maximumRange: 3);
        PlaceTestTarget(harness.World, harness.ComponentManager, CorpseEntityId, creaturePosition);
        return (harness, attackId, ComputeScreenPositionForMapPosition(harness.MapWindow, harness.MapViewState, creaturePosition));
    }

    private static Engine.ECS.Components.Stores.PackedComponentPool<PendingActionActivationComponent> PendingActionsOf(TestMapWindows.MapWindowHarness harness) =>
        harness.ComponentManager.GetPackedPool<PendingActionActivationComponent>();

    [TestMethod]
    [DataRow(TargetingMode.Ground, false)]
    [DataRow(TargetingMode.Target, false)]
    [DataRow(TargetingMode.Ground, true)]
    [DataRow(TargetingMode.Target, true)]
    public void PressingACreatureInRange_OrChoosingAttack_UsesTheDefaultAttackOnIt_InEitherMode(TargetingMode mode, bool usesMenu)
    {
        var creaturePosition = new Vector3Int(102, 100, 0);
        var (harness, attackId, screenPosition) = BuildDefaultAttackScene(creaturePosition, mode);

        Assert.IsTrue(usesMenu
            ? harness.MapWindow.TryAttack(CorpseEntityId, creaturePosition)
            : harness.MapWindow.HandlePress(screenPosition, global::UIEngine.Input.KeyModifiers.None));

        var pending = PendingActionsOf(harness).GetReadonly(PlayerEntityId);
        Assert.AreEqual(attackId, pending.ActionId);
        Assert.AreEqual(creaturePosition, pending.Selection.AimedTile);
        Assert.AreEqual(harness.World.EntityKeys.GetKey(CorpseEntityId), pending.Selection.MarkedEntity);
        Assert.IsFalse(harness.PlayerMovement.Walk!.IsWalking);
    }

    [TestMethod]
    [DataRow(global::UIEngine.Input.KeyModifiers.None, "Test Ranged")]
    [DataRow(global::UIEngine.Input.KeyModifiers.Shift, "Test Ranged")]
    [DataRow(global::UIEngine.Input.KeyModifiers.Control, "Inspect")]
    [DataRow(global::UIEngine.Input.KeyModifiers.Alt, "Force Move")]
    public void HoveringWhatAClickWouldAttack_NamesTheDefaultAttack_InRangeAndOut(global::UIEngine.Input.KeyModifiers modifiers, string expected)
    {
        foreach (var x in new[] { 102, 106 })
        {
            var (harness, _, screenPosition) = BuildDefaultAttackScene(new Vector3Int(x, 100, 0));

            Assert.AreEqual(expected, harness.MapWindow.DecideClick(screenPosition, modifiers).Text);
        }
    }

    [TestMethod]
    [DataRow(global::UIEngine.Input.KeyModifiers.None)]
    [DataRow(global::UIEngine.Input.KeyModifiers.Shift)]
    public void NoAttackIsNamed_WithNoneBound_OverWhatCannotBeAttacked_OrWhilePaused(global::UIEngine.Input.KeyModifiers modifiers)
    {
        var (unbound, _, unboundPosition) = BuildDefaultAttackScene(new Vector3Int(102, 100, 0), isBound: false);
        Assert.IsNull(unbound.MapWindow.DecideClick(unboundPosition, modifiers).Text);
        unbound.MapWindow.TryOpenEntityContextMenuAt(unboundPosition);
        Assert.IsFalse(unbound.MapWindow.ContextMenuController.Menu.ChildElements.OfType<Button>().Any(button => MenuRows.LabelOf(button) == "Attack *"));

        var (harness, _, screenPosition) = BuildDefaultAttackScene(new Vector3Int(102, 100, 0));
        harness.MapViewState.IsPausedByPlayer = true;
        Assert.IsNull(harness.MapWindow.DecideClick(screenPosition, modifiers).Text, "An attack is refused while paused.");
        harness.MapViewState.IsPausedByPlayer = false;
        Assert.AreEqual("Test Ranged", harness.MapWindow.DecideClick(screenPosition, modifiers).Text);

        harness.ComponentManager.Merge(CorpseEntityId, new DeadComponent(KilledBy: Game.World.ActionSource.Admin, DiedAtFrame: 0));
        Assert.AreNotEqual("Test Ranged", harness.MapWindow.DecideClick(screenPosition, modifiers).Text);
    }

    [TestMethod]
    public void TheAttackMenuOption_AttacksAsAPressDoes_AndIsAbsentFromACorpse()
    {
        var (harness, attackId, screenPosition) = BuildDefaultAttackScene(new Vector3Int(102, 100, 0));
        Button? AttackOption() => harness.MapWindow.ContextMenuController.Menu.ChildElements.OfType<Button>().SingleOrDefault(button => MenuRows.LabelOf(button) == "Attack *");

        harness.MapWindow.TryOpenEntityContextMenuAt(screenPosition);
        var option = AttackOption();
        Assert.IsNotNull(option);
        Assert.IsTrue(option.Enabled);
        option.HandleClick(option.Rectangle.Center);
        Assert.AreEqual(attackId, PendingActionsOf(harness).GetReadonly(PlayerEntityId).ActionId);

        harness.ComponentManager.Merge(CorpseEntityId, new DeadComponent(KilledBy: Game.World.ActionSource.Admin, DiedAtFrame: 0));
        harness.MapWindow.TryOpenEntityContextMenuAt(screenPosition);
        Assert.IsNull(AttackOption());
    }

    [TestMethod]
    public void PressingACreatureOutOfRange_WalksIntoRange_NamingTheAttack()
    {
        var (harness, _, screenPosition) = BuildDefaultAttackScene(new Vector3Int(106, 100, 0));

        Assert.IsTrue(harness.MapWindow.HandlePress(screenPosition, global::UIEngine.Input.KeyModifiers.None));

        Assert.AreEqual(Game.Modules.Actions.PlayerWalkTargetKind.Aim, harness.PlayerMovement.Walk!.Target.Kind);
        Assert.AreEqual(CorpseEntityId, harness.PlayerMovement.Walk.FollowedEntityId);
        Assert.AreEqual("Test Ranged", harness.PlayerMovement.ArrivalLabel);
        Assert.IsFalse(PendingActionsOf(harness).Has(PlayerEntityId));

        Assert.IsTrue(harness.PlayerMovement.StopWalkingToUse());
        Assert.IsNull(harness.PlayerMovement.ArrivalLabel);
        Assert.IsFalse(harness.PlayerMovement.Walk.IsWalking);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AttackingInRange_AStopEndsIt_ThoughNothingWalks(bool isEscape)
    {
        var (harness, _, screenPosition) = BuildDefaultAttackScene(new Vector3Int(102, 100, 0));
        harness.MapWindow.HandlePress(screenPosition, global::UIEngine.Input.KeyModifiers.None);
        Assert.IsFalse(harness.PlayerMovement.Walk!.IsWalking);
        Assert.AreEqual("Test Ranged", harness.PlayerMovement.ArrivalLabel);

        Assert.IsTrue(isEscape ? harness.MapWindow.HandleEscape() : harness.PlayerMovement.StopWalkingToUse());

        Assert.IsNull(harness.PlayerMovement.ArrivalLabel);
        Assert.IsFalse(harness.PlayerMovement.StopWalkingToUse());
    }

    [TestMethod]
    public void ShiftPressingACreatureOutOfRange_UsesTheDefaultAttackTowardIt_WithoutWalking()
    {
        var (harness, attackId, screenPosition) = BuildDefaultAttackScene(new Vector3Int(106, 100, 0));

        Assert.IsTrue(harness.MapWindow.HandlePress(screenPosition, global::UIEngine.Input.KeyModifiers.Shift));

        var pending = PendingActionsOf(harness).GetReadonly(PlayerEntityId);
        Assert.AreEqual(attackId, pending.ActionId);
        Assert.AreEqual(new Vector3Int(103, 100, 0), pending.Selection.AimedTile);
        Assert.IsFalse(harness.PlayerMovement.Walk!.IsWalking);
    }

    [TestMethod]
    public void AltAndCtrlOnACreature_AttackNothing()
    {
        var (harness, _, screenPosition) = BuildDefaultAttackScene(new Vector3Int(102, 100, 0));

        Assert.IsFalse(harness.MapWindow.HandlePress(screenPosition, global::UIEngine.Input.KeyModifiers.Control));
        Assert.IsTrue(harness.MapWindow.HandlePress(screenPosition, global::UIEngine.Input.KeyModifiers.Alt));

        Assert.IsFalse(PendingActionsOf(harness).Has(PlayerEntityId));
        Assert.IsTrue(harness.PlayerMovement.Walk!.Target.IsForceMove);
    }

    [TestMethod]
    public void WithSomethingArmed_ThePressIsLeftToTheConfirm()
    {
        var (harness, _, screenPosition) = BuildDefaultAttackScene(new Vector3Int(102, 100, 0));
        harness.ComponentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, PendingAttackIdOf(harness)));
        PressKeys(harness.MapWindow, new KeyboardState(Keys.D4), new KeyboardState());

        Assert.IsFalse(harness.MapWindow.HandlePress(screenPosition, global::UIEngine.Input.KeyModifiers.None));
        Assert.IsFalse(PendingActionsOf(harness).Has(PlayerEntityId));
    }

    private static Guid PendingAttackIdOf(TestMapWindows.MapWindowHarness harness) =>
        ActionHotkeyBindingQueries.TryGet(harness.ComponentManager.GetMultiPool<ActionHotkeyBindingComponent>(), PlayerEntityId, HotkeySlot.DefaultAttack, out var actionId) ? actionId : Guid.Empty;

    [TestMethod]
    public void WithNothingInTheDefaultAttackSlot_APressWalksUpToTheCreature_AndShiftDoesNothing()
    {
        var (harness, _, screenPosition) = BuildDefaultAttackScene(new Vector3Int(106, 100, 0), isBound: false);

        Assert.IsFalse(harness.MapWindow.HandlePress(screenPosition, global::UIEngine.Input.KeyModifiers.Shift));
        Assert.IsTrue(harness.MapWindow.HandlePress(screenPosition, global::UIEngine.Input.KeyModifiers.None));

        Assert.AreEqual(Game.Modules.Actions.PlayerWalkTargetKind.Entity, harness.PlayerMovement.Walk!.Target.Kind);
    }

    [TestMethod]
    public void PressingACreatureWhilePaused_IsDenied_AndStartsNothing()
    {
        var (harness, _, screenPosition) = BuildDefaultAttackScene(new Vector3Int(102, 100, 0));
        harness.MapViewState.IsPausedByPlayer = true;
        var refusals = new List<string>();
        harness.PlayerMovement.WalkRefused += refusals.Add;

        Assert.IsTrue(harness.MapWindow.HandlePress(screenPosition, global::UIEngine.Input.KeyModifiers.None));

        CollectionAssert.AreEqual(new[] { ActionTargetingController.DeniedWhilePausedText }, refusals);
        Assert.IsFalse(PendingActionsOf(harness).Has(PlayerEntityId));
        Assert.IsNull(harness.PlayerMovement.ArrivalLabel);
    }

    [TestMethod]
    public void APressOnACreature_KeepsItsTargetWhileHeld_WhereverTheCursorGoes()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        UnlockPlayer(componentManager);
        var creaturePosition = new Vector3Int(106, 100, 0);
        var transform = new TransformComponent(creaturePosition, new Vector2Byte(1, 1));
        componentManager.Merge(CorpseEntityId, transform);
        world.PlaceEntityOnMap(CorpseEntityId, creaturePosition, ref transform);
        world.EntityKeys.Issue(CorpseEntityId);

        Assert.IsTrue(mapWindow.HandlePress(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, creaturePosition), global::UIEngine.Input.KeyModifiers.None));
        mapWindow.HandlePressHeld(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(100, 106, 0)), isDrag: true);

        Assert.AreEqual(creaturePosition, componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition);
    }

    [TestMethod]
    public void AHeldPressThatHasNotMoved_KeepsItsWalkToAChest_WhateverTileIsNowUnderIt()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        UnlockPlayer(componentManager);
        mapWindow.OnOpenContainerRequested = (_, _) => { };
        var chestPosition = new Vector3Int(110, 100, 0);
        PlaceChest(world, componentManager, chestPosition);
        world.EntityKeys.Issue(ChestEntityId);
        var chestCenter = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, chestPosition);
        var pressPosition = chestCenter;
        while (mapWindow.TryGetPointerHit(new Point(pressPosition.X + 1, pressPosition.Y), out var hit) && hit.Tile == chestPosition)
        {
            pressPosition = new Point(pressPosition.X + 1, pressPosition.Y);
        }

        Assert.IsTrue(mapWindow.HandlePress(pressPosition, global::UIEngine.Input.KeyModifiers.None));
        mapWindow.HandlePressHeld(new Point(pressPosition.X + 2, pressPosition.Y), isDrag: false);

        Assert.AreEqual(chestPosition, componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition, "A press held still is a click: the camera moving the map under it changes nothing.");
    }

    [TestMethod]
    public void HoldingThePress_FollowsTheCursor_AndOverThePlayerStops()
    {
        var (_, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        UnlockPlayer(componentManager);
        var movements = componentManager.GetPackedPool<MovementComponent>();

        mapWindow.HandlePress(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(104, 100, 0)), global::UIEngine.Input.KeyModifiers.None);
        mapWindow.HandlePressHeld(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(100, 106, 0)), isDrag: true);
        Assert.AreEqual(new Vector3Int(100, 106, 0), movements.GetReadonly(PlayerEntityId).TargetMapPosition);

        mapWindow.HandlePressHeld(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(100, 100, 0)), isDrag: true);
        Assert.IsNull(movements.GetReadonly(PlayerEntityId).TargetMapPosition);
    }

    private const int ChestEntityId = 4;

    private static void PlaceChest(Game.World.World world, ComponentManager componentManager, Vector3Int position, int gold = 5)
    {
        componentManager.Merge(ChestEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: gold, credits: 0));
        var transform = new TransformComponent(position, new Vector2Byte(1, 1));
        componentManager.Merge(ChestEntityId, transform);
        world.PlaceEntityOnMap(ChestEntityId, position, ref transform);
        componentManager.Merge(ChestEntityId, new Game.Modules.Containers.Components.ContainerComponent());
    }

    [TestMethod]
    public void AChestBesideThePlayer_OffersTakeAll_WhichTakesEverythingThroughTheOneCommand()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        var takenFrom = new List<int>();
        mapWindow.OnOpenContainerRequested = (_, _) => { };
        mapWindow.OnTakeAllRequested = takenFrom.Add;
        var chestPosition = new Vector3Int(101, 100, 0);
        PlaceChest(world, componentManager, chestPosition);

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, chestPosition));
        var takeAll = mapWindow.ContextMenuController.Menu.ChildElements.OfType<Button>().Single(button => MenuRows.LabelOf(button) == "Take All");
        Assert.IsTrue(takeAll.Enabled);
        takeAll.HandleClick(takeAll.Rectangle.Center);

        CollectionAssert.AreEqual(new[] { ChestEntityId }, takenFrom);
    }

    [TestMethod]
    public void AnEmptyChestBesideThePlayer_ShowsTakeAllDisabled()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        mapWindow.OnOpenContainerRequested = (_, _) => { };
        var takenFrom = new List<int>();
        mapWindow.OnTakeAllRequested = takenFrom.Add;
        var chestPosition = new Vector3Int(101, 100, 0);
        PlaceChest(world, componentManager, chestPosition, gold: 0);

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, chestPosition));

        Assert.IsFalse(mapWindow.ContextMenuController.Menu.ChildElements.OfType<Button>().Single(button => MenuRows.LabelOf(button) == "Take All").Enabled);
        Assert.IsFalse(mapWindow.TryTakeAll(ChestEntityId));
        Assert.IsEmpty(takenFrom);
    }

    [TestMethod]
    public void AChestOutOfReach_ShowsTakeAllDisabled_AndACorpseOffersNone()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        mapWindow.OnOpenContainerRequested = (_, _) => { };
        mapWindow.OnTakeAllRequested = _ => { };
        var chestPosition = new Vector3Int(110, 100, 0);
        PlaceChest(world, componentManager, chestPosition);
        var corpsePosition = new Vector3Int(101, 100, 0);
        PlaceCorpse(world, componentManager, corpsePosition);

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, chestPosition));
        Assert.IsFalse(mapWindow.ContextMenuController.Menu.ChildElements.OfType<Button>().Single(button => MenuRows.LabelOf(button) == "Take All").Enabled);
        Assert.IsFalse(mapWindow.TryTakeAll(ChestEntityId));

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, corpsePosition));
        Assert.IsFalse(mapWindow.ContextMenuController.Menu.ChildElements.OfType<Button>().Any(button => MenuRows.LabelOf(button) == "Take All"));
    }

    private const int ShopEntityId = 3;

    private static void PlaceShop(Game.World.World world, ComponentManager componentManager, Vector3Int position)
    {
        var transform = new TransformComponent(position, new Vector2Byte(1, 1));
        componentManager.Merge(ShopEntityId, transform);
        world.PlaceEntityOnMap(ShopEntityId, position, ref transform);
        componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: null, buyMultiplier: 1.2f, sellMultiplier: 0.8f));
    }

    [TestMethod]
    public void TryOpenEntityContextMenuAt_AdjacentShop_OpensMenuWithTradeEnabledAndNoLoot()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        mapWindow.OnOpenContainerRequested = (_, _) => { };
        var shopPosition = new Vector3Int(101, 100, 0);
        PlaceShop(world, componentManager, shopPosition);

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, shopPosition));

        Assert.IsTrue(mapWindow.ContextMenuController.IsOpen);
        var rows = mapWindow.ContextMenuController.Menu.ChildElements;
        Assert.HasCount(4, rows, "[0] header, [1] Trade, [2] Inspect, [3] Walk here -- no Loot for a shop.");
        var shopButton = (Button)rows[1];
        Assert.AreEqual("Trade *", MenuRows.LabelOf(shopButton));
        Assert.IsTrue(shopButton.Enabled);
    }

    [TestMethod]
    public void ContextMenuTradeOption_Selected_OpensTheShopWindowAndClosesMenu()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        var invokedEntityId = -1;
        var invokedKind = ContainerWindowKind.None;
        mapWindow.OnOpenContainerRequested = (entityId, kind) => (invokedEntityId, invokedKind) = (entityId, kind);
        var shopPosition = new Vector3Int(101, 100, 0);
        PlaceShop(world, componentManager, shopPosition);

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, shopPosition));
        var menu = mapWindow.ContextMenuController.Menu;
        var shopButton = (Button)menu.ChildElements[1];
        shopButton.HandleClick(shopButton.Rectangle.Center);

        Assert.AreEqual(ShopEntityId, invokedEntityId);
        Assert.AreEqual(ContainerWindowKind.Shop, invokedKind);
        Assert.IsFalse(mapWindow.ContextMenuController.IsOpen);
    }

    /// <summary>A destroyed shop still has ShopComponent/ContainerComponent (ContainerDestructionSystem only renames it and clears its stock -- see AddEntityGroup's own doc comment), so isShop alone can't distinguish it from a live one; DeadComponent is what actually does, the same component DeathSystem adds to any dying SimpleHealthComponent entity regardless of type.</summary>
    [TestMethod]
    public void TryOpenEntityContextMenuAt_DestroyedShop_OffersOpenNotTrade()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        mapWindow.OnOpenContainerRequested = (_, _) => { };
        var shopPosition = new Vector3Int(101, 100, 0);
        PlaceShop(world, componentManager, shopPosition);
        componentManager.Merge(ShopEntityId, new Game.Modules.Containers.Components.ContainerComponent());
        componentManager.Merge(ShopEntityId, new DeadComponent(KilledBy: Game.World.ActionSource.Admin, DiedAtFrame: 0));

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, shopPosition));

        Assert.IsTrue(mapWindow.ContextMenuController.IsOpen);
        var rows = mapWindow.ContextMenuController.Menu.ChildElements;
        Assert.HasCount(4, rows, "[0] header, [1] Open, [2] Inspect, [3] Walk here -- no Trade for a destroyed one.");
        var openButton = (Button)rows[1];
        Assert.AreEqual("Open *", MenuRows.LabelOf(openButton));
    }

    [TestMethod]
    public void TryOpenEntityContextMenuAt_NonBlockingCorpse_StillOffersInspect()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        mapWindow.OnOpenContainerRequested = (_, _) => { };
        var corpsePosition = new Vector3Int(101, 100, 0);
        PlaceCorpse(world, componentManager, corpsePosition);

        // Mirrors DeathSystem's own sequence -- a real corpse is converted non-Blocking, so
        // GetBlockingEntityId no longer resolves it there (unlike PlaceCorpse's own bare
        // DeadComponent merge above, which leaves the corpse Blocking -- see this class's own
        // doc comment on the AdjacentCorpse test).
        componentManager.GetMultiPool<NonBlockingComponent>().Add(CorpseEntityId, new NonBlockingComponent());
        var transform = componentManager.GetDirectPool<TransformComponent>().GetReadonly(CorpseEntityId);
        world.ConvertToNonBlocking(CorpseEntityId, ref transform);

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, corpsePosition));

        Assert.IsTrue(mapWindow.ContextMenuController.IsOpen);
        var rows = mapWindow.ContextMenuController.Menu.ChildElements;
        Assert.HasCount(4, rows); // [0] header, [1] Loot, [2] Inspect, [3] Walk here.
        var inspectButton = (Button)rows[2];
        Assert.AreEqual("Inspect", MenuRows.LabelOf(inspectButton));
    }

    [TestMethod]
    public void TryOpenEntityContextMenuAt_BlockingEntity_WhilePlayerIsLocked_OpensMenuWithInspectEnabled()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        componentManager.Merge(PlayerEntityId, new ActionLockComponent(currentLockTotalFrames: 600, unlockedAtFrame: 600));
        var targetPosition = new Vector3Int(101, 100, 0);
        var transform = new TransformComponent(targetPosition, new Vector2Byte(1, 1));
        componentManager.Merge(CorpseEntityId, transform);
        world.PlaceEntityOnMap(CorpseEntityId, targetPosition, ref transform);

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, targetPosition));

        Assert.IsTrue(mapWindow.ContextMenuController.IsOpen);
        var rows = mapWindow.ContextMenuController.Menu.ChildElements;
        Assert.HasCount(3, rows); // [0] header, [1] Inspect, [2] Walk here.
        var inspectButton = (Button)rows[1];
        Assert.AreEqual("Inspect", MenuRows.LabelOf(inspectButton));
        Assert.IsTrue(inspectButton.Enabled);
    }

    [TestMethod]
    public void ContextMenuInspectOption_Selected_SetsDetailInspectionWithoutLockingPlayer()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        componentManager.Merge(PlayerEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        var targetPosition = new Vector3Int(101, 100, 0);
        var transform = new TransformComponent(targetPosition, new Vector2Byte(1, 1));
        componentManager.Merge(CorpseEntityId, transform);
        world.PlaceEntityOnMap(CorpseEntityId, targetPosition, ref transform);

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, targetPosition));
        var menu = mapWindow.ContextMenuController.Menu;
        var inspectButton = (Button)menu.ChildElements[1]; // [0] is the entity's own name header.
        inspectButton.HandleClick(inspectButton.Rectangle.Center);

        Assert.AreEqual(InspectionMode.Detail, mapViewState.InspectionMode);
        Assert.AreEqual(CorpseEntityId, mapViewState.InspectedEntityId);
        Assert.IsFalse(ActionLockGate.IsBlocked(componentManager.GetPackedPool<ActionLockComponent>(), PlayerEntityId, now: 0));
    }

    [TestMethod]
    public void ContextMenuInspectOption_Selected_WhileAdminModeOn_SetsAdminInspection()
    {
        // AdminMode.IsOn is true cross-layer static state -- reset in finally so this
        // doesn't leak into any other test regardless of pass/fail (this class is already
        // [DoNotParallelize], so no other test can observe it mid-run either way).
        AdminMode.IsOn = true;
        try
        {
            var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
            componentManager.Merge(PlayerEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
            var targetPosition = new Vector3Int(101, 100, 0);
            var transform = new TransformComponent(targetPosition, new Vector2Byte(1, 1));
            componentManager.Merge(CorpseEntityId, transform);
            world.PlaceEntityOnMap(CorpseEntityId, targetPosition, ref transform);

            mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, targetPosition));
            var menu = mapWindow.ContextMenuController.Menu;
            var inspectButton = (Button)menu.ChildElements[1]; // [0] is the entity's own name header.
            inspectButton.HandleClick(inspectButton.Rectangle.Center);

            Assert.AreEqual(InspectionMode.Admin, mapViewState.InspectionMode);
            Assert.AreEqual(CorpseEntityId, mapViewState.InspectedEntityId);
        }
        finally
        {
            AdminMode.IsOn = false;
        }
    }

    private static readonly Guid TestPotionId = new("66666666-6666-6666-6666-666666666666");
    private static readonly Guid TestNonConsumableItemId = new("55555555-5555-5555-5555-555555555555");
    private static readonly Guid TestNonSelfPotionId = new("77777777-7777-7777-7777-777777777777");

    private static void RegisterTestPotion(ItemCatalog itemCatalog) =>
        itemCatalog.Register(new ItemDefinition(
            TestPotionId, "Test Potion", null, "p", Color.Green, Tags: [GameTags.TargetingSelf],
            Effects: [new Effect([new DirectHeal(0.5f)])],
            Activator: new PotionActivator(new TargetingSpec(TargetShape.Circle, MaximumRange: 3, AreaSize: 1, TargetModeAffects: TargetModeAffects.MarkedOnly), new ActionTiming(ActionTimingCategory.Immediate, 60, null))));

    /// <summary>Same PotionActivator/Burst shape as RegisterTestPotion, but deliberately untagged Self -- covers using an item on the player being keyed off GameTags.TargetingSelf rather than any particular IActionActivator kind.</summary>
    private static void RegisterTestNonSelfPotion(ItemCatalog itemCatalog) =>
        itemCatalog.Register(new ItemDefinition(
            TestNonSelfPotionId, "Test Non-Self Potion", null, "p", Color.Green, Tags: [],
            Effects: [new Effect([new DirectHeal(0.5f)])],
            Activator: new PotionActivator(new TargetingSpec(TargetShape.Circle, MaximumRange: 3, AreaSize: 1), new ActionTiming(ActionTimingCategory.Immediate, 60, null))));

    private static void RegisterTestNonConsumableItem(ItemCatalog itemCatalog) =>
        itemCatalog.Register(new ItemDefinition(TestNonConsumableItemId, "Test Hammer", null, "h", Color.Gray, Tags: [], Effects: []));

    /// <summary>Makes the player, at position, size tiles wide and deep, on the map as a whole footprint.</summary>
    private static void GrowPlayer(Game.World.World world, ComponentManager componentManager, Vector3Int position, Vector2Byte size)
    {
        var transforms = componentManager.GetDirectPool<TransformComponent>();
        var transform = transforms.GetReadonly(PlayerEntityId);
        world.RemoveEntityFromMap(PlayerEntityId, ref transform);
        transform = transform with { Size = size };
        world.PlaceEntityOnMap(PlayerEntityId, position, ref transform);
        transforms.TrySet(PlayerEntityId, transform);
    }

    private static Vector3Int[] FootprintOf(Vector3Int position, int width, int depth) =>
        [.. Enumerable.Range(0, depth).SelectMany(offsetY => Enumerable.Range(0, width).Select(offsetX => new Vector3Int(position.X + offsetX, position.Y + offsetY, position.Z)))];

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void UpdateHoveredTile_InTargetMode_HoveringAnyTileOfALargePlayer_HighlightsTheirWholeFootprint(bool selfTagged)
    {
        var playerPosition = new Vector3Int(100, 100, 0);
        var (world, mapViewState, mapWindow, componentManager, itemCatalog) = BuildMapWindowWithPlayerAndItems(300, 300, 1, playerPosition);
        GrowPlayer(world, componentManager, playerPosition, new Vector2Byte(2, 2));
        mapViewState.TargetingMode = TargetingMode.Target;
        RegisterTestPotion(itemCatalog);
        RegisterTestNonSelfPotion(itemCatalog);
        var stackInstanceId = InventoryActions.AddItem(componentManager, PlayerEntityId, selfTagged ? TestPotionId : TestNonSelfPotionId, quantity: 1);
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, stackInstanceId));
        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        foreach (var hovered in FootprintOf(playerPosition, 2, 2))
        {
            mapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, hovered));

            foreach (var footprintTile in FootprintOf(playerPosition, 2, 2))
            {
                Assert.IsTrue(mapWindow.HoveredFootprint.Contains(footprintTile), $"Hovering {hovered}: {footprintTile} is part of the player.");
            }
        }
    }

    [TestMethod]
    public void UpdateHoveredTile_InTargetMode_HoveringALargeCreature_HighlightsItsWholeFootprint()
    {
        var (world, mapViewState, mapWindow, componentManager, itemCatalog) = BuildMapWindowWithPlayerAndItems(300, 300, 1, new Vector3Int(100, 100, 0));
        mapViewState.TargetingMode = TargetingMode.Target;
        RegisterTestPotion(itemCatalog);
        var creaturePosition = new Vector3Int(102, 100, 0);
        world.EntityKeys.Issue(2);
        var creatureTransform = new TransformComponent(creaturePosition, new Vector2Byte(2, 2));
        componentManager.Merge(2, creatureTransform);
        world.PlaceEntityOnMap(2, creaturePosition, ref creatureTransform);
        componentManager.Merge(2, new SimpleHealthComponent(100, 100));
        var stackInstanceId = InventoryActions.AddItem(componentManager, PlayerEntityId, TestPotionId, quantity: 1);
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, stackInstanceId));
        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        mapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(103, 101, 0)));

        CollectionAssert.AreEquivalent(FootprintOf(creaturePosition, 2, 2), mapWindow.HoveredFootprint.ToArray());
    }

    [TestMethod]
    public void Keys_PressingBoundItemSlot_ArmsIt()
    {
        var (_, mapViewState, mapWindow, componentManager, itemCatalog) = BuildMapWindowWithPlayerAndItems(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestPotion(itemCatalog);
        var stackInstanceId = InventoryActions.AddItem(componentManager, PlayerEntityId, TestPotionId, quantity: 1);
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, stackInstanceId));

        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        Assert.AreEqual(stackInstanceId, mapViewState.ArmedItemStackInstanceId);
        Assert.AreEqual(HotkeySlot.Slot1, mapViewState.ArmedSlot);
        Assert.IsNull(mapViewState.ArmedActionId);
    }

    /// <summary>A GameTags.TargetingSelf item is used on the player when its armed slot is pressed again, wherever the cursor is: a potion is drunk, not splashed.</summary>
    [TestMethod]
    public void Keys_PressingArmedSelfPotionSlotAgain_DrinksIt_AndDisarms()
    {
        var (world, mapViewState, mapWindow, componentManager, itemCatalog) = BuildMapWindowWithPlayerAndItems(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestPotion(itemCatalog);
        var stackInstanceId = InventoryActions.AddItem(componentManager, PlayerEntityId, TestPotionId, quantity: 1);
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, stackInstanceId));
        PlaceTestTarget(world, componentManager, entityId: 2, new Vector3Int(102, 100, 0));

        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());
        mapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(102, 100, 0)));
        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        var pendingActivations = componentManager.GetPackedPool<PendingItemActivationComponent>();
        Assert.IsTrue(pendingActivations.Has(PlayerEntityId));
        var pending = pendingActivations.GetReadonly(PlayerEntityId);
        Assert.AreEqual(stackInstanceId, pending.StackInstanceId);
        Assert.AreEqual(TargetingMode.Target, pending.Selection.Mode, "A potion is drunk: Target mode on the player.");
        Assert.AreEqual(world.EntityKeys.GetKey(PlayerEntityId), pending.Selection.MarkedEntity);
        Assert.IsNull(mapViewState.ArmedItemStackInstanceId);
        Assert.IsNull(mapViewState.ArmedSlot);
    }

    /// <summary>A non-self item follows the same rule as an action: in Target mode with no target under the cursor, the nearest target.</summary>
    [TestMethod]
    public void Keys_PressingArmedNonSelfItemSlotAgainInTargetMode_PicksTheNearestTarget()
    {
        var (world, mapViewState, mapWindow, componentManager, itemCatalog) = BuildMapWindowWithPlayerAndItems(300, 300, 1, new Vector3Int(100, 100, 0));
        mapViewState.TargetingMode = TargetingMode.Target;
        RegisterTestNonSelfPotion(itemCatalog);
        var stackInstanceId = InventoryActions.AddItem(componentManager, PlayerEntityId, TestNonSelfPotionId, quantity: 1);
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, stackInstanceId));
        PlaceTestTarget(world, componentManager, entityId: 2, new Vector3Int(100, 102, 0));

        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());
        mapWindow.UpdateHoveredTile(null);
        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        var pending = componentManager.GetPackedPool<PendingItemActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(stackInstanceId, pending.StackInstanceId);
        Assert.AreEqual(new Vector3Int(100, 102, 0), pending.Selection.AimedTile);
        Assert.AreEqual(world.EntityKeys.GetKey(2), pending.Selection.MarkedEntity);
        Assert.IsNull(mapViewState.ArmedItemStackInstanceId);
    }

    [TestMethod]
    public void Keys_PressingArmedNonSelfItemSlotAgainWithNoTarget_QueuesNothingAndStaysArmed()
    {
        var (_, mapViewState, mapWindow, componentManager, itemCatalog) = BuildMapWindowWithPlayerAndItems(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestNonSelfPotion(itemCatalog);
        var stackInstanceId = InventoryActions.AddItem(componentManager, PlayerEntityId, TestNonSelfPotionId, quantity: 1);
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, stackInstanceId));

        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());
        mapWindow.UpdateHoveredTile(null);
        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        Assert.IsFalse(componentManager.GetPackedPool<PendingItemActivationComponent>().Has(PlayerEntityId));
        Assert.AreEqual(stackInstanceId, mapViewState.ArmedItemStackInstanceId);
        Assert.AreEqual(HotkeySlot.Slot1, mapViewState.ArmedSlot);
    }

    [TestMethod]
    public void Keys_PressingBoundNonConsumableItemSlot_DoesNothing()
    {
        var (_, mapViewState, mapWindow, componentManager, itemCatalog) = BuildMapWindowWithPlayerAndItems(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestNonConsumableItem(itemCatalog);
        var nonConsumableStackId = InventoryActions.AddItem(componentManager, PlayerEntityId, TestNonConsumableItemId, quantity: 1);
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, nonConsumableStackId));

        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        Assert.IsNull(mapViewState.ArmedItemStackInstanceId);
        Assert.IsNull(mapViewState.ArmedSlot);
    }

    /// <summary>A user-friendly parallel to the inventory grid deleting the item once its last use is consumed -- a bound-but-out-of-stock slot must not arm, the same inert no-op a non-consumable (Hammer) slot already is.</summary>
    [TestMethod]
    public void Keys_PressingBoundPotionSlotWithNoRemainingStock_DoesNothing()
    {
        var (_, mapViewState, mapWindow, componentManager, itemCatalog) = BuildMapWindowWithPlayerAndItems(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestPotion(itemCatalog);
        // Deliberately no InventoryActions.AddItem -- the entity has never had (or has fully
        // consumed) this item.
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, stackInstanceId: 9999));

        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        Assert.IsNull(mapViewState.ArmedItemStackInstanceId);
        Assert.IsNull(mapViewState.ArmedSlot);
    }

    [TestMethod]
    public void HandleClick_ArmedItem_ClickWithinFootprint_QueuesItemActivationAndDisarms()
    {
        var (_, mapViewState, mapWindow, componentManager, itemCatalog) = BuildMapWindowWithPlayerAndItems(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestPotion(itemCatalog);
        var stackInstanceId = InventoryActions.AddItem(componentManager, PlayerEntityId, TestPotionId, quantity: 1);
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, stackInstanceId));
        mapViewState.TargetingMode = TargetingMode.Ground;
        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        // Within the Potion's Range 3, so within TargetableTiles.
        var clickPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(102, 100, 0));
        mapWindow.HandleClick(clickPosition);

        var pendingActivations = componentManager.GetPackedPool<PendingItemActivationComponent>();
        Assert.IsTrue(pendingActivations.Has(PlayerEntityId));
        Assert.AreEqual(stackInstanceId, pendingActivations.GetReadonly(PlayerEntityId).StackInstanceId);
        Assert.IsNull(mapViewState.ArmedItemStackInstanceId, "Confirming a target must disarm.");
        Assert.IsNull(mapViewState.TargetableTiles);
    }

    /// <summary>
    /// Clicking your own tile with a Potion armed must produce the exact same single-tile,
    /// no-splash result a hotkey re-press does (see Keys_PressingArmedSelfPotionSlotAgain_DrinksIt_AndDisarms)
    /// -- not the real Burst/AreaSize splash the shape would otherwise resolve to when centered
    /// on yourself.
    /// </summary>
    [TestMethod]
    public void HandleClick_ArmedPotion_ClickOwnTileInTargetMode_MarksThePlayer()
    {
        var (world, mapViewState, mapWindow, componentManager, itemCatalog) = BuildMapWindowWithPlayerAndItems(300, 300, 1, new Vector3Int(100, 100, 0));
        mapViewState.TargetingMode = TargetingMode.Target;
        RegisterTestPotion(itemCatalog);
        var stackInstanceId = InventoryActions.AddItem(componentManager, PlayerEntityId, TestPotionId, quantity: 1);
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, stackInstanceId));
        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        var clickPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(100, 100, 0));
        mapWindow.HandleClick(clickPosition);

        var pendingActivations = componentManager.GetPackedPool<PendingItemActivationComponent>();
        Assert.IsTrue(pendingActivations.Has(PlayerEntityId));
        var pending = pendingActivations.GetReadonly(PlayerEntityId);
        Assert.AreEqual(stackInstanceId, pending.StackInstanceId);
        Assert.AreEqual(TargetingMode.Target, pending.Selection.Mode);
        Assert.AreEqual(world.EntityKeys.GetKey(PlayerEntityId), pending.Selection.MarkedEntity, "In Target mode, clicking your own tile marks you: a MarkedOnly potion reaches you alone, not the splash.");
        Assert.IsNull(mapViewState.ArmedItemStackInstanceId, "Confirming a target must disarm.");
    }

    [TestMethod]
    public void HandleRightClickTap_ArmedItem_CancelsIt()
    {
        var (_, mapViewState, mapWindow, componentManager, itemCatalog) = BuildMapWindowWithPlayerAndItems(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestPotion(itemCatalog);
        var stackInstanceId = InventoryActions.AddItem(componentManager, PlayerEntityId, TestPotionId, quantity: 1);
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, stackInstanceId));
        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        mapWindow.HandleRightClickTap(new Point(0, 0));

        Assert.IsNull(mapViewState.ArmedItemStackInstanceId);
        Assert.IsNull(mapViewState.ArmedSlot);
    }

    [TestMethod]
    public void Keys_ArmingItemSlot_WhileActionArmed_DisarmsTheActionFirst()
    {
        var actionCatalog = new ActionCatalog();
        RegisterTestAdjacentAction(actionCatalog);
        var itemCatalog = new ItemCatalog();
        RegisterTestPotion(itemCatalog);
        var (_, mapViewState, mapWindow, componentManager) = BuildMapWindowCore(300, 300, 1, new Vector3Int(100, 100, 0), actionCatalog, itemCatalog);
        var stackInstanceId = InventoryActions.AddItem(componentManager, PlayerEntityId, TestPotionId, quantity: 1);
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(TestActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, TestActionId));
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, stackInstanceId));

        PressKeys(mapWindow, new KeyboardState(Keys.D4), new KeyboardState());
        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        Assert.IsNull(mapViewState.ArmedActionId);
        Assert.AreEqual(stackInstanceId, mapViewState.ArmedItemStackInstanceId);
        Assert.AreEqual(HotkeySlot.Slot1, mapViewState.ArmedSlot);
    }

    [TestMethod]
    public void Keys_ArmingActionSlot_WhileItemArmed_DisarmsTheItemFirst()
    {
        var actionCatalog = new ActionCatalog();
        RegisterTestAdjacentAction(actionCatalog);
        var itemCatalog = new ItemCatalog();
        RegisterTestPotion(itemCatalog);
        var (_, mapViewState, mapWindow, componentManager) = BuildMapWindowCore(300, 300, 1, new Vector3Int(100, 100, 0), actionCatalog, itemCatalog);
        var stackInstanceId = InventoryActions.AddItem(componentManager, PlayerEntityId, TestPotionId, quantity: 1);
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(TestActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, TestActionId));
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, stackInstanceId));

        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());
        PressKeys(mapWindow, new KeyboardState(Keys.D4), new KeyboardState());

        Assert.IsNull(mapViewState.ArmedItemStackInstanceId);
        Assert.AreEqual(TestActionId, mapViewState.ArmedActionId);
        Assert.AreEqual(HotkeySlot.Slot4, mapViewState.ArmedSlot);
    }
}
