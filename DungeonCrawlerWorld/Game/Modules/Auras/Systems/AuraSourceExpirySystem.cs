using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Events;
using Game.Modules.Auras.Components;

namespace Game.Modules.Auras.Systems;

/// <summary>
/// On the frame an AuraSourceExpiryComponent expires, revokes that entity's aura source of the
/// expired aura (AuraSourceEffects.Revoke -- a targeted, unconditional remove, not a flip, so it
/// can't accidentally re-add an already-off source) and removes the expiry.
/// </summary>
/// <remarks>
/// Driven by a timer wheel (MultiTimerWheel), the same one-shot "always remove, no re-arm" shape
/// as ParalysisSystem: only expiries actually due are touched, at every processing tier.
/// AuraSourceEffects.ExpireAt writing the component is all that schedules it.
/// </remarks>
public sealed class AuraSourceExpirySystem : ISystem
{
    private readonly MultiComponentPool<AuraSourceComponent> _sources;
    private readonly EventBus _eventBus;
    private readonly MultiTimerWheel<AuraSourceExpiryComponent> _wheel;
    private readonly TimerFired<AuraSourceExpiryComponent> _tick;

    public AuraSourceExpirySystem(
        MultiComponentPool<AuraSourceExpiryComponent> expiries,
        MultiComponentPool<AuraSourceComponent> sources,
        EventBus eventBus,
        SimulationScope simulationScope)
    {
        _sources = sources;
        _eventBus = eventBus;
        _tick = Tick;
        _wheel = new MultiTimerWheel<AuraSourceExpiryComponent>(expiries, simulationScope);
    }

    /// <summary>Every frame; the wheel only touches expiries actually due.</summary>
    public byte StripeCount => 1;

    public void Update(EngineTime time, byte stripeIndex) => _wheel.Tick(time.FrameCount, _tick);

    private bool Tick(int entityId, AuraSourceExpiryComponent expiry, long now)
    {
        AuraSourceEffects.Revoke(_sources, _eventBus, entityId, expiry.AuraId);
        return true;
    }
}
