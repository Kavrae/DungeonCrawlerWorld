using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Utilities;
using Game.Modules.Core.Components;
using Game.World;

namespace Game.Modules.Core.Systems;

/// <summary>Gives each entity its own size back on the frame its SizeChangeComponent expires.</summary>
/// <remarks>A shrunk entity with no room to grow back keeps its change and tries again every RetryFrames until there is.</remarks>
public sealed class SizeChangeExpirySystem : ISystem
{
    /// <summary>Half a second.</summary>
    public static readonly int RetryFrames = GameTiming.FramesForSeconds(0.5f);

    private readonly PackedTimerWheel<SizeChangeComponent> _wheel;
    private readonly TimerFired<SizeChangeComponent> _expire;

    public SizeChangeExpirySystem(PackedComponentPool<SizeChangeComponent> pool, SizeChanges sizeChanges, SimulationScope simulationScope)
    {
        _wheel = new PackedTimerWheel<SizeChangeComponent>(pool, simulationScope);
        _expire = (entityId, _, now) =>
        {
            if (sizeChanges.TryRestoreSize(entityId))
            {
                return true;
            }

            using var change = pool.Write(entityId);
            change.Value.ExpiresAtFrame = FrameDeadline.After(now, RetryFrames);
            return false;
        };
    }

    public byte StripeCount => 1;

    public void Update(EngineTime time, byte stripeIndex) => _wheel.Tick(time.FrameCount, _expire);
}
