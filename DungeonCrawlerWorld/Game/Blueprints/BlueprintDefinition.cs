using Engine.Decisions;
using Engine.Math;
using Game.Modules.Actions;
using Game.Modules.Core.Components;
using Game.Modules.Health;
using Game.Modules.Lootboxes;

namespace Game.Blueprints;

/// <summary>One composable entity building block: the blueprints it includes, the facets it grants and the components it writes itself.</summary>
/// <remarks>
/// Every entity is spawned from one definition, and a definition can include any number of others,
/// themselves composites -- a goblin engineer is Goblin and Engineer plus its own step, a goblin
/// foreman is that plus Boss. BlueprintRegistry flattens the includes into one build order
/// (ResolvedBlueprint): each included definition is built before the one including it, in list order,
/// and a definition reached twice is built once, where it was first reached.
///
/// What must be known without building an entity is declared here rather than written by the
/// blueprint: its appearance, race (body plan), class, occupancy, shared actions, the auras it radiates and where
/// and how big it spawns by default. Blueprint writes only the per-entity state a build creates.
/// </remarks>
/// <param name="Id">The stable identity mods replace a definition by, and what a save persists.</param>
/// <cleanupVersion>1</cleanupVersion>
public sealed record BlueprintDefinition(Guid Id, string Name)
{
    /// <summary>The definitions built before this one, in order, by Guid.</summary>
    public IReadOnlyList<Guid> Includes { get; init; } = [];

    /// <summary>Writes the components this definition builds itself, after everything it includes, or null for one that only composes or declares.</summary>
    /// <remarks>
    /// A blueprint's own private static Build method, so it can hold no state: everything a build depends
    /// on arrives in its BlueprintContext, and one method serves every world and every seed -- the real
    /// world and SpawnRecordRebuilder' staging world alike. Blueprints compose, so a later part may write a
    /// component an earlier one already wrote: write with Merge rather than Add, which combines with an
    /// earlier write instead of throwing against it, and TryUpdate where a real override is meant.
    /// </remarks>
    public Action<BlueprintContext>? Build { get; init; }

    /// <summary>How an entity built with this definition looks and is called, as far as this definition says.</summary>
    public AppearanceFacet? Appearance { get; init; }

    /// <summary>Set when building this definition makes an entity that race.</summary>
    public RaceFacet? Race { get; init; }

    /// <summary>Set when building this definition gives an entity that class.</summary>
    public ClassFacet? Class { get; init; }

    /// <summary>Set when this definition is one thing a class grants, included by the classes that grant it: what can be lost, shared by two classes or kept on its own.</summary>
    public ClassFeatureFacet? ClassFeature { get; init; }

    /// <summary>Set when this definition is what holding several classes together gives (ClassCombinationFacet).</summary>
    public ClassCombinationFacet? ClassCombination { get; init; }

    /// <summary>Set when this definition makes an entity never block its cell, with how the map draws it; held from spawn, since occupancy can't wait for a build.</summary>
    public NonBlockingKind? NonBlocking { get; init; }

    /// <summary>The actions every entity built with this definition can use, held here rather than per entity -- see ActionGrant.</summary>
    public IReadOnlyList<ActionGrant> Actions { get; init; } = [];

    /// <summary>The actions its Build reads from the catalog beyond what Actions grants, by Guid.</summary>
    /// <remarks>Declared rather than found by building, so a plan that spawns it can load them ahead of the build (ResolvedBlueprint.ContentActionIds); BlueprintContentDeclarationTests holds every built-in to what its build reads.</remarks>
    public IReadOnlyList<Guid> UsesActions { get; init; } = [];

    /// <summary>The items its Build reads from the catalog, by Guid -- what it gives, stocks or rolls from -- declared for the same reason as UsesActions.</summary>
    public IReadOnlyList<Guid> UsesItems { get; init; } = [];

    /// <summary>The auras every entity built with this definition radiates.</summary>
    /// <remarks>Declared rather than written by Build: an aura is the same for every entity of the definition, and declaring it lets a build that names an unregistered aura fail when it is configured rather than at its first spawn.</remarks>
    public IReadOnlyList<AuraGrant> Auras { get; init; } = [];

    /// <summary>The immunities every entity built with this definition holds for good, by Guid in the content's Immunities table.</summary>
    /// <remarks>Declared rather than written by Build, as auras are, so a build that names an immunity no content holds fails when it is configured (ImmunityContentValidation).</remarks>
    public IReadOnlyList<Guid> Immunities { get; init; } = [];

    /// <summary>The permanent stat modifiers every entity built with this definition holds, each granted by this definition's Guid.</summary>
    /// <remarks>Granted after Build. A class feature declares its modifiers here rather than writing them in Build, so they go when the class does.</remarks>
    public IReadOnlyList<BlueprintStatModifier> StatModifiers { get; init; } = [];

    /// <summary>What every entity built with this definition can decide to do: a later part's grant of a behavior replaces an earlier one's, and Rank 0 takes it away (BehaviorSet).</summary>
    /// <remarks>Declared rather than built, like Actions: every entity of a composition shares one resolved set (NpcBehaviorSets), so an entity stores only which set it decides with.</remarks>
    public IReadOnlyList<NpcBehaviorGrant> Behaviors { get; init; } = [];

    /// <summary>What scales the weight of the behaviors every entity built with this definition holds, by drive tag or by behavior.</summary>
    public IReadOnlyList<BehaviorModifier> BehaviorModifiers { get; init; } = [];

    /// <summary>The MapLayer an entity of it spawns on when the spawn names none.</summary>
    public MapLayer? Layer { get; init; }

    /// <summary>The footprint an entity of it spawns with when the spawn names none.</summary>
    /// <remarks>Two races' are averaged (ResolvedBlueprint.AverageOfRaceSizes), a race that names none counting as 1x1; one named by a part that isn't a race replaces them.</remarks>
    public Vector2Byte? Size { get; init; }

    /// <summary>The loot box the player is granted for landing the killing blow on an entity built with this definition, or null for none -- see BossLootboxAwarder.</summary>
    /// <remarks>Declared rather than built, so an entity that died before it was ever built past a skeleton still pays out.</remarks>
    public LootboxReward? Lootbox { get; init; }
}

/// <summary>What makes a definition a race: the body plan every creature of it shares, and its default attack.</summary>
/// <param name="BodyParts">The race's body plan, at least one part of it Vital; the build refuses a race without -- see EntityBodyParts.</param>
/// <cleanupVersion>1</cleanupVersion>
public sealed record RaceFacet(BodyPartTemplate[] BodyParts)
{
    /// <summary>The most body parts one race can have; the build refuses a race with more, by name.</summary>
    public const int MaximumBodyParts = 16;

    /// <remarks>An array rather than a list: EntityBodyParts indexes it once per part on hot paths, where interface dispatch showed up in the benchmark.</remarks>
    public BodyPartTemplate[] BodyParts { get; init; } = BodyParts;

    /// <summary>The action the player's DefaultAttack slot starts with when they are this race, by Guid; null leaves the slot empty.</summary>
    /// <remarks>Only the player is given it (PlayerKit): creatures choose among the race's own Actions, and aim a melee one at their own tile.</remarks>
    public Guid? DefaultAttack { get; init; }
}

/// <summary>What makes a definition a class. A class's name follows the entity's own in the name it composes.</summary>
/// <remarks>
/// A class grants nothing itself: it includes a class feature (ClassFeatureFacet) for each thing it grants, and what they
/// grant is credited to it. Its Build, like a feature's, may write only what stays when the class goes (ClassDefinitionRules).
/// </remarks>
/// <cleanupVersion>1</cleanupVersion>
public sealed record ClassFacet
{
    /// <summary>Whether the player can choose it as their first class.</summary>
    public bool IsStartingClass { get; init; }

    /// <summary>The classes that derive from it, by Guid: what it offers where its rules offer subclasses.</summary>
    public IReadOnlyList<Guid> Subclasses { get; init; } = [];

    /// <summary>What the player gains on later floors by having chosen it first.</summary>
    public IReadOnlyList<ClassAdvancementRule> Advancement { get; init; } = ClassAdvancementRule.Default;
}

/// <summary>What makes a definition a class feature (BlueprintDefinition.ClassFeature).</summary>
public sealed record ClassFeatureFacet;

/// <summary>What makes a definition a class combination: an entity has it for as long as it holds every one of Classes, in whatever order it gained them.</summary>
/// <remarks>
/// Registering one is enough: a blueprint that brings the whole set resolves with it (BlueprintRegistry.Resolve), and ClassGrants
/// applies and removes it as classes come and go, so nothing includes one. It declares its grants itself, or in class features
/// it includes, and like a class may hold only what can be taken back (ClassDefinitionRules).
/// </remarks>
/// <param name="Classes">The classes it needs, by Guid: two or more, each once.</param>
public sealed record ClassCombinationFacet(IReadOnlyList<Guid> Classes);
