using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Entities;
using Engine.Events;
using Engine.Math;
using Game.Blueprints;
using Game.Modules.AbilityScores;
using Game.Modules.AbilityScores.Components;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Auras;
using Game.Modules.Auras.Components;
using Game.Modules.Core;
using Game.Modules.Death;
using Game.Modules.Death.Components;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.Mana;
using Game.Modules.Mana.Components;
using Game.Modules.Race;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Modules.StatusEffects;
using Game.Modules.Immunity;
using Game.Modules.Immunity.Components;
using Game.Spawning;
using Game.World;

namespace Game.Effects;

/// <summary>The session's pools and services every effect entry works with, the same for every application.</summary>
/// <remarks>
/// One per build (GameModuleContext.EffectServices), handed to everything that applies effects, so
/// an applier passes this and what is its own -- who caused the effect, whom it lands on, when --
/// rather than each naming every pool an entry might read.
/// </remarks>
public sealed record EffectServices(
    ComponentManager ComponentManager,
    EntityKeys EntityKeys,
    EventBus EventBus,
    MathUtility MathUtility,
    IPlayerQuery PlayerQuery,
    BlueprintRegistry Definitions,
    EntityNaming EntityNaming,
    PackedComponentPool<SimpleHealthComponent> Health,
    EntityBodyParts BodyParts,
    PackedComponentPool<DeadComponent> DeadEntities,
    DamageLedger DamageLedger,
    MultiComponentPool<StatModifierComponent> StatModifiers,
    PackedComponentPool<AbilityScoresComponent> AbilityScores,
    PackedComponentPool<ManaComponent> Mana,
    PackedComponentPool<HotkeyExpansionUnlockComponent> HotkeyExpansionUnlocks,
    InventoryStackExpansion InventoryStackExpansion,
    ActionCatalog ActionCatalog,
    EntityActions Actions,
    StatusEffectApplierRegistry StatusEffectAppliers,
    MultiComponentPool<ImmunityComponent> Immunities,
    ImmunityCatalog ImmunityCatalog,
    AuraSources AuraSources,
    AuraAnchors AuraAnchors,
    FloatingTextFeed FloatingTextFeed,
    World.World World,
    EntityTeleporter Teleporter,
    SizeChanges SizeChanges,
    MultiComponentPool<DisabledActivationComponent> DisabledActivations)
{
    /// <summary>The stream every effect entry rolls from: damage variance, crits, procs, and the body part an effect lands on.</summary>
    public static readonly RandomStreamKey RandomStream = new(CoreModule.ModuleId, "Effects");

    /// <summary>What a hit's portions are checked against before the target's IncomingDamage modifiers (HealthDamage).</summary>
    public DamageImmunities DamageImmunities => new(Immunities, ImmunityCatalog);

    /// <summary>The modules whose pools the services are made from. A module that applies effects (reads GameModuleContext.EffectServices) lists these in its Requires.</summary>
    public static IReadOnlyList<Guid> RequiredModuleIds { get; } =
    [
        HealthModule.ModuleId, RaceModule.ModuleId, DeathModule.ModuleId, StatModifiersModule.ModuleId,
        AbilityScoresModule.ModuleId, ManaModule.ModuleId, ActionsModule.ModuleId, AurasModule.ModuleId,
        StatusEffectsModule.ModuleId,
    ];

    /// <summary>The services over a build's registered pools.</summary>
    /// <param name="world">The build's world, through which an effect changes terrain (World.SetTerrain).</param>
    /// <param name="teleporter">What moves an entity straight to another cell, for an effect that does.</param>
    /// <param name="sizeChanges">What grows and shrinks an entity for a while, for an effect that does.</param>
    /// <param name="inventoryStackExpansion">What grows the inventory of anything but the player a hotkey expansion reaches.</param>
    /// <param name="spawnAuraAnchor">Spawns an AuraAnchor at a tile, for an aura placed there (AuraAnchors).</param>
    public static EffectServices For(
        ComponentManager componentManager,
        EntityKeys entityKeys,
        EventBus eventBus,
        MathUtility mathUtility,
        IPlayerQuery playerQuery,
        BlueprintRegistry definitions,
        EntityNaming entityNaming,
        ActionCatalog actionCatalog,
        StatusEffectApplierRegistry statusEffectAppliers,
        AuraCatalog auras,
        ImmunityCatalog immunityCatalog,
        FloatingTextFeed floatingTextFeed,
        EntityManager entityManager,
        World.World world,
        EntityTeleporter teleporter,
        SizeChanges sizeChanges,
        InventoryStackExpansion inventoryStackExpansion,
        Func<Vector3Int, int> spawnAuraAnchor)
    {
        var auraSources = new AuraSources(componentManager.GetMultiPool<AuraSourceComponent>(), auras, eventBus);
        return new(
            componentManager,
            entityKeys,
            eventBus,
            mathUtility,
            playerQuery,
            definitions,
            entityNaming,
            componentManager.GetPackedPool<SimpleHealthComponent>(),
            EntityBodyParts.For(componentManager, definitions),
            componentManager.GetPackedPool<DeadComponent>(),
            DamageLedger.For(componentManager, entityKeys),
            componentManager.GetMultiPool<StatModifierComponent>(),
            componentManager.GetPackedPool<AbilityScoresComponent>(),
            componentManager.GetPackedPool<ManaComponent>(),
            componentManager.GetPackedPool<HotkeyExpansionUnlockComponent>(),
            inventoryStackExpansion,
            actionCatalog,
            EntityActions.For(componentManager, actionCatalog, definitions),
            statusEffectAppliers,
            componentManager.GetMultiPool<ImmunityComponent>(),
            immunityCatalog,
            auraSources,
            new AuraAnchors(componentManager, entityManager, auraSources, spawnAuraAnchor),
            floatingTextFeed,
            world,
            teleporter,
            sizeChanges,
            componentManager.GetMultiPool<DisabledActivationComponent>());
    }
}
