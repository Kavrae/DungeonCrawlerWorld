using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.Math;
using Game.Modules.Actions;
using Game.Modules.Inventory;
using Game.Spawning;
using Game.World;

namespace Game.Blueprints;

/// <summary>The entity a blueprint builds, and what it builds it with.</summary>
/// <param name="Rolls">The only random sequence a build may draw from -- EntityFactory seeds it per creature, so drawing from anything else breaks SpawnRecordComponent's rebuild.</param>
/// <param name="EntityKeys">The key table of the world ComponentManager belongs to.</param>
/// <param name="Seed">The entity's own seed (Rolls starts from it for a creature). For choices that must be known without building, like appearance -- see EntityAppearance.</param>
/// <param name="Definitions">The session's blueprint definitions -- what a blueprint looks a race or class up in (see EntityBodyParts, ActionSource).</param>
/// <param name="Naming">What the entities of ComponentManager's world are called, for a source naming this one.</param>
/// <param name="Actions">The session's action definitions -- what an action granted by id is read from (see ActionGrantEffects).</param>
/// <param name="Items">The session's item definitions -- what an item granted, stocked or dropped by id is read from.</param>
/// <cleanupVersion>1</cleanupVersion>
public readonly record struct BlueprintContext(ComponentManager ComponentManager, int EntityId, MathUtility Rolls, EntityKeys EntityKeys, uint Seed, BlueprintRegistry Definitions, EntityNaming Naming, ActionCatalog Actions, ItemCatalog Items)
{
    /// <summary>What the running Build step's grants are credited to: its own part, or for a class feature the class that brought it; null outside a build.</summary>
    public BlueprintDefinition? Part { get; init; }

    /// <summary>The entity as the source of what this part grants it, credited to the part: "Tank" rather than the entity alone.</summary>
    public ActionSource PartSource() =>
        ActionSource.FromEntity(ComponentManager, EntityKeys, EntityId, Naming, Part is { } part ? SourceCause.Of(part) : SourceCause.None);
}
