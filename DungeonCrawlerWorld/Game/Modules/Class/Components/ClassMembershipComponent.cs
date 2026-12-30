using Engine.ECS.Properties;

namespace Game.Modules.Class.Components;

/// <summary>Where a class an entity holds came from -- what removes it again, and whose name a grant it makes is attributed to.</summary>
/// <cleanupVersion>1</cleanupVersion>
public enum ClassGrantKind : byte
{
    /// <summary>Built in at spawn, from a class blueprint an entity was spawned from.</summary>
    Spawn,

    /// <summary>Gained by reaching a floor: the first class, a subclass, another of a group (ClassAdvancement).</summary>
    Advancement,

    /// <summary>Granted by an achievement.</summary>
    Achievement,

    /// <summary>Held for this floor only.</summary>
    TemporaryForFloor,

    /// <summary>Applied outside the entity's own advancement: from Admin Mode, or by a system that applies a blueprint.</summary>
    Direct,
}

/// <summary>One class the player gained since spawning, permanent or not.</summary>
/// <remarks>
/// A MultiComponentPool entry per class, written only through ClassGrants. The player can hold any number, some for one
/// floor only, and how and in what order each was gained matters later (a subclass derives from the first class chosen),
/// which ClassSlotsComponent can't express. An NPC holds none: its classes are all in its slots. Sparse, since one entity
/// in the world has any.
/// </remarks>
[DescribedComponent]
public partial struct ClassMembershipComponent(ushort classId, ClassGrantKind grantedBy, byte acquisitionOrder, ushort expiresAfterFloor = ClassMembershipComponent.Permanent, ushort advancementFloor = 0)
{
    /// <summary>The ExpiresAfterFloor of a membership that never expires on its own.</summary>
    public const ushort Permanent = 0;

    [PropertyMeaning(GamePropertyMeanings.BlueprintId)]
    [ReadOnlyProperty]
    public ushort ClassId { get; init; } = classId;

    public ClassGrantKind GrantedBy { get; init; } = grantedBy;

    /// <summary>Where this class sits in the order the entity acquired its classes -- what a subclass derives from, since a later class can depend on an earlier one.</summary>
    public byte AcquisitionOrder { get; init; } = acquisitionOrder;

    /// <summary>The floor after which this class is removed, or Permanent.</summary>
    [PropertyMeaning(GamePropertyMeanings.Floor)]
    public ushort ExpiresAfterFloor { get; init; } = expiresAfterFloor;

    /// <summary>The floor whose offer or automatic rule gave this class, whether for good or for that floor; 0 for a class gained any other way. While it is held, that floor's offer counts as taken.</summary>
    public ushort AdvancementFloor { get; init; } = advancementFloor;

    public readonly bool IsPermanent => ExpiresAfterFloor == Permanent;

    /// <summary>Whether the end of floor takes it.</summary>
    public readonly bool EndsWith(int floor) => !IsPermanent && ExpiresAfterFloor <= floor;

    /// <summary>Whether a class held until expiresAfterFloor is held for longer than this one.</summary>
    public readonly bool IsOutlastedBy(ushort expiresAfterFloor) => !IsPermanent && (expiresAfterFloor == Permanent || expiresAfterFloor > ExpiresAfterFloor);
}
