using Engine.Math;
using Engine.Modules;
using Game.Blueprints;
using Game.Effects;
using Game.Floors;
using Game.Modules.Class.Components;

namespace Game.Modules.Class;

public sealed class ClassModule : IGameModule
{
    public static readonly Guid ModuleId = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000006");

    /// <summary>Which features of a class lost at a floor's end are kept.</summary>
    public static readonly RandomStreamKey KeptFeaturesRandomStream = new(ModuleId, "KeptFeatures");

    public Guid Id => ModuleId;

    public IReadOnlyList<Guid> Requires { get; } = [BlueprintsModule.ModuleId, .. EffectServices.RequiredModuleIds];

    public void RegisterComponents(ComponentRegistration registration)
    {
        var componentManager = registration.ComponentManager;

        componentManager.RegisterPackedPool<ClassSlotsComponent>(static (ref existing, incoming) =>
        {
            existing.Add(incoming.Class1);
            existing.Add(incoming.Class2);
        });

        // Sparse: only the player gains classes as memberships.
        componentManager.RegisterMultiPool<ClassMembershipComponent>(initialCapacity: 8);
    }

    public void RegisterBehavior(BehaviorRegistration<GameModuleContext> registration)
    {
        var context = registration.Context;
        context.EventBus.Subscribe<FloorCompletedEvent>(completed => context.ClassAdvancement.EndClassesFor(completed.FloorNumber));
        context.EventBus.Subscribe<FloorEnteredEvent>(_ => context.ClassAdvancement.GrantAutomatic());
    }
}