using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Entities;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Engine.Utilities;
using Game.Blueprints;
using Game.Modules.AbilityScores;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Modules.Auras.Components;
using Game.Modules.Immunity;
using Game.Modules.Immunity.Components;
using Game.Modules.Class;
using Game.Modules.Class.Components;
using Game.Modules.Health;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Modules.Mana;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;

namespace Game.Spawning;

/// <summary>Builds a blueprint into an entity's components: a blueprint and a seed, into a creature.</summary>
/// <remarks>
/// Building is in two steps: the skeleton is what the entity needs to exist on the map before it is ever
/// simulated (its spawn record, and a NonBlockingComponent for a part that never blocks its cell), the body
/// is every definition in the blueprint's resolved build order -- each one's race or class, then its own
/// blueprint -- then the auras it radiates and its action-lock stagger. One reusable random sequence, reseeded per entity, is the
/// BlueprintContext.Rolls every part builds with, so an entity's rolls depend on its seed alone -- not on
/// how many entities were built before it, in what order, or when.
///
/// Needs no world, tiers or clock, which is what lets SpawnRecordRebuilder rebuild a record in a staging
/// world against the session's own definitions. EntityFactory builds through one of these.
/// </remarks>
/// <cleanupVersion>1</cleanupVersion>
public sealed class EntityBuilder
{
    /// <summary>The longest a freshly built entity waits before its first action, so a batch built together doesn't act in lockstep.</summary>
    private static readonly ushort MaximumStaggerFrames = GameTiming.FramesForSeconds(1f);

    private readonly BlueprintRegistry _definitions;
    private readonly AuraCatalog _auras;
    private readonly ImmunityCatalog _immunities;
    private readonly ActionCatalog _actions;
    private readonly ItemCatalog _items;
    private readonly EntityKeys _entityKeys;
    private readonly SeededRandom _random = new();
    private readonly MathUtility _rolls;
    private readonly List<IEntityBuildStep> _steps = [];
    private ComponentManager? _namedComponentManager;
    private EntityNaming? _naming;

    /// <summary>The identity handles blueprint immunities have been credited to, so building another of the same creature takes no lock (EntityIdentities.Intern); a crawler's, unique to it, is never kept.</summary>
    private readonly Dictionary<World.EntityIdentity, int> _identityHandles = [];

    public EntityBuilder(BlueprintRegistry definitions, AuraCatalog auras, ImmunityCatalog immunities, ActionCatalog actions, ItemCatalog items, EntityKeys entityKeys)
    {
        _definitions = definitions;
        _auras = auras;
        _immunities = immunities;
        _actions = actions;
        _items = items;
        _entityKeys = entityKeys;
        _rolls = new MathUtility(_random);
    }

    /// <summary>What entities in componentManager are called, kept from one build to the next: a builder builds into one world.</summary>
    private EntityNaming NamingIn(ComponentManager componentManager)
    {
        if (_naming is null || !ReferenceEquals(_namedComponentManager, componentManager))
        {
            _namedComponentManager = componentManager;
            _naming = EntityNaming.For(componentManager, _definitions, _items);
        }

        return _naming;
    }

    /// <summary>Has every later build and application run step after the blueprint's own parts.</summary>
    public void AddStep(IEntityBuildStep step) => _steps.Add(step);

    /// <summary>The steps every build runs after the blueprint's own parts, in the order they were added.</summary>
    public IReadOnlyList<IEntityBuildStep> Steps => _steps;

    /// <summary>The skeleton, then everything else (BuildComplete).</summary>
    /// <param name="now">The frame the body is built on -- the action-lock stagger counts from it.</param>
    public void Build(ComponentManager componentManager, int entityId, ushort blueprintId, uint seed, long now, SpawnFlags flags = SpawnFlags.None)
    {
        BuildSkeleton(componentManager, entityId, blueprintId, seed, flags);
        BuildComplete(componentManager, entityId, blueprintId, seed, now);
    }

    /// <summary>Writes entityId's skeleton (see EntityFactory.SkeletonComponentTypes) from its blueprint: an unplaced transform on the blueprint's layer and size if it has none yet, its occupancy and its spawn record.</summary>
    public void BuildSkeleton(ComponentManager componentManager, int entityId, ushort blueprintId, uint seed, SpawnFlags flags = SpawnFlags.None)
    {
        var resolved = _definitions.Resolve(blueprintId);
        if (!componentManager.GetDirectPool<TransformComponent>().Has(entityId))
        {
            componentManager.Merge(entityId, new TransformComponent(TransformComponent.UnplacedOn(resolved.Layer), resolved.Size));
        }

        var nonBlockingKinds = resolved.NonBlocking;
        for (var index = 0; index < nonBlockingKinds.Count; index++)
        {
            componentManager.Merge(entityId, new NonBlockingComponent(nonBlockingKinds[index]));
        }

        componentManager.Merge(entityId, new SpawnRecordComponent(blueprintId, flags, seed));
    }

    /// <summary>Builds everything but the skeleton: each part in build order -- its race or class, then its Build step -- then its action-lock stagger.</summary>
    /// <param name="now">The frame it is built on -- the action-lock stagger counts from it.</param>
    public void BuildComplete(ComponentManager componentManager, int entityId, ushort blueprintId, uint seed, long now)
    {
        var resolved = _definitions.Resolve(blueprintId);
        _random.Reseed(seed);
        var context = new BlueprintContext(componentManager, entityId, _rolls, _entityKeys, seed, _definitions, NamingIn(componentManager), _actions, _items);

        var buildOrder = resolved.BuildOrder;
        for (var index = 0; index < buildOrder.Count; index++)
        {
            BuildPart(context, buildOrder[index], resolved.Credits[index]);
        }

        GrantManaIfAnyActionDrainsIt(componentManager, entityId, resolved.Actions);
        GrantAuras(componentManager, entityId, resolved.Auras);
        for (var index = 0; index < buildOrder.Count; index++)
        {
            GrantImmunities(componentManager, entityId, _definitions.Get(buildOrder[index]), resolved.Credits[index]);
        }

        var actionLocks = componentManager.GetPackedPool<ActionLockComponent>();
        if (actionLocks.Has(entityId))
        {
            ActionLockGate.Lock(actionLocks, entityId, now, (ushort)_rolls.Next(0, MaximumStaggerFrames + 1));
        }

        foreach (var step in _steps)
        {
            step.Built(componentManager, entityId);
        }
    }

    /// <summary>Builds blueprintId's parts onto a built entity, skipping any it already has, and records each part it builds as an AppliedBlueprintComponent.</summary>
    /// <remarks>See EntityFactory.Apply, which builds a skeleton before calling this.</remarks>
    public void Apply(ComponentManager componentManager, int entityId, ushort blueprintId, ClassMembershipGrant? classMembership)
    {
        var blueprint = _definitions.Resolve(blueprintId);
        var appliedParts = componentManager.GetMultiPool<AppliedBlueprintComponent>();

        ResolvedBlueprint? own = null;
        var seed = 0u;
        if (componentManager.GetDirectPool<SpawnRecordComponent>().TryGetReadonly(entityId, out var record))
        {
            seed = record.Seed;
            _definitions.TryResolve(record.BlueprintId, out own);
        }

        _random.Reseed(SeedMix.Mix(seed, SeedMix.Of(blueprint.Definition.Id)));
        var context = new BlueprintContext(componentManager, entityId, _rolls, _entityKeys, seed, _definitions, NamingIn(componentManager), _actions, _items);

        for (var index = 0; index < blueprint.BuildOrder.Count; index++)
        {
            var partId = blueprint.BuildOrder[index];
            var credit = blueprint.Credits[index];
            var reason = credit switch
            {
                { Class: not null } => AppliedPartReason.Class,
                { ClassCombination: not null } => AppliedPartReason.Combination,
                _ => AppliedPartReason.Direct,
            };
            if (own?.BuildOrder.Contains(partId) == true || IsAppliedNow(appliedParts, entityId, partId, reason))
            {
                continue;
            }

            var definition = _definitions.Get(partId);
            if (definition.NonBlocking is { } kind)
            {
                componentManager.Merge(entityId, new NonBlockingComponent(kind));
            }

            BuildPart(context, partId, credit, classMembership);
            appliedParts.Add(entityId, new AppliedBlueprintComponent(partId, AppliedBlueprints.NextOrder(appliedParts, entityId), reason));
            GrantManaIfAnyActionDrainsIt(componentManager, entityId, definition.Actions);
            GrantAuras(componentManager, entityId, definition.Auras);
            GrantImmunities(componentManager, entityId, definition, credit);
        }

        foreach (var step in _steps)
        {
            step.Applied(componentManager, entityId);
        }
    }

    /// <summary>Takes parts applied to entityId away: the stat modifiers and immunities they granted, then the parts themselves, and with them the actions, behaviors and names read through them.</summary>
    /// <remarks>What their Build steps wrote stays. See EntityFactory.RemoveParts.</remarks>
    public void RemoveParts(ComponentManager componentManager, int entityId, IReadOnlyList<ushort> partIds, EventBus eventBus)
    {
        var grantorIds = partIds.Select(partId => _definitions.Get(partId).Id).ToList();
        StatModifierEffects.RemoveGrantedBy(componentManager.GetMultiPool<StatModifierComponent>(), eventBus, entityId, grantorIds);
        Immunities.RemoveGrantedBy(componentManager.GetMultiPool<ImmunityComponent>(), entityId, grantorIds);

        var appliedParts = componentManager.GetMultiPool<AppliedBlueprintComponent>();
        foreach (var partId in partIds)
        {
            appliedParts.RemoveFirst(entityId, new PartMatcher(partId));
        }

        foreach (var step in _steps)
        {
            step.Applied(componentManager, entityId);
        }
    }

    /// <inheritdoc cref="EntityFactory.KeepParts"/>
    public void KeepParts(ComponentManager componentManager, int entityId, IReadOnlyList<ushort> partIds, ushort classId)
    {
        var keptFromClass = World.SourceCause.KeptFrom(_definitions.Get(classId));
        var appliedParts = componentManager.GetMultiPool<AppliedBlueprintComponent>();
        foreach (var partId in partIds)
        {
            using (var applied = appliedParts.TryWriteFirst(entityId, new PartMatcher(partId)))
            {
                if (applied.Found)
                {
                    applied.Value = applied.Value with { Reason = AppliedPartReason.Kept, KeptFromClassId = classId };
                }
            }

            var grantorId = _definitions.Get(partId).Id;
            StatModifierEffects.CreditGrantedBy(componentManager.GetMultiPool<StatModifierComponent>(), entityId, grantorId, keptFromClass);
            Immunities.CreditGrantedBy(componentManager.GetMultiPool<ImmunityComponent>(), entityId, grantorId, keptFromClass);
        }
    }

    /// <summary>Whether partId is applied to entityId already; one a class brought becomes the entity's own when it is applied directly, so losing the class leaves it.</summary>
    private static bool IsAppliedNow(MultiComponentPool<AppliedBlueprintComponent> appliedParts, int entityId, ushort partId, AppliedPartReason reason)
    {
        using var applied = appliedParts.TryWriteFirst(entityId, new PartMatcher(partId));
        if (applied.Found && reason == AppliedPartReason.Direct && applied.Value.Reason != reason)
        {
            applied.Value = applied.Value with { Reason = reason };
        }

        return applied.Found;
    }

    private readonly struct PartMatcher(ushort partId) : IComponentMatcher<AppliedBlueprintComponent>
    {
        public bool Matches(in AppliedBlueprintComponent applied) => applied.BlueprintId == partId;
    }

    /// <summary>Grants partId's race or class, then builds its own blueprint, so a blueprint already sees the race or class it belongs to, then grants its stat modifiers.</summary>
    /// <param name="credit">What the part's grants are credited to (ResolvedBlueprint.Credits).</param>
    /// <param name="classMembership">The membership a class becomes, or null for one that takes a slot.</param>
    private void BuildPart(BlueprintContext context, ushort partId, BlueprintDefinition credit, ClassMembershipGrant? classMembership = null)
    {
        var definition = _definitions.Get(partId);
        var componentManager = context.ComponentManager;

        if (definition.Race is not null)
        {
            MaximumHealthShift.GrantRace(componentManager, _definitions, context.EntityId, partId);
        }

        if (definition.Class is not null)
        {
            if (classMembership is { } membership)
            {
                ClassEffects.GrantMembership(componentManager, context.EntityId, partId, membership.GrantedBy, membership.ExpiresAfterFloor, membership.AdvancementFloor);
            }
            else
            {
                ClassEffects.GrantSlot(componentManager, context.EntityId, partId);
            }
        }

        var creditedContext = context with { Part = credit };
        definition.Build?.Invoke(creditedContext);
        GrantStatModifiers(creditedContext, definition);
    }

    /// <summary>Grants part's declared stat modifiers for good, by part's own Guid, moving current health and ability score totals with them.</summary>
    private void GrantStatModifiers(BlueprintContext context, BlueprintDefinition part)
    {
        if (part.StatModifiers.Count == 0)
        {
            return;
        }

        var componentManager = context.ComponentManager;
        var entityId = context.EntityId;
        var source = context.PartSource();
        for (var index = 0; index < part.StatModifiers.Count; index++)
        {
            var modifier = part.StatModifiers[index];
            var movesHealth = modifier.Target == StatModifierTarget.MaximumHealth;
            var additiveBefore = 0f;
            var multiplicativeBefore = 0f;
            if (movesHealth)
            {
                MaximumHealthShift.Capture(componentManager, entityId, out additiveBefore, out multiplicativeBefore);
            }

            StatModifierEffects.Apply(componentManager, entityId, modifier.Target, modifier.Operation, modifier.Polarity, modifier.CanModify, modifier.Magnitude, FrameDeadline.Never, source, modifier.ConditionTag, part.Id);

            if (movesHealth)
            {
                MaximumHealthShift.Apply(componentManager, _definitions, entityId, additiveBefore, multiplicativeBefore);
            }

            AbilityScoreEffects.RecomputeIfAbilityScore(componentManager, entityId, modifier.Target);
        }
    }

    /// <summary>Gives entityId a source of each granted aura it doesn't already radiate.</summary>
    /// <remarks>
    /// Added straight to the pool: AuraSystem observes it, and puts the sources into the aura field once
    /// the entity is on the map. An aura the entity already radiates is left as it is, so applying a
    /// blueprint to a live entity never replaces a source it has.
    /// </remarks>
    private void GrantAuras(ComponentManager componentManager, int entityId, IReadOnlyList<AuraGrant> grants)
    {
        if (grants.Count == 0)
        {
            return;
        }

        var sources = componentManager.GetMultiPool<AuraSourceComponent>();
        for (var index = 0; index < grants.Count; index++)
        {
            var auraId = _auras.GetId(grants[index].AuraId);
            if (!Radiates(sources, entityId, auraId))
            {
                sources.Add(entityId, new AuraSourceComponent(auraId, grants[index].Power, grants[index].Size));
            }
        }
    }

    /// <summary>Makes entityId immune for good to each immunity part grants, credited to the entity through credit ("Ghost") and granted by part, so each part's is an instance of its own.</summary>
    private void GrantImmunities(ComponentManager componentManager, int entityId, BlueprintDefinition part, BlueprintDefinition credit)
    {
        var immunityIds = part.Immunities;
        if (immunityIds.Count == 0)
        {
            return;
        }

        var immunities = componentManager.GetMultiPool<ImmunityComponent>();
        var identity = World.ActionSource.IdentityOf(componentManager, NamingIn(componentManager), entityId, World.SourceCause.Of(credit));
        int identityHandle;
        if (identity.CrawlerNumber is not null)
        {
            identityHandle = World.EntityIdentities.Intern(identity);
        }
        else if (!_identityHandles.TryGetValue(identity, out identityHandle))
        {
            identityHandle = World.EntityIdentities.Intern(identity);
            _identityHandles.Add(identity, identityHandle);
        }

        var source = World.ActionSource.FromEntityIdentity(_entityKeys.GetKey(entityId), identityHandle);
        for (var index = 0; index < immunityIds.Count; index++)
        {
            Immunities.GrantPermanent(immunities, _immunities, entityId, _immunities.GetId(immunityIds[index]), source, part.Id);
        }
    }

    private static bool Radiates(MultiComponentPool<AuraSourceComponent> sources, int entityId, byte auraId)
    {
        for (var denseIndex = sources.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = sources.GetNextDenseIndex(denseIndex))
        {
            if (sources.GetReadonlyByDenseIndex(denseIndex).AuraId == auraId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The definition-grant counterpart of ActionGrantEffects' mana hook: an entity whose blueprint grants an action that drains its user's mana (ManaUse.DrainsUsersMana) gains a ManaComponent, once every part has granted the ability scores it is sized from.</summary>
    private void GrantManaIfAnyActionDrainsIt(ComponentManager componentManager, int entityId, IReadOnlyList<ActionGrant> actions)
    {
        for (var index = 0; index < actions.Count; index++)
        {
            var grant = actions[index];
            if ((grant.ResolveOverride(_actions) ?? (_actions.TryGet(grant.ActionId, out var definition) ? definition : null)) is { } action && ManaUse.DrainsUsersMana(action))
            {
                ManaGrant.EnsureManaComponentExists(componentManager, entityId);
                return;
            }
        }
    }
}
