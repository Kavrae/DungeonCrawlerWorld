using Engine.ECS.Components;
using Engine.Math;
using Game.Modules.Containers.Components;
using Game.Modules.Core.Components;
using Game.Modules.Currency.Components;
using Game.Modules.Death.Components;
using Game.Modules.Inventory.Components;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using Presentation.UI;
using UIEngine.Input;

namespace Tests.Presentation;

/// <summary>The names over item piles and lootable corpses while Left Alt is held, through a real MapWindow, and what a press on one does.</summary>
[TestClass]
[DoNotParallelize]
public sealed class MapItemLabelsTests
{
    private static readonly GameTime OneFrame = new(TimeSpan.Zero, TimeSpan.FromSeconds(1 / 60.0));

    private static TestMapWindows.MapWindowHarness CreateHarness(IMapSight? sight = null)
    {
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0), sight: sight);
        harness.MapWindow.Update(OneFrame);
        return harness;
    }

    private static void Place(TestMapWindows.MapWindowHarness harness, int entityId, int x, int y, int gold, bool isBlocking = false)
    {
        var position = new Vector3Int(x, y, 0);
        var transform = new TransformComponent(position, new Vector2Byte(1, 1));
        harness.ComponentManager.Merge(entityId, transform);
        harness.World.PlaceEntityOnMap(entityId, position, ref transform);
        if (!isBlocking)
        {
            harness.ComponentManager.GetMultiPool<NonBlockingComponent>().Add(entityId, new NonBlockingComponent(NonBlockingKind.None));
            harness.World.ConvertToNonBlocking(entityId, ref transform);
        }

        harness.World.EntityKeys.Issue(entityId);
        if (gold > 0)
        {
            harness.ComponentManager.Merge(entityId, new CurrencyComponent(gold, 0));
        }
    }

    private static void PlacePile(TestMapWindows.MapWindowHarness harness, int entityId, int x, int y, int gold = 5)
    {
        Place(harness, entityId, x, y, gold);
        harness.ComponentManager.Merge(entityId, new ContainerComponent());
    }

    private static MapItemLabels ShownLabels(TestMapWindows.MapWindowHarness harness)
    {
        harness.PointerState.HeldModifiers = KeyModifiers.Alt;
        harness.MapWindow.Update(OneFrame);
        return harness.MapWindow.ItemLabels;
    }

    [TestMethod]
    public void HoldingAlt_NamesPilesAndLootableCorpses_ButNoChestOrEmptyCorpse()
    {
        var harness = CreateHarness();
        PlacePile(harness, 10, 102, 100);
        Place(harness, 11, 98, 100, gold: 7);
        harness.ComponentManager.Merge(11, new DeadComponent(Game.World.ActionSource.Admin, 0));
        Place(harness, 12, 98, 98, gold: 0);
        harness.ComponentManager.Merge(12, new DeadComponent(Game.World.ActionSource.Admin, 0));
        Place(harness, 13, 102, 98, gold: 9, isBlocking: true);
        harness.ComponentManager.Merge(13, new ContainerComponent());
        Assert.IsEmpty(harness.MapWindow.ItemLabels.Labels, "Nothing is shown until Alt is held.");

        var labels = ShownLabels(harness).Labels;

        CollectionAssert.AreEquivalent(new[] { 10, 11 }, labels.Select(static label => label.EntityId).ToArray());
        Assert.AreEqual("Gold x5", labels.Single(static label => label.EntityId == 10).Text);

        harness.PointerState.HeldModifiers = KeyModifiers.None;
        harness.MapWindow.Update(OneFrame);
        Assert.IsEmpty(harness.MapWindow.ItemLabels.Labels);
    }

    [TestMethod]
    public void AChest_IsNamedLikeAPile_OnceOpened_WhileItHoldsSomething_AndPressingTheNameOpensIt()
    {
        var harness = CreateHarness();
        var opened = new List<int>();
        harness.MapWindow.OnOpenContainerRequested = (entityId, _) => opened.Add(entityId);
        Place(harness, 10, 101, 100, gold: 9, isBlocking: true);
        harness.ComponentManager.Merge(10, new ContainerComponent());
        Place(harness, 11, 98, 98, gold: 0, isBlocking: true);
        harness.ComponentManager.Merge(11, new ContainerComponent());
        harness.ComponentManager.Merge(11, new LootedComponent());
        Assert.IsEmpty(ShownLabels(harness).Labels);

        harness.ComponentManager.Merge(10, new LootedComponent());
        var label = ShownLabels(harness).Labels.Single();
        Assert.AreEqual((10, "Gold x9"), (label.EntityId, label.Text));

        var origin = harness.MapWindow.ContentAbsolutePosition;
        harness.MapWindow.HandlePress(new Point((int)origin.X + label.Area.Center.X, (int)origin.Y + label.Area.Center.Y), KeyModifiers.Alt);
        CollectionAssert.AreEqual(new[] { 10 }, opened);
    }

    [TestMethod]
    public void APileThePlayerCannotSee_HasNoLabel()
    {
        var harness = CreateHarness(new TestMapSight([TestMapWindows.PlayerEntityId]));
        PlacePile(harness, 10, 102, 100);

        Assert.IsEmpty(ShownLabels(harness).Labels);
    }

    [TestMethod]
    public void LabelsNeverOverlap()
    {
        var harness = CreateHarness();
        for (var index = 0; index < 9; index++)
        {
            PlacePile(harness, 10 + index, 101 + index % 3, 100 + index / 3, gold: 1000 + index);
        }

        var labels = ShownLabels(harness).Labels;

        Assert.HasCount(9, labels);
        for (var first = 0; first < labels.Count; first++)
        {
            for (var second = first + 1; second < labels.Count; second++)
            {
                Assert.IsFalse(labels[first].Area.Intersects(labels[second].Area), $"{labels[first]} over {labels[second]}");
            }
        }
    }

    [TestMethod]
    public void PressingALabel_OpensItsPile_ThoughAltIsHeld()
    {
        var harness = CreateHarness();
        var opened = new List<int>();
        harness.MapWindow.OnOpenContainerRequested = (entityId, _) => opened.Add(entityId);
        PlacePile(harness, 10, 101, 100);
        var label = ShownLabels(harness).Labels.Single();
        var origin = harness.MapWindow.ContentAbsolutePosition;

        harness.MapWindow.HandlePress(new Point((int)origin.X + label.Area.Center.X, (int)origin.Y + label.Area.Center.Y), KeyModifiers.Alt);

        CollectionAssert.AreEqual(new[] { 10 }, opened);
        Assert.IsFalse(harness.PlayerMovement.Walk?.IsWalking ?? false);
    }

    [TestMethod]
    public void TheHoveredMark_IsRoundThePickedFootprint_ElseTheTile_AndNeverAnUnexploredOne()
    {
        var harness = CreateHarness();
        Place(harness, 10, 103, 100, gold: 0, isBlocking: true);

        Assert.AreEqual(new Point(105, 100), MarkAt(harness, 105, 100).Single().Position);

        harness.MapWindow.IsPointerOver = false;
        var marks = new List<MapGroundMark>();
        harness.MapWindow.AddHoveredMark(marks);
        Assert.IsEmpty(marks);

        var blind = CreateHarness(new TestMapSight([TestMapWindows.PlayerEntityId], static tile => false));
        Assert.IsEmpty(MarkAt(blind, 105, 100));
    }

    private static List<MapGroundMark> MarkAt(TestMapWindows.MapWindowHarness harness, int x, int y)
    {
        var onScreen = harness.Camera.TileToScreen(new Vector2(x + 0.5f, y + 0.5f)) + harness.MapWindow.ContentAbsolutePosition;
        harness.PointerState.CursorPosition = new Point((int)onScreen.X, (int)onScreen.Y);
        harness.MapWindow.IsPointerOver = true;
        var marks = new List<MapGroundMark>();
        harness.MapWindow.AddHoveredMark(marks);
        return marks;
    }
}
