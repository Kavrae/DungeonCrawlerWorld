using Game.Modules.Sight;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;

namespace Tests.Presentation.MapRendering;

[TestClass]
public sealed class MapLightTexelsTests
{
    private const float SeenLevel = LightField.DefaultSeenLightLevel;

    [TestMethod]
    public void AFullyLitTile_IsDrawnAsIs()
    {
        Assert.AreEqual(Color.White, MapLightTexels.TexelOf(MapTileSight.FullyLit, SeenLevel));
    }

    [TestMethod]
    public void AnUnexploredTile_IsBlack_AndClear()
    {
        Assert.AreEqual(Color.Transparent, MapLightTexels.TexelOf(MapTileSight.Unexplored, SeenLevel));
    }

    [TestMethod]
    public void ARememberedTile_IsAFixedGrey_WithNoColour()
    {
        var texel = MapLightTexels.TexelOf(MapTileSight.Remembered, SeenLevel);

        Assert.AreEqual(0, texel.A, "No alpha: the effect greys a remembered tile's colours.");
        Assert.AreEqual(texel.R, texel.G);
        Assert.AreEqual(texel.R, texel.B);
        Assert.AreEqual(MapLightTexels.RememberedBrightness, texel.R / 255f, 1f / 255f);
    }

    [TestMethod]
    public void TheDimmestSeenTile_StillReads_AndBrighterThanMemory()
    {
        var dimmest = MapLightTexels.TexelOf(new MapTileSight(MapTileSightState.Seen, SeenLevel, Color.White), SeenLevel);
        var remembered = MapLightTexels.TexelOf(MapTileSight.Remembered, SeenLevel);

        Assert.AreEqual(255, dimmest.A, "A seen tile keeps its colours.");
        Assert.AreEqual(MapLightTexels.MinimumSeenBrightness, dimmest.R / 255f, 1f / 255f);
        Assert.IsGreaterThan(remembered.R, dimmest.R);
    }

    [TestMethod]
    public void MoreLight_IsBrighter()
    {
        var half = MapLightTexels.TexelOf(new MapTileSight(MapTileSightState.Seen, 0.5f, Color.White), SeenLevel);
        var dimmest = MapLightTexels.TexelOf(new MapTileSight(MapTileSightState.Seen, SeenLevel, Color.White), SeenLevel);

        Assert.IsGreaterThan(dimmest.R, half.R);
        Assert.IsLessThan(255, (int)half.R);
    }

    [TestMethod]
    public void ColouredLight_LeansTheTile_TowardItsColour_ButOnlyPartWay()
    {
        var texel = MapLightTexels.TexelOf(new MapTileSight(MapTileSightState.Seen, 1f, new Color(255, 128, 0)), SeenLevel);

        Assert.AreEqual(255, texel.R);
        Assert.IsLessThan(255, (int)texel.B);
        Assert.IsGreaterThan(0, (int)texel.B, "The tint leans only part of the way.");
        Assert.AreEqual(255f * (1f - MapLightTexels.LightTintStrength), texel.B, 1f, "The tint leans LightTintStrength of the way.");
    }
}
