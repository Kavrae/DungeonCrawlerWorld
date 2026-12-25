using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Engine.Tiles;
using Game.Modules.Auras;
using Game.Modules.Auras.Components;
using Game.Modules.Core.Components;
using Game.Terrain;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;

namespace Game.Modules.Sight;

/// <summary>How lit each tile of a rectangle is: every light-emitting aura reaching it added up, capped at full, over an ambient level.</summary>
/// <remarks>
/// <para>
/// PLAN-field-of-view-and-darkness.md, Decisions 5-7. Light is a property of an aura (AuraDefinition.EmitsLight): each
/// source of one lights the tiles around it that it can see, walls stopping it as they stop every aura, as strong as its
/// power at the source and fading by straight-line distance to nothing LightExtension tiles past its size (LightFalloff);
/// the aura's Falloff is its effects' alone. Unlike an aura's effects, light adds: two torches light a tile more
/// than one. A tile's colour is the sources' glow colours weighted by what each gives and by the square of how saturated each is
/// (ColorWeightOf): white, grey or uncoloured light brightens a tile without washing out a coloured source's tint, and a
/// strongly coloured source outweighs a paler one, so lava's orange still shows under a torch and beside the crawler's light.
/// </para>
/// <para>
/// Worked out only over the rectangle Refresh is given (the player's view), from every source that can reach it, held as
/// whole sums of light units (LightFalloff.UnitsPerPower) and colour per tile in two layers:
/// </para>
/// <list type="bullet">
/// <item>Standing light -- terrain from the map, and sources that stand still from the AuraField's index -- is gathered
/// again only when the rectangle, the walls or the field (AuraField.Version) change, and laid out again only when what was
/// gathered differs.</item>
/// <item>Moving light -- AuraPulseSources' carriers -- is gathered again when a light source is added or removed, or one
/// is carried by something that moved near the rectangle this frame, and changed source by source: a source no longer
/// there takes its light out, a new one (a carrier that moved is both) puts its own in. The sums are whole numbers, so
/// taking light out leaves exactly what was there before it.</item>
/// </list>
/// <para>Pools are fetched on first Refresh, so a build without the Auras module never asks for them.</para>
/// </remarks>
public sealed class LightField : ILightLevels
{
    /// <summary>The power a light source gives a tile for it to be fully lit by that source alone.</summary>
    public const int FullLightPower = 8;

    /// <summary>The light level a tile in view must have to be seen, unless a field is given another (SeenLightLevel).</summary>
    public const float DefaultSeenLightLevel = 0.1f;

    private const int FullLightUnits = FullLightPower * LightFalloff.UnitsPerPower;

    private const int LargestFootprintTiles = 3;

    /// <summary>How far past the rectangle asked for the light is worked out, so a step of the player inside it moves nothing.</summary>
    private const int RegionMarginTiles = 16;

    /// <summary>How far past the light's region walls are counted (SightBlockerCounts): twice the radius of any ordinary light, so one standing outside the region is covered too.</summary>
    private const int WallCountMarginTiles = 16;

    /// <summary>The standing sources from which counting the walls costs less than the sweeps it saves.</summary>
    private const int SourcesWorthCountingWallsFor = 64;

    private readonly ComponentManager _componentManager;
    private readonly IMapQuery _map;
    private readonly ISightBlockers _walls;
    private readonly TerrainRegistry _terrain;
    private readonly AuraCatalog _auras;
    private readonly AuraField _auraField;
    private readonly AuraPulseSources _pulses;
    private readonly FrameEventBuffer<EntityMovedEvent> _movedEntities;
    private readonly SimulationScope _simulationScope;

    private readonly TileVisibility _sourceSight = new();
    private readonly SightBlockerCounts _wallCounts = new();
    private bool _hasWallCounts;
    private readonly List<LightSource> _standingSources = [];
    private readonly List<LightSource> _movingSources = [];
    private readonly List<LightSource> _gatheredSources = [];
    private readonly List<LightSource> _leftSources = [];
    private readonly List<PulseSourceReach> _pulseScratch = [];
    private readonly List<(Vector3Int Position, ushort Power, byte Size)> _entityScratch = [];

    private MultiComponentPool<AuraSourceComponent>? _sourcePool;
    private readonly LightFalloff _falloff = new();
    private bool[] _emitsLightByAuraId = [];
    private int[] _lightExtensionByAuraId = [];
    private int _maximumLightExtension;
    private int _emitsLightBuiltForAuraCount = -1;
    private AuraSourceComponent[]?[]? _lightAurasByTerrainTypeId;
    private int _lightTerrainBuiltForCount = -1;
    private int _maximumTerrainLightRadius;

    private LightSum[] _standing = [];
    private LightSum[] _moving = [];
    private bool _hasRegion;
    private int _minX;
    private int _minY;
    private int _width;
    private int _height;
    private int _layer;
    private int _builtForWallsVersion;
    private bool _standingMayHaveChanged;
    private DirectComponentPool<TransformComponent>? _transforms;
    private int _requestedMinX;
    private int _requestedMinY;
    private int _requestedMaxX;
    private int _requestedMaxY;
    private bool _movingMayHaveChanged;
    private bool _anyLit;
    private int _litMinX;
    private int _litMinY;
    private int _litMaxX;
    private int _litMaxY;

    public LightField(ComponentManager componentManager, IMapQuery map, ISightBlockers walls, TerrainRegistry terrain, AuraCatalog auras, AuraField auraField, AuraPulseSources pulses, FrameEventBuffer<EntityMovedEvent> movedEntities, SimulationScope simulationScope, EventBus eventBus)
    {
        _componentManager = componentManager;
        _map = map;
        _walls = walls;
        _terrain = terrain;
        _auras = auras;
        _auraField = auraField;
        _pulses = pulses;
        _movedEntities = movedEntities;
        _simulationScope = simulationScope;
        eventBus.Subscribe<AuraSourceRemovedEvent>(OnAuraSourceRemoved);
        auraField.SourceReachChanged += OnFieldSourceReachChanged;
    }

    /// <summary>Added to every tile, from 0 (the dungeon's darkness) to 1 (everything fully lit): SightModule.AmbientLight.</summary>
    public float AmbientLight { get; set; }

    /// <summary>The light level a tile in view must have to be seen.</summary>
    public float SeenLightLevel { get; init; } = DefaultSeenLightLevel;

    /// <summary>Changes whenever a level or colour in the rectangle may have changed.</summary>
    public int Version { get; private set; }

    /// <summary>Works out the light over the rectangle again where anything that decides it may have changed since it last did.</summary>
    /// <remarks>
    /// The light is held over the rectangle and RegionMarginTiles past it, so a rectangle that moves a little (the player's
    /// view as they step) still lies inside it and nothing is laid out again; only one that leaves it moves the region.
    /// The standing light is stale only when a source of a light-emitting aura near the region is added or removed
    /// (AuraField.SourceReachChanged), never for another aura or a source far away. The moving light is kept for the
    /// rectangle alone, gathered again as it moves: over the margin it was gathered far more often for nothing read.
    /// </remarks>
    /// <returns>Whether any tile's light may have changed.</returns>
    /// <param name="layer">The layer shown; Flying is lit as the Ground under it (PlayerSight.SightLayerOf).</param>
    public bool Refresh(int minX, int minY, int width, int height, int layer)
    {
        layer = PlayerSight.SightLayerOf(layer);
        var sourcePool = _sourcePool ??= SubscribeToSources();
        var requestChanged = minX != _requestedMinX || minY != _requestedMinY || minX + width != _requestedMaxX || minY + height != _requestedMaxY;
        _requestedMinX = minX;
        _requestedMinY = minY;
        _requestedMaxX = minX + width;
        _requestedMaxY = minY + height;
        if (!_movingMayHaveChanged && _hasRegion)
        {
            _movingMayHaveChanged = requestChanged || AnyLightCarrierMovedNear(sourcePool);
        }

        var sameRegion = _hasRegion && layer == _layer && minX >= _minX && minY >= _minY && minX + width <= _minX + _width && minY + height <= _minY + _height;
        var wallsChanged = _walls.Version != _builtForWallsVersion;
        var standingStale = !sameRegion || wallsChanged || _standingMayHaveChanged;
        if (!standingStale && !_movingMayHaveChanged)
        {
            if (requestChanged)
            {
                FindLitBounds();
            }

            return false;
        }

        _movingMayHaveChanged = false;
        _standingMayHaveChanged = false;
        _builtForWallsVersion = _walls.Version;
        if (!sameRegion)
        {
            UseRegion(minX - RegionMarginTiles, minY - RegionMarginTiles, width + (2 * RegionMarginTiles), height + (2 * RegionMarginTiles), layer);
        }

        var relayAll = !sameRegion || wallsChanged;
        if (relayAll)
        {
            _hasWallCounts = false;
        }

        var changed = relayAll;
        if (standingStale)
        {
            changed |= RefreshStandingLight(relayAll);
        }

        changed |= RefreshMovingLight(relayAll);
        if (!changed)
        {
            if (requestChanged)
            {
                FindLitBounds();
            }

            return false;
        }

        FindLitBounds();
        Version++;
        return true;
    }

    /// <summary>Forgets the rectangle, so every tile reads as unlit until the next Refresh.</summary>
    public void Clear()
    {
        if (_hasRegion)
        {
            _hasRegion = false;
            Version++;
        }
    }

    /// <summary>How lit tile is, from 0 to 1: the ambient level and every light reaching it, capped at full; 0 outside the rectangle.</summary>
    public float LevelAt(int x, int y, int layer) => TryIndexOf(x, y, layer, out var index) ? LevelOf(index) : 0f;

    /// <summary>Whether tile is lit enough to be seen (SeenLightLevel).</summary>
    public bool IsLit(int x, int y, int layer) => LevelAt(x, y, layer) >= SeenLightLevel;

    /// <summary>The light on tile in one look: LevelAt's level, and the colour of the light -- each coloured source's glow colour weighted by what it gives there and by its saturation, black where no coloured source reaches; dark outside the rectangle.</summary>
    /// <remarks>
    /// The colour is blended here, in Game, unlike an aura's glow (Presentation's AuraGlowBlend): the field already keeps a
    /// power- and saturation-weighted colour sum per tile, changed source by source as light comes and goes, so a tile's colour is one
    /// division. Blending it anywhere else would need every source's share of every tile (IMPLEMENTATION-NOTES "Field of
    /// view and darkness").
    /// </remarks>
    public LightSample LightAt(int x, int y, int layer)
    {
        if (!TryIndexOf(x, y, layer, out var index))
        {
            return LightSample.Dark;
        }

        var standing = _standing[index];
        var moving = _moving[index];
        var colorWeight = standing.ColorWeight + moving.ColorWeight;
        var level = LevelOf(index);
        if (colorWeight <= 0)
        {
            return new LightSample(level, Color.Black);
        }

        var scale = 1f / (colorWeight * (float)byte.MaxValue);
        return new LightSample(level, new Color((standing.Red + moving.Red) * scale, (standing.Green + moving.Green) * scale, (standing.Blue + moving.Blue) * scale));
    }

    private float LevelOf(int index) => Math.Min(1f, AmbientLight + ((_standing[index].Units + _moving[index].Units) / (float)FullLightUnits));

    /// <summary>How far, in tiles of Chebyshev distance from the footprint, the farthest tile lit enough to be seen lies: every tile when the ambient level alone is enough, -1 when none is lit.</summary>
    /// <remarks>What sight need sweep no further than: a tile past it is too dark to be seen whatever is in view.</remarks>
    public int LitReachFrom(int footprintMinX, int footprintMinY, int footprintWidth, int footprintHeight)
    {
        if (AmbientLight >= SeenLightLevel)
        {
            return int.MaxValue;
        }

        if (!_hasRegion || !_anyLit)
        {
            return -1;
        }

        var footprintMaxX = footprintMinX + footprintWidth - 1;
        var footprintMaxY = footprintMinY + footprintHeight - 1;
        var reachX = Math.Max(Math.Max(footprintMinX - _litMinX, _litMaxX - footprintMaxX), 0);
        var reachY = Math.Max(Math.Max(footprintMinY - _litMinY, _litMaxY - footprintMaxY), 0);
        return Math.Max(reachX, reachY);
    }

    private MultiComponentPool<AuraSourceComponent> SubscribeToSources()
    {
        var pool = _componentManager.GetMultiPool<AuraSourceComponent>();
        pool.ComponentChanged += (entityId, denseIndex) =>
        {
            if (!_movingMayHaveChanged && IsLightSourceNearRegion(entityId, pool.GetReadonlyByDenseIndex(denseIndex)))
            {
                _movingMayHaveChanged = true;
            }
        };
        return pool;
    }

    /// <summary>A source taken off an entity: the moving light may have lost it, if it emitted light near the region.</summary>
    private void OnAuraSourceRemoved(AuraSourceRemovedEvent removed)
    {
        if (!_movingMayHaveChanged && IsLightSourceNearRegion(removed.EntityId, removed.Source))
        {
            _movingMayHaveChanged = true;
        }
    }

    /// <summary>A field source was added or removed: the standing light may have changed, if its aura emits light and that light reaches the region.</summary>
    private void OnFieldSourceReachChanged(byte auraId, Vector3Int position, int reach)
    {
        if (!_standingMayHaveChanged && _hasRegion && EmitsLightByAuraId()[auraId] && IsNearRegion(position, reach + _lightExtensionByAuraId[auraId]))
        {
            _standingMayHaveChanged = true;
        }
    }

    /// <summary>Whether source emits light and its carrier stands near enough the region to reach it; true for one whose carrier can't be found.</summary>
    private bool IsLightSourceNearRegion(int entityId, AuraSourceComponent source)
    {
        if (!_hasRegion || !EmitsLightByAuraId()[source.AuraId])
        {
            return false;
        }

        var transforms = _transforms ??= _componentManager.GetDirectPool<TransformComponent>();
        return !transforms.TryGetReadonly(entityId, out var transform) || IsNearRequest(transform.Position, source.Size + _lightExtensionByAuraId[source.AuraId]);
    }

    private bool AnyLightCarrierMovedNear(MultiComponentPool<AuraSourceComponent> sourcePool)
    {
        EmitsLightByAuraId();
        var reach = _pulses.MaximumReach + _maximumLightExtension;
        foreach (var moved in _movedEntities.ItemSpan)
        {
            if ((IsNearRequest(moved.OldPosition, reach) || IsNearRequest(moved.NewPosition, reach)) &&
                _simulationScope.IsSimulated(moved.EntityId) && sourcePool.Has(moved.EntityId) && CarriesLight(sourcePool, moved.EntityId))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a source at position with this reach may light a tile of the rectangle last asked for, the only tiles moving light is kept for.</summary>
    private bool IsNearRequest(Vector3Int position, int reach)
    {
        var margin = reach + LargestFootprintTiles;
        return position.X >= _requestedMinX - margin && position.X < _requestedMaxX + margin && position.Y >= _requestedMinY - margin && position.Y < _requestedMaxY + margin;
    }

    private bool IsNearRegion(Vector3Int position, int reach)
    {
        var margin = reach + LargestFootprintTiles;
        return position.X >= _minX - margin && position.X < _minX + _width + margin && position.Y >= _minY - margin && position.Y < _minY + _height + margin;
    }

    private void UseRegion(int minX, int minY, int width, int height, int layer)
    {
        _hasRegion = true;
        _minX = minX;
        _minY = minY;
        _width = width;
        _height = height;
        _layer = layer;
        var area = width * height;
        if (_standing.Length < area)
        {
            _standing = new LightSum[area];
            _moving = new LightSum[area];
        }
    }

    /// <summary>Gathers the standing sources again and lays them out if they differ from the last ones (or relayAll says the rectangle or walls changed).</summary>
    private bool RefreshStandingLight(bool relayAll)
    {
        _gatheredSources.Clear();
        GatherTerrainSources();
        GatherFieldEntitySources();
        if (!relayAll && _gatheredSources.SequenceEqual(_standingSources))
        {
            return false;
        }

        _standingSources.Clear();
        _standingSources.AddRange(_gatheredSources);
        if (!_hasWallCounts && _standingSources.Count >= SourcesWorthCountingWallsFor)
        {
            _wallCounts.Count(_walls, _minX - WallCountMarginTiles, _minY - WallCountMarginTiles, _width + (2 * WallCountMarginTiles), _height + (2 * WallCountMarginTiles), _layer);
            _hasWallCounts = true;
        }

        Array.Clear(_standing, 0, _width * _height);
        foreach (var source in _standingSources)
        {
            AddLight(source, _standing, sign: 1);
        }

        return true;
    }

    /// <summary>Gathers the moving sources again and changes the moving light by what differs: each source gone taken out, each new one put in; all of it laid out again when relayAll.</summary>
    private bool RefreshMovingLight(bool relayAll)
    {
        _gatheredSources.Clear();
        GatherPulseSources();
        if (relayAll)
        {
            _movingSources.Clear();
            _movingSources.AddRange(_gatheredSources);
            Array.Clear(_moving, 0, _width * _height);
            foreach (var source in _movingSources)
            {
                AddLight(source, _moving, sign: 1);
            }

            return true;
        }

        _leftSources.Clear();
        _leftSources.AddRange(_movingSources);
        var changed = false;
        foreach (var source in _gatheredSources)
        {
            var index = _leftSources.IndexOf(source);
            if (index >= 0)
            {
                _leftSources[index] = _leftSources[^1];
                _leftSources.RemoveAt(_leftSources.Count - 1);
                continue;
            }

            AddLight(source, _moving, sign: 1);
            changed = true;
        }

        foreach (var source in _leftSources)
        {
            AddLight(source, _moving, sign: -1);
            changed = true;
        }

        _movingSources.Clear();
        _movingSources.AddRange(_gatheredSources);
        return changed;
    }

    private bool TryIndexOf(int x, int y, int layer, out int index)
    {
        var localX = x - _minX;
        var localY = y - _minY;
        if (!_hasRegion || PlayerSight.SightLayerOf(layer) != _layer || (uint)localX >= (uint)_width || (uint)localY >= (uint)_height)
        {
            index = -1;
            return false;
        }

        index = (localY * _width) + localX;
        return true;
    }

    private bool CarriesLight(MultiComponentPool<AuraSourceComponent> sourcePool, int entityId)
    {
        var emitsLight = EmitsLightByAuraId();
        for (var denseIndex = sourcePool.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = sourcePool.GetNextDenseIndex(denseIndex))
        {
            if (emitsLight[sourcePool.GetReadonlyByDenseIndex(denseIndex).AuraId])
            {
                return true;
            }
        }

        return false;
    }

    private bool[] EmitsLightByAuraId()
    {
        if (_emitsLightBuiltForAuraCount == _auras.Count)
        {
            return _emitsLightByAuraId;
        }

        var emitsLight = new bool[AuraCatalog.Capacity];
        var lightExtensions = new int[AuraCatalog.Capacity];
        _maximumLightExtension = 0;
        for (var auraId = 0; auraId < _auras.Count; auraId++)
        {
            var aura = _auras.Get((byte)auraId);
            if (aura.EmitsLight)
            {
                emitsLight[auraId] = true;
                lightExtensions[auraId] = aura.LightExtension;
                _maximumLightExtension = Math.Max(_maximumLightExtension, aura.LightExtension);
            }
        }

        _emitsLightByAuraId = emitsLight;
        _lightExtensionByAuraId = lightExtensions;
        _emitsLightBuiltForAuraCount = _auras.Count;
        _lightTerrainBuiltForCount = -1;
        return emitsLight;
    }

    private AuraSourceComponent[]?[]? LightAurasByTerrainTypeId()
    {
        var emitsLight = EmitsLightByAuraId();
        if (_lightTerrainBuiltForCount == _terrain.Count)
        {
            return _lightAurasByTerrainTypeId;
        }

        _maximumTerrainLightRadius = 0;
        _lightAurasByTerrainTypeId = null;
        if (TerrainAuraSources.AurasByTypeId(_terrain, _auras) is { } byTypeId)
        {
            var lightByTypeId = new AuraSourceComponent[]?[byTypeId.Length];
            for (var typeId = 0; typeId < byTypeId.Length; typeId++)
            {
                if (byTypeId[typeId]?.Where(aura => emitsLight[aura.AuraId]).ToArray() is { Length: > 0 } lightAuras)
                {
                    lightByTypeId[typeId] = lightAuras;
                    _maximumTerrainLightRadius = Math.Max(_maximumTerrainLightRadius, lightAuras.Max(aura => aura.Size + _lightExtensionByAuraId[aura.AuraId]));
                    _lightAurasByTerrainTypeId = lightByTypeId;
                }
            }
        }

        _lightTerrainBuiltForCount = _terrain.Count;
        return _lightAurasByTerrainTypeId;
    }

    private void GatherTerrainSources()
    {
        if (LightAurasByTerrainTypeId() is not { } lightByTypeId || Map.TerrainLayerFor(_layer) is null)
        {
            return;
        }

        var reach = _maximumTerrainLightRadius;
        for (var y = _minY - reach; y < _minY + _height + reach; y++)
        {
            for (var x = _minX - reach; x < _minX + _width + reach; x++)
            {
                var position = new Vector3Int(x, y, _layer);
                if (!_map.IsOnMap(position))
                {
                    continue;
                }

                var typeId = _map.GetTerrainAt(position).TypeId;
                if (typeId >= lightByTypeId.Length || lightByTypeId[typeId] is not { } lightAuras)
                {
                    continue;
                }

                foreach (var aura in lightAuras)
                {
                    _gatheredSources.Add(new LightSource(aura.AuraId, position, aura.Power, aura.Size + _lightExtensionByAuraId[aura.AuraId]));
                }
            }
        }
    }

    private void GatherFieldEntitySources()
    {
        var emitsLight = EmitsLightByAuraId();
        for (var auraId = 0; auraId < _auras.Count; auraId++)
        {
            if (!emitsLight[auraId])
            {
                continue;
            }

            var extension = _lightExtensionByAuraId[auraId];
            var reach = _auraField.MaximumEntitySourceSizeOf((byte)auraId) + extension;
            _entityScratch.Clear();
            _auraField.CollectEntitySourcesIn((byte)auraId, _minX - reach, _minY - reach, _minX + _width + reach, _minY + _height + reach, _entityScratch);
            foreach (var (position, power, size) in _entityScratch)
            {
                if (PlayerSight.SightLayerOf(position.Z) == _layer)
                {
                    _gatheredSources.Add(new LightSource((byte)auraId, position with { Z = _layer }, power, size + extension));
                }
            }
        }
    }

    /// <remarks>
    /// Collected over a wider rectangle, since a light reaches past its aura and is round where an aura is a diamond:
    /// the extension covers a source beside the rectangle, a quarter of the reach more one off its corner.
    /// </remarks>
    private void GatherPulseSources()
    {
        var emitsLight = EmitsLightByAuraId();
        var margin = _maximumLightExtension + ((_pulses.MaximumReach + 3) / 4);
        var minX = _requestedMinX - margin;
        var minY = _requestedMinY - margin;
        var maxX = _requestedMaxX + margin;
        var maxY = _requestedMaxY + margin;
        _pulseScratch.Clear();
        _pulses.CollectSourcesReaching(minX, minY, maxX, maxY, _layer, _pulseScratch);
        if (_layer == (int)MapLayer.Ground)
        {
            _pulses.CollectSourcesReaching(minX, minY, maxX, maxY, (int)MapLayer.Flying, _pulseScratch);
        }

        foreach (var pulse in _pulseScratch)
        {
            if (emitsLight[pulse.AuraId])
            {
                _gatheredSources.Add(new LightSource(pulse.AuraId, pulse.Center with { Z = _layer }, pulse.Power, pulse.Size + _lightExtensionByAuraId[pulse.AuraId]));
            }
        }
    }

    /// <summary>Adds source's light to sums over the tiles in its radius it can see (sign 1), or takes it back out (sign -1).</summary>
    private void AddLight(LightSource source, LightSum[] sums, int sign)
    {
        var center = source.Center;
        var radius = source.Radius;
        var unitsByDistanceSquared = _falloff.UnitsByDistanceSquared(source.Power, radius);
        var seesAll = _hasWallCounts && _wallCounts.IsClearAround(center.X, center.Y, radius);
        if (!seesAll)
        {
            LineOfSight.ComputeVisibleFromFootprint(center, new Vector2Byte(1, 1), radius, _walls, _sourceSight);
        }

        var color = _auras.Get(source.AuraId).GlowColor;
        var saturation = ColorWeightOf(color);
        var firstY = Math.Max(center.Y - radius, _minY);
        var lastY = Math.Min(center.Y + radius, _minY + _height - 1);
        for (var y = firstY; y <= lastY; y++)
        {
            var rowDistanceSquared = (y - center.Y) * (y - center.Y);
            var firstX = Math.Max(center.X - radius, _minX);
            var lastX = Math.Min(center.X + radius, _minX + _width - 1);
            for (var x = firstX; x <= lastX; x++)
            {
                var distanceSquared = rowDistanceSquared + ((x - center.X) * (x - center.X));
                if (distanceSquared >= unitsByDistanceSquared.Length || (!seesAll && !_sourceSight.IsVisible(x, y, center.Z)))
                {
                    continue;
                }

                var units = sign * unitsByDistanceSquared[distanceSquared];
                ref var sum = ref sums[((y - _minY) * _width) + (x - _minX)];
                sum.Units += units;
                var colorWeight = (long)units * saturation;
                sum.ColorWeight += colorWeight;
                sum.Red += colorWeight * color.R;
                sum.Green += colorWeight * color.G;
                sum.Blue += colorWeight * color.B;
            }
        }
    }

    /// <summary>How much color decides a tile's light colour, from 0 (white, grey or black: brightness only) to 255 (fully saturated): the square of its saturation, (max - min) / max of its channels, so a strongly coloured light outweighs a pale one.</summary>
    private static int ColorWeightOf(Color color)
    {
        var maximum = Math.Max(color.R, Math.Max(color.G, color.B));
        if (maximum == 0)
        {
            return 0;
        }

        var minimum = Math.Min(color.R, Math.Min(color.G, color.B));
        var saturation = (maximum - minimum) * byte.MaxValue / maximum;
        return saturation * saturation / byte.MaxValue;
    }

    /// <summary>Finds the lit tiles' bounds within the rectangle last asked for, not the margin around it: sight sweeps no further than what is lit in view.</summary>
    private void FindLitBounds()
    {
        _anyLit = false;
        var threshold = (SeenLightLevel - AmbientLight) * FullLightUnits;
        var firstRow = Math.Max(_requestedMinY - _minY, 0);
        var lastRow = Math.Min(_requestedMaxY - _minY, _height);
        var firstColumn = Math.Max(_requestedMinX - _minX, 0);
        var lastColumn = Math.Min(_requestedMaxX - _minX, _width);
        for (var row = firstRow; row < lastRow; row++)
        {
            var rowStart = row * _width;
            for (var column = firstColumn; column < lastColumn; column++)
            {
                if (_standing[rowStart + column].Units + _moving[rowStart + column].Units < threshold)
                {
                    continue;
                }

                var x = _minX + column;
                var y = _minY + row;
                if (!_anyLit)
                {
                    _anyLit = true;
                    _litMinX = _litMaxX = x;
                    _litMinY = _litMaxY = y;
                    continue;
                }

                _litMinX = Math.Min(_litMinX, x);
                _litMaxX = Math.Max(_litMaxX, x);
                _litMinY = Math.Min(_litMinY, y);
                _litMaxY = Math.Max(_litMaxY, y);
            }
        }
    }

    private readonly record struct LightSource(byte AuraId, Vector3Int Center, ushort Power, int Radius);

    private struct LightSum
    {
        public int Units;
        public long ColorWeight;
        public long Red;
        public long Green;
        public long Blue;
    }
}
