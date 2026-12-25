using Engine.ECS.Systems;
using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.Math;
using Game.Modules;
using Game.Modules.Auras;
using Game.Modules.Immunity;
using Game.Modules.Immunity.Components;
using Game.Views;
using Game.World;

namespace Tests.Fixtures;

/// <summary>An AuraView over a field alone: no pulse source is ever placed, so only the field is read.</summary>
internal static class TestAuraViews
{
    public static AuraView Over(AuraField field, AuraCatalog auras) => new(field, NoPulses(auras), auras, TestPlayerQuery.NoPlayer, new DamageImmunities(EmptyPools.Multi<ImmunityComponent>(), TestImmunities.Catalog));

    /// <summary>The view a build of the game reads its auras through.</summary>
    public static AuraView Of(GameModuleContext context) => new(context.AuraField, context.AuraPulses, context.Auras, context.PlayerQuery, context.EffectServices.DamageImmunities);

    /// <summary>A pulse-source set nothing pulses in: its reach stays 0, so it never reads a pool or the map.</summary>
    public static AuraPulseSources NoPulses(AuraCatalog auras) =>
        new(new ComponentManager(1, 1), new EntityKeys(), TestSources.NamingIn(BuiltInTestComponents.RegisterAll(new ComponentManager(1, 1))), TestWorlds.Create(new Map(new Vector3Int(1, 1, 1))), EmptyPools.NoWalls, auras, new SimulationScope(static _ => true));
}
