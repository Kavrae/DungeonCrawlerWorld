using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Game.Blueprints;
using Game.Modules.Class;
using Game.Modules.Class.Components;
using Game.Modules.Race.Components;

namespace Game.Spawning;

/// <summary>What an entity counts as right now: its races, the classes in its slots and the parts applied to it since it spawned.</summary>
/// <param name="AppliedPartsSignature">A number that differs when the parts, or their order, do.</param>
/// <remarks>Equal for as long as nothing is applied to the entity or taken from it, so a view that shows its name, races or classes compares this to know when to read them again.</remarks>
public readonly record struct EntityHeritage(ushort Race1, ushort Race2, ushort Class1, ushort Class2, ulong AppliedPartsSignature)
{
    public static EntityHeritage Of(ComponentManager componentManager, int entityId)
    {
        componentManager.GetPackedPool<RaceSlotsComponent>().TryGetReadonly(entityId, out var races);
        componentManager.GetPackedPool<ClassSlotsComponent>().TryGetReadonly(entityId, out var classes);
        return new EntityHeritage(races.Race1, races.Race2, classes.Class1, classes.Class2, SignatureOf(componentManager.GetMultiPool<AppliedBlueprintComponent>(), entityId));
    }

    /// <summary>Each part's id and order mixed together and summed, since the pool hands parts back in no fixed order.</summary>
    private static ulong SignatureOf(MultiComponentPool<AppliedBlueprintComponent> appliedParts, int entityId)
    {
        var signature = 0ul;
        for (var denseIndex = appliedParts.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = appliedParts.GetNextDenseIndex(denseIndex))
        {
            ref readonly var part = ref appliedParts.GetReadonlyByDenseIndex(denseIndex);
            var mixed = (((ulong)part.BlueprintId << 16) | part.Order) + 1;
            mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9;
            mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EB;
            signature += mixed ^ (mixed >> 31);
        }

        return signature;
    }

    /// <summary>The names of the entity's races, first race first ("Goblin, Human"), or null when it has none.</summary>
    public string? RaceNames(BlueprintRegistry definitions) => NamesOf(definitions, [Race1, Race2]);

    /// <summary>The names of every class entityId holds, first gained first ("Engineer, Tank"), or null when it has none.</summary>
    public static string? ClassNamesOf(ComponentManager componentManager, int entityId, BlueprintRegistry definitions)
    {
        var classIds = new List<ushort>();
        ClassQueries.CopyTo(componentManager.GetPackedPool<ClassSlotsComponent>(), componentManager.GetMultiPool<ClassMembershipComponent>(), entityId, classIds);
        return NamesOf(definitions, classIds);
    }

    private static string? NamesOf(BlueprintRegistry definitions, IEnumerable<ushort> ids)
    {
        var names = ids.Where(id => definitions.TryGet(id, out _)).Select(id => definitions.Get(id).Name).ToList();
        return names.Count == 0 ? null : string.Join(", ", names);
    }
}
