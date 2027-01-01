using System.Net;
using Engine.Diagnostics;
using Engine.ECS.Components;
using Engine.ECS.Context;
using Engine.ECS.Systems;
using Engine.Math;
using Game.Blueprints.Composites;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Modules.Core.Components;
using Game.World;

namespace Tests.GameTests.Bootstrap;

[TestClass]
public sealed class DiagnosticsLinkWorldTests
{
    [TestMethod]
    [DoNotParallelize]
    public void ASeededRun_EndsOnTheSameWorld_WithTheLinkOnOrOff()
    {
        var withoutLink = RunSeededWorld(linkEndPoint: null);

        using var receiver = new LoopbackDiagnosticsReceiver();
        var withLink = RunSeededWorld(receiver.EndPoint);

        Assert.AreEqual(withoutLink, withLink);
        Assert.IsTrue(receiver.Messages.Any(static message => message.Type == DiagnosticsLinkMessageType.Frame));
    }

    private static string RunSeededWorld(IPEndPoint? linkEndPoint)
    {
        using var engine = linkEndPoint is null ? null : new DiagnosticsEngine(DiagnosticsFeatures.FrameBudget | DiagnosticsFeatures.Gauges, randomSeed: 5, writesPeriodicReports: false, linkEndPoint: linkEndPoint);
        engine?.Start();

        var map = new Map(new Vector3Int(40, 40, 3));
        var session = GameBootstrapper.Build(ValidatedMods.None, map, TestContent.Layers, sessionSeed: 5, initialEntityCapacity: 1_000, initialComponentCapacity: 100);
        using var ecsContext = session.EcsContext;
        var factory = session.Internals.Factory;
        for (var index = 0; index < 6; index++)
        {
            factory.Spawn(Goblin.Id, 5 + (index * 4), 10);
            factory.Spawn(Fairy.Id, 5 + (index * 4), 14);
            factory.Spawn(GoblinEngineer.Id, 5 + (index * 4), 18);
        }

        ecsContext.BeginSession();
        for (var frame = 1; frame <= 600; frame++)
        {
            ecsContext.Update(new EngineTime(TimeSpan.Zero, TimeSpan.Zero, IsRunningSlowly: false, FrameCount: frame));
            EngineHooks.HostFrames.Listener?.HostUpdated(simulated: true);
            EngineHooks.HostFrames.Listener?.HostDrew();
        }

        return Fingerprint(ecsContext);
    }

    private static string Fingerprint(EcsContext ecsContext)
    {
        var parts = new List<string> { ecsContext.EntityManager.LivingEntityCount.ToString() };
        var transforms = ecsContext.ComponentManager.GetDirectPool<TransformComponent>();
        for (var entityId = 0; entityId < transforms.Capacity; entityId++)
        {
            if (transforms.TryGetReadonly(entityId, out var transform))
            {
                parts.Add($"{entityId}:{transform.Position.X},{transform.Position.Y},{transform.Position.Z}");
            }
        }

        foreach (var pool in ecsContext.ComponentManager.AllPools.OfType<IMemoryReportingComponentPool>().OrderBy(static pool => pool.ComponentType.FullName, StringComparer.Ordinal))
        {
            parts.Add($"{pool.ComponentType.Name}={pool.Count}");
        }

        return string.Join(";", parts);
    }
}
