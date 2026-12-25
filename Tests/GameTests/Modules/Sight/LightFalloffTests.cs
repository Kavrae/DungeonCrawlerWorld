using Game.Modules.Auras;
using Game.Modules.Sight;

namespace Tests.GameTests.Modules.Sight;

[TestClass]
public sealed class LightFalloffTests
{
    private static float LevelAt(int power, int radius, int distance)
    {
        var units = new LightFalloff().UnitsByDistanceSquared(power, radius);
        var distanceSquared = distance * distance;
        return distanceSquared < units.Length ? Math.Min(1f, units[distanceSquared] / (float)(LightField.FullLightPower * LightFalloff.UnitsPerPower)) : 0f;
    }

    [TestMethod]
    [DataRow(8, 5, new[] { 0.92f, 0.73f, 0.51f, 0.31f, 0.17f, 0.07f }, DisplayName = "Wall torch")]
    [DataRow(8, 3, new[] { 0.90f, 0.66f, 0.39f, 0.17f, 0.04f, 0f }, DisplayName = "Lava")]
    [DataRow(4, 4, new[] { 0.46f, 0.35f, 0.23f, 0.13f, 0.05f, 0.01f }, DisplayName = "Crawler's Light")]
    public void ALight_FadesAlongARow_AsPlanned(int power, int size, float[] levels)
    {
        for (var distance = 1; distance <= levels.Length; distance++)
        {
            Assert.AreEqual(levels[distance - 1], LevelAt(power, size + AuraDefinition.DefaultLightExtension, distance), 0.0061f, $"{distance} tiles away");
        }
    }

    [TestMethod]
    public void StrengthAt_IsWhatTheTablesHold_AndNothingPastTheRadius()
    {
        var units = new LightFalloff().UnitsByDistanceSquared(8, 6);
        for (var distanceSquared = 0; distanceSquared < units.Length; distanceSquared++)
        {
            Assert.AreEqual(units[distanceSquared] / (float)(8 * LightFalloff.UnitsPerPower), LightFalloff.StrengthAt(distanceSquared, 6), 0.5f / (8 * LightFalloff.UnitsPerPower) + 0.0001f);
        }

        Assert.AreEqual(0f, LightFalloff.StrengthAt(37f, 6));
        Assert.AreEqual(1f, LightFalloff.StrengthAt(0f, 0));
    }

    [TestMethod]
    public void ALight_IsFullAtItsSource_FadesAllTheWay_AndIsExactlyNothingAtItsRadius()
    {
        for (var radius = 1; radius <= 12; radius++)
        {
            var units = new LightFalloff().UnitsByDistanceSquared(8, radius);

            Assert.AreEqual(8 * LightFalloff.UnitsPerPower, units[0]);
            Assert.AreEqual((radius * radius) + 1, units.Length);
            Assert.AreEqual(0, units[radius * radius]);
            for (var distanceSquared = 1; distanceSquared < units.Length; distanceSquared++)
            {
                Assert.IsLessThanOrEqualTo(units[distanceSquared - 1], units[distanceSquared]);
            }
        }
    }

    [TestMethod]
    public void ALightOfNoReach_LightsItsOwnTileAlone()
    {
        var units = new LightFalloff().UnitsByDistanceSquared(8, 0);

        Assert.AreEqual(1, units.Length);
        Assert.AreEqual(8 * LightFalloff.UnitsPerPower, units[0]);
    }

    /// <summary>The power and size of each light the game ships, and how many tiles along a row it was seen at before light left the aura's own falloff.</summary>
    [TestMethod]
    [DataRow(8, 5, 5, DisplayName = "Wall torch")]
    [DataRow(8, 3, 3, DisplayName = "Lava")]
    [DataRow(8, 4, 4, DisplayName = "Lantern")]
    [DataRow(16, 4, 4, DisplayName = "Torch")]
    [DataRow(4, 4, 4, DisplayName = "Crawler's Light")]
    public void EveryShippedLight_IsSeenAsFarAlongARow_AsTheAuraReaches(int power, int size, int seenTiles) =>
        Assert.IsGreaterThanOrEqualTo(LightField.DefaultSeenLightLevel, LevelAt(power, size + AuraDefinition.DefaultLightExtension, seenTiles));
}
