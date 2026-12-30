namespace Game.Blueprints;

/// <summary>What a class gives the player who chose it first, on reaching a floor: a choice among other classes, or all of them at once.</summary>
/// <remarks>
/// Read by ClassAdvancement, and only from the first class the player chose. The choices are the class's own Subclasses, when
/// OffersSubclasses, every starting class, when OffersStartingClasses, and Group, less what the player already holds for good.
/// </remarks>
/// <param name="Floor">The floor it applies from; one rule a floor. It waits for as long as it isn't taken, or its Group isn't held far enough, unless it IsForEachFloor.</param>
public sealed record ClassAdvancementRule(int Floor)
{
    /// <summary>The floor the first class is chosen on: no crawler has a class before it.</summary>
    public const int FirstClassFloor = 2;

    /// <summary>The floor a subclass is chosen on, unless a class's own rules say otherwise.</summary>
    public const int SubclassFloor = 6;

    /// <summary>The rules of a class that names none: a subclass on SubclassFloor.</summary>
    public static IReadOnlyList<ClassAdvancementRule> Default { get; } = [new(SubclassFloor) { OffersSubclasses = true }];

    /// <summary>Whether every choice is granted at once, rather than one the player picks.</summary>
    public bool IsAutomatic { get; init; }

    /// <summary>Whether the class's own Subclasses are among the choices.</summary>
    public bool OffersSubclasses { get; init; }

    /// <summary>Whether every starting class is among the choices.</summary>
    public bool OffersStartingClasses { get; init; }

    /// <summary>Whether it applies again on every floor from Floor on, each time giving a class that is lost when that floor ends.</summary>
    /// <remarks>An offer not taken lapses with its floor. The class can have no other rule from Floor on, since an offer is named by its floor.</remarks>
    public bool IsForEachFloor { get; init; }

    /// <summary>How likely each feature of a class lost at a floor's end is to stay for good, from 0 to 1; only for a rule that IsForEachFloor.</summary>
    public float FeatureKeepChance { get; init; }

    /// <summary>Further classes to choose from, by Guid; one the player holds isn't offered.</summary>
    public IReadOnlyList<Guid> Group { get; init; } = [];

    /// <summary>How many of Group the player must hold before the rule applies.</summary>
    public int RequiredGroupHeld { get; init; }
}
