using Engine.Math;
using Game.Modules.Actions.Effects;
using Game.World;

namespace Game.Modules.Actions;

/// <summary>What makes an action or item a dodge -- what it does, never which Guid it has -- and the rule a dodge's step keeps.</summary>
/// <remarks>
/// A dodge is anything whose own effects hold a DodgeActivation: today's Dodge, an enhanced dodge an NPC starts with,
/// one the player learns, a race's override of Dodge. Presentation asks this of the armed action's effective definition
/// (ActionStateView.TryGetEffectiveAction) to offer the dodge's step tiles and WASD confirm. A dodge steps one tile: its
/// targeting's MaximumRange is its step, and a longer step isn't built yet (DodgeFootprint), so a dodge declaring one is
/// refused rather than silently stepping less than it says. ProblemsOf is that rule for one definition; EnsureValid runs
/// it over the build's content beside ToggleContentValidation.
/// </remarks>
public static class Dodges
{
    /// <summary>How far a dodge steps, in tiles: the only step length built.</summary>
    public const int StepTiles = 1;

    /// <summary>Whether definition is a dodge: one of its own effects' entries is a DodgeActivation.</summary>
    public static bool IsDodge(ActivatableDefinition definition)
    {
        var effects = definition.Effects;
        for (var effectIndex = 0; effectIndex < effects.Count; effectIndex++)
        {
            var entries = effects[effectIndex].Entries;
            for (var entryIndex = 0; entryIndex < entries.Count; entryIndex++)
            {
                if (entries[entryIndex] is DodgeActivation)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>The step a dodge aimed in direction takes: direction itself when canStep allows it, else the nearest of the eight directions to either side of it, one that isn't hazardous before one that is; false when all three are blocked.</summary>
    /// <remarks>
    /// A dodge turns at most one direction, so one aimed south goes south-east or south-west and never east or west. A
    /// hazard decides only between the two sides: a dodge aimed at one goes there, and one whose only open side is
    /// hazardous takes it.
    /// </remarks>
    /// <param name="direction">One tile along either axis or both.</param>
    /// <param name="triesClockwiseFirst">Which side is taken when both are open and both or neither are hazardous, clockwise as seen with y pointing down.</param>
    /// <param name="isHazardous">Whether a step enters hazardous terrain (EntersHazardousTerrain); asked only of a side canStep allows.</param>
    public static bool TryChooseStep(Vector3Int direction, bool triesClockwiseFirst, Func<Vector3Int, bool> canStep, Func<Vector3Int, bool> isHazardous, out Vector3Int step)
    {
        step = direction;
        if (canStep(step))
        {
            return true;
        }

        step = TurnedOneDirection(direction, triesClockwiseFirst);
        var isFirstSideOpen = canStep(step);
        if (isFirstSideOpen && !isHazardous(step))
        {
            return true;
        }

        var otherSide = TurnedOneDirection(direction, !triesClockwiseFirst);
        if (canStep(otherSide) && (!isFirstSideOpen || !isHazardous(otherSide)))
        {
            step = otherSide;
            return true;
        }

        return isFirstSideOpen;
    }

    /// <summary>Whether stepping the footprint at position one tile in direction puts it on any tile of hazardous terrain (TerrainRegistry.IsHazardous) it wasn't already on, as a terrain contact counts stepping on.</summary>
    public static bool EntersHazardousTerrain(World.World world, Vector3Int position, Vector2Byte size, Vector3Int direction)
    {
        if (Map.TerrainLayerFor(position.Z) is not { } terrainLayer)
        {
            return false;
        }

        var destination = position + direction;
        for (var x = destination.X; x < destination.X + size.X; x++)
        {
            for (var y = destination.Y; y < destination.Y + size.Y; y++)
            {
                var wasCovered = x >= position.X && x < position.X + size.X && y >= position.Y && y < position.Y + size.Y;
                if (!wasCovered && world.Terrain.IsHazardous(world.Map.GetTerrain(x, y, terrainLayer).TypeId))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static Vector3Int TurnedOneDirection(Vector3Int direction, bool isClockwise) => isClockwise
        ? new Vector3Int(System.Math.Sign(direction.X - direction.Y), System.Math.Sign(direction.X + direction.Y), 0)
        : new Vector3Int(System.Math.Sign(direction.X + direction.Y), System.Math.Sign(direction.Y - direction.X), 0);

    /// <summary>The dodge rule definition breaks, as a sentence naming heldBy; none for one that isn't a dodge or steps one tile.</summary>
    public static IReadOnlyList<string> ProblemsOf(ActivatableDefinition definition, string heldBy) =>
        IsDodge(definition) && definition.ActivatorOrNone is { } activator && activator.Targeting.MaximumRange > StepTiles
            ? [$"{heldBy} is a dodge with a range of {activator.Targeting.MaximumRange}: a dodge steps {StepTiles} tile, and longer steps aren't built yet. Set its range to {StepTiles}."]
            : [];

    /// <exception cref="InvalidOperationException">A dodge declares a step longer than one tile, naming it.</exception>
    internal static void EnsureValid(GameModuleContext context)
    {
        foreach (var action in context.Actions.Definitions)
        {
            ThrowFirst(ProblemsOf(action, $"Action '{action.Name}'"));
        }

        foreach (var item in context.Items.Definitions)
        {
            ThrowFirst(ProblemsOf(item, $"Item '{item.Name}'"));
        }
    }

    private static void ThrowFirst(IReadOnlyList<string> problems)
    {
        if (problems.Count > 0)
        {
            throw new InvalidOperationException(problems[0]);
        }
    }
}
