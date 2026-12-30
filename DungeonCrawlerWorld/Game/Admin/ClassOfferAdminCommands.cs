using Game.Blueprints;
using Game.Modules.Class;
using Game.World;

namespace Game.Admin;

/// <summary>One open class offer, as an admin command names it.</summary>
public readonly record struct ClassOfferChoices(int Floor, IReadOnlyList<BlueprintChoice> Classes, bool IsForThisFloorOnly);

/// <summary>Admin Mode's way to take a class offer, until there is a window for it.</summary>
public sealed class ClassOfferAdminCommands(ClassAdvancement classAdvancement, BlueprintRegistry definitions, IPlayerQuery playerQuery)
{
    /// <summary>Every class offer open to entityId (ClassAdvancement.Offers); empty for anyone but the player.</summary>
    public IReadOnlyList<ClassOfferChoices> OffersTo(int entityId) =>
        entityId != playerQuery.PlayerEntityId
            ? []
            : [.. classAdvancement.Offers().Select(offer => new ClassOfferChoices(offer.Floor, [.. offer.ClassIds.Select(classId => new BlueprintChoice(classId, definitions.Get(classId).Name))], offer.IsForThisFloorOnly))];

    /// <inheritdoc cref="ClassAdvancement.Take"/>
    public bool Take(int floor, ushort classId) => classAdvancement.Take(floor, classId);
}
