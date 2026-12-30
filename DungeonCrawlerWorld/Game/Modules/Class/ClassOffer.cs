namespace Game.Modules.Class;

/// <summary>A choice of one class the player can make now (ClassAdvancement.Offers).</summary>
/// <param name="Floor">The floor that made the offer, which names it: there is one a floor.</param>
/// <param name="ClassIds">What can be chosen, as BlueprintRegistry class ids; never empty.</param>
/// <param name="IsForThisFloorOnly">Whether the class chosen is lost when the floor ends, as the offer is.</param>
public readonly record struct ClassOffer(int Floor, IReadOnlyList<ushort> ClassIds, bool IsForThisFloorOnly = false);
