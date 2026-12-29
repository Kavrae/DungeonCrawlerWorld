using UIEngine.TileMaps;
using Microsoft.Xna.Framework;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Game.Modules.StatusEffects;
using Game.World;
using Presentation.MapRendering;
using Presentation.UI.Chrome;
using Presentation.UI.FloatingText;

namespace Tests.Presentation;

[TestClass]
public sealed class FloatingTextControllerTests
{
    private sealed class Harness
    {
        public EventBus EventBus { get; } = new();
        public SimulationClock Clock { get; } = new();
        public FloatingTextDisplay Display { get; } = new();
        public FloatingTextController Controller { get; }

        public Harness(IMapSight? sight = null, MapEntityMotion? motion = null) => Controller = new FloatingTextController(EventBus, Clock, sight ?? FullMapSight.Instance, motion ?? MapEntityMotion.None, Display, new Random(7));

        public void Publish(int entityId, FloatingTextKind kind = FloatingTextKind.DamageTaken, ushort amount = 1, int x = 10, int y = 20, int layer = 1, StatusEffectType effectType = default) =>
            EventBus.Publish(new FloatingTextEvent(entityId, kind, amount, new Vector3Int(x, y, layer), new Vector2Byte(1, 1), effectType));

        public void AdvanceFrames(int frames)
        {
            for (var i = 0; i < frames; i++)
            {
                Clock.Advance(Clock.CurrentFrame + 1);
                Controller.Update();
            }
        }

        public List<FloatingTextInstance> ActiveTexts()
        {
            var texts = new List<FloatingTextInstance>();
            for (var index = 0; index < Controller.ActiveTextCount; index++)
            {
                texts.Add(Controller.GetActiveText(index));
            }

            return texts;
        }
    }

    [TestMethod]
    public void AnEventWhereThePlayerCannotSee_MakesNoText()
    {
        var seenTile = new Vector3Int(10, 20, 1);
        var harness = new Harness(new TestMapSight([], tile => tile == seenTile));
        harness.Publish(3, amount: 5, x: 30, y: 20, layer: 1);
        harness.Publish(4, amount: 7, x: 10, y: 20, layer: 1);

        harness.AdvanceFrames(1);

        Assert.AreEqual(7, harness.ActiveTexts().Single().Amount);
        Assert.AreEqual(0, harness.Controller.GetWaitingCount(3), "Nothing waits to show either.");
    }

    [TestMethod]
    public void AnEventIsJudgedByTheSightWhenItsTextIsReleased_NotWhenItIsPublished()
    {
        var seesTile = false;
        var harness = new Harness(new TestMapSight([], _ => seesTile));
        harness.Publish(3, amount: 5);
        seesTile = true;
        harness.Publish(4, amount: 7);
        seesTile = false;

        harness.AdvanceFrames(1);
        Assert.AreEqual(0, harness.Controller.ActiveTextCount, "Out of sight when released: neither shows.");

        harness.Publish(5, amount: 9);
        seesTile = true;
        harness.AdvanceFrames(1);
        Assert.AreEqual(9, harness.ActiveTexts().Single().Amount, "Published as the creature came into view, released once it is seen.");
    }

    [TestMethod]
    public void AnEventOnAnyTileOfAFootprintThePlayerSees_MakesText()
    {
        var harness = new Harness(new TestMapSight([], tile => tile == new Vector3Int(12, 21, 1)));
        harness.EventBus.Publish(new FloatingTextEvent(3, FloatingTextKind.DamageTaken, 9, new Vector3Int(10, 20, 1), new Vector2Byte(3, 3)));

        harness.AdvanceFrames(1);

        Assert.AreEqual(9, harness.ActiveTexts().Single().Amount);
    }

    [TestMethod]
    public void OverAnEntityMidStep_TheTextStartsWhereItIsDrawn()
    {
        var steps = new TestEntitySteps { StepFrames = 10 };
        var motion = new MapEntityMotion(steps);
        var camera = new TileMapCamera(new MapViewTileArea(new FakeMapView()), new IsometricProjection(), 64);
        camera.Initialize(new Vector2(1280, 768));
        camera.CenterOn(new Point(10, 20));
        steps.Advance(TestEntitySteps.Move(3, 9, 20, 10, 20, layer: 1));
        motion.Update(FullMapSight.Instance, camera);
        var harness = new Harness(motion: motion);
        harness.Publish(3, amount: 12, x: 10, y: 20, layer: 1);

        harness.AdvanceFrames(1);

        Assert.AreEqual(9.6f, harness.ActiveTexts().Single().FootprintCenterTiles.X, 0.001f);
    }

    [TestMethod]
    public void Update_NextSimulatedFrame_ReleasesTheTextAboveItsEntity()
    {
        var harness = new Harness();
        harness.Publish(3, amount: 12, x: 10, y: 20, layer: 1);

        harness.AdvanceFrames(1);

        var text = harness.ActiveTexts().Single();
        Assert.AreEqual(12, text.Amount);
        Assert.AreEqual(1, text.MapLayer);
        Assert.AreEqual(new Vector2(10.5f, 20.5f), text.FootprintCenterTiles);
        Assert.AreEqual(new Vector2(1f, 1f), text.FootprintSizeTiles);
        Assert.IsGreaterThanOrEqualTo(-FloatingTextChrome.SpawnJitterTiles, text.JitterTiles, "A number appears on the left half of its entity.");
        Assert.IsLessThanOrEqualTo(0f, text.JitterTiles, "A number appears on the left half of its entity.");
        Assert.AreEqual(-1, text.VerticalDirection);
        Assert.AreEqual(0, text.AgeFrames);
    }

    [TestMethod]
    public void Update_SimulationPaused_NeitherReleasesNorAges()
    {
        var harness = new Harness();
        harness.Publish(3);

        harness.Controller.Update();
        Assert.AreEqual(0, harness.Controller.ActiveTextCount);

        harness.AdvanceFrames(1);
        harness.Controller.Update();
        harness.Controller.Update();

        Assert.AreEqual(0, harness.ActiveTexts().Single().AgeFrames);
    }

    [TestMethod]
    public void Update_SimultaneousEventsOnOneEntity_ReleasesOnePerInterval()
    {
        var harness = new Harness();
        harness.Publish(3, amount: 1);
        harness.Publish(3, amount: 2);
        harness.Publish(3, amount: 3);

        harness.AdvanceFrames(1);
        Assert.AreEqual(1, harness.Controller.ActiveTextCount);

        harness.AdvanceFrames(FloatingTextChrome.ReleaseIntervalFrames - 1);
        Assert.AreEqual(1, harness.Controller.ActiveTextCount);

        harness.AdvanceFrames(1);
        CollectionAssert.AreEqual(new ushort[] { 1, 2 }, harness.ActiveTexts().Select(static text => text.Amount).ToArray());
    }

    [TestMethod]
    public void Update_EventsOnDifferentEntities_ReleaseTogether()
    {
        var harness = new Harness();
        harness.Publish(3);
        harness.Publish(4);

        harness.AdvanceFrames(1);

        Assert.AreEqual(2, harness.Controller.ActiveTextCount);
    }

    [TestMethod]
    public void Update_EventAfterADrainedQueueWaitsOutTheInterval()
    {
        var harness = new Harness();
        harness.Publish(3);
        harness.AdvanceFrames(1);

        harness.Publish(3);
        harness.AdvanceFrames(1);

        Assert.AreEqual(1, harness.Controller.ActiveTextCount);

        harness.AdvanceFrames(FloatingTextChrome.ReleaseIntervalFrames);
        Assert.AreEqual(2, harness.Controller.ActiveTextCount);
    }

    [TestMethod]
    public void Publish_PastTheBacklog_AddsIntoTheNewestWaitingTextOfTheSameKind()
    {
        var harness = new Harness();
        var eventCount = FloatingTextChrome.MaxBacklogPerEntity + 3;
        for (var i = 0; i < eventCount; i++)
        {
            harness.Publish(3, amount: 1);
        }

        Assert.AreEqual(FloatingTextChrome.MaxBacklogPerEntity, harness.Controller.GetWaitingCount(3));

        harness.AdvanceFrames(FloatingTextChrome.MaxBacklogPerEntity * FloatingTextChrome.ReleaseIntervalFrames);
        Assert.AreEqual(eventCount, harness.ActiveTexts().Sum(static text => text.Amount));
    }

    [TestMethod]
    public void Publish_PastTheBacklog_KeepsDifferentKindsApart()
    {
        var harness = new Harness();
        for (var i = 0; i < FloatingTextChrome.MaxBacklogPerEntity; i++)
        {
            harness.Publish(3, FloatingTextKind.DamageTaken);
        }

        harness.Publish(3, FloatingTextKind.Healed);

        Assert.AreEqual(FloatingTextChrome.MaxBacklogPerEntity + 1, harness.Controller.GetWaitingCount(3));
    }

    [TestMethod]
    public void Update_AtTheEndOfItsLifetime_RemovesTheText()
    {
        var harness = new Harness();
        harness.Publish(3);
        harness.AdvanceFrames(1);

        harness.AdvanceFrames(FloatingTextChrome.LifetimeFrames - 1);
        Assert.AreEqual(1, harness.Controller.ActiveTextCount);

        harness.AdvanceFrames(1);
        Assert.AreEqual(0, harness.Controller.ActiveTextCount);
    }

    [TestMethod]
    public void EveryKind_IsShownByDefault_AndNoneWhileFloatingTextIsOff()
    {
        var display = new FloatingTextDisplay();
        Assert.IsTrue(Enum.GetValues<FloatingTextKind>().All(display.Shows));

        display.IsOn = false;

        Assert.IsFalse(Enum.GetValues<FloatingTextKind>().Any(display.Shows));
    }

    [TestMethod]
    public void AKindTurnedOff_MakesNoText_AndTheOthersStillDo()
    {
        var harness = new Harness();
        harness.Display.ShowsDamageTaken = false;
        harness.Publish(3, FloatingTextKind.DamageTaken, amount: 5);
        harness.Publish(3, FloatingTextKind.StatusEffectDamageTaken, amount: 6);
        harness.Publish(3, FloatingTextKind.Healed, amount: 7);
        Assert.AreEqual(1, harness.Controller.GetWaitingCount(3));

        harness.AdvanceFrames(1);

        Assert.AreEqual(7, harness.ActiveTexts().Single().Amount);
    }

    [TestMethod]
    public void ATextLivesAsLongAsTheDisplaySays()
    {
        var harness = new Harness();
        harness.Display.LifetimeFrames = FloatingTextChrome.LifetimeFrames * 2;
        harness.Publish(3);

        harness.AdvanceFrames(harness.Display.LifetimeFrames);
        Assert.AreEqual(1, harness.Controller.ActiveTextCount);

        harness.AdvanceFrames(1);
        Assert.AreEqual(0, harness.Controller.ActiveTextCount);
    }

    [TestMethod]
    public void Update_PastTheActiveCap_RetiresTheOldestText()
    {
        var harness = new Harness();
        harness.Publish(1, amount: 1);
        harness.AdvanceFrames(1);

        for (var entityId = 2; entityId <= FloatingTextChrome.MaxActiveTexts + 1; entityId++)
        {
            harness.Publish(entityId, amount: (ushort)entityId);
        }

        harness.AdvanceFrames(1);

        Assert.AreEqual(FloatingTextChrome.MaxActiveTexts, harness.Controller.ActiveTextCount);
        Assert.AreEqual(2, harness.Controller.GetActiveText(0).Amount);
        Assert.AreEqual(FloatingTextChrome.MaxActiveTexts + 1, harness.Controller.GetActiveText(FloatingTextChrome.MaxActiveTexts - 1).Amount);
    }

    [TestMethod]
    public void Update_NumberAndStatusOnOneEntity_ReleaseTogetherFromTheirOwnLanes()
    {
        var harness = new Harness();
        harness.Publish(3, FloatingTextKind.DamageTaken, x: 10);
        harness.Publish(3, FloatingTextKind.StatusEffectStacksAdded, x: 10, effectType: StatusEffectType.Burning);

        harness.AdvanceFrames(1);

        var texts = harness.ActiveTexts();
        Assert.HasCount(2, texts);
        Assert.IsLessThanOrEqualTo(0f, texts.Single(static text => text.Kind == FloatingTextKind.DamageTaken).JitterTiles);
        Assert.IsGreaterThanOrEqualTo(0f, texts.Single(static text => text.Kind == FloatingTextKind.StatusEffectStacksAdded).JitterTiles);
    }

    [TestMethod]
    [DataRow(FloatingTextKind.Dodged, 1)]
    [DataRow(FloatingTextKind.Immune, 1)]
    [DataRow(FloatingTextKind.DamageImmune, 1)]
    [DataRow(FloatingTextKind.DamageTaken, -1)]
    [DataRow(FloatingTextKind.StatusEffectStacksAdded, -1)]
    [DataRow(FloatingTextKind.Regenerated, -1)]
    public void Update_TextMovesInItsKindsDirection(FloatingTextKind kind, int expectedVerticalDirection)
    {
        var harness = new Harness();
        harness.Publish(3, kind);

        harness.AdvanceFrames(1);

        Assert.AreEqual(expectedVerticalDirection, harness.ActiveTexts().Single().VerticalDirection);
    }

    [TestMethod]
    [DataRow(false, 1, 1)]
    [DataRow(false, 3, 2)]
    [DataRow(true, 1, 1)]
    [DataRow(true, 3, 2)]
    public void FallingTextStartsAtTheBottomOfTheFootprintOnScreen_RisingTextAtTheTop_AtItsCentreAcross(bool isometric, int columns, int rows)
    {
        var camera = new TileMapCamera(new MapViewTileArea(new FakeMapView()), isometric ? new IsometricProjection() : new ThreeQuarterProjection(), 64);
        camera.Initialize(new Vector2(1280, 720));
        camera.CenterOn(new Point(20, 20));
        var footprint = camera.FootprintOnScreen(new Point(18, 19), new Point(columns, rows));
        var center = new Vector2(18 + columns / 2f, 19 + rows / 2f);

        var rising = FloatingTextRenderer.StartOnScreen(camera, new FloatingTextInstance(center, new Vector2(columns, rows), 0f, 1, FloatingTextKind.DamageTaken, 1, default, default, 0, 1, -1));
        var falling = FloatingTextRenderer.StartOnScreen(camera, new FloatingTextInstance(center, new Vector2(columns, rows), 0f, 1, FloatingTextKind.Dodged, 0, default, default, 0, 1, 1));

        var bounds = footprint.Bounds;
        Assert.AreEqual(bounds.Top, rising.Y, 1f);
        Assert.AreEqual(bounds.Bottom, falling.Y, 1f);
        Assert.AreEqual(bounds.Center.X, rising.X, 1f);
        Assert.AreEqual(rising.X, falling.X, 0.001f);
    }

    [TestMethod]
    public void ATextIsNearTheView_ByWhereItIsOnTheScreen_NotByTheTilesAroundTheView()
    {
        var camera = new TileMapCamera(new MapViewTileArea(new FakeMapView()), new IsometricProjection(), 64);
        camera.Initialize(new Vector2(1280, 720));
        camera.CenterOn(new Point(20, 20));
        var region = new TileRegion();
        camera.FillGridRegion(TileOverscan.None, region);
        var cornerOfTheTileBox = camera.TileToScreen(new Vector2(region.MinX, region.MinY));

        Assert.IsFalse(FloatingTextRenderer.IsNearView(camera, cornerOfTheTileBox));
        Assert.IsTrue(FloatingTextRenderer.IsNearView(camera, new Vector2(640, 360)));
        Assert.IsTrue(FloatingTextRenderer.IsNearView(camera, new Vector2(-100, 800)));
        Assert.IsFalse(FloatingTextRenderer.IsNearView(camera, new Vector2(640, 900)));
    }

    [TestMethod]
    public void Publish_PastTheBacklog_KeepsDifferentEffectsApart()
    {
        var harness = new Harness();
        for (var i = 0; i < FloatingTextChrome.MaxBacklogPerEntity; i++)
        {
            harness.Publish(3, FloatingTextKind.StatusEffectStacksAdded, effectType: StatusEffectType.Burning);
        }

        harness.Publish(3, FloatingTextKind.StatusEffectStacksAdded, effectType: StatusEffectType.Poison);
        harness.Publish(3, FloatingTextKind.StatusEffectStacksAdded, effectType: StatusEffectType.Burning);

        Assert.AreEqual(FloatingTextChrome.MaxBacklogPerEntity + 1, harness.Controller.GetWaitingCount(3, FloatingTextLane.Statuses));
    }
}
