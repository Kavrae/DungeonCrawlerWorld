using Engine.ECS.Components;
using Game.Blueprints;
using Game.Modules.Class.Components;
using Game.Modules.Race.Components;

namespace Game.Spawning;

/// <summary>What an entity counts as right now: its races, its classes and how many parts were applied to it since it spawned.</summary>
/// <remarks>Equal for as long as nothing is applied to the entity, so a view that shows its name, races or classes compares this to know when to read them again.</remarks>
public readonly record struct EntityHeritage(ushort Race1, ushort Race2, ushort Class1, ushort Class2, int AppliedPartCount)
{
    public static EntityHeritage Of(ComponentManager componentManager, int entityId)
    {
        componentManager.GetPackedPool<RaceSlotsComponent>().TryGetReadonly(entityId, out var races);
        componentManager.GetPackedPool<ClassSlotsComponent>().TryGetReadonly(entityId, out var classes);
        return new EntityHeritage(races.Race1, races.Race2, classes.Class1, classes.Class2, componentManager.GetMultiPool<AppliedBlueprintComponent>().CountForEntity(entityId));
    }

    /// <summary>The names of the entity's races, first race first ("Goblin, Human"), or null when it has none.</summary>
    public string? RaceNames(BlueprintRegistry definitions) => NamesOf(definitions, Race1, Race2);

    /// <summary>The names of the entity's classes, first class first ("Engineer, Tank"), or null when it has none.</summary>
    public string? ClassNames(BlueprintRegistry definitions) => NamesOf(definitions, Class1, Class2);

    private static string? NamesOf(BlueprintRegistry definitions, ushort firstId, ushort secondId)
    {
        var first = definitions.TryGet(firstId, out var firstDefinition) ? firstDefinition.Name : null;
        var second = definitions.TryGet(secondId, out var secondDefinition) ? secondDefinition.Name : null;
        return first is null || second is null ? first ?? second : $"{first}, {second}";
    }
}
