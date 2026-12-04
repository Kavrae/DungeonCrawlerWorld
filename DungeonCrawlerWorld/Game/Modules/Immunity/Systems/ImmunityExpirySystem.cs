using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Game.Modules.Immunity.Components;

namespace Game.Modules.Immunity.Systems;

/// <summary>Removes each timed ImmunityComponent on the frame it expires, at every processing tier, through one MultiTimerWheel over the pool; a permanent or held immunity is never scheduled and costs nothing.</summary>
public sealed class ImmunityExpirySystem(MultiComponentPool<ImmunityComponent> immunities, SimulationScope simulationScope) : ISystem
{
    public byte StripeCount => 1;

    private static readonly TimerFired<ImmunityComponent> Expire = static (entityId, immunity, now) => true;

    private readonly MultiTimerWheel<ImmunityComponent> _wheel = new(immunities, simulationScope);

    public void Update(EngineTime time, byte stripeIndex) => _wheel.Tick(time.FrameCount, Expire);
}
