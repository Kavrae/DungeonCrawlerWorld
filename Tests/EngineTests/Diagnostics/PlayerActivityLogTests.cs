using Game.Blueprints;
using Game.Modules.Inventory;
using Game.Spawning;
using Game.Modules.Immunity;
﻿using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Game.Diagnostics;
using Game.Modules.Core.Components;
using Game.Modules.StatusEffects;
using Game.World;

namespace Tests.EngineTests.Diagnostics;

[TestClass]
public sealed class PlayerActivityLogTests
{
    private static string CreateTempLogPath() => Path.Combine(Directory.CreateTempSubdirectory().FullName, "player-activity.log");

    /// <summary>Issues entity ids 0-9 their keys in order, so every EntityKeys built this way agrees on each id's key.</summary>
    private static EntityKeys IssueKeys(EntityKeys keys)
    {
        for (var entityId = 0; entityId < 10; entityId++)
        {
            keys.Issue(entityId);
        }

        return keys;
    }

    private static Game.World.World CreateWorld(int playerEntityId) =>
        TestWorlds.Create(new Map(new Vector3Int(10, 10, 1)), entityKeys: IssueKeys(new EntityKeys()), playerEntityId: playerEntityId);

    private static ComponentManager CreateComponentManager()
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 10, initialComponentCapacity: 10));
        return componentManager;
    }

    [TestMethod]
    public void EntityMoved_ForPlayer_IsLoggedWithFrameAndPositions()
    {
        var world = CreateWorld(playerEntityId: 0);
        var eventBus = new EventBus();
        var simulationClock = new SimulationClock();
        var logPath = CreateTempLogPath();
        try
        {
            var log = new PlayerActivityLog(world, eventBus, simulationClock, logPath, EntityNaming.For(CreateComponentManager(), new BlueprintRegistry(), new ItemCatalog()), actionSourceNaming: TestActionSources.Naming());
            simulationClock.Advance(5);

            eventBus.Publish(new EntityMovedEvent(0, new Vector3Int(1, 1, 0), new Vector3Int(2, 1, 0), new Vector2Byte(1, 1)));
            log.Dispose();

            var contents = File.ReadAllText(log.FilePath);
            StringAssert.Contains(contents, "MOVE");
            StringAssert.Contains(contents, "Frame 5");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(logPath)!, recursive: true);
        }
    }

    [TestMethod]
    public void EntityMoved_ForNonPlayer_IsNotLogged()
    {
        var world = CreateWorld(playerEntityId: 0);
        var eventBus = new EventBus();
        var simulationClock = new SimulationClock();
        var logPath = CreateTempLogPath();
        try
        {
            using var log = new PlayerActivityLog(world, eventBus, simulationClock, logPath, EntityNaming.For(CreateComponentManager(), new BlueprintRegistry(), new ItemCatalog()), actionSourceNaming: TestActionSources.Naming());
            simulationClock.Advance(1);

            eventBus.Publish(new EntityMovedEvent(1, new Vector3Int(1, 1, 0), new Vector3Int(2, 1, 0), new Vector2Byte(1, 1)));

            Assert.AreEqual(0L, new FileInfo(log.FilePath).Length);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(logPath)!, recursive: true);
        }
    }

    [TestMethod]
    public void EntityDamaged_ForPlayer_IsLoggedWithAmountAndSource()
    {
        var world = CreateWorld(playerEntityId: 0);
        var eventBus = new EventBus();
        var simulationClock = new SimulationClock();
        var logPath = CreateTempLogPath();
        try
        {
            var log = new PlayerActivityLog(world, eventBus, simulationClock, logPath, EntityNaming.For(CreateComponentManager(), new BlueprintRegistry(), new ItemCatalog()), actionSourceNaming: TestActionSources.Naming());
            simulationClock.Advance(9);

            eventBus.Publish(new EntityDamagedEvent(0, 7, ActionSource.Admin, 93, 100, "Status Effect (Burning)"));
            log.Dispose();

            var contents = File.ReadAllText(log.FilePath);
            StringAssert.Contains(contents, "DAMAGE");
            StringAssert.Contains(contents, "amount=7");
            StringAssert.Contains(contents, "Status Effect (Burning)");
            StringAssert.Contains(contents, "Admin");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(logPath)!, recursive: true);
        }
    }

    [TestMethod]
    public void EntityDamaged_ForNonPlayer_IsNotLogged()
    {
        var world = CreateWorld(playerEntityId: 0);
        var eventBus = new EventBus();
        var simulationClock = new SimulationClock();
        var logPath = CreateTempLogPath();
        try
        {
            using var log = new PlayerActivityLog(world, eventBus, simulationClock, logPath, EntityNaming.For(CreateComponentManager(), new BlueprintRegistry(), new ItemCatalog()), actionSourceNaming: TestActionSources.Naming());
            simulationClock.Advance(1);

            eventBus.Publish(new EntityDamagedEvent(1, 7, ActionSource.Admin, 93, 100, "Status Effect (Burning)"));

            Assert.AreEqual(0L, new FileInfo(log.FilePath).Length);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(logPath)!, recursive: true);
        }
    }

    /// <summary>HealthDamage.Apply already publishes this case (player as Source, an NPC as the damaged EntityId) -- this guards that the log's own filter doesn't drop it.</summary>
    [TestMethod]
    public void EntityDamaged_PlayerIsSourceOfDamageToNonPlayer_IsLoggedWithTarget()
    {
        var world = CreateWorld(playerEntityId: 0);
        var eventBus = new EventBus();
        var simulationClock = new SimulationClock();
        var logPath = CreateTempLogPath();
        try
        {
            var log = new PlayerActivityLog(world, eventBus, simulationClock, logPath, EntityNaming.For(CreateComponentManager(), new BlueprintRegistry(), new ItemCatalog()), actionSourceNaming: TestActionSources.Naming());
            simulationClock.Advance(3);

            eventBus.Publish(new EntityDamagedEvent(5, 12, ActionSource.FromEntity(CreateComponentManager(), IssueKeys(new EntityKeys()), 0, TestSources.NamingIn(CreateComponentManager())), 88, 100, "Default Attack"));
            log.Dispose();

            var contents = File.ReadAllText(log.FilePath);
            StringAssert.Contains(contents, "DAMAGE");
            StringAssert.Contains(contents, "amount=12");
            StringAssert.Contains(contents, "target=5");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(logPath)!, recursive: true);
        }
    }

    [TestMethod]
    public void EntityDamaged_TargetHasDisplayTextComponent_LogsNameAlongsideEntityId()
    {
        var world = CreateWorld(playerEntityId: 0);
        var eventBus = new EventBus();
        var simulationClock = new SimulationClock();
        var logPath = CreateTempLogPath();
        var componentManager = CreateComponentManager();
        componentManager.Merge(5, new DisplayTextComponent("Goblin1", "A goblin."));
        try
        {
            var log = new PlayerActivityLog(world, eventBus, simulationClock, logPath, EntityNaming.For(componentManager, new BlueprintRegistry(), new ItemCatalog()), actionSourceNaming: TestActionSources.Naming());
            simulationClock.Advance(4);

            eventBus.Publish(new EntityDamagedEvent(5, 12, ActionSource.FromEntity(CreateComponentManager(), IssueKeys(new EntityKeys()), 0, TestSources.NamingIn(CreateComponentManager())), 88, 100, "Default Attack"));
            log.Dispose();

            var contents = File.ReadAllText(log.FilePath);
            StringAssert.Contains(contents, "target=Goblin1 (#5)");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(logPath)!, recursive: true);
        }
    }

    [TestMethod]
    public void EntityDamaged_SourceEntityHasDisplayTextComponent_LogsNameAlongsideEntityId()
    {
        var world = CreateWorld(playerEntityId: 0);
        var eventBus = new EventBus();
        var simulationClock = new SimulationClock();
        var logPath = CreateTempLogPath();
        var componentManager = CreateComponentManager();
        componentManager.Merge(0, new DisplayTextComponent("PlayerOne", "The player."));
        try
        {
            var log = new PlayerActivityLog(world, eventBus, simulationClock, logPath, EntityNaming.For(componentManager, new BlueprintRegistry(), new ItemCatalog()), actionSourceNaming: TestActionSources.Naming());
            simulationClock.Advance(4);

            eventBus.Publish(new EntityDamagedEvent(5, 12, ActionSource.FromEntity(componentManager, IssueKeys(new EntityKeys()), 0, TestSources.NamingIn(componentManager)), 88, 100, "Default Attack"));
            log.Dispose();

            var contents = File.ReadAllText(log.FilePath);
            StringAssert.Contains(contents, "source=PlayerOne");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(logPath)!, recursive: true);
        }
    }

    [TestMethod]
    public void EntityDamaged_PlayerIsItsOwnSource_LogsSelf()
    {
        var world = CreateWorld(playerEntityId: 0);
        var eventBus = new EventBus();
        var simulationClock = new SimulationClock();
        var logPath = CreateTempLogPath();
        var componentManager = CreateComponentManager();
        var entityKeys = IssueKeys(new EntityKeys());
        componentManager.Merge(0, new DisplayTextComponent("PlayerOne", "The player."));
        try
        {
            var log = new PlayerActivityLog(world, eventBus, simulationClock, logPath, EntityNaming.For(componentManager, new BlueprintRegistry(), new ItemCatalog()), actionSourceNaming: TestActionSources.Naming(entityKeys: entityKeys));

            eventBus.Publish(new EntityDamagedEvent(0, 12, ActionSource.FromEntity(componentManager, entityKeys, 0, TestSources.NamingIn(componentManager)), 88, 100, "Default Attack"));
            log.Dispose();

            var contents = File.ReadAllText(log.FilePath);
            StringAssert.Contains(contents, "source=Self");
            StringAssert.Contains(contents, "target=PlayerOne (#0)");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(logPath)!, recursive: true);
        }
    }

    [TestMethod]
    public void EntityDamaged_ByAnotherEntitysAction_LogsTheActionAndTheEntity()
    {
        var world = CreateWorld(playerEntityId: 0);
        var eventBus = new EventBus();
        var simulationClock = new SimulationClock();
        var logPath = CreateTempLogPath();
        var componentManager = CreateComponentManager();
        var entityKeys = IssueKeys(new EntityKeys());
        componentManager.Merge(5, new DisplayTextComponent("Goblin", "A goblin."));
        try
        {
            var log = new PlayerActivityLog(world, eventBus, simulationClock, logPath, EntityNaming.For(componentManager, new BlueprintRegistry(), new ItemCatalog()), actionSourceNaming: TestActionSources.Naming(entityKeys: entityKeys));

            var source = ActionSource.FromEntity(componentManager, entityKeys, 5, TestSources.NamingIn(componentManager), new SourceCause(SourceCauseKind.Action, "Toxic Strike"));
            eventBus.Publish(new EntityDamagedEvent(0, 12, source, 88, 100, "Toxic Strike"));
            log.Dispose();

            StringAssert.Contains(File.ReadAllText(log.FilePath), "source=Toxic Strike (Goblin)");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(logPath)!, recursive: true);
        }
    }

    [TestMethod]
    public void EntityHealed_PlayerHealedThemself_LogsSelf()
    {
        var world = CreateWorld(playerEntityId: 0);
        var eventBus = new EventBus();
        var simulationClock = new SimulationClock();
        var logPath = CreateTempLogPath();
        try
        {
            var log = new PlayerActivityLog(world, eventBus, simulationClock, logPath, EntityNaming.For(CreateComponentManager(), new BlueprintRegistry(), new ItemCatalog()), actionSourceNaming: TestActionSources.Naming());

            eventBus.Publish(new EntityHealedEvent(0, 12f, 0, 93f, 100f, "Healing Potion"));
            log.Dispose();

            StringAssert.Contains(File.ReadAllText(log.FilePath), "source=Self");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(logPath)!, recursive: true);
        }
    }

    [TestMethod]
    public void EntityHealed_ForPlayer_IsLoggedWithAmountAndSource()
    {
        var world = CreateWorld(playerEntityId: 0);
        var eventBus = new EventBus();
        var simulationClock = new SimulationClock();
        var logPath = CreateTempLogPath();
        try
        {
            var log = new PlayerActivityLog(world, eventBus, simulationClock, logPath, EntityNaming.For(CreateComponentManager(), new BlueprintRegistry(), new ItemCatalog()), actionSourceNaming: TestActionSources.Naming());
            simulationClock.Advance(9);

            eventBus.Publish(new EntityHealedEvent(0, 12f, null, 93f, 100f, "Regeneration"));
            log.Dispose();

            var contents = File.ReadAllText(log.FilePath);
            StringAssert.Contains(contents, "HEAL");
            StringAssert.Contains(contents, "amount=12");
            StringAssert.Contains(contents, "Regeneration");
            StringAssert.Contains(contents, "Admin");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(logPath)!, recursive: true);
        }
    }

    [TestMethod]
    public void EntityHealed_ForNonPlayer_IsNotLogged()
    {
        var world = CreateWorld(playerEntityId: 0);
        var eventBus = new EventBus();
        var simulationClock = new SimulationClock();
        var logPath = CreateTempLogPath();
        try
        {
            using var log = new PlayerActivityLog(world, eventBus, simulationClock, logPath, EntityNaming.For(CreateComponentManager(), new BlueprintRegistry(), new ItemCatalog()), actionSourceNaming: TestActionSources.Naming());
            simulationClock.Advance(1);

            eventBus.Publish(new EntityHealedEvent(1, 12f, null, 93f, 100f, "Regeneration"));

            Assert.AreEqual(0L, new FileInfo(log.FilePath).Length);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(logPath)!, recursive: true);
        }
    }

    /// <summary>HealthHeal.Apply already publishes this case (player as Source, an NPC as the healed EntityId) -- this guards that the log's own filter doesn't drop it, mirroring EntityDamaged_PlayerIsSourceOfDamageToNonPlayer_IsLoggedWithTarget.</summary>
    [TestMethod]
    public void EntityHealed_PlayerIsSourceOfHealToNonPlayer_IsLoggedWithTarget()
    {
        var world = CreateWorld(playerEntityId: 0);
        var eventBus = new EventBus();
        var simulationClock = new SimulationClock();
        var logPath = CreateTempLogPath();
        try
        {
            var log = new PlayerActivityLog(world, eventBus, simulationClock, logPath, EntityNaming.For(CreateComponentManager(), new BlueprintRegistry(), new ItemCatalog()), actionSourceNaming: TestActionSources.Naming());
            simulationClock.Advance(3);

            eventBus.Publish(new EntityHealedEvent(5, 20f, 0, 88f, 100f, "Heal"));
            log.Dispose();

            var contents = File.ReadAllText(log.FilePath);
            StringAssert.Contains(contents, "HEAL");
            StringAssert.Contains(contents, "amount=20");
            StringAssert.Contains(contents, "target=5");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(logPath)!, recursive: true);
        }
    }

    [TestMethod]
    public void ImmunityBlocked_ForPlayer_IsLoggedWithTypeAndSource()
    {
        var world = CreateWorld(playerEntityId: 0);
        var eventBus = new EventBus();
        var simulationClock = new SimulationClock();
        var logPath = CreateTempLogPath();
        try
        {
            var log = new PlayerActivityLog(world, eventBus, simulationClock, logPath, EntityNaming.For(CreateComponentManager(), new BlueprintRegistry(), new ItemCatalog()), actionSourceNaming: TestActionSources.Naming());
            simulationClock.Advance(9);

            eventBus.Publish(new ImmunityBlockedEvent(0, StatusEffectType.Burning, ActionSource.FromEntity(CreateComponentManager(), IssueKeys(new EntityKeys()), 7, TestSources.NamingIn(CreateComponentManager()))));
            log.Dispose();

            var contents = File.ReadAllText(log.FilePath);
            StringAssert.Contains(contents, "BLOCKED");
            StringAssert.Contains(contents, "Burning");
            StringAssert.Contains(contents, "target=0");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(logPath)!, recursive: true);
        }
    }

    [TestMethod]
    public void ImmunityBlocked_ForNonPlayer_IsNotLogged()
    {
        var world = CreateWorld(playerEntityId: 0);
        var eventBus = new EventBus();
        var simulationClock = new SimulationClock();
        var logPath = CreateTempLogPath();
        try
        {
            using var log = new PlayerActivityLog(world, eventBus, simulationClock, logPath, EntityNaming.For(CreateComponentManager(), new BlueprintRegistry(), new ItemCatalog()), actionSourceNaming: TestActionSources.Naming());
            simulationClock.Advance(1);

            eventBus.Publish(new ImmunityBlockedEvent(1, StatusEffectType.Poison, ActionSource.Admin));

            Assert.AreEqual(0L, new FileInfo(log.FilePath).Length);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(logPath)!, recursive: true);
        }
    }

    /// <summary>Mirrors EntityDamaged_PlayerIsSourceOfDamageToNonPlayer_IsLoggedWithTarget -- the player attempting (and being blocked) to inflict an effect on an immune NPC must still be logged.</summary>
    [TestMethod]
    public void ImmunityBlocked_PlayerIsSourceOnNonPlayerTarget_IsLoggedWithTarget()
    {
        var world = CreateWorld(playerEntityId: 0);
        var eventBus = new EventBus();
        var simulationClock = new SimulationClock();
        var logPath = CreateTempLogPath();
        try
        {
            var log = new PlayerActivityLog(world, eventBus, simulationClock, logPath, EntityNaming.For(CreateComponentManager(), new BlueprintRegistry(), new ItemCatalog()), actionSourceNaming: TestActionSources.Naming());
            simulationClock.Advance(3);

            eventBus.Publish(new ImmunityBlockedEvent(5, StatusEffectType.Poison, ActionSource.FromEntity(CreateComponentManager(), IssueKeys(new EntityKeys()), 0, TestSources.NamingIn(CreateComponentManager()))));
            log.Dispose();

            var contents = File.ReadAllText(log.FilePath);
            StringAssert.Contains(contents, "BLOCKED");
            StringAssert.Contains(contents, "target=5");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(logPath)!, recursive: true);
        }
    }
}
