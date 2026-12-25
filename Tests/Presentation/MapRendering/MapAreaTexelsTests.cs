using Engine.Events;
using Engine.Math;
using Engine.Tiles;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Auras;
using Game.Modules.Auras.Components;
using Game.Modules.Immunity;
using Game.Modules.Inventory;
using Game.Terrain;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using Tests.UIEngine.TileMaps;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Tests.Presentation.MapRendering;

[TestClass]
public sealed class MapAreaTexelsTests
{
    private const byte HarmfulId = 0;
    private const byte OtherHarmfulId = 1;
    private const byte BeneficialId = 2;
    private const byte GlowOnlyId = 3;
    private const byte HarmfulLightId = 4;
    private const byte LightOnlyId = 5;

    private static readonly IReadOnlyList<Effect> Hurts = [new Effect([new HealthDrain(1)])];
    private static readonly IReadOnlyList<Effect> Helps = [new Effect([new DirectManaRestore(1f)])];
    private static readonly MapImageKey Key = new(new Point(20, 30), TileColumns: 14, TileRows: 12, TileSize: new Point(32, 32), Projection: ThreeQuarterTestView.Projection, MapLayer: 0);
    private static readonly Vector3Int Centre = new(26, 36, 0);
    private static readonly TileOverscan GlowOverscan = MapGlowTexels.OverscanFor(ThreeQuarterTestView.ReachBox);

    private sealed class Areas
    {
        private readonly AuraView _view;
        private readonly List<PulseSourceReach> _pulses = [];

        public Areas()
        {
            var auras = new AuraCatalog();
            auras.Register(Aura(HarmfulId, Hurts));
            auras.Register(Aura(OtherHarmfulId, Hurts));
            auras.Register(Aura(BeneficialId, Helps));
            auras.Register(Aura(GlowOnlyId, null));
            auras.Register(Aura(HarmfulLightId, Hurts) with { EmitsLight = true });
            auras.Register(Aura(LightOnlyId, null) with { EmitsLight = true });
            Field = new AuraField(TestWorlds.Create(new Map(new Vector3Int(100, 100, 1))), EmptyPools.NoWalls, new TerrainRegistry(), auras, new EventBus());
            _view = TestAuraViews.Over(Field, auras);
            Texels = new MapAreaTexels(Map, _view);
        }

        public FakeMapView Map { get; } = new();

        public AuraField Field { get; }

        public MapAreaTexels Texels { get; }

        public IMapSight Sight { get; set; } = FullMapSight.Instance;

        public Areas With(byte auraId, Vector3Int at, byte size)
        {
            Field.AddSource(at, new AuraSourceComponent(auraId, power: 8, size));
            return this;
        }

        public Areas WithPulse(byte auraId, Vector3Int at, byte size)
        {
            _pulses.Clear();
            _pulses.Add(new PulseSourceReach(auraId, at, 8, size, AuraFalloff.Linear, CarrierId: 1));
            return this;
        }

        public Areas Update()
        {
            Texels.Update(
                Key,
                TestRegions.Around(Key.Scroll, Key.TileColumns, Key.TileRows),
                TestRegions.Around(Key.Scroll, Key.TileColumns, Key.TileRows, GlowOverscan),
                TestRegions.Around(Key.Scroll, Key.TileColumns, Key.TileRows, GlowOverscan.Plus(MapAreaTexels.ReadMargin)),
                Sight,
                _pulses);
            return this;
        }

        public Color At(int x, int y) => Texels.TexelAt(x, y);

        private static AuraDefinition Aura(byte id, IReadOnlyList<Effect>? effects) => new(new Guid(id + 1, 0, 0, [0, 0, 0, 0, 0, 0, 0, 0xd1]), $"Aura {id}", Color.Green, effects, Falloff: AuraFalloff.None);
    }

    private static Color Harmful(int depth) => SpriteEffectArea.TexelOf(depth, 0, 0, isDrawn: true);

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ADiamond_IsDeeperTowardItsCentre_PulseAndFieldAlike(bool isPulse)
    {
        var areas = isPulse ? new Areas().WithPulse(HarmfulId, Centre, 3) : new Areas().With(HarmfulId, Centre, 3);

        areas.Update();

        Assert.IsTrue(areas.Texels.HasAny);
        int[] depthsAlongTheRow = [0, 1, 1, 2, 2, 2, 1, 1, 0];
        for (var index = 0; index < depthsAlongTheRow.Length; index++)
        {
            Assert.AreEqual(Harmful(depthsAlongTheRow[index]), areas.At(Centre.X - 4 + index, Centre.Y), $"Column {index}.");
        }

        Assert.AreEqual(Harmful(0), areas.At(Centre.X + 2, Centre.Y + 2));
    }

    [TestMethod]
    public void OverlappingAurasOfOneMeaning_AreOneArea()
    {
        var one = new Areas().With(HarmfulId, Centre, 3).Update();
        var two = new Areas().With(HarmfulId, Centre, 3).With(OtherHarmfulId, new Vector3Int(Centre.X + 2, Centre.Y, 0), 3).Update();

        Assert.AreEqual(Harmful(1), one.At(Centre.X + 3, Centre.Y));
        Assert.AreEqual(Harmful(2), two.At(Centre.X + 3, Centre.Y), "The first's edge inside the second is no edge.");
    }

    [TestMethod]
    public void OverlappingAurasOfDifferentMeanings_KeepBothOutlines()
    {
        var areas = new Areas().With(HarmfulId, Centre, 1).With(BeneficialId, Centre, 2).Update();

        Assert.AreEqual(SpriteEffectArea.TexelOf(1, 2, 0, isDrawn: true), areas.At(Centre.X, Centre.Y));
        Assert.AreEqual(SpriteEffectArea.TexelOf(0, 1, 0, isDrawn: true), areas.At(Centre.X + 2, Centre.Y));
    }

    /// <summary>A lake's middle is as deep as a texel can say; only the tiles along its shore are 1.</summary>
    [TestMethod]
    public void ALavaLake_HasAnEdgeOnlyAtItsShore()
    {
        var areas = new Areas();
        for (var y = 0; y < 7; y++)
        {
            for (var x = 0; x < 7; x++)
            {
                areas.With(HarmfulLightId, new Vector3Int(23 + x, 33 + y, 0), 0);
            }
        }

        areas.Update();

        for (var y = 0; y < 7; y++)
        {
            for (var x = 0; x < 7; x++)
            {
                var fromShore = 1 + Math.Min(Math.Min(x, 6 - x), Math.Min(y, 6 - y));
                Assert.AreEqual(Harmful(Math.Min(fromShore, SpriteEffectArea.MaximumDepth)), areas.At(23 + x, 33 + y), $"Tile {x}, {y}.");
            }
        }
    }

    /// <summary>A wall isn't drawn on, and gives the tiles beside it no edge.</summary>
    [TestMethod]
    public void AWallThroughAnArea_IsNoEdge()
    {
        var areas = new Areas().With(HarmfulId, Centre, 3);
        for (var y = 30; y < 42; y++)
        {
            areas.Map.AddWall(Centre.X + 1, y, "wall");
        }

        areas.Update();

        Assert.AreEqual(0, areas.At(Centre.X + 1, Centre.Y).A);
        Assert.AreEqual(byte.MaxValue, areas.At(Centre.X + 1, Centre.Y).R);
        Assert.AreEqual(Harmful(2), areas.At(Centre.X, Centre.Y), "The edge two tiles away along the wall is what is nearest.");

        var alongTheWall = new Areas().With(HarmfulId, Centre, 0);
        for (var y = 35; y <= 37; y++)
        {
            for (var x = 25; x <= 27; x++)
            {
                if (x != Centre.X || y != Centre.Y)
                {
                    alongTheWall.Map.AddWall(x, y, "wall");
                }
            }
        }

        Assert.AreEqual(Harmful(SpriteEffectArea.MaximumDepth), alongTheWall.Update().At(Centre.X, Centre.Y), "Walled in on every side, it has no edge at all.");
    }

    [TestMethod]
    public void UnseenTiles_AreNotDrawnOn_AndAreNoEdge()
    {
        var areas = new Areas().With(HarmfulId, Centre, 3);
        areas.Sight = new TestMapSight([], static tile => tile.X <= Centre.X);

        areas.Update();

        Assert.AreEqual(0, areas.At(Centre.X + 1, Centre.Y).A);
        Assert.AreEqual(Harmful(2), areas.At(Centre.X, Centre.Y));

        areas.Sight = TestMapSight.SeeingNoEntity;
        areas.Texels.Invalidate();
        Assert.IsTrue(areas.Update().Texels.HasAny);

        areas.Sight = new TestMapSight([], static _ => false);
        areas.Texels.Invalidate();
        Assert.IsFalse(areas.Update().Texels.HasAny, "An area only remembered isn't shown.");
    }

    [TestMethod]
    public void ALightAura_IsAnArea_OnlyWhenItDoesSomething()
    {
        Assert.AreEqual(Harmful(1), new Areas().With(HarmfulLightId, Centre, 1).Update().At(Centre.X, Centre.Y));
        Assert.IsFalse(new Areas().With(LightOnlyId, Centre, 3).Update().Texels.HasAny);
        Assert.IsFalse(new Areas().WithPulse(LightOnlyId, Centre, 3).Update().Texels.HasAny);
    }

    [TestMethod]
    public void AnAuraThatOnlyGlows_IsDrawn_WithNoEdge()
    {
        var areas = new Areas().With(GlowOnlyId, Centre, 2).Update();

        Assert.IsTrue(areas.Texels.HasAny);
        Assert.AreEqual(Harmful(0), areas.At(Centre.X, Centre.Y));
    }

    [TestMethod]
    public void DrawnTiles_AreTheSeenTilesTheAreasCover()
    {
        var drawn = new Areas().With(HarmfulId, Centre, 2).Update().Texels.DrawnTiles;

        Assert.AreEqual((Centre.X - 2, Centre.X + 3), (drawn.RowMinX(Centre.Y), drawn.RowMaxXExclusive(Centre.Y)));
        Assert.AreEqual((Centre.X, Centre.X + 1), (drawn.RowMinX(Centre.Y - 2), drawn.RowMaxXExclusive(Centre.Y - 2)));
        Assert.AreEqual(drawn.RowMinX(Centre.Y - 3), drawn.RowMaxXExclusive(Centre.Y - 3));
    }

    /// <summary>An edge outside the glow's area still counts for the depth of the tiles at the area's rim.</summary>
    [TestMethod]
    public void TheRimOfTheArea_KnowsTheEdgesPastIt()
    {
        var rimX = Key.Scroll.X + Key.TileColumns + GlowOverscan.Right - 1;
        var areas = new Areas();
        for (var y = 30; y < 42; y++)
        {
            areas.With(HarmfulId, new Vector3Int(rimX - 1, y, 0), 0).With(HarmfulId, new Vector3Int(rimX, y, 0), 0).With(HarmfulId, new Vector3Int(rimX - 2, y, 0), 0);
        }

        Assert.IsFalse(areas.Update().Texels.HasAny, "Nothing of it is in the grid.");

        areas.With(HarmfulId, new Vector3Int(Key.Scroll.X, 36, 0), 0).Update();
        Assert.AreEqual(Harmful(1), areas.At(rimX, 36));
        Assert.AreEqual(Harmful(2), areas.At(rimX - 1, 36));
    }

    [TestMethod]
    public void AnUnchangedFrame_RebuildsNothing_AndAMovedAuraDoes()
    {
        var areas = new Areas().With(HarmfulId, Centre, 2).WithPulse(BeneficialId, Centre, 2).Update();

        areas.Update().Update();
        Assert.AreEqual(1, areas.Texels.BuildCount);

        areas.WithPulse(BeneficialId, new Vector3Int(Centre.X + 1, Centre.Y, 0), 2).Update();
        Assert.AreEqual(2, areas.Texels.BuildCount);

        areas.With(HarmfulId, new Vector3Int(Centre.X + 5, Centre.Y, 0), 1).Update();
        Assert.AreEqual(3, areas.Texels.BuildCount);
    }

    [TestMethod]
    public void ALightCarriedAcrossTheView_RebuildsNothing()
    {
        var areas = new Areas().WithPulse(LightOnlyId, Centre, 3).Update();

        areas.WithPulse(LightOnlyId, new Vector3Int(Centre.X + 1, Centre.Y, 0), 3).Update();

        Assert.AreEqual(1, areas.Texels.BuildCount);
    }

    /// <summary>A source never affects its carrier, so the player's own Toxic Idol is no danger to them; a second idol's area still is.</summary>
    [TestMethod]
    public void AHarmfulAuraThePlayerCarries_IsNotForThem_AndAnothersOfTheSameAuraIsStillHarmful()
    {
        const int PlayerEntityId = 5;
        const int OtherEntityId = 6;
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(100, 100, 3)));
        build.World.PlayerEntityId = PlayerEntityId;
        var idolAura = TestContent.Item(BuiltInItemIds.ToxicIdol).Effects.SelectMany(static effect => effect.Entries).OfType<AuraSourceGrant>().Single().Aura;
        var idolAuraId = build.Context.Auras.Register(idolAura);
        var texels = new MapAreaTexels(new FakeMapView(), TestAuraViews.Of(build.Context));

        void Update(params PulseSourceReach[] pulses) => texels.Update(
            Key,
            TestRegions.Around(Key.Scroll, Key.TileColumns, Key.TileRows),
            TestRegions.Around(Key.Scroll, Key.TileColumns, Key.TileRows, GlowOverscan),
            TestRegions.Around(Key.Scroll, Key.TileColumns, Key.TileRows, GlowOverscan.Plus(MapAreaTexels.ReadMargin)),
            FullMapSight.Instance,
            pulses);

        var own = new PulseSourceReach(idolAuraId, Centre, 16, 0, AuraFalloff.Linear, PlayerEntityId);
        var others = own with { CarrierId = OtherEntityId };

        Update(own);
        Assert.AreEqual(SpriteEffectArea.TexelOf(0, 0, 1, isDrawn: true), texels.TexelAt(Centre.X, Centre.Y));

        Update(others);
        Assert.AreEqual(Harmful(1), texels.TexelAt(Centre.X, Centre.Y), "The same source in another's hands.");

        Update(own, others);
        Assert.AreEqual(SpriteEffectArea.TexelOf(1, 0, 1, isDrawn: true), texels.TexelAt(Centre.X, Centre.Y));
    }

    /// <summary>An immunity gained changes no aura, but turns a harmful area into one that isn't for the player.</summary>
    [TestMethod]
    public void AnImmunityGained_RebuildsTheAreasItChanges()
    {
        const int PlayerEntityId = 5;
        var build = BuiltInTestModules.Build(new Map(new Vector3Int(100, 100, 3)));
        build.World.PlayerEntityId = PlayerEntityId;
        var lavaId = build.Context.Auras.GetId(BuiltInAuraIds.Lava);
        build.Context.AuraField.AddSource(Centre, new AuraSourceComponent(lavaId, power: 4, size: 0));
        var texels = new MapAreaTexels(new FakeMapView(), TestAuraViews.Of(build.Context));

        void Update() => texels.Update(
            Key,
            TestRegions.Around(Key.Scroll, Key.TileColumns, Key.TileRows),
            TestRegions.Around(Key.Scroll, Key.TileColumns, Key.TileRows, GlowOverscan),
            TestRegions.Around(Key.Scroll, Key.TileColumns, Key.TileRows, GlowOverscan.Plus(MapAreaTexels.ReadMargin)),
            FullMapSight.Instance,
            []);

        Update();
        Assert.AreEqual(Harmful(1), texels.TexelAt(Centre.X, Centre.Y));

        TestImmunities.GrantPermanent(build.EcsContext.ComponentManager, PlayerEntityId, BuiltInImmunityIds.Fire);
        Update();
        Assert.AreEqual(SpriteEffectArea.TexelOf(0, 0, 1, isDrawn: true), texels.TexelAt(Centre.X, Centre.Y));
    }
}
