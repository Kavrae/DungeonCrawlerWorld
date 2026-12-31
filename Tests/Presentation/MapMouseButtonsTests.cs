using Engine.Math;
using Engine.Tiles;
using Game.Effects;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Health.Components;
using Game.Modules.Movement.Components;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.Input;
using Presentation.UI;
using Tests.UIEngine;
using UIEngine.Input;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>Every choice of the Move With and Confirm With buttons, as real button and key states through a UiInputController over a real map.</summary>
[TestClass]
[DoNotParallelize]
public sealed class MapMouseButtonsTests
{
    private const MapMouseButton Left = MapMouseButton.Left;
    private const MapMouseButton Right = MapMouseButton.Right;
    private const int CreatureEntityId = 10;

    private static readonly Vector3Int PlayerPosition = new(100, 100, 0);
    private static readonly Vector3Int InReach = new(102, 100, 0);
    private static readonly Vector3Int OutOfReach = new(107, 100, 0);
    private static readonly Vector3Int Elsewhere = new(104, 103, 0);

    [TestCleanup]
    public void LeaveAdminMode() => AdminMode.IsOn = false;

    /// <summary>The map under a mouse and keyboard, with a ranged action of 3 tiles' reach on slot 5.</summary>
    private sealed class Scene
    {
        private readonly UiInputController _input;
        private KeyboardState _keys;
        private Point _pointer;
        private ButtonState _left;
        private ButtonState _right;

        public Scene(MapMouseButton moveButton, MapMouseButton confirmButton, HotkeySlot attackSlot = HotkeySlot.Slot5)
        {
            var actions = new ActionCatalog();
            Map = TestMapWindows.Create(300, 300, 1, PlayerPosition, actions);
            Map.MapViewState.MouseButtons.MoveButton = moveButton;
            Map.MapViewState.MouseButtons.ConfirmButton = confirmButton;
            AttackId = Guid.NewGuid();
            actions.Register(new ActionDefinition(
                AttackId, "Test Ranged", null, "*", default, [], Effects: [Effect.None],
                Activator: new DirectAction(new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 3), new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));
            var components = Map.ComponentManager;
            components.Merge(TestMapWindows.PlayerEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
            components.Merge(TestMapWindows.PlayerEntityId, new ActionInstanceComponent(AttackId, overrideDefinition: null));
            components.Merge(TestMapWindows.PlayerEntityId, new ActionHotkeyBindingComponent(attackSlot, AttackId));
            Layers.Add(UiLayer.Base, Map.MapWindow);
            _input = new UiInputController(Layers, new Vector2(1256, 776), Map.PointerState, [new HotbarKeyInputHandler(Map.ActionTargetingController)], [], Map.MapWindow.ContextMenuController.Dropdowns, inputActions: TestFrameKeys.DefaultGameActions)
            {
                StartTextInput = static () => { },
                StopTextInput = static () => { },
            };
            Frame();
        }

        public TestMapWindows.MapWindowHarness Map { get; }

        public UiLayerStack Layers { get; } = new();

        public Guid AttackId { get; }

        public bool IsMenuOpen => Map.MapWindow.ContextMenuController.IsOpen;

        public Vector3Int? Destination => Map.ComponentManager.GetPackedPool<MovementComponent>().GetReadonly(TestMapWindows.PlayerEntityId).TargetMapPosition;

        public Vector3Int? AimedAt => Map.ComponentManager.GetPackedPool<PendingActionActivationComponent>().TryGetReadonly(TestMapWindows.PlayerEntityId, out var pending) ? pending.Selection.AimedTile : null;

        public void PlaceCreature(Vector3Int position)
        {
            Map.World.EntityKeys.Issue(CreatureEntityId);
            var transform = new TransformComponent(position, new Vector2Byte(1, 1));
            Map.ComponentManager.Merge(CreatureEntityId, transform);
            Map.World.PlaceEntityOnMap(CreatureEntityId, position, ref transform);
            Map.ComponentManager.Merge(CreatureEntityId, new SimpleHealthComponent(100, 100));
        }

        public Point On(Vector3Int tile)
        {
            var onScreen = Map.Camera.TileToScreen(new Vector2(tile.X + 0.5f, tile.Y + 0.5f)) + Map.MapWindow.ContentAbsolutePosition;
            return new Point((int)onScreen.X, (int)onScreen.Y);
        }

        public void Press(MapMouseButton button, Point position, params Keys[] keys)
        {
            _pointer = position;
            _keys = new KeyboardState(keys);
            Set(button, ButtonState.Pressed);
            Frame();
        }

        public void MoveTo(Point position)
        {
            _pointer = position;
            Frame();
        }

        public void Release(MapMouseButton button)
        {
            Set(button, ButtonState.Released);
            Frame();
            _keys = default;
            Frame();
        }

        public void Click(MapMouseButton button, Point position, params Keys[] keys)
        {
            Press(button, position, keys);
            Release(button);
        }

        /// <summary>Arms the action on slot 5 with its key.</summary>
        public void Arm()
        {
            _keys = new KeyboardState(Keys.D5);
            Frame();
            _keys = default;
            Frame();
            Assert.IsTrue(Map.MapViewState.IsAnythingArmed);
        }

        private void Set(MapMouseButton button, ButtonState state)
        {
            if (button == Left)
            {
                _left = state;
            }
            else
            {
                _right = state;
            }
        }

        private void Frame() =>
            _input.Update(_keys, new MouseState(_pointer.X, _pointer.Y, 0, _left, ButtonState.Released, _right, ButtonState.Released, ButtonState.Released));
    }

    private static MapMouseButton Other(MapMouseButton button) => button == Left ? Right : Left;

    [TestMethod]
    [DataRow(Left, Left)]
    [DataRow(Right, Left)]
    [DataRow(Left, Right)]
    [DataRow(Right, Right)]
    public void NothingArmed_TheMoveButtonWalks_AndTheOtherOpensTheMenu(MapMouseButton move, MapMouseButton confirm)
    {
        var scene = new Scene(move, confirm);

        scene.Click(Other(move), scene.On(Elsewhere));
        Assert.IsTrue(scene.IsMenuOpen);
        Assert.IsNull(scene.Destination);

        scene = new Scene(move, confirm);
        scene.Press(move, scene.On(Elsewhere));
        Assert.AreEqual(Elsewhere, scene.Destination, "It walks as the button goes down.");
        scene.Release(move);
        Assert.IsFalse(scene.IsMenuOpen);
        Assert.AreEqual(Elsewhere, scene.Destination);
    }

    [TestMethod]
    [DataRow(Left, Left)]
    [DataRow(Right, Left)]
    [DataRow(Left, Right)]
    [DataRow(Right, Right)]
    public void SomethingArmed_TheConfirmButtonUsesIt_AndTheOtherCancels(MapMouseButton move, MapMouseButton confirm)
    {
        var scene = new Scene(move, confirm);
        scene.Arm();
        scene.Click(Other(confirm), scene.On(InReach));
        Assert.IsFalse(scene.Map.MapViewState.IsAnythingArmed);
        Assert.IsNull(scene.AimedAt);
        Assert.IsNull(scene.Destination);
        Assert.IsFalse(scene.IsMenuOpen);

        scene.Arm();
        scene.Press(confirm, scene.On(InReach));
        Assert.IsNull(scene.AimedAt, "It is used as the button is let go.");
        scene.Release(confirm);
        Assert.AreEqual(InReach, scene.AimedAt);
        Assert.IsNull(scene.Destination);
    }

    [TestMethod]
    [DataRow(Left)]
    [DataRow(Right)]
    public void TheMoveButton_CarriesCtrlAltAndShift(MapMouseButton move)
    {
        var scene = new Scene(move, Left, HotkeySlot.DefaultAttack);
        scene.PlaceCreature(InReach);

        scene.Click(move, scene.On(Elsewhere), Keys.LeftControl);
        Assert.AreEqual(new Point(Elsewhere.X, Elsewhere.Y), scene.Map.MapViewState.SelectedMapNodePosition);
        Assert.IsNull(scene.Destination);

        scene.Click(move, scene.On(Elsewhere), Keys.LeftShift);
        Assert.IsNull(scene.Destination, "Shift stands.");

        scene.Click(move, scene.On(Elsewhere), Keys.LeftAlt);
        Assert.AreEqual(Elsewhere, scene.Destination);
        Assert.IsTrue(scene.Map.PlayerMovement.Walk!.Target.IsForceMove);

        scene.Click(move, scene.On(InReach), Keys.LeftShift);
        Assert.AreEqual(InReach, scene.AimedAt, "Shift attacks from here.");
    }

    [TestMethod]
    [DataRow(Left)]
    [DataRow(Right)]
    public void TheMoveButton_AttacksACreature(MapMouseButton move)
    {
        var scene = new Scene(move, Left, HotkeySlot.DefaultAttack);
        scene.PlaceCreature(InReach);

        scene.Press(move, scene.On(InReach));

        Assert.AreEqual(InReach, scene.AimedAt);
    }

    [TestMethod]
    [DataRow(Left)]
    [DataRow(Right)]
    public void TheConfirmButton_WalksIntoRange_ExceptWithShift(MapMouseButton confirm)
    {
        var scene = new Scene(Left, confirm);
        scene.Arm();
        scene.Click(confirm, scene.On(OutOfReach), Keys.LeftAlt);
        Assert.AreEqual(PlayerWalkTargetKind.Aim, scene.Map.PlayerMovement.Walk!.Target.Kind);
        Assert.IsTrue(scene.Map.PlayerMovement.Walk.Target.IsForceMove);
        Assert.IsNull(scene.AimedAt);

        scene = new Scene(Left, confirm);
        scene.Arm();
        scene.Click(confirm, scene.On(OutOfReach), Keys.LeftShift);
        Assert.IsNotNull(scene.AimedAt);
        Assert.IsNull(scene.Destination);
    }

    [TestMethod]
    [DataRow(Left)]
    [DataRow(Right)]
    public void HoldingTheMoveButton_KeepsWalkingAfterTheCursor(MapMouseButton move)
    {
        var scene = new Scene(move, Left);
        scene.Press(move, scene.On(Elsewhere));

        scene.MoveTo(scene.On(OutOfReach));
        scene.Release(move);

        Assert.AreEqual(OutOfReach, scene.Destination);
        Assert.IsFalse(scene.IsMenuOpen);
    }

    [TestMethod]
    [DataRow(Left)]
    [DataRow(Right)]
    public void ADragOfTheOtherButton_OpensNoMenu_AndMovesNothing(MapMouseButton move)
    {
        var scene = new Scene(move, Left);
        var scroll = scene.Map.Camera.CurrentScrollPosition;
        scene.Press(Other(move), scene.On(Elsewhere));
        scene.MoveTo(scene.On(OutOfReach));
        scene.Release(Other(move));

        Assert.IsFalse(scene.IsMenuOpen);
        Assert.IsNull(scene.Destination);
        Assert.AreEqual(scroll, scene.Map.Camera.CurrentScrollPosition);
    }

    [TestMethod]
    [DataRow(Left, Right)]
    [DataRow(Right, Left)]
    public void ArmingWhileTheMoveButtonIsHeld_IsNotCancelledByLettingGo(MapMouseButton move, MapMouseButton confirm)
    {
        var scene = new Scene(move, confirm);
        scene.Press(move, scene.On(Elsewhere));
        scene.Arm();

        scene.Release(move);

        Assert.IsTrue(scene.Map.MapViewState.IsAnythingArmed);
        Assert.IsNull(scene.AimedAt);
        Assert.IsFalse(scene.IsMenuOpen);
    }

    [TestMethod]
    [DataRow(Left)]
    [DataRow(Right)]
    public void DisarmingWhileTheConfirmButtonIsHeld_OpensNoMenuAsItIsLetGo(MapMouseButton confirm)
    {
        var scene = new Scene(Other(confirm), confirm);
        scene.Arm();
        scene.Press(confirm, scene.On(InReach));
        scene.Map.ActionTargetingController.CancelArmedOrPendingAction();

        scene.Release(confirm);

        Assert.IsFalse(scene.IsMenuOpen);
        Assert.IsNull(scene.AimedAt);
    }

    [TestMethod]
    [DataRow(Left, Left)]
    [DataRow(Right, Left)]
    [DataRow(Left, Right)]
    [DataRow(Right, Right)]
    public void InAdminMode_TheButtonThatDoesNotMove_DragsTheCamera_AndStillClicks(MapMouseButton move, MapMouseButton confirm)
    {
        AdminMode.IsOn = true;
        var scene = new Scene(move, confirm);
        var pan = Other(move);
        var scroll = scene.Map.Camera.CurrentScrollPosition;
        var from = scene.On(OutOfReach);

        scene.Press(pan, from);
        scene.MoveTo(new Point(from.X - scene.Map.Camera.CurrentTileSize.X * 2, from.Y));
        scene.Release(pan);
        Assert.AreEqual(new Point(scroll.X + 2, scroll.Y), scene.Map.Camera.CurrentScrollPosition);
        Assert.IsFalse(scene.IsMenuOpen);

        scene.Arm();
        from = scene.On(InReach);
        scene.Press(pan, from);
        scene.MoveTo(new Point(from.X + scene.Map.Camera.CurrentTileSize.X * 2, from.Y));
        scene.Release(pan);
        Assert.AreEqual(scroll, scene.Map.Camera.CurrentScrollPosition);
        Assert.IsTrue(scene.Map.MapViewState.IsAnythingArmed, "A drag neither uses nor cancels.");
        Assert.IsNull(scene.AimedAt);

        scene.Click(pan, scene.On(InReach));
        Assert.AreEqual(pan == confirm ? InReach : null, scene.AimedAt);
        Assert.IsFalse(scene.Map.MapViewState.IsAnythingArmed);
    }

    [TestMethod]
    public void ARightPressThatWalks_FocusesTheMap_AsALeftOneDoes()
    {
        var scene = new Scene(Right, Left);
        Assert.IsFalse(scene.Map.MapWindow.IsFocused);

        scene.Press(Right, scene.On(Elsewhere));

        Assert.IsTrue(scene.Map.MapWindow.IsFocused);
    }

    [TestMethod]
    public void ARightPressThatClosesTheMenu_OnlyClosesIt()
    {
        var scene = new Scene(Right, Left);
        scene.Click(Left, scene.On(Elsewhere));
        Assert.IsTrue(scene.IsMenuOpen);

        scene.Click(Right, scene.On(new Vector3Int(96, 97, 0)));

        Assert.IsFalse(scene.IsMenuOpen);
        Assert.IsNull(scene.Destination);
    }
}
