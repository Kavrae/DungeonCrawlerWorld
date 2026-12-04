using Engine.Modules;
using Game.Modules.Immunity.Components;
using Game.Modules.Immunity.Systems;

namespace Game.Modules.StatusEffects;

/// <summary>
/// Shared immunity storage (ImmunityComponent: named immunities to damage types and status effects), plus
/// ImmunityExpirySystem, the one system every timed immunity expires through. Individual effects (BurningModule, ...)
/// are their own separate modules depending on this one plus whatever else they specifically need. Active-effect and
/// stack-count querying (StatusEffectQueries) goes through StatusEffectDisplayRegistry instead -- each effect's own
/// StackCount already lives on its own timer component.
/// </summary>
public sealed class StatusEffectsModule : IGameModule
{
    public static readonly Guid ModuleId = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000007");

    public Guid Id => ModuleId;

    public void RegisterComponents(ComponentRegistration registration)
    {
        var componentManager = registration.ComponentManager;

        componentManager.RegisterMultiPool<ImmunityComponent>();
    }

    public void RegisterBehavior(BehaviorRegistration<GameModuleContext> registration)
    {
        var context = registration.Context;
        var systemManager = registration.SystemManager;
        var componentManager = registration.ComponentManager;

        systemManager.Register(new ImmunityExpirySystem(
            componentManager.GetMultiPool<ImmunityComponent>(),
            context.SimulationScope));
    }
}
