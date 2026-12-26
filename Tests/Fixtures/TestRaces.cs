using Game.Blueprints;
using Game.Modules.Health;
using Game.Modules.Health.Components;

namespace Tests.Fixtures;

/// <summary>Bodies for test races whose anatomy doesn't matter to the test.</summary>
internal static class TestRaces
{
    /// <summary>A race of one vital part, the least a race can have.</summary>
    public static RaceFacet OnePart(float maximumHealth = 10f) =>
        new([new BodyPartTemplate("Body", BodyPartType.Torso, 0f, maximumHealth, IsVital: true)]);
}
