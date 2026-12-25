using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.Text;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Modules.ItemPiles;
using Game.Blueprints;

namespace Game.Spawning;

/// <summary>What an entity is called and how it describes itself: its own DisplayTextComponent when it has one, else what its blueprint calls it.</summary>
/// <remarks>
/// An entity's name and description come from its blueprint's EntityAppearance (BlueprintRegistry.NameFor),
/// shared by every entity of that blueprint rather than written to each one -- so a DisplayTextComponent
/// means "this one entity is called something its blueprint would not call it", such as a container
/// renamed by ContainerDestructionSystem. The class names and name suffixes of parts applied to it after it
/// spawned (EntityFactory.Apply) follow its blueprint's name, unless the blueprint names it outright. The
/// same resolution serves an entity that has never been built, since it reads the spawn record rather
/// than anything a build writes. A blueprint that shows the only item it holds (AppearanceFacet.ShowsOnlyItemHeld:
/// an item pile) is called and described as that item while it holds one.
/// </remarks>
/// <cleanupVersion>1</cleanupVersion>
public sealed class EntityNaming(
    PackedComponentPool<DisplayTextComponent> displayTexts,
    DirectComponentPool<SpawnRecordComponent> spawnRecords,
    BlueprintRegistry creatures,
    MultiComponentPool<AppliedBlueprintComponent> appliedParts,
    ItemPileContents pileContents)
{
    /// <summary>What an entity is called when neither it nor its blueprint names it.</summary>
    public const string UnknownName = "Unknown";


    /// <summary>Builds one from a ComponentManager, for callers that hold the manager rather than the pools.</summary>
    public static EntityNaming For(ComponentManager componentManager, BlueprintRegistry creatures, ItemCatalog items)
    {
        ArgumentNullException.ThrowIfNull(componentManager);

        return new EntityNaming(
            componentManager.GetPackedPool<DisplayTextComponent>(),
            componentManager.GetDirectPool<SpawnRecordComponent>(),
            creatures,
            componentManager.GetMultiPool<AppliedBlueprintComponent>(),
            new ItemPileContents(componentManager, items));
    }

    /// <summary>The entity's name, or fallback when nothing names it.</summary>
    public string NameOf(int entityId, string fallback = UnknownName) =>
        TryGetName(entityId, out var name) ? name : fallback;

    /// <summary>The entity's name, or false when nothing names it.</summary>
    public bool TryGetName(int entityId, out string name)
    {
        if (displayTexts.TryGetReadonly(entityId, out var displayText) && !string.IsNullOrEmpty(displayText.Name))
        {
            name = displayText.Name;
            return true;
        }

        if (TryGetOnlyItemShown(entityId, out var item))
        {
            name = item.Name;
            return true;
        }

        if (spawnRecords.TryGetReadonly(entityId, out var record) && BlueprintName(record, entityId) is { Length: > 0 } creatureName)
        {
            name = creatureName;
            return true;
        }

        name = string.Empty;
        return false;
    }

    /// <summary>The item entityId is named and described as, because its blueprint shows the only item it holds and it holds one; false for everything else.</summary>
    /// <remarks>It changes as the contents do, so whatever keeps a name or description on screen compares it.</remarks>
    public bool TryGetOnlyItemShown(int entityId, out ItemDefinition item)
    {
        if (spawnRecords.TryGetReadonly(entityId, out var record)
            && creatures.TryGetAppearance(record.BlueprintId, out var appearance)
            && appearance.ShowsOnlyItemHeld)
        {
            return pileContents.TryGetOnlyItem(entityId, out item);
        }

        item = null!;
        return false;
    }

    /// <summary>The entity's description, or empty when it has none.</summary>
    public FormattedText DescriptionOf(int entityId)
    {
        if (displayTexts.TryGetReadonly(entityId, out var displayText) && !string.IsNullOrEmpty(displayText.Description))
        {
            return displayText.Description;
        }

        if (TryGetOnlyItemShown(entityId, out var item))
        {
            return FormattedText.Parse(item.Description);
        }

        return spawnRecords.TryGetReadonly(entityId, out var record)
            && creatures.TryGetAppearance(record.BlueprintId, out var appearance)
                ? appearance.Description
                : string.Empty;
    }

    /// <summary>What record's blueprint calls the entity, followed by each applied part's name suffix and class name in the order they were applied -- unless the blueprint gives it an explicit name, which nothing extends (the player stays "Player1").</summary>
    private string BlueprintName(SpawnRecordComponent record, int entityId)
    {
        if (!creatures.TryResolve(record.BlueprintId, out var blueprint))
        {
            return string.Empty;
        }

        var name = blueprint.NameFor(record.Seed);
        if (blueprint.Appearance.HasExplicitName || appliedParts.GetFirstDenseIndex(entityId) == -1)
        {
            return name;
        }

        var applied = new List<AppliedBlueprintComponent>();
        appliedParts.CopyAll(entityId, applied);
        applied.Sort(static (left, right) => left.Order.CompareTo(right.Order));

        foreach (var part in applied)
        {
            if (!creatures.TryGet(part.BlueprintId, out var definition))
            {
                continue;
            }

            if (definition.Appearance?.NameSuffix is { } suffix)
            {
                name = Joined(name, suffix);
            }

            if (definition.Class is not null)
            {
                name = Joined(name, definition.Name);
            }
        }

        return name;
    }

    private static string Joined(string name, string suffix) => name.Length == 0 ? suffix : $"{name} {suffix}";
}
