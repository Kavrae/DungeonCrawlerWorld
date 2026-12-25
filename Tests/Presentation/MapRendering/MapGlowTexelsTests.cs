using Engine.Tiles;
using Engine.Events;
using Engine.Math;
using Game.Modules.Auras;
using Game.Modules.Auras.Components;
using Game.Terrain;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using Tests.UIEngine.TileMaps;
using UIEngine.TileMaps;

namespace Tests.Presentation.MapRendering;

[TestClass]
public sealed class MapGlowTexelsTests
{
    private const byte OrangeAuraId = 0;
    private static readonly AuraDefinition OrangeAura = new(new Guid("00000000-0000-0000-0000-0000000000c1"), "Orange", Color.Orange);
    private static readonly MapImageKey Key = new(new Point(20, 30), TileColumns: 10, TileRows: 6, TileSize: new Point(32, 32), Projection: ThreeQuarterTestView.Projection, MapLayer: 0);

    private static readonly TileOverscan Margin = MapGlowTexels.OverscanFor(ThreeQuarterTestView.ReachBox);

    private static TileRegion GlowAreaOf(MapImageKey key) =>
        TestRegions.Around(key.Scroll, key.TileColumns, key.TileRows, MapGlowTexels.OverscanFor(ThreeQuarterTestView.ReachBox));

    private static Color GridTexel(MapGlowTexels texels, int column, int row) => texels.TexelAt(Key.Scroll.X + column, Key.Scroll.Y + row);

    private static (AuraField Field, MapGlowTexels Texels) Build(float glowOpacityMultiplier = 0.5f)
    {
        var auras = new AuraCatalog();
        auras.Register(OrangeAura with { GlowOpacityMultiplier = glowOpacityMultiplier });
        var world = TestWorlds.Create(new Map(new Vector3Int(100, 100, 1)));
        var field = new AuraField(world, world, new TerrainRegistry(), auras, new EventBus());
        return (field, new MapGlowTexels(new FakeMapView(), new AuraGlowBlend(TestAuraViews.Over(field, auras))));
    }

    [TestMethod]
    public void Covers_TheGridAndTheMarginOnEverySide()
    {
        var (_, texels) = Build();

        texels.Build(GlowAreaOf(Key), 0, []);

        Assert.AreEqual(Key.TileColumns + Margin.Left + Margin.Right, texels.Width);
        Assert.AreEqual(Key.TileRows + Margin.Above + Margin.Below, texels.Height);
    }

    /// <summary>A pulse source -- an aura carried by something that can move, never in the field -- glows as a field source of the same power and reach would.</summary>
    [TestMethod]
    public void APulseSource_GlowsAsAFieldSourceOfTheSamePowerAndReach()
    {
        var center = new Vector3Int(Key.Scroll.X + 3, Key.Scroll.Y + 2, 0);
        var (field, fieldTexels) = Build();
        field.AddSource(center, new AuraSourceComponent(OrangeAuraId, power: 8, size: 2));
        fieldTexels.Build(GlowAreaOf(Key), 0, []);
        var (_, pulseTexels) = Build();

        pulseTexels.Build(GlowAreaOf(Key), 0, [new PulseSourceReach(OrangeAuraId, center, 8, 2, AuraFalloff.Linear, CarrierId: 1)]);

        for (var row = -1; row <= 5; row++)
        {
            for (var column = 0; column <= 6; column++)
            {
                Assert.AreEqual(GridTexel(fieldTexels, column, row), GridTexel(pulseTexels, column, row), $"Texel {column},{row}.");
            }
        }
    }

    /// <summary>Where the field and a pulse source of one aura overlap, the stronger glows: strongest wins, as it applies.</summary>
    [TestMethod]
    public void AFieldSourceAndAPulseSourceOfOneAura_GlowAtTheStronger()
    {
        var tile = new Vector3Int(Key.Scroll.X + 3, Key.Scroll.Y + 2, 0);
        var (field, texels) = Build();
        field.AddSource(tile, new AuraSourceComponent(OrangeAuraId, power: 2, size: 0));

        texels.Build(GlowAreaOf(Key), 0, [new PulseSourceReach(OrangeAuraId, tile, 6, 0, AuraFalloff.Linear, CarrierId: 1)]);

        Assert.AreEqual(Color.Orange * (6f / MapGlowTexels.FullGlowPower * 0.5f), GridTexel(texels, 3, 2));
    }

    /// <summary>The colour the glow overlay used to draw over the tile: the aura's colour times its capped power's share, times its opacity multiplier (half by default).</summary>
    [TestMethod]
    public void GlowingTile_IsItsColourPremultipliedByItsStrength()
    {
        var (field, texels) = Build();
        field.AddSource(new Vector3Int(Key.Scroll.X + 3, Key.Scroll.Y + 2, 0), new AuraSourceComponent(OrangeAuraId, power: 4, size: 0));

        texels.Build(GlowAreaOf(Key), 0, []);

        Assert.AreEqual(Color.Orange * (4f / MapGlowTexels.FullGlowPower * 0.5f), GridTexel(texels, 3, 2));
    }

    [TestMethod]
    public void PowerPastFull_GlowsNoBrighter()
    {
        var (field, texels) = Build();
        field.AddSource(new Vector3Int(Key.Scroll.X + 3, Key.Scroll.Y + 2, 0), new AuraSourceComponent(OrangeAuraId, power: 20, size: 0));

        texels.Build(GlowAreaOf(Key), 0, []);

        Assert.AreEqual(Color.Orange * 0.5f, GridTexel(texels, 3, 2));
    }

    [TestMethod]
    public void MoreOpaqueAura_GlowsAtItsOwnOpacity()
    {
        var (field, texels) = Build(glowOpacityMultiplier: 0.75f);
        field.AddSource(new Vector3Int(Key.Scroll.X + 3, Key.Scroll.Y + 2, 0), new AuraSourceComponent(OrangeAuraId, power: 4, size: 0));

        texels.Build(GlowAreaOf(Key), 0, []);

        Assert.AreEqual(Color.Orange * (4f / MapGlowTexels.FullGlowPower * 0.75f), GridTexel(texels, 3, 2));
    }

    [TestMethod]
    public void GlowOpacity_NeverPastFullyOpaque()
    {
        var (field, texels) = Build(glowOpacityMultiplier: 5f);
        field.AddSource(new Vector3Int(Key.Scroll.X + 3, Key.Scroll.Y + 2, 0), new AuraSourceComponent(OrangeAuraId, power: 8, size: 0));

        texels.Build(GlowAreaOf(Key), 0, []);

        Assert.AreEqual(Color.Orange, GridTexel(texels, 3, 2));
    }

    [TestMethod]
    public void WhereNoAuraReaches_IsTransparent()
    {
        var (field, texels) = Build();
        field.AddSource(new Vector3Int(Key.Scroll.X + 3, Key.Scroll.Y + 2, 0), new AuraSourceComponent(OrangeAuraId, power: 8, size: 0));

        texels.Build(GlowAreaOf(Key), 0, []);

        Assert.AreEqual(Color.Transparent, GridTexel(texels, 5, 2));
    }

    /// <summary>A sprite anchored in the overscan just outside the grid reads the glow of the tile it stands on.</summary>
    [TestMethod]
    public void TileOutsideTheGrid_InTheMargin_HasItsGlow()
    {
        var (field, texels) = Build();
        field.AddSource(new Vector3Int(Key.Scroll.X - 2, Key.Scroll.Y + Key.TileRows + 1, 0), new AuraSourceComponent(OrangeAuraId, power: 8, size: 0));

        texels.Build(GlowAreaOf(Key), 0, []);

        Assert.AreNotEqual(Color.Transparent, GridTexel(texels, -2, Key.TileRows + 1));
    }

    [TestMethod]
    public void OffTheMap_IsTransparent()
    {
        var (_, texels) = Build();

        texels.Build(GlowAreaOf(Key with { Scroll = new Point(-5, -5) }), 0, []);

        Assert.AreEqual(Color.Transparent, texels.TexelAt(-5, -5));
    }
}
