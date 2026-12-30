namespace Game.Modules.Class;

/// <summary>Why an entity can't gain a class (ClassGrants.RefusalOf).</summary>
public enum ClassGrantRefusal : byte
{
    /// <summary>It can.</summary>
    None,

    /// <summary>What was asked for is no class and brings none.</summary>
    NotAClass,

    /// <summary>It holds the class for at least as long already.</summary>
    AlreadyHeld,

    /// <summary>It is an NPC, and the classes it would hold are more than ClassSlotsComponent.MaximumClasses.</summary>
    NpcClassLimit,

    /// <summary>It is a crawler, the player included, and the floor is before ClassAdvancementRule.FirstClassFloor.</summary>
    BeforeFirstClassFloor,

    /// <summary>It is an NPC, whose classes are all for good.</summary>
    TemporaryForNpc,
}
