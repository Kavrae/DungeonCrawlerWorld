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

    /// <summary>Mirrors MapCamera.BaseTileSizePixels (Team zoom) -- kept as its own constant here so every tile-size-derived literal below is computed from one place instead of a second hand-copied magic number.</summary>
    private const int TileSizePixels = 36;

    /// <summary>
    /// Visible column/row count MapCamera.UpdateTileSizes computes for BuildMapWindowCore's fixed
    /// 1256x776 content size at Team zoom -- floor(contentSize / TileSizePixels) + 2, see that
    /// method's own margin comment. Verified against the real camera rather than re-derived by
    /// hand in each test that needs it.
    /// </summary>
    private const int ViewportColumns = 36;

    private const int ViewportRows = 23;

    /// <summary>Column/row the camera centers a followed player on -- ViewportColumns/2 and ViewportRows/2, verified against the real camera's initial CenterCameraOn.</summary>
    private const int ScreenCenterColumn = 18;

    private const int ScreenCenterRow = 11;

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

    /// <summary>A key press as the input controller hands it out with the map focused: to the map's own keys and to the hotbar's.</summary>
    private static void PressKeys(MapWindow mapWindow, KeyboardState current, KeyboardState previous)
    {
        mapWindow.HandleHotkeys(current, previous);
        if (HotbarKeysByMapWindow.TryGetValue(mapWindow, out var hotbarKeys))
        {
            hotbarKeys.HandleKeys(current, previous, isTakingTypedText: false);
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
        mapWindow.SelectMapNodes(new Point((ViewportColumns - 1) * TileSizePixels + 1, 1));

        Assert.AreEqual(new Point(199, 0), mapViewState.SelectedMapNodePosition);
    }

    /// <summary>
    /// Regression test: UpdateZoomLevel changed the visible tile count via UpdateTileSizes
    /// but never recalculated max scroll, so it went stale after any zoom change. A 100-wide
    /// map is bigger than Team's 36-column viewport (so there's a real max scroll of 64 to
    /// start from), but Borough's viewport (9px tiles, floor(1256/9)+2 = 141 columns) fits the
    /// whole map, so zooming out to Borough must re-clamp the stale scroll position down to 0,
    /// not leave it at 64.
    /// </summary>
    [TestMethod]
    public void UpdateZoomLevel_RecalculatesMaxScrollAndReclampsCurrentPosition()
    {
        var (_, mapViewState, mapWindow) = BuildMapWindow(100, 5, 1);
        mapWindow.UpdateScrollPosition(new Point(100_000, 0));

        mapWindow.UpdateZoomLevel(ZoomLevel.Borough);
        mapWindow.SelectMapNodes(new Point(1, 1));

        Assert.AreEqual(new Point(0, 0), mapViewState.SelectedMapNodePosition);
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
    /// MapWindow's own hotkeys (see OnHotkeysAction) -- UiInputController only ever routes
    /// the whole keyboard state to whichever window is focused (see
    /// UiInputControllerTests.HotkeysAreRoutedToTheFocusedWindow), so these are tested
    /// directly against HandleHotkeys rather than through a real UiInputController.
    /// </summary>
    [TestMethod]
    public void HandleHotkeys_PressingSpace_TogglesIsPaused()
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

    /// <summary>
    /// WASD moves the player character (through MovementComponent.NextMapPosition, like any
    /// other entity -- see PlayerCommands.Flush), not the camera. A fresh press moves
    /// immediately (no initial delay), but the camera must not recenter until the queued move
    /// actually lands -- MovementSystem applies it later (possibly much later, if the player's
    /// action lock is still counting down from a previous move), and snapping the camera ahead
    /// of the entity used to make the camera visibly jump before the glyph caught up to it.
    /// </summary>
    [TestMethod]
    public void HandleHotkeys_PressingD_MovesPlayerImmediatelyButCameraWaitsForTheActualMove()
    {
        var (_, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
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
        mapWindow.Update(new GameTime());

        mapWindow.SelectMapNodes(new Point(ScreenCenterColumn * TileSizePixels + 1, ScreenCenterRow * TileSizePixels + 1));
        Assert.AreEqual(new Point(101, 100), mapViewState.SelectedMapNodePosition, "Camera should follow once the entity's own position actually changes.");
    }

    /// <summary>Each fresh press replaces a step MovementSystem hasn't taken yet -- the action lock MovementSystem sets on the step itself is what paces movement.</summary>
    [TestMethod]
    public void HandleHotkeys_AlternatingDirectionsBeforeTheStepLands_NewestPressWins()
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
    public void HandleHotkeys_HoldingD_StepsAgainOnceTheFirstStepHasLanded()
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
    public void HandleHotkeys_PressingA_AtMapEdge_DoesNotQueueAnOffMapMove()
    {
        var (_, _, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(0, 100, 0));
        UnlockPlayer(componentManager);
        var movementPool = componentManager.GetPackedPool<MovementComponent>();

        PressKeys(mapWindow, new KeyboardState(Keys.A), new KeyboardState());

        Assert.IsNull(movementPool.GetReadonly(PlayerEntityId).NextMapPosition);
    }

    /// <summary>
    /// A right-mouse-drag pans the camera directly (not through the player) and decouples it
    /// from following the player until HOME re-centers/re-couples.
    /// </summary>
    [TestMethod]
    public void RightMouseDrag_DecouplesCameraFromPlayer_UntilHomeRecouples()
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
        var (_, mapViewState, mapWindow, _) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));

        mapWindow.HandleRightDragStart();

        // Team zoom = 36px tiles; 19px is just past half a tile (18px).
        mapWindow.HandleRightDrag(new Vector2(-19, 0));
        mapWindow.HandleRightDragEnd();

        mapWindow.SelectMapNodes(new Point(ScreenCenterColumn * TileSizePixels + 1, ScreenCenterRow * TileSizePixels + 1));
        Assert.AreEqual(new Point(101, 100), mapViewState.SelectedMapNodePosition, "Ending the drag must snap a past-half-tile remainder up to the next tile.");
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
    public void HandleHotkeys_PressingHome_ClampsToMapBounds()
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
    public void Initialize_AndHandleHotkeys_PressingHome_SyncViewedLayerToThePlayers()
    {
        var (_, mapViewState, mapWindow, _) = BuildMapWindowWithPlayer(300, 300, 3, new Vector3Int(100, 100, 0));

        Assert.AreEqual(0, mapViewState.CurrentMapLayer, "Should start viewing the player's own layer (UnderGround), not the default Ground.");

        mapWindow.ChangeLayer(2);
        Assert.AreEqual(2, mapViewState.CurrentMapLayer, "Sanity check -- now viewing Flying, away from the player.");

        PressKeys(mapWindow, new KeyboardState(Keys.Home), new KeyboardState());

        Assert.AreEqual(0, mapViewState.CurrentMapLayer, "HOME must switch back to the layer the player actually occupies.");
    }

    [TestMethod]
    public void HandleHotkeys_PressingPageUp_ChangesLayer()
    {
        var (_, mapViewState, mapWindow) = BuildMapWindow(5, 5, 3);
        Assert.AreEqual(1, mapViewState.CurrentMapLayer);

        PressKeys(mapWindow, new KeyboardState(Keys.PageUp), new KeyboardState());

        Assert.AreEqual(2, mapViewState.CurrentMapLayer);
    }

    /// <summary>Mirrors UpdateZoomLevel_RecalculatesMaxScrollAndReclampsCurrentPosition above, but via the OemMinus hotkey instead of a direct UpdateZoomLevel call.</summary>
    [TestMethod]
    public void HandleHotkeys_PressingOemMinus_ZoomsOutOneLevelAndRecalculatesMaxScroll()
    {
        // 60 wide: bigger than Team's 36-column viewport (so there's a real max scroll to
        // start from) but small enough to fully fit Neighborhood's 71-column viewport (so
        // the re-clamp actually lands on 0, not some other nonzero bound).
        var (_, mapViewState, mapWindow) = BuildMapWindow(60, 5, 1);
        mapWindow.UpdateScrollPosition(new Point(100_000, 0));

        // OemMinus cycles zoom out one level (Team, 36px tiles -> Neighborhood, 18px tiles);
        // 71 columns are now visible against the 60-wide map, so the previously-valid
        // Team-zoom max scroll (24) must be re-clamped down to 0.
        PressKeys(mapWindow, new KeyboardState(Keys.OemMinus), new KeyboardState());
        mapWindow.SelectMapNodes(new Point(1, 1));

        Assert.AreEqual(new Point(0, 0), mapViewState.SelectedMapNodePosition);
    }

    private static readonly Guid TestActionId = new("99999999-9999-9999-9999-999999999999");

    private static void RegisterTestAdjacentAction(ActionCatalog actionCatalog) =>
        actionCatalog.Register(new ActionDefinition(
            TestActionId, "Test Adjacent", null, "#", default, [],
            Effects: [Effect.None],
            Activator: new DirectAction(new TargetingSpec(TargetShape.Adjacent, MaximumRange: 0, Anchor: TargetAnchor.Caster), new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));

    [TestMethod]
    public void HandleHotkeys_PressingBoundSlot_ArmsIt()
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
    public void HandleHotkeys_PressingArmedAdjacentSlotAgain_ActivatesAroundTheCaster_AndDisarms()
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
    public void HandleHotkeys_PressingUnboundSlot_DoesNothing()
    {
        var (_, mapViewState, mapWindow, _, _) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));

        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        Assert.IsNull(mapViewState.ArmedActionId);
        Assert.IsNull(mapViewState.ArmedSlot);
    }

    private static Guid RegisterTestRangedAction(ActionCatalog actionCatalog, ComponentManager componentManager, HotkeySlot slot)
    {
        var rangedActionId = Guid.NewGuid();
        actionCatalog.Register(new ActionDefinition(
            rangedActionId, "Test Ranged", null, "*", default, [],
            Effects: [Effect.None],
            Activator: new DirectAction(new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 10), new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(rangedActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(slot, rangedActionId));
        return rangedActionId;
    }

    private static void PlaceTestTarget(Game.World.World world, ComponentManager componentManager, int entityId, Vector3Int position)
    {
        var transform = new TransformComponent(position, new Vector2Byte(1, 1));
        componentManager.Merge(entityId, transform);
        world.PlaceEntityOnMap(entityId, position, ref transform);
        componentManager.Merge(entityId, new SimpleHealthComponent(100, 100));
    }

    /// <summary>In Target mode with the cursor on the map but no target under it, a re-press picks the target nearest the cursor.</summary>
    [TestMethod]
    public void HandleHotkeys_PressingArmedSlotAgainInTargetMode_WithNoHoveredTarget_PicksTheTargetNearestTheCursor()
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
    public void HandleHotkeys_PressingArmedSlotAgainInTargetMode_WithTargetsEquallyNearTheCursor_PrefersTheBlockingOne()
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
    public void HandleHotkeys_PressingArmedSlotAgainInTargetMode_WithTheCursorOffTheMap_PicksTheTargetNearestThePlayer()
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
    public void HandleHotkeys_PressingArmedSlotAgainInTargetMode_WithTheOnlyTargetBeyondTheSearchDistanceOfTheCursor_StaysArmed()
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
    public void HandleHotkeys_PressingArmedSlotAgainInTargetMode_WithTheCursorOffTheMap_SearchesOnlyTheDistanceAroundThePlayer()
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

    /// <summary>A potion's hotkey re-press drinks it in Ground mode too: the Self rule skips the mode on the hotbar.</summary>
    [TestMethod]
    public void HandleHotkeys_PressingArmedSelfPotionSlotAgainInGroundMode_DrinksIt()
    {
        var (world, mapViewState, mapWindow, componentManager, itemCatalog) = BuildMapWindowWithPlayerAndItems(300, 300, 1, new Vector3Int(100, 100, 0));
        RegisterTestPotion(itemCatalog);
        var stackInstanceId = InventoryActions.AddItem(componentManager, PlayerEntityId, TestPotionId, quantity: 1);
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot1, stackInstanceId));
        mapViewState.TargetingMode = TargetingMode.Ground;

        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());
        mapWindow.UpdateHoveredTile(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(102, 100, 0)));
        PressKeys(mapWindow, new KeyboardState(Keys.D1), new KeyboardState());

        var pending = componentManager.GetPackedPool<PendingItemActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(world.EntityKeys.GetKey(PlayerEntityId), pending.Selection.MarkedEntity);
    }

    [TestMethod]
    public void HandleHotkeys_PressingArmedSlotAgainInTargetMode_PrefersTheHoveredTarget()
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
    public void HandleHotkeys_PressingArmedSlotAgainInTargetMode_WithNoTargetInRange_QueuesNothingAndStaysArmed()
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
    public void HandleHotkeys_PressingArmedSlotAgainInGroundMode_ActivatesOnTheHoveredTile()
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
    public void HandleHotkeys_PressingArmedSlotAgainInGroundMode_WithNoHoveredTile_QueuesNothingAndStaysArmed()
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
    public void HandleHotkeys_ArmingAdjacentAction_SetsTargetableTilesToTheFixedFootprint()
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
    public void HandleHotkeys_ArmingRangedAction_SetsTargetableTilesToTheFullCircleWithinRange()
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
    public void HandleHotkeys_CasterMovesWhileArmed_RecomputesTargetableTilesFromTheNewPosition()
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
        var wall = world.Terrain.Register(new Game.Terrain.TerrainDefinition("test:wall", "Wall", "", "#", Color.Gray, BlocksMovement: true));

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
    public void HandleClick_ArmedActionInGroundMode_ClickOutsideTargetableTiles_DoesNothingAndStaysArmed()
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

        Assert.IsFalse(componentManager.GetPackedPool<PendingActionActivationComponent>().Has(PlayerEntityId));
        Assert.IsNotNull(mapViewState.ArmedActionId, "A miss shouldn't disarm -- the player can just try again.");
    }

    [TestMethod]
    public void HandleClick_ArmedActionInGroundMode_ClickOnAWall_LandsOnTheNearestTileInReach_OnTheCastersSide()
    {
        var (world, mapViewState, mapWindow, componentManager, actionCatalog) = BuildMapWindowWithPlayerAndActions(300, 300, 1, new Vector3Int(100, 100, 0));
        var burstActionId = Guid.NewGuid();
        actionCatalog.Register(new ActionDefinition(burstActionId, "Test Burst", null, "*", default, [], Effects: [Effect.None], Activator: new DirectAction(new TargetingSpec(TargetShape.Circle, MaximumRange: 5, AreaSize: 1), new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(burstActionId, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot4, burstActionId));
        var wall = world.Terrain.Register(new Game.Terrain.TerrainDefinition("test:wall", "Wall", "", "#", Color.Gray, BlocksMovement: true));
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

        mapWindow.HandleEscape();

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
        mapWindow.HandleEscape();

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
        // Blocking corpse.
        Assert.HasCount(3, rows);
        var lootButton = (Button)rows[1];
        Assert.AreEqual("Loot", MenuRows.LabelOf(lootButton));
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
        Assert.AreEqual("Loot", MenuRows.LabelOf(lootButton));
        Assert.IsTrue(lootButton.Enabled);
    }

    [TestMethod]
    public void TryOpenEntityContextMenuAt_NonAdjacentCorpse_OpensMenuWithLootDisabled()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        mapWindow.OnOpenContainerRequested = (_, _) => { };
        var corpsePosition = new Vector3Int(110, 100, 0);
        PlaceCorpse(world, componentManager, corpsePosition);

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, corpsePosition));

        Assert.IsTrue(mapWindow.ContextMenuController.IsOpen, "Still shown -- just disabled -- so the player sees why nothing happens rather than the menu silently omitting it.");
        var lootButton = (Button)mapWindow.ContextMenuController.Menu.ChildElements[1]; // [0] is the entity's own name header.
        Assert.IsFalse(lootButton.Enabled);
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
    public void TryOpenEntityContextMenuAt_CorpseReservedForAnotherEntity_OffersADisabledReservedLoot()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        mapWindow.OnOpenContainerRequested = (_, _) => { };
        var corpsePosition = PlaceCorpseReservedForAnotherEntity(world, componentManager);

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, corpsePosition));

        var lootButton = (Button)mapWindow.ContextMenuController.Menu.ChildElements[1];
        Assert.AreEqual("Loot (reserved)", MenuRows.LabelOf(lootButton));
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
            Assert.AreEqual("Loot", MenuRows.LabelOf(lootButton));
            Assert.IsTrue(lootButton.Enabled);
        }
        finally
        {
            AdminMode.IsOn = false;
        }
    }

    [TestMethod]
    public void TryOpenEntityContextMenuAt_NoCorpseOnTile_OpensNothing()
    {
        var (_, mapViewState, mapWindow, _) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        mapWindow.OnOpenContainerRequested = (_, _) => { };

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, new Vector3Int(105, 100, 0)));

        Assert.IsFalse(mapWindow.ContextMenuController.IsOpen);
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
    public void DoubleClickingAnAdjacentCorpse_OpensItsLootAsTheMenuOptionDoes()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        var opened = new List<(int EntityId, ContainerWindowKind Kind)>();
        mapWindow.OnOpenContainerRequested = (entityId, kind) => opened.Add((entityId, kind));
        var corpsePosition = new Vector3Int(101, 100, 0);
        PlaceCorpse(world, componentManager, corpsePosition);
        var screenPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, corpsePosition);

        mapWindow.HandleClick(screenPosition);
        Assert.IsTrue(mapWindow.HandleDoubleClick(screenPosition));

        CollectionAssert.AreEqual(new[] { (CorpseEntityId, ContainerWindowKind.Loot) }, opened);
    }

    [TestMethod]
    public void DoubleClickingACorpseOutOfReach_OpensNothing_AndIsASecondClick()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        var opened = new List<int>();
        mapWindow.OnOpenContainerRequested = (entityId, _) => opened.Add(entityId);
        var corpsePosition = new Vector3Int(110, 100, 0);
        PlaceCorpse(world, componentManager, corpsePosition);
        var screenPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, corpsePosition);

        mapWindow.HandleClick(screenPosition);

        Assert.IsFalse(mapWindow.HandleDoubleClick(screenPosition));
        Assert.IsEmpty(opened);
    }

    [TestMethod]
    public void ADoubleClickWhoseFirstClickConfirmedAnArmedActivation_OpensNothing()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        var opened = new List<int>();
        mapWindow.OnOpenContainerRequested = (entityId, _) => opened.Add(entityId);
        var corpsePosition = new Vector3Int(101, 100, 0);
        PlaceCorpse(world, componentManager, corpsePosition);
        var screenPosition = ComputeScreenPositionForMapPosition(mapWindow, mapViewState, corpsePosition);
        mapViewState.ArmedActionId = Guid.NewGuid();

        mapWindow.HandleClick(screenPosition);
        mapViewState.ArmedActionId = null;

        Assert.IsFalse(mapWindow.HandleDoubleClick(screenPosition));
        Assert.IsEmpty(opened);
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
    public void TryOpenEntityContextMenuAt_AdjacentShop_OpensMenuWithShopEnabledAndNoLoot()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        mapWindow.OnOpenContainerRequested = (_, _) => { };
        var shopPosition = new Vector3Int(101, 100, 0);
        PlaceShop(world, componentManager, shopPosition);

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, shopPosition));

        Assert.IsTrue(mapWindow.ContextMenuController.IsOpen);
        var rows = mapWindow.ContextMenuController.Menu.ChildElements;
        Assert.HasCount(3, rows, "[0] header, [1] Shop, [2] Inspect -- no Loot for a shop.");
        var shopButton = (Button)rows[1];
        Assert.AreEqual("Shop", MenuRows.LabelOf(shopButton));
        Assert.IsTrue(shopButton.Enabled);
    }

    [TestMethod]
    public void ContextMenuShopOption_Selected_OpensTheShopWindowAndClosesMenu()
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
    public void TryOpenEntityContextMenuAt_DestroyedShop_OffersLootNotShop()
    {
        var (world, mapViewState, mapWindow, componentManager) = BuildMapWindowWithPlayer(300, 300, 1, new Vector3Int(100, 100, 0));
        mapWindow.OnOpenContainerRequested = (_, _) => { };
        var shopPosition = new Vector3Int(101, 100, 0);
        PlaceShop(world, componentManager, shopPosition);
        componentManager.Merge(ShopEntityId, new DeadComponent(KilledBy: Game.World.ActionSource.Admin, DiedAtFrame: 0));

        mapWindow.TryOpenEntityContextMenuAt(ComputeScreenPositionForMapPosition(mapWindow, mapViewState, shopPosition));

        Assert.IsTrue(mapWindow.ContextMenuController.IsOpen);
        var rows = mapWindow.ContextMenuController.Menu.ChildElements;
        Assert.HasCount(3, rows, "[0] header, [1] Loot, [2] Inspect -- no Shop for a destroyed one.");
        var lootButton = (Button)rows[1];
        Assert.AreEqual("Loot", MenuRows.LabelOf(lootButton));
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
        Assert.HasCount(3, rows); // [0] header, [1] Loot, [2] Inspect.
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
        Assert.HasCount(2, rows); // [0] header, [1] Inspect.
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
    public void HandleHotkeys_PressingBoundItemSlot_ArmsIt()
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
    public void HandleHotkeys_PressingArmedSelfPotionSlotAgain_DrinksIt_AndDisarms()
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
    public void HandleHotkeys_PressingArmedNonSelfItemSlotAgainInTargetMode_PicksTheNearestTarget()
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
    public void HandleHotkeys_PressingArmedNonSelfItemSlotAgainWithNoTarget_QueuesNothingAndStaysArmed()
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
    public void HandleHotkeys_PressingBoundNonConsumableItemSlot_DoesNothing()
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
    public void HandleHotkeys_PressingBoundPotionSlotWithNoRemainingStock_DoesNothing()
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
    /// no-splash result a hotkey re-press does (see HandleHotkeys_PressingArmedSelfPotionSlotAgain_DrinksIt_AndDisarms)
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
    public void HandleHotkeys_ArmingItemSlot_WhileActionArmed_DisarmsTheActionFirst()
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
    public void HandleHotkeys_ArmingActionSlot_WhileItemArmed_DisarmsTheItemFirst()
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
