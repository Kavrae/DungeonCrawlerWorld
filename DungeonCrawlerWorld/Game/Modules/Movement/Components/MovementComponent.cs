using Engine.ECS.Properties;
using Engine.Math;
using Game.Modules.Core.Components;

namespace Game.Modules.Movement.Components;

/// <summary>What an entity's movement cooldown was last set by.</summary>
public enum MovementCooldownCause : byte
{
    /// <summary>An ordinary step.</summary>
    Step,

    /// <summary>A dodge, with whatever was left when it was used: the only cooldown another dodge waits for.</summary>
    Dodge,
}

/// <summary>An entity's ability to move through the map.</summary>
/// <remarks>What it does next is written by whoever decides for it, through IntentWriter: one step at a time, taken by MovementSystem once the movement cooldown allows. The cooldown is read and written only through MovementCooldown.</remarks>
/// <cleanupVersion>1</cleanupVersion>
[DescribedComponent]
public partial struct MovementComponent(Vector3Int? targetMapPosition, Vector3Int? nextMapPosition)
{
    /// <summary>The 3D position the entity is pathing toward.</summary>
    [PropertyMeaning(ComponentPropertyMeaningNames.MapPosition)]
    public Vector3Int? TargetMapPosition
    {
        readonly get => PositionOrNull(_targetMapPosition);
        set => _targetMapPosition = value ?? NoPosition;
    }

    /// <summary>The map node to attempt to move to next, as a step toward TargetMapPosition -- separated out to allow delayed/recalculated movement.</summary>
    [PropertyMeaning(ComponentPropertyMeaningNames.MapPosition)]
    public Vector3Int? NextMapPosition
    {
        readonly get => PositionOrNull(_nextMapPosition);
        set => _nextMapPosition = value ?? NoPosition;
    }

    /// <summary>The simulation frame the entity may step again on. Reached (or 0) means it may now.</summary>
    [PropertyMeaning(ComponentPropertyMeaningNames.Frame)]
    public uint CooldownEndsAtFrame { get; set; }

    /// <summary>How long the running cooldown is in all, in frames: what the hotbar's wedge divides by.</summary>
    [PropertyMeaning(ComponentPropertyMeaningNames.Frames)]
    public ushort CooldownTotalFrames { get; set; }

    /// <summary>What set the running cooldown.</summary>
    public MovementCooldownCause CooldownCause { get; set; }

    /// <summary>The last simulation frame a windup holds the entity still on, beside whatever cooldown its last step left; 0 when none does. What is left of an interrupted windup still holds.</summary>
    [PropertyMeaning(ComponentPropertyMeaningNames.Frame)]
    public uint HeldByWindupUntilFrame { get; set; }

    /// <summary>Whether NextMapPosition is a dodge's own step, already paid for by the dodge: it is taken at once, over the running cooldown.</summary>
    public bool IsNextStepPaid { get; set; }

    /// <summary>Held as a sentinel position rather than a Vector3Int?, which pays 4 bytes of padding for its flag -- the same trick TransformComponent.UnplacedOn already uses for "not on the map".</summary>
    private Vector3Int _targetMapPosition = targetMapPosition ?? NoPosition;

    /// <inheritdoc cref="_targetMapPosition"/>
    private Vector3Int _nextMapPosition = nextMapPosition ?? NoPosition;

    /// <summary>The position that means "none": far outside any map, since every small coordinate is a real tile.</summary>
    private static readonly Vector3Int NoPosition = new(TransformComponent.UnplacedCoordinate, TransformComponent.UnplacedCoordinate, 0);

    private static Vector3Int? PositionOrNull(Vector3Int position) => position.X == TransformComponent.UnplacedCoordinate ? null : position;
}
