using Engine.ECS.Systems;
using Engine.Math;
using Engine.Settings;
using Game.Blueprints.Composites;
using Game.Blueprints.Objects;
using Game.Bootstrap;
using Game.Floors;
using Game.Modules.Actions;
using Game.Modules.Core.Components;
using Game.Modules.Movement.Components;
using Game.Spawning;
using Game.Terrain;
using Game.World;

namespace Tests.GameTests.Modules.Actions;

/// <summary>A real game session on a small open map with its player placed, run a frame at a time as the game runs it: the commands flushed, then the simulation updated.</summary>
internal sealed class PlayerSessionScene
{
    private static readonly TimeSpan FrameDuration = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);

    private const int Ground = (int)MapLayer.Ground;
    private const int MaximumFrames = 3_000;

    private long _frame;

    public PlayerSessionScene(Vector3Int playerTile, byte playerSide = 1, bool isLit = false, int mapWidth = 48)
    {
        Session = GameBootstrapper.Build(ValidatedMods.None, new Map(new Vector3Int(mapWidth, 24, 3)), TestContent.Layers, sessionSeed: 1, initialEntityCapacity: 200, initialComponentCapacity: 50,
            settingsSources: isLit ? [new CommandLineSettingsSource(["--setting=SightModule.AmbientLight=1"])] : null);
        var ecs = Session.EcsContext;
        var resolver = Session.Internals.ProcessingTierResolver;
        resolver.SetReferencePosition(playerTile);
        PlayerEntityId = FloorBuilder.ReservePlayerEntity(ecs);
        resolver.PinLocalAndNotify(PlayerEntityId);
        var definitions = Session.Catalogs.Definitions;
        Session.Internals.Factory.LoadContentFor(definitions.GetId(Player.Id));
        Session.Internals.Factory.Spawn(SpawnRequest.At(definitions.GetId(Player.Id), playerTile) with { ReservedEntityId = PlayerEntityId, Size = new Vector2Byte(playerSide, playerSide) });
        Session.World.PlayerEntityId = PlayerEntityId;
        Walk.Stopped += reason => Stops.Add(reason);
        RunFrames(2);
    }

    public GameSession Session { get; }

    public long Frame => _frame;

    public int PlayerEntityId { get; }

    public PlayerCommands Commands => Session.Commands.PlayerCommands;

    public IPlayerWalkView Walk => Session.Views.PlayerWalk;

    public List<PlayerWalkStop> Stops { get; } = [];

    public Game.World.World World => Session.World;

    public Vector3Int PlayerPosition => Session.EcsContext.ComponentManager.GetDirectPool<TransformComponent>().GetReadonly(PlayerEntityId).Position;

    public Vector3Int? TargetMapPosition => Session.EcsContext.ComponentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).TargetMapPosition;

    private static Vector3Int Tile(int x, int y) => new(x, y, Ground);

    public void Wall(int x, int y) => World.SetStructure(Tile(x, y), new TerrainCell(World.Terrain.GetId(BuiltInTerrainIds.StoneWall)));

    public int Chest(int x, int y) => Session.Internals.Factory.Spawn(new SpawnRequest(Session.Catalogs.Definitions.GetId(TreasureChest.Id), x, y));

    public void RunFrame()
    {
        Commands.Flush(default);
        _frame++;
        Session.EcsContext.Update(new EngineTime(FrameDuration * _frame, FrameDuration, IsRunningSlowly: false, _frame));
    }

    public void RunFrames(int count)
    {
        for (var frame = 0; frame < count; frame++)
        {
            RunFrame();
        }
    }

    public void RunUntilStopped()
    {
        for (var frame = 0; frame < MaximumFrames && Walk.IsWalking; frame++)
        {
            RunFrame();
        }

        Assert.IsFalse(Walk.IsWalking, "The walk never ended.");
    }

    public void RunUntilMoved()
    {
        var start = PlayerPosition;
        for (var frame = 0; frame < MaximumFrames && PlayerPosition == start; frame++)
        {
            RunFrame();
        }

        Assert.AreNotEqual(start, PlayerPosition, "The player never stepped.");
    }
}
