using UIEngine.TileMaps;
using Engine.Diagnostics;
using Engine.Math;
using Engine.Tiles;
using Game.Modules.Core.Components;
using Game.Views;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Presentation.Rendering;
using Presentation.UI.Chrome;
using Presentation.UI.ColorPalettes;
using SpriteFormat;
using UIEngine.Fonts;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Presentation.MapRendering;

/// <summary>Draws the map as the world looks through a camera: the flat fill, terrain and walls, the areas auras cover, and everything standing on them, lit by the auras' glow.</summary>
/// <remarks>
/// <para>
/// Reads the world only through IMapViewQuery and AuraView, so the game feeds it a live session and a map editor an
/// authored layout. Reads nothing about what the player is doing: its host draws targeting over it, and hands it the selection
/// as ground marks (MapGroundMark), which belong under what stands on them.
/// </para>
/// <para>
/// Two calls a frame: Update, outside the UI's pass, re-renders the cached ground and wall-top images when they are
/// stale; Draw rebuilds the glow texture when it is stale and blits the images under the occupant pass. Each is stale when the
/// camera shows something other than what it was built for (MapImageKey), so no camera move has to announce itself. What
/// the key can't see is told: terrain changes through InvalidateTerrain/InvalidateTerrainIn, and aura changes through
/// AuraView.Version, read here.
/// </para>
/// <para>
/// Draw order is significant, not incidental -- each pass lands on top of the previous one with no depth buffer
/// (SpriteEffectBatch draws in call order): the flat fill first so everything else has something to draw over,
/// then the ground (a terrain's sprite is its background; terrain with none shows the flat fill under its glyph), the
/// areas auras cover, the ground marks, the walls' tops, and the occupant pass. The glow is not a pass: the sprite effect lights each draw as it is made (see Draw).
/// </para>
/// </remarks>
public sealed class MapRenderer : IDisposable
{
    private static readonly Point OneTile = new(1, 1);
    private const int MaxTinyEntitiesDrawn = 9;
    internal const int TinyGridDimension = 3;
    /// <summary>How long one cycle of churned ground, or of a tremor's rings, takes: 2 s of simulation frames.</summary>
    private const int FeltMotionCycleFrames = 120;

    /// <summary>How long one cycle of an area's ring takes: 1 s of simulation frames, as often as auras apply.</summary>
    private const int AreaRingCycleFrames = 60;

    private const float HealthBarWidthFraction = 0.9f;
    internal const int HealthBarHeightPixels = 4;

    /// <summary>Fraction of a single tile's own size (not the corpse's own possibly-multi-tile footprint) -- anchored to the tile's top-right corner.</summary>
    private const float LootBagBadgeSizeFraction = 0.4f;

    /// <summary>The X over a corpse's footprint, so a corpse never reads as a living entity standing still.</summary>
    private static readonly Color CorpseMarkerColor = new Color(200, 30, 30) * 0.8f;

    /// <summary>Fractions of a single tile's size: how far the X's ends sit in from the footprint's edges, and how thick its lines are.</summary>
    private const float CorpseMarkerInsetFraction = 0.2f;
    private const float CorpseMarkerThicknessFraction = 0.08f;

    /// <summary>Color of a dodging entity's own inner-fade glow -- Combat Overhaul: Dodge.</summary>
    private static readonly Color DodgingGlowColor = Color.LightGreen;

    /// <summary>Boosts GlowRenderer's own 50%-at-the-edge default toward fully opaque -- see the call site's own doc comment for why the un-boosted default read as invisible.</summary>
    private const float DodgingGlowAlphaMultiplier = 2f;

    /// <summary>A Phasing occupant draws at half opacity over the Blocking one sharing its tiles, so it reads as translucently in front rather than hidden.</summary>
    private const float PhasingAlphaMultiplier = 0.5f;

    /// <summary>Fraction of a tile's own size the charging-action badge renders at, matching LootBagBadgeSizeFraction's own scale.</summary>
    private const float ChargingBadgeSizeFraction = 0.4f;


    /// <summary>How strongly a shadow under something flying darkens what it lies on.</summary>
    private const float FlyingShadowOpacity = 0.55f;

    /// <summary>How much darker than itself Ground's floor is drawn under a view of the Flying layer, so what flies stands out from it.</summary>
    private const float GroundBelowDimming = 0.6f;

    private static readonly Color MapFillColor = new(40, 40, 40);

    /// <summary>What a tile off the loaded map is drawn as, so the edge of the world reads as an edge rather than as floor with nothing on it.</summary>
    private static readonly Color OffMapColor = Color.Black;

    private static readonly FrameCostRowId TerrainCacheRebuildFrameCostRow = FrameCostRowIds.Of(FrameCostCategory.Update, "Map", "Terrain cache rebuild");

    private readonly IMapViewQuery _mapView;
    private readonly AuraView _auraView;
    private IMapSight _sight;
    private readonly MapEntityMotion _entityMotion;
    private readonly TileMapCamera _camera;
    private readonly UiRenderService _renderService;
    private readonly SpriteSheetService _spriteSheetService;


    private readonly FontStashTextMeasurer _mediumFontMeasurer;
    private readonly FontStashTextMeasurer _largeFontMeasurer;
    private readonly FontStashTextMeasurer _hugeFontMeasurer;
    private readonly FontStashTextMeasurer _mediumBelowFontMeasurer;
    private readonly FontStashTextMeasurer _largeBelowFontMeasurer;
    private readonly FontStashTextMeasurer _hugeBelowFontMeasurer;
    private readonly FontStashTextMeasurer _tinyFontMeasurer;
    private readonly FontStashTextMeasurer _badgeFontMeasurer;

    /// <summary>
    /// LootBag resolved once, not per badge per frame -- a sprite lookup by name is a
    /// string-keyed dictionary lookup, and repeating it for every corpse badge of every frame is
    /// needless work on the draw path. The first cell rather than a random one because a badge has
    /// to look the same on every corpse.
    /// </summary>
    private readonly SpriteView? _lootBagSprite;


    /// <summary>What the occupant pass draws and in what order, re-planned every frame into the same buffers.</summary>
    private readonly MapDrawOrder _drawOrder = new();

    /// <summary>The creatures on Ground under a view of the Flying layer, in the order they are drawn, re-planned every frame they are made out.</summary>
    private readonly MapDrawOrder _belowDrawOrder = new();

    /// <summary>Which walls' faces and tops are cached and which the occupant pass draws live; re-planned whenever the cached terrain image is rendered (DrawStructures), so its overhangs always match the image.</summary>
    private readonly MapWallPlan _wallPlan = new();

    /// <summary>The terrain and structures around the grid, read once per rebuild of the cached terrain image (DrawTerrainDirectly) and resolved for drawing.</summary>
    private readonly MapTerrainCells _terrainCells;

    /// <summary>The drawn sprites of this frame's watched entities, the player's grown by a tile on every side, which overhangs fade over (OverhangFade). A field so it isn't reallocated per frame.</summary>
    private readonly List<Rectangle> _watchedRectangles = [];

    /// <summary>The entity each of _watchedRectangles is for.</summary>
    private readonly List<int> _watchedRectangleEntityIds = [];

    /// <summary>The tiles each of them stands on.</summary>
    private readonly List<TileGround> _watchedGrounds = [];

    /// <summary>Which of the plan's live pieces are drawn, and which walls are cut low.</summary>
    private readonly MapWallSight _wallSight;

    /// <summary>What each entity is drawn as and where, shared with the picker so the pointer picks what is drawn.</summary>
    private readonly MapEntityLayout _entityLayout;

    private readonly MapEntityPicker _entityPicker;

    /// <summary>The image passes, as delegates made once rather than per Update.</summary>
    private readonly Action<SpriteEffectBatch, MapImageKey> _drawGroundIntoCache;
    private readonly Func<TileWallSlab, Rectangle> _tallSlabRectangleOf;
    private readonly Action<SpriteEffectBatch, MapImageKey> _drawTopsIntoCache;

    /// <summary>Floors, off-map black and the cached walls' faces over the flat fill, rendered unlit and lit when blitted -- so the fill is lit once, as part of the image, and never drawn under it. Null until the first Update that finds a GraphicsDevice, and permanently null for a headless renderer that never gets one, which may Update but never Draw. Built on first use because UiRenderService only receives a GraphicsDevice in the host's LoadContent.</summary>
    private MapTileLayerCache? _groundCache;

    /// <summary>The cached walls' tops, a separate image from _groundCache because tops cover the areas and ground marks drawn between the two. Null until a wall plan has any.</summary>
    private MapTileLayerCache? _topsCache;

    /// <summary>The auras' glow as the texture the sprite effect reads, rebuilt when the grid or the auras change.</summary>
    private readonly MapGlowTexture _glowTexture;

    /// <summary>How far outside the grid a creature's rings may still reach into it: the largest footprint, the tiles past it its rings spread and one it is sliding over.</summary>
    private static readonly TileOverscan TremorOverscan = new(6, 6, 3, 3);

    /// <summary>The light the sprite effect multiplies the map's draws by, over the glow's area, rebuilt when the grid or the sight changes.</summary>
    private readonly MapLightTexture _lightTexture;

    /// <summary>How churned each tile is this frame by what moves under it, rebuilt every frame it is felt.</summary>
    private readonly MapChurnTexels _churnTexels;
    private readonly MapChurnTexture _churnTexture = new();

    /// <summary>The areas auras cover, rebuilt when the grid, the sight, the auras or what they mean to the player change.</summary>
    private readonly MapAreaTexels _areaTexels;
    private readonly MapAreaTexture _areaTexture = new();

    /// <summary>Whether DrawVisual's draws are lit by the light: while DrawMap draws to the screen, never while an image is rendered for its cache (the light is applied as the image is drawn).</summary>
    private bool _lightsDraws;

    /// <summary>The pulse sources reaching the view this frame (UpdateAreas), without the lights once Draw has brought the areas up to date.</summary>
    private readonly List<PulseSourceReach> _pulseSourcesInView = [];

    /// <summary>The grid _wallPlan was last planned for; the cached tops and the occupant pass's overhangs read the plan, so it must match what is drawn.</summary>
    private readonly MapBuildStamp _plannedWalls = new();

    private readonly MapGroundRing _groundRing = new();

    private readonly TileShadowShapes _shadowShapes = new();

    public MapRenderer(
        IMapViewQuery mapView,
        AuraView auraView,
        IMapSight sight,
        MapEntityMotion entityMotion,
        TileMapCamera camera,
        UiRenderService renderService,
        FontService fontService,
        SpriteSheetService spriteSheetService)
    {
        _mapView = mapView;
        _auraView = auraView;
        _sight = sight;
        _entityMotion = entityMotion;
        _camera = camera;
        _renderService = renderService;
        _spriteSheetService = spriteSheetService;
        _glowTexture = new MapGlowTexture(new MapGlowTexels(mapView, new AuraGlowBlend(auraView)));
        _lightTexture = new MapLightTexture(new MapLightTexels(mapView));
        _churnTexels = new MapChurnTexels(mapView, entityMotion);
        _areaTexels = new MapAreaTexels(mapView, auraView);
        _terrainCells = new MapTerrainCells(mapView, spriteSheetService.Sprites);
        _wallSight = new MapWallSight(camera, _wallPlan);
        _entityLayout = new MapEntityLayout(mapView, camera, entityMotion, spriteSheetService, _terrainCells, _wallSight.CutWalls);
        _entityPicker = new MapEntityPicker(mapView, camera, entityMotion, _entityLayout, sight);

        _mediumFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont(GameFontChrome.MapMediumFontSize));
        _largeFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont(GameFontChrome.MapLargeFontSize));
        _hugeFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont(GameFontChrome.MapHugeFontSize));
        _mediumBelowFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont((int)(GameFontChrome.MapMediumFontSize * BirdsEyeView.Scale)));
        _largeBelowFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont((int)(GameFontChrome.MapLargeFontSize * BirdsEyeView.Scale)));
        _hugeBelowFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont((int)(GameFontChrome.MapHugeFontSize * BirdsEyeView.Scale)));
        _tinyFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont(GameFontChrome.MapTinyFontSize)); // ~1/3 of the medium font, for the tiny-entity grid.
        _badgeFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont(GameFontChrome.MapBadgeFontSize)); // Double the tiny font, for the loot-bag and charging badges -- legible at a glance without competing with the main glyph.

        _lootBagSprite = spriteSheetService.Sprites.TryGetFirst(PresentationSpriteIds.LootBag, out var lootBagSprite) ? lootBagSprite : null;



        _drawGroundIntoCache = DrawGroundIntoCache;
        _tallSlabRectangleOf = TallSlabRectangleOf;
        _drawTopsIntoCache = DrawTopsIntoCache;
    }

    /// <summary>Releases the cached images' render targets and the glow texture -- a host that replaces its renderer (a preview showing another build) disposes the old one.</summary>
    public void Dispose()
    {
        _groundCache?.Dispose();
        _topsCache?.Dispose();
        _glowTexture.Dispose();
        _lightTexture.Dispose();
        _churnTexture.Dispose();
        _areaTexture.Dispose();
        _groundRing.Dispose();
        _shadowShapes.Dispose();
        _groundCache = null;
        _topsCache = null;
    }

    /// <summary>Finds the entity this draws under the pointer.</summary>
    public IMapEntityPicker EntityPicker => _entityPicker;

    /// <summary>What the map may show and how lit it is; setting another redraws the light.</summary>
    public IMapSight Sight
    {
        get => _sight;
        set
        {
            if (ReferenceEquals(_sight, value))
            {
                return;
            }

            _sight = value;
            _entityPicker.Sight = value;
            _lightTexture.Invalidate();
            _areaTexels.Invalidate();
        }
    }

    /// <summary>Drops the cached images and the glow: the terrain or structures they were drawn from changed.</summary>
    /// <remarks>The glow too, so the images and the glow never disagree about which cells they describe.</remarks>
    public void InvalidateTerrain()
    {
        _groundCache?.Invalidate();
        _topsCache?.Invalidate();
        _glowTexture.Invalidate();
        _lightTexture.Invalidate();
        _areaTexels.Invalidate();
        _plannedWalls.Invalidate();
    }

    /// <summary>InvalidateTerrain, only when area overlaps what the images are drawn from: a neighborhood streams in a row at a time, mostly out of view.</summary>
    public void InvalidateTerrainIn(MapBounds area)
    {
        if (TouchesDrawnArea(area, _camera.GridRegionWith(TerrainImageOverscan(_camera.Projection.ReachBox))))
        {
            InvalidateTerrain();
        }
    }

    /// <summary>How far past the grid a terrain image reads: the walls' walk (see MapWallPlan) plus one tile, since a wall just outside the grid can reach into it and a tile next to a wall decides whether it shows its face.</summary>
    public static TileOverscan TerrainImageOverscan(SpriteReachBox reach) =>
        TileOverscan.Reaching(reach).Plus(new TileOverscan(1, 0, 1, 1));

    /// <summary>Whether area overlaps drawn, the tiles a terrain image reads (the grid widened by TerrainImageOverscan).</summary>
    public static bool TouchesDrawnArea(MapBounds area, TileRegion drawn)
    {
        var maxYExclusive = Math.Min(area.MaxY, drawn.MaxYExclusive);
        for (var y = Math.Max(area.MinY, drawn.MinY); y < maxYExclusive; y++)
        {
            if (area.MinX < drawn.RowMaxXExclusive(y) && area.MaxX > drawn.RowMinX(y))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Re-renders whichever cached image is stale for mapLayer as the camera now shows it. Must run outside the UI's pass.</summary>
    /// <remarks>
    /// Rendering into MapTileLayerCache's own texture means swapping render targets, and by the time anything draws,
    /// GameLoop has already begun the UI's pass (UiRenderService.BeginFrame). Run it
    /// after anything that moves the camera this frame, so a frame that re-centres rebuilds against the new scroll
    /// position rather than drawing the uncached path once before catching up.
    /// </remarks>
    public void Update(int mapLayer)
    {
        if (_renderService.GraphicsDevice is not { } graphicsDevice)
        {
            return;
        }

        var key = MapImageKey.Of(_camera, mapLayer);
        var imageArea = _camera.GridScreenBounds;
        _groundCache ??= new MapTileLayerCache(graphicsDevice, MapFillColor);
        _groundCache.EnsureRendered(_renderService.Batch, key, imageArea, _drawGroundIntoCache);
        if (_wallPlan.HasCachedTops)
        {
            _topsCache ??= new MapTileLayerCache(graphicsDevice, Color.Transparent);
            _topsCache.EnsureRendered(_renderService.Batch, key, imageArea, _drawTopsIntoCache);
        }
    }

    /// <summary>Drops the sources that light rather than glow: a light aura draws no glow (AuraGlowBlend), so one carried across the view never rebuilds the glow image.</summary>
    private void RemoveLightSources(List<PulseSourceReach> pulseSources)
    {
        for (var index = pulseSources.Count - 1; index >= 0; index--)
        {
            if (_auraView.EmitsLightOf(pulseSources[index].AuraId))
            {
                pulseSources.RemoveAt(index);
            }
        }
    }

    /// <summary>What the glow image is as of: the field's version with every pulse source reaching the view folded in, so the image is rebuilt when a visible carried aura moves or changes, and not when one out of view does.</summary>
    private static int GlowVersionOf(int fieldVersion, List<PulseSourceReach> pulseSources)
    {
        var hash = new HashCode();
        hash.Add(fieldVersion);
        foreach (var source in pulseSources)
        {
            hash.Add(source);
        }

        return hash.ToHashCode();
    }

    /// <summary>Draws one frame of the map: the flat fill, the ground, the areas auras cover, the ground marks, the walls' tops, then the occupant pass, whatever stands on the ground in its own colours, never an aura's.</summary>
    /// <remarks>
    /// Drawn into the UI's one pass (UiRenderService.Batch), in its place among the windows and under their draw offset
    /// and clip: the map sets the batch's Glow for its own draws and clears it after, so nothing
    /// drawn before or after reads the map's light. The ground and the tops are
    /// blitted from their cached images when those match what the camera shows, and drawn directly otherwise (the frame or two
    /// before the first render, a camera moved since Update) -- the same pixels at the old cost.
    /// The auras' glow colours only the ground, as the areas' fill (MapAreaTexels), read from a texture of one texel per tile (MapGlowTexels).
    /// Creatures, items and fixtures take only the light at their footprint's ground point, so an area never hides what stands in it.
    /// </remarks>
    /// <param name="watchedEntityIds">The entities whose drawn sprites overhangs fade over, so whoever stands behind a wall stays visible.</param>
    /// <param name="groundMarks">Rings drawn on the ground, unlit, after it and before anything standing on it -- the host's selection.</param>
    /// <remarks>Needs the GraphicsDevice: unlike Update, it is never called on a headless renderer.</remarks>
    public void Draw(int mapLayer, IReadOnlyList<int> watchedEntityIds, IReadOnlyList<MapGroundMark> groundMarks)
    {
        var key = MapImageKey.Of(_camera, mapLayer);
        var reach = _camera.Projection.ReachBox;
        var glowRegion = _camera.GridRegionWith(MapGlowTexels.OverscanFor(reach));
        UpdateAreas(key);
        RemoveLightSources(_pulseSourcesInView);
        var glowTexture = _glowTexture.Ensure(_renderService.GraphicsDevice, key, glowRegion, GlowVersionOf(_auraView.Version, _pulseSourcesInView), _pulseSourcesInView);
        var batch = _renderService.Batch;
        var lightTexture = _lightTexture.Ensure(_renderService.GraphicsDevice, key, glowRegion, _sight);
        _churnTexels.Build(glowRegion, mapLayer, _sight);
        var churn = _churnTexels.HasAny
            ? new SpriteEffectChurn(_churnTexture.Ensure(batch.GraphicsDevice, _churnTexels), _churnTexels.OriginTile, FeltMotionPhase)
            : SpriteEffectChurn.None;
        var area = _areaTexels.HasAny
            ? new SpriteEffectArea(_areaTexture.Ensure(batch.GraphicsDevice, _areaTexels), AreaPalette.Harmful, AreaPalette.Beneficial, AreaPalette.NotForYou, AreaRingPhase)
            : SpriteEffectArea.None;
        batch.Glow = SpriteEffectGlow.OverTileGrid(glowTexture, _camera.GridTransform, new Point(glowRegion.MinX - key.Scroll.X, glowRegion.MinY - key.Scroll.Y), lightTexture) with { Churn = churn, Area = area };
        try
        {
            DrawMap(batch, key, watchedEntityIds, groundMarks, _groundRing.TextureFor(batch.GraphicsDevice));
        }
        finally
        {
            batch.Glow = SpriteEffectGlow.None;
        }
    }

    /// <summary>Draw's frame without its glow, into any target: the ground and tops come from the cached images when target is a SpriteEffectBatch, which can draw them, and are drawn directly into any other target.</summary>
    internal void DrawInto<TTarget>(TTarget target, int mapLayer, IReadOnlyList<int> watchedEntityIds, IReadOnlyList<MapGroundMark> groundMarks, Texture2D groundRingTexture)
        where TTarget : ISpriteDrawTarget
    {
        var key = MapImageKey.Of(_camera, mapLayer);
        _churnTexels.Build(_camera.GridRegionWith(MapGlowTexels.OverscanFor(_camera.Projection.ReachBox)), mapLayer, _sight);
        UpdateAreas(key);
        DrawMap(target, key, watchedEntityIds, groundMarks, groundRingTexture);
    }

    private void DrawMap<TTarget>(TTarget batch, MapImageKey key, IReadOnlyList<int> watchedEntityIds, IReadOnlyList<MapGroundMark> groundMarks, Texture2D groundRingTexture)
        where TTarget : ISpriteDrawTarget
    {
        _lightsDraws = true;
        try
        {
            DrawMapLit(batch, key, watchedEntityIds, groundMarks, groundRingTexture);
        }
        finally
        {
            _lightsDraws = false;
        }
    }

    private void DrawMapLit<TTarget>(TTarget batch, MapImageKey key, IReadOnlyList<int> watchedEntityIds, IReadOnlyList<MapGroundMark> groundMarks, Texture2D groundRingTexture)
        where TTarget : ISpriteDrawTarget
    {
        var lit = SpriteDrawStyle.Plain.WithLight();
        var cacheBatch = batch as SpriteEffectBatch;

        if (cacheBatch is null || _groundCache?.Draw(cacheBatch, key, -_camera.RenderPixelOffset, lit) != true)
        {
            batch.FillRectangle(_camera.GridScreenBounds, MapFillColor, lit);
            DrawGroundDirectly(batch, key, _camera.RenderPixelOffset);
        }
        else if (!_plannedWalls.IsCurrentFor(key))
        {
            PlanWalls(key);
        }

        DrawAreas(batch);
        DrawChurnedGround(batch, key);
        DrawCreaturesBelow(batch, key);
        DrawGroundMarks(batch, key, groundMarks, groundRingTexture);

        if (_wallPlan.HasCachedTops && (cacheBatch is null || _topsCache?.Draw(cacheBatch, key, -_camera.RenderPixelOffset, SpriteDrawStyle.Plain.WithLight()) != true))
        {
            DrawCachedTops(batch, key, _camera.RenderPixelOffset);
        }

        DrawOccupants(batch, key, watchedEntityIds);
        DrawTremors(batch, key);
    }

    /// <summary>How far through its cycle what is felt moving is, 0 to 1; it holds still while the game is paused.</summary>
    private float FeltMotionPhase => _entityMotion.CurrentFrame % FeltMotionCycleFrames / (float)FeltMotionCycleFrames;

    /// <summary>How far through its cycle an area's ring is, 0 to 1; it holds still while the game is paused.</summary>
    private float AreaRingPhase => _entityMotion.CurrentFrame % AreaRingCycleFrames / (float)AreaRingCycleFrames;

    /// <summary>Collects the pulse sources around the view and brings the areas up to date with them.</summary>
    private void UpdateAreas(MapImageKey key)
    {
        var glowOverscan = MapGlowTexels.OverscanFor(_camera.Projection.ReachBox);
        var readArea = _camera.GridRegionWith(glowOverscan.Plus(MapAreaTexels.ReadMargin));
        _auraView.CopyPulseSourcesReaching(readArea.MinX, readArea.MinY, readArea.MaxXExclusive, readArea.MaxYExclusive, key.MapLayer, _pulseSourcesInView);
        _areaTexels.Update(key, _camera.GridRegionWith(TileOverscan.None), _camera.GridRegionWith(glowOverscan), readArea, _sight, _pulseSourcesInView);
    }

    /// <summary>The areas auras cover, each with its edge (MapAreaTexels), as one quad over the tiles that show any: on the ground, under everything else.</summary>
    private void DrawAreas<TTarget>(TTarget batch)
        where TTarget : ISpriteDrawTarget
    {
        if (!_areaTexels.HasAny)
        {
            return;
        }

        var bounds = _camera.ScreenBoundsOf(_areaTexels.DrawnTiles);
        batch.FillRectangle(new Vector2(bounds.X, bounds.Y) - _camera.RenderPixelOffset, new Vector2(bounds.Width, bounds.Height), 0f, Vector2.Zero, Color.White, new SpriteDrawStyle(SpriteDrawMode.AreaIndicator));
    }

    /// <summary>Rings around each creature felt moving overhead (Tremors), lying flat where it stands and following its steps. Over everything and unlit, since they are felt through walls and darkness.</summary>
    private void DrawTremors<TTarget>(TTarget batch, MapImageKey key)
        where TTarget : ISpriteDrawTarget
    {
        if (!Tremors.AreShownOn(_sight, key.MapLayer))
        {
            return;
        }

        var area = _camera.GridRegionWith(TremorOverscan);
        var view = new Rectangle(0, 0, (int)_camera.ViewSize.X, (int)_camera.ViewSize.Y);
        var phase = FeltMotionPhase;
        foreach (var cell in _mapView.GetOccupiedCellsIn(area.MinX, area.MinY, area.MaxXExclusive, area.MaxYExclusive, (int)MapLayer.Ground))
        {
            foreach (var entityId in cell.Occupants)
            {
                if (!_mapView.TryGetOccupant(entityId, out var occupant) || occupant.Position != cell.Position || !_sight.FeelsAbove(entityId))
                {
                    continue;
                }

                var rings = Tremors.RingsAround(_entityLayout.FootprintOf(entityId, occupant));
                if (rings.Intersects(view))
                {
                    batch.FillRectangle(rings, Tremors.RingColor, SpriteDrawStyle.Plain.WithSoundWaves(phase + Tremors.PhaseOffsetOf(entityId)));
                }
            }
        }
    }

    /// <summary>
    /// Renders the ground at whole-tile positions with no sub-tile offset, unlit, for MapTileLayerCache to capture into its
    /// texture -- the caller applies the offset once when blitting that texture, and the light with it.
    /// </summary>
    /// <remarks>
    /// Terrain is drawn as its own full pass, ahead of every occupant, and that ordering is
    /// load-bearing rather than incidental: a multi-tile entity's sprite is drawn once from its
    /// origin tile covering its whole footprint, so a neighbouring tile's terrain draw -- a later
    /// call, and SpriteEffectBatch submits in call order with no depth buffer -- would
    /// otherwise land on top of part of that footprint. Since terrain lives in its own texture
    /// blitted before any occupant, that separation is structural rather than something the loop
    /// order has to keep getting right.
    /// </remarks>
    private void DrawGroundIntoCache(SpriteEffectBatch batch, MapImageKey key)
    {
        using (EngineHooks.FrameCost(TerrainCacheRebuildFrameCostRow))
        {
            DrawGroundDirectly(batch, key, Vector2.Zero);
        }
    }

    /// <summary>Renders the cached walls' tops at whole-tile positions for their own image, after the ground image planned them.</summary>
    private void DrawTopsIntoCache(SpriteEffectBatch batch, MapImageKey key) =>
        DrawCachedTops(batch, key, Vector2.Zero);

    /// <summary>Reads the grid's cells and plans its walls -- which pieces the images cache and which the occupant pass draws as overhangs.</summary>
    private void PlanWalls(MapImageKey key)
    {
        var reach = _camera.Projection.ReachBox;
        _terrainCells.Read(_camera.GridRegionWith(MapTerrainCells.OverscanFor(reach)), ShowsGroundBelow(key) ? (int)MapLayer.Ground : key.MapLayer);
        if (ShowsGroundBelow(key))
        {
            _wallPlan.PlanNothing();
        }
        else
        {
            _wallPlan.Plan(_terrainCells, _camera.GridRegionWith(TileOverscan.Reaching(reach)), _camera.Projection);
            KeepWallsReachingView();
        }

        _plannedWalls.Record(key);
    }

    /// <summary>Whether the layer shown has no floor of its own and shows Ground's under it, dimmed: Flying.</summary>
    private static bool ShowsGroundBelow(MapImageKey key) => key.MapLayer == (int)MapLayer.Flying;

    /// <summary>Drops the walls whose slabs all lie outside the view, a tile's width allowed for the sub-tile offset changing while the plan is kept.</summary>
    private void KeepWallsReachingView()
    {
        if (_wallPlan.Slabs.IsEmpty)
        {
            return;
        }

        var margin = _camera.TileScale;
        var view = new Rectangle(-margin, -margin, (int)_camera.ViewSize.X + 2 * margin, (int)_camera.ViewSize.Y + 2 * margin);
        _wallPlan.KeepWallsReaching(view, _tallSlabRectangleOf);
    }

    private Rectangle TallSlabRectangleOf(TileWallSlab slab)
    {
        var (topLeft, size) = TileWallSlab.RectangleOf(slab.TallSprite, _camera.TileToScreen(slab.Piece.PivotTile), _camera.TileScale);
        return new Rectangle((int)topLeft.X, (int)topLeft.Y, (int)size.X, (int)size.Y);
    }

    /// <summary>The uncached path for the ground: the same floors, off-map black and cached walls' faces MapTileLayerCache captures, drawn straight to the screen at the given sub-tile offset. Used to render into the cache (offset zero) and as Draw's fallback when the cache doesn't match. Either way it re-plans the walls, so the tops and the overhangs the occupant pass draws always match the image.</summary>
    private void DrawGroundDirectly<TTarget>(TTarget batch, MapImageKey key, Vector2 pixelOffset)
        where TTarget : ISpriteDrawTarget
    {
        PlanWalls(key);

        var showsGroundBelow = ShowsGroundBelow(key);
        var grid = _camera.GridRegionWith(TileOverscan.None);
        for (var mapNodeY = grid.MinY; mapNodeY < grid.MaxYExclusive; mapNodeY++)
        {
            for (var mapNodeX = grid.RowMinX(mapNodeY); mapNodeX < grid.RowMaxXExclusive(mapNodeY); mapNodeX++)
            {
                var tile = _camera.FootprintOnScreen(new Point(mapNodeX, mapNodeY), OneTile, pixelOffset);

                if (!_terrainCells.IsOnMap(mapNodeX, mapNodeY) || (showsGroundBelow && _terrainCells.HasStructure(mapNodeX, mapNodeY)))
                {
                    _camera.Projection.FillGround(batch, tile, OffMapColor, SpriteDrawStyle.Plain);
                    continue;
                }

                if (_camera.Projection.WallStyle == TileWallStyle.SlabsOnOpenSides && _terrainCells.HasStructure(mapNodeX, mapNodeY))
                {
                    _camera.Projection.FillGround(batch, tile, OffMapColor, SpriteDrawStyle.Plain);
                    if (!HasDrawableSlabs(mapNodeX, mapNodeY) && _terrainCells.TryGetFace(mapNodeX, mapNodeY, out var wall))
                    {
                        DrawVisual(batch, wall with { Sprite = null }, _mediumFontMeasurer, tile, footprintTiles: null, SpriteGlow.None, out _);
                    }

                    continue;
                }

                DrawFloor(batch, mapNodeX, mapNodeY, tile, SpriteGlow.None);
            }
        }

        if (showsGroundBelow)
        {
            batch.FillRectangle(_camera.GridScreenBounds, Color.Black * GroundBelowDimming, SpriteDrawStyle.Plain);
        }

        foreach (ref readonly var piece in _wallPlan.CachedPieces)
        {
            if (!piece.IsTop)
            {
                DrawStructurePiece(batch, piece, pixelOffset);
            }
        }
    }

    /// <summary>Whether the wall at (x, y) stands as slabs (TileWallSlab) whose sheet can be drawn; one that doesn't shows its glyph on its tile.</summary>
    private bool HasDrawableSlabs(int x, int y) =>
        _terrainCells.TryGetEdges(x, y, out var sprites, out var seed, out _) && sprites.TryGetFace(seed, mask: null, out var slab) && _spriteSheetService.GetTexture(slab.Sheet) is not null;

    /// <summary>Every wall's top that the last wall plan caches, unlit; faces are the ground's, and the rest are the occupant pass's overhangs.</summary>
    private void DrawCachedTops<TTarget>(TTarget batch, MapImageKey key, Vector2 pixelOffset)
        where TTarget : ISpriteDrawTarget
    {
        foreach (ref readonly var piece in _wallPlan.CachedPieces)
        {
            if (piece.IsTop)
            {
                DrawStructurePiece(batch, piece, pixelOffset);
            }
        }
    }

    /// <summary>A wall's face or top on the tile it sits on, sized and placed by its sprite's placement.</summary>
    private void DrawStructurePiece<TTarget>(TTarget batch, in MapOverhang piece, Vector2 pixelOffset)
        where TTarget : ISpriteDrawTarget
    {
        var tile = _camera.FootprintOnScreen(new Point(piece.AnchorX, piece.AnchorY), OneTile, pixelOffset);
        DrawVisual(batch, piece.Visual, _mediumFontMeasurer, tile, new Vector2Byte(1, 1), SpriteGlow.None, out _);
    }

    /// <summary>The tile's floor, stretched to its tile -- static, so it belongs in the cached ground image. Walls are the wall plan's.</summary>
    private void DrawFloor<TTarget>(TTarget batch, int mapNodeX, int mapNodeY, TileFootprintScreen tile, SpriteGlow glow)
        where TTarget : ISpriteDrawTarget
    {
        if (_terrainCells.TryGetFloor(mapNodeX, mapNodeY, out var floor))
        {
            DrawVisual(batch, floor, _mediumFontMeasurer, tile, footprintTiles: null, glow, out _);
        }
    }

    /// <summary>The floor again, broken up, on each seen tile something is felt moving under (MapChurnTexels); live, over the cached ground, since it never holds still. A wall has no floor to break up.</summary>
    private void DrawChurnedGround<TTarget>(TTarget batch, MapImageKey key)
        where TTarget : ISpriteDrawTarget
    {
        if (!_churnTexels.HasAny)
        {
            return;
        }

        var style = new SpriteDrawStyle(SpriteDrawMode.Churn).WithGlowAtPixel().WithLight();
        var grid = _camera.GridRegionWith(TileOverscan.None);
        for (var mapNodeY = grid.MinY; mapNodeY < grid.MaxYExclusive; mapNodeY++)
        {
            for (var mapNodeX = grid.RowMinX(mapNodeY); mapNodeX < grid.RowMaxXExclusive(mapNodeY); mapNodeX++)
            {
                if (!_churnTexels.ShowsOn(mapNodeX, mapNodeY) || _terrainCells.HasStructure(mapNodeX, mapNodeY) ||
                    !_sight.IsSeen(mapNodeX, mapNodeY, key.MapLayer) || !_terrainCells.TryGetFloor(mapNodeX, mapNodeY, out var floor))
                {
                    continue;
                }

                var tile = _camera.FootprintOnScreen(new Point(mapNodeX, mapNodeY), OneTile);
                if (_entityLayout.IsDrawnAsSprite(floor, out var sprite))
                {
                    SpriteOrGlyphRenderer.Draw(batch, _spriteSheetService, sprite, _mediumFontMeasurer, string.Empty, Color.White, tile.TopLeft, tile.Size, SpriteFit.Fill, Color.White, 1f, outline: true, style);
                }
                else
                {
                    _camera.Projection.FillGround(batch, tile, MapFillColor, style);
                    DrawFloor(batch, mapNodeX, mapNodeY, tile, SpriteGlow.AtPixel);
                }
            }
        }
    }

    /// <summary>Each creature made out on Ground below a view of the Flying layer (BirdsEyeView), small, blurred and in the ground's light, without its bars and badges: on the dimmed ground, under everything of the layer shown.</summary>
    private void DrawCreaturesBelow<TTarget>(TTarget batch, MapImageKey key)
        where TTarget : ISpriteDrawTarget
    {
        if (!BirdsEyeView.IsShownOn(_sight, key.MapLayer))
        {
            return;
        }

        var overscan = TileOverscan.Reaching(_camera.Projection.ReachBox);
        _belowDrawOrder.PlanCreaturesBelow(_mapView, _camera.GridRegionWith(_entityMotion.IsAnythingSliding ? overscan.Plus(SlideOverscan) : overscan), _camera.Projection, (int)MapLayer.Ground, _entityMotion, _sight);
        foreach (ref readonly var item in _belowDrawOrder.Items)
        {
            if (!_entityLayout.TryGetLook(item.EntityId, out var look) || look.IsHidden)
            {
                continue;
            }

            var footprint = _entityLayout.FootprintDrawnAt(new Point(item.MapX, item.MapY), item.Size, item.SlideOffset + look.OffsetTiles);
            var style = (look.Visual.DrawStyle with { Glow = SpriteGlow.LightOnlyAtGroundPoint, GroundPoint = footprint.GroundPoint }).WithLight().WithBlur(BirdsEyeView.BlurRadiusPixels(footprint));
            var (topLeft, size) = _entityLayout.IsDrawnAsSprite(look.Visual, out var sprite)
                ? _entityLayout.DrawnAreaOf(look.Visual, sprite, footprint, item.Size)
                : (footprint.TopLeft, footprint.Size);
            var (shrunkTopLeft, shrunkSize) = BirdsEyeView.Shrunk(topLeft, size, footprint);
            SpriteOrGlyphRenderer.Draw(batch, _spriteSheetService, look.Visual.Sprite, BelowFontMeasurerForSize(item.Size.X), look.Visual.Glyph, look.Visual.GlyphColor, shrunkTopLeft, shrunkSize, SpriteFit.Fill, Color.White, style: style);
        }
    }

    /// <summary>Each ground mark in its shape -- a ring under its footprint, an outline around it, a line between two footprints' centres --, over the ground and walls' faces and under the walls' tops and the occupant pass.</summary>
    private void DrawGroundMarks<TTarget>(TTarget batch, MapImageKey key, IReadOnlyList<MapGroundMark> groundMarks, Texture2D groundRingTexture)
        where TTarget : ISpriteDrawTarget
    {
        var lineThickness = MapGroundLines.ThicknessFor(_camera.CurrentTileSize);
        for (var markIndex = 0; markIndex < groundMarks.Count; markIndex++)
        {
            var mark = groundMarks[markIndex];
            switch (mark.Shape)
            {
                case MapGroundMarkShape.Line:
                    MapGroundLines.DrawSegment(batch, _camera.TileToScreen(MapGroundMark.FootprintCentre(mark.Position, mark.Size)), _camera.TileToScreen(MapGroundMark.FootprintCentre(mark.LineEnd, mark.Size)), lineThickness, mark.Color);
                    break;
                case MapGroundMarkShape.Outline:
                    MapGroundLines.DrawOutline(batch, _camera, mark.Position, mark.Size, lineThickness, mark.Color);
                    break;
                default:
                    var footprint = _entityLayout.FootprintDrawnAt(mark.Position, mark.Size, mark.SlideOffset);
                    MapGroundRing.Draw(batch, groundRingTexture, mark.Color, footprint);
                    break;
            }
        }
    }

    /// <summary>Every occupant of the visible grid, drawn on top of the terrain -- corpses, the Tiny sub-grid, Blocking occupants, Phasing overlays -- in the order MapDrawOrder plans.</summary>
    /// <remarks>
    /// Rows top to bottom, each row left to right, anything that stands up drawn from the lowest row of its footprint (see
    /// MapDrawOrder): a later row overlaps an earlier one, which is what lets a sprite reach above its own tile. The order is
    /// chosen for what overlaps what, not for speed -- Map's per-cell arrays are X-fastest, and walking them row-major or
    /// column-major was measured to make no difference against the same warm cache. SpriteEffectBatch draws in call
    /// order with no depth buffer, so the plan's order is the draw order.
    /// </remarks>
    private void DrawOccupants<TTarget>(TTarget batch, MapImageKey key, IReadOnlyList<int> watchedEntityIds)
        where TTarget : ISpriteDrawTarget
    {
        var walkOverscan = TileOverscan.Reaching(_camera.Projection.ReachBox);
        CollectWatchedRectangles(watchedEntityIds, key);
        var playerIndex = _watchedRectangleEntityIds.IndexOf(_mapView.PlayerEntityId);
        _wallSight.Update(_sight, key.MapLayer, playerIndex >= 0 ? _watchedRectangles[playerIndex] : null, playerIndex >= 0 ? _watchedGrounds[playerIndex] : default);
        _drawOrder.Plan(
            _mapView,
            _camera.GridRegionWith(TileOverscan.None),
            _camera.GridRegionWith(_entityMotion.IsAnythingSliding ? walkOverscan.Plus(SlideOverscan) : walkOverscan),
            _camera.Projection,
            key.MapLayer,
            _mapView.Bounds.Depth,
            _wallSight.Overhangs,
            _wallSight.Slabs,
            _entityMotion,
            _sight);

        var tinyTile = new Point(int.MinValue, int.MinValue);
        var tinyDrawnCount = 0;

        foreach (ref readonly var item in _drawOrder.Items)
        {
            if (item.Kind == MapDrawItemKind.WallSlab)
            {
                DrawWallSlab(batch, _wallSight.Slabs[item.EntityId]);
                continue;
            }

            if (item.Kind == MapDrawItemKind.Overhang)
            {
                DrawOverhang(batch, _wallSight.Overhangs[item.EntityId]);
                continue;
            }

            var footprint = _entityLayout.FootprintDrawnAt(new Point(item.MapX, item.MapY), item.Size, item.SlideOffset);

            switch (item.Kind)
            {
                case MapDrawItemKind.Corpse:
                    TryDrawEntityVisual(batch, item.EntityId, FontMeasurerForSize(item.Size.X), footprint, item.Size);
                    DrawCorpseMarker(batch, footprint);
                    DrawLootBagBadge(batch, _mapView.GetStatus(item.EntityId).LootBag, footprint);
                    break;

                case MapDrawItemKind.FloorObject:
                    TryDrawEntityVisual(batch, item.EntityId, FontMeasurerForSize(item.Size.X), footprint, item.Size);
                    DrawLootBagBadge(batch, _mapView.GetStatus(item.EntityId).LootBag, footprint);
                    break;

                case MapDrawItemKind.Tiny:
                    if (tinyTile.X != item.MapX || tinyTile.Y != item.MapY)
                    {
                        tinyTile = new Point(item.MapX, item.MapY);
                        tinyDrawnCount = 0;
                    }

                    if (tinyDrawnCount < MaxTinyEntitiesDrawn && DrawTinyOccupant(batch, item.EntityId, footprint, tinyDrawnCount))
                    {
                        tinyDrawnCount++;
                    }

                    break;

                case MapDrawItemKind.Blocking:
                    DrawPrimaryOccupant(batch, item, footprint);
                    break;

                case MapDrawItemKind.Phasing:
                    TryDrawEntityVisual(batch, item.EntityId, FontMeasurerForSize(item.Size.X), footprint, item.Size, PhasingAlphaMultiplier);
                    break;


                case MapDrawItemKind.Shadow:
                    if (_sight.IsSeen(item.MapX, item.MapY, key.MapLayer) && _sight.ShowsFlyingShadowsOn(key.MapLayer))
                    {
                        DrawShadow(batch, item.LinkMask, footprint);
                    }

                    break;
            }
        }

        for (var watchedIndex = 0; watchedIndex < watchedEntityIds.Count; watchedIndex++)
        {
            DrawSilhouetteIfCovered(batch, watchedEntityIds[watchedIndex]);
        }
    }

    /// <summary>How much farther the occupant pass reaches while anything slides: a step's length, so what steps out of the walk is drawn until it has.</summary>
    private static readonly TileOverscan SlideOverscan = new(1, 1, 1, 1);

    /// <summary>The hidden part of a watched entity's flat shape, faintly over whatever was drawn in front of it, so the player never loses themselves or what they inspect behind something tall. What nothing covers keeps its colours.</summary>
    private void DrawSilhouetteIfCovered<TTarget>(TTarget batch, int entityId)
        where TTarget : ISpriteDrawTarget
    {
        var itemIndex = IndexOfStanding(entityId);
        if (itemIndex < 0 || !_entityLayout.TryGetLook(entityId, out var look) || look.IsHidden ||
            !_entityLayout.IsDrawnAsSprite(look.Visual, out var sprite) || _spriteSheetService.GetTexture(sprite.Sheet) is not { } texture)
        {
            return;
        }

        var item = _drawOrder.Items[itemIndex];
        var footprint = _entityLayout.FootprintDrawnAt(new Point(item.MapX, item.MapY), item.Size, item.SlideOffset + look.OffsetTiles);
        var (topLeft, size) = _entityLayout.DrawnAreaOf(look.Visual, sprite, footprint, item.Size);
        if (!MaskWhatCovers(batch, itemIndex, new Rectangle((int)topLeft.X, (int)topLeft.Y, (int)size.X, (int)size.Y), look.Visual, sprite, footprint))
        {
            return;
        }

        var color = entityId == _mapView.PlayerEntityId ? MapPointerPalette.PlayerSilhouetteColor : MapPointerPalette.InspectedSilhouetteColor;
        SpriteRenderer.Draw(batch, texture, sprite.SourceRectangle, topLeft, size, SpriteFit.Fill, color * MapPointerPalette.SilhouetteOpacity, sprite.Transform, new SpriteDrawStyle(SpriteDrawMode.Silhouette));
    }

    /// <summary>Where in the draw order entityId stands; -1 when it isn't drawn, lies on the floor or is Tiny.</summary>
    private int IndexOfStanding(int entityId)
    {
        var items = _drawOrder.Items;
        for (var index = 0; index < items.Length; index++)
        {
            ref readonly var item = ref items[index];
            if (item.EntityId == entityId && item.Kind is MapDrawItemKind.Blocking or MapDrawItemKind.Phasing)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Draws into the silhouette mask (SpriteDrawMode.SilhouetteMask) everything drawn after the item at itemIndex -- another entity's sprite, or a wall left tall in front of it -- that is over the painted part of its sprite. Returns whether anything is.</summary>
    /// <remarks>What an entity looks like is asked only when its ground, grown by the farthest a sprite reaches, meets the covered sprite, and the painted parts are read only of two sprites whose whole boxes meet (SpriteSheetService.PaintedArea).</remarks>
    private bool MaskWhatCovers<TTarget>(TTarget batch, int itemIndex, Rectangle drawnArea, MapVisual visual, SpriteView sprite, TileFootprintScreen footprint)
        where TTarget : ISpriteDrawTarget
    {
        var isCovered = false;
        var items = _drawOrder.Items;
        ref readonly var covered = ref items[itemIndex];
        var reach = _camera.Projection.ReachBox;
        var tile = footprint.TileScreenSize;
        var reachAbove = (reach.RowsAbove + 1) * tile.Y;
        var reachBeside = (reach.ColumnsBeside + 1) * tile.X;
        var reachBelow = (reach.RowsBelow + 1) * tile.Y;
        var coveredGround = new TileGround(new Vector2(covered.MapX, covered.MapY), new Vector2(covered.Size.X, covered.Size.Y));
        for (var index = itemIndex + 1; index < items.Length; index++)
        {
            ref readonly var item = ref items[index];
            if (item.Kind is MapDrawItemKind.WallSlab or MapDrawItemKind.Overhang)
            {
                if (TryGetTallCover(item, coveredGround, out var cover) &&
                    cover.Intersects(drawnArea) && cover.Intersects(_entityLayout.PaintedAreaOf(visual, sprite, footprint, covered.Size)))
                {
                    isCovered |= MaskWall(batch, item);
                }

                continue;
            }

            if (item.Kind is not (MapDrawItemKind.Blocking or MapDrawItemKind.Phasing))
            {
                continue;
            }

            var ground = _entityLayout.FootprintDrawnAt(new Point(item.MapX, item.MapY), item.Size, item.SlideOffset);
            if (ground.TopLeft.X - reachBeside >= drawnArea.Right || ground.TopLeft.X + ground.Size.X + reachBeside <= drawnArea.Left ||
                ground.TopLeft.Y - reachAbove >= drawnArea.Bottom || ground.TopLeft.Y + ground.Size.Y + reachBelow <= drawnArea.Top)
            {
                continue;
            }

            if (!_entityLayout.TryGetLook(item.EntityId, out var look) || look.IsHidden || !_entityLayout.IsDrawnAsSprite(look.Visual, out var coveringSprite))
            {
                continue;
            }

            var coveringFootprint = _entityLayout.FootprintDrawnAt(new Point(item.MapX, item.MapY), item.Size, item.SlideOffset + look.OffsetTiles);
            var (topLeft, size) = _entityLayout.DrawnAreaOf(look.Visual, coveringSprite, coveringFootprint, item.Size);
            if (drawnArea.Intersects(new Rectangle((int)topLeft.X, (int)topLeft.Y, (int)size.X, (int)size.Y)) &&
                _entityLayout.PaintedAreaOf(look.Visual, coveringSprite, coveringFootprint, item.Size).Intersects(_entityLayout.PaintedAreaOf(visual, sprite, footprint, covered.Size)))
            {
                isCovered |= MaskSprite(batch, coveringSprite, topLeft, size);
            }
        }

        return isCovered;
    }

    /// <summary>Masks a wall's tall piece where DrawWallSlab or DrawOverhang drew it.</summary>
    private bool MaskWall<TTarget>(TTarget batch, in MapDrawItem item)
        where TTarget : ISpriteDrawTarget
    {
        if (item.Kind == MapDrawItemKind.WallSlab)
        {
            ref readonly var slab = ref _wallSight.Slabs[item.EntityId];
            var (slabTopLeft, slabSize) = TileWallSlab.RectangleOf(slab.TallSprite, _camera.TileToScreen(slab.Piece.PivotTile), _camera.TileScale);
            return MaskSprite(batch, slab.TallSprite, slabTopLeft, slabSize);
        }

        ref readonly var overhang = ref _wallSight.Overhangs[item.EntityId];
        if (!_entityLayout.IsDrawnAsSprite(overhang.Visual, out var sprite))
        {
            return false;
        }

        var tile = _camera.FootprintOnScreen(new Point(overhang.AnchorX, overhang.AnchorY), OneTile);
        var (topLeft, size) = _entityLayout.DrawnAreaOf(overhang.Visual, sprite, tile, new Vector2Byte(1, 1));
        return MaskSprite(batch, sprite, topLeft, size);
    }

    private bool MaskSprite<TTarget>(TTarget batch, SpriteView sprite, Vector2 topLeft, Vector2 size)
        where TTarget : ISpriteDrawTarget
    {
        if (_spriteSheetService.GetTexture(sprite.Sheet) is not { } texture)
        {
            return false;
        }

        SpriteRenderer.Draw(batch, texture, sprite.SourceRectangle, topLeft, size, SpriteFit.Fill, Color.White, sprite.Transform, new SpriteDrawStyle(SpriteDrawMode.SilhouetteMask));
        return true;
    }

    /// <summary>What a wall's piece left standing in front of ground covers on the screen; false for one that is cut low or not in front of it.</summary>
    private bool TryGetTallCover(in MapDrawItem item, TileGround ground, out Rectangle cover)
    {
        cover = default;
        if (item.Kind == MapDrawItemKind.WallSlab)
        {
            ref readonly var slab = ref _wallSight.Slabs[item.EntityId];
            if (!_camera.Projection.IsInFrontOf(slab.Piece.Ground, ground) || _wallSight.CutWalls.Contains(MapWallSight.WallOf(slab)))
            {
                return false;
            }

            cover = _wallSight.CoverOf(slab, slab.TallSprite);
            return true;
        }

        ref readonly var overhang = ref _wallSight.Overhangs[item.EntityId];
        if (!_wallSight.IsInFrontOf(overhang, ground) || _wallSight.CutWalls.Contains(MapWallSight.WallOf(overhang)))
        {
            return false;
        }

        cover = _wallSight.CoverOf(overhang);
        return true;
    }

    /// <summary>Where each watched entity on the shown layer has its sprite drawn this frame, the player's grown by a tile on every side, for OverhangFade.</summary>
    private void CollectWatchedRectangles(IReadOnlyList<int> watchedEntityIds, MapImageKey key)
    {
        _watchedRectangles.Clear();
        _watchedRectangleEntityIds.Clear();
        _watchedGrounds.Clear();

        for (var watchedIndex = 0; watchedIndex < watchedEntityIds.Count; watchedIndex++)
        {
            var entityId = watchedEntityIds[watchedIndex];
            if (!_mapView.TryGetOccupant(entityId, out var occupant) || occupant.Position.Z != key.MapLayer || !_mapView.TryGetVisual(entityId, out var visual))
            {
                continue;
            }

            var footprint = _entityLayout.FootprintOf(entityId, occupant);
            var mapVisual = _spriteSheetService.Sprites.Resolve(visual);
            var drawnSprite = mapVisual.IsItem
                ? WatchedItemRectangle(mapVisual, footprint, occupant.Size)
                : OverhangFade.WatchedRectangle(_camera.Projection, footprint, occupant.Size, mapVisual.Sprite);
            _watchedRectangles.Add(entityId == _mapView.PlayerEntityId
                ? OverhangFade.PlayerRectangle(drawnSprite, footprint)
                : drawnSprite);
            _watchedRectangleEntityIds.Add(entityId);
            _watchedGrounds.Add(TileGround.Of(new Point(occupant.Position.X, occupant.Position.Y), new Point(occupant.Size.X, occupant.Size.Y)));
        }
    }

    /// <summary>Where a watched item lying on the ground is drawn: its small sprite, or the corner of its tile its glyph lies in.</summary>
    private Rectangle WatchedItemRectangle(MapVisual visual, TileFootprintScreen footprint, Vector2Byte footprintTiles)
    {
        if (!_entityLayout.IsDrawnAsSprite(visual, out var sprite))
        {
            return _entityLayout.ItemGroundOf(footprint, footprintTiles).Bounds;
        }

        var (topLeft, size) = _entityLayout.DrawnAreaOf(visual, sprite, footprint, footprintTiles);
        return new Rectangle((int)topLeft.X, (int)topLeft.Y, (int)size.X, (int)size.Y);
    }

    /// <summary>A wall's live face or top, faded where it is drawn over a watched entity (OverhangFade). A face is lit at each pixel, as a cached face is when the ground image is blitted, so a wall reads the same whichever way its face is drawn; a top is never lit.</summary>
    /// <remarks>Where its wall is cut low (MapWallSight) the top lies on the wall's own tile, hiding the face; a wall with no top has nothing lower to show, so its face fades.</remarks>
    private void DrawOverhang<TTarget>(TTarget batch, in MapOverhang overhang)
        where TTarget : ISpriteDrawTarget
    {
        var isCut = _wallSight.CutWalls.Contains(MapWallSight.WallOf(overhang));
        if (isCut && overhang.IsUnderTop)
        {
            return;
        }

        var tile = _camera.FootprintOnScreen(isCut ? MapWallSight.WallOf(overhang) : new Point(overhang.AnchorX, overhang.AnchorY), OneTile);
        var isLowered = isCut && overhang.IsTop;
        var alpha = isLowered ? 1f : isCut ? OverhangFade.FadedAlpha : OverhangFade.AlphaFor(_wallSight.CoverOf(overhang), _watchedRectangles);
        DrawVisual(batch, overhang.Visual, _mediumFontMeasurer, tile, new Vector2Byte(1, 1), SpriteGlow.None, out _, alpha);
    }

    /// <summary>A slab or pillar of a wall, in its wall's light over its whole height; its cut piece when its wall is cut (MapWallSight), faded in front of a watched entity other than the player.</summary>
    private void DrawWallSlab<TTarget>(TTarget batch, in TileWallSlab slab)
        where TTarget : ISpriteDrawTarget
    {
        var wall = MapWallSight.WallOf(slab);
        var sprite = _wallSight.CutWalls.Contains(wall) ? slab.CutSprite : slab.TallSprite;
        var alpha = 1f;
        for (var watchedIndex = 0; watchedIndex < _watchedRectangles.Count; watchedIndex++)
        {
            if (_watchedRectangleEntityIds[watchedIndex] != _mapView.PlayerEntityId && _camera.Projection.IsInFrontOf(slab.Piece.Ground, _watchedGrounds[watchedIndex]) &&
                _wallSight.CoverOf(slab, sprite).Intersects(_watchedRectangles[watchedIndex]))
            {
                alpha = OverhangFade.FadedAlpha;
            }
        }

        var (topLeft, size) = TileWallSlab.RectangleOf(sprite, _camera.TileToScreen(slab.Piece.PivotTile), _camera.TileScale);
        var style = SpriteDrawStyle.Plain with { Glow = SpriteGlow.LightOnlyAtGroundPoint, GroundPoint = _camera.FootprintOnScreen(wall, OneTile).GroundPoint, LitByLight = _lightsDraws };
        SpriteOrGlyphRenderer.Draw(batch, _spriteSheetService, sprite, _mediumFontMeasurer, string.Empty, Color.White, topLeft, size, SpriteFit.Fill, Color.White, alpha, outline: true, style);
    }

    /// <summary>Draws entityId's sprite if it has one, else falls back to its glyph, lit along its footprint's ground row -- see DrawVisual. Returns whether anything was actually drawn.</summary>
    private bool TryDrawEntityVisual<TTarget>(TTarget batch, int entityId, FontStashTextMeasurer fontMeasurer, TileFootprintScreen footprint, Vector2Byte footprintTiles, float alphaMultiplier = 1f)
        where TTarget : ISpriteDrawTarget =>
        TryDrawEntityVisual(batch, entityId, fontMeasurer, footprint, footprintTiles, out _, alphaMultiplier);

    /// <inheritdoc cref="TryDrawEntityVisual{TTarget}(TTarget, int, FontStashTextMeasurer, TileFootprintScreen, Vector2Byte, float)"/>
    /// <param name="drawnTop">Where the top of what was drawn landed, for cues that sit above it; the footprint's top for a glyph or a miss.</param>
    private bool TryDrawEntityVisual<TTarget>(TTarget batch, int entityId, FontStashTextMeasurer fontMeasurer, TileFootprintScreen footprint, Vector2Byte footprintTiles, out float drawnTop, float alphaMultiplier = 1f)
        where TTarget : ISpriteDrawTarget
    {
        drawnTop = footprint.TopLeft.Y;
        if (!_entityLayout.TryGetLook(entityId, out var look))
        {
            return false;
        }

        if (look.OffsetTiles != Vector2.Zero)
        {
            footprint = footprint.Translated(_camera.TileOffsetOnScreen(look.OffsetTiles));
        }

        return look.IsHidden || DrawVisual(batch, look.Visual, fontMeasurer, footprint, footprintTiles, SpriteGlow.LightOnlyAtGroundPoint, out drawnTop, alphaMultiplier);
    }

    /// <summary>The one place that turns a resolved visual into a draw, shared by every per-tile visual draw. A sprite with a placement is sized and positioned by it (SpritePlacementMath) -- it may reach above and beside its footprint -- and one without fills the footprint, as a glyph does. A corpse draws in its own colours, desaturated by the sprite effect (MapVisual.DrawStyle). Delegates the actual draw to SpriteOrGlyphRenderer, shared with Folder/inventory item cells.</summary>
    /// <param name="footprintTiles">The footprint in tiles, which a placed sprite scales with; null draws a sprite stretched to the footprint whatever its placement (a floor).</param>
    /// <param name="glow">Where it reads the glow and light: LightOnlyAtGroundPoint for anything standing, which no aura colours; None for a floor or a wall's piece, AtPixel for churned ground.</param>
    private bool DrawVisual<TTarget>(TTarget batch, MapVisual visual, FontStashTextMeasurer fontMeasurer, TileFootprintScreen footprint, Vector2Byte? footprintTiles, SpriteGlow glow, out float drawnTop, float alphaMultiplier = 1f)
        where TTarget : ISpriteDrawTarget
    {
        drawnTop = footprint.TopLeft.Y;
        var style = visual.DrawStyle with { Glow = glow, GroundPoint = glow == SpriteGlow.LightOnlyAtGroundPoint ? footprint.GroundPoint : default, LitByLight = _lightsDraws };
        if (!_entityLayout.IsDrawnAsSprite(visual, out var sprite))
        {
            if (visual.IsItem && footprintTiles is { } itemTiles)
            {
                footprint = _entityLayout.ItemGroundOf(footprint, itemTiles);
                fontMeasurer = _tinyFontMeasurer;
            }

            return SpriteOrGlyphRenderer.Draw(batch, _spriteSheetService, (SpriteView?)null, fontMeasurer, visual.Glyph, visual.GlyphColor, footprint.TopLeft, footprint.Size, SpriteFit.Fill, Color.White, alphaMultiplier, outline: true, style);
        }

        var (drawnTopLeft, drawnSize) = footprintTiles is { } tiles
            ? _entityLayout.DrawnAreaOf(visual, sprite, footprint, tiles)
            : (footprint.TopLeft, footprint.Size);
        drawnTop = drawnTopLeft.Y;
        return SpriteOrGlyphRenderer.Draw(batch, _spriteSheetService, sprite, fontMeasurer, string.Empty, Color.White, drawnTopLeft, drawnSize, SpriteFit.Fill, Color.White, alphaMultiplier, outline: true, style);
    }


    /// <summary>One Tiny occupant in the tile's 3x3 sub-grid, at the cell for how many of the tile's Tiny occupants were drawn before it, lit along its tile's row. Returns whether anything was drawn, so an occupant with no visual doesn't take a cell.</summary>
    private bool DrawTinyOccupant<TTarget>(TTarget batch, int entityId, TileFootprintScreen tile, int drawnBefore)
        where TTarget : ISpriteDrawTarget
    {
        var subCell = _camera.Projection.SubdivisionOnScreen(tile, TinyGridDimension, new Point(drawnBefore % TinyGridDimension, drawnBefore / TinyGridDimension));

        if (!TryDrawEntityVisual(batch, entityId, _tinyFontMeasurer, subCell, new Vector2Byte(1, 1)))
        {
            return false;
        }

        if (_mapView.TryGetOccupant(entityId, out var occupant) && occupant.IsDead)
        {
            DrawCorpseMarker(batch, subCell);
        }

        return true;
    }

    /// <summary>A Blocking occupant, its health bar and loot badge, its charging badge and its dodge glow. The health bar and charging badge follow the drawn sprite (a tall sprite's head would otherwise cover them); the loot badge and dodge glow are about the footprint and stay on it.</summary>
    private void DrawPrimaryOccupant<TTarget>(TTarget batch, in MapDrawItem item, TileFootprintScreen footprint)
        where TTarget : ISpriteDrawTarget
    {
        var entityId = item.EntityId;
        var size = item.Size;
        var status = _mapView.GetStatus(entityId);

        TryDrawEntityVisual(batch, entityId, FontMeasurerForSize(size.X), footprint, size, out var drawnTop);
        var cueTop = MapEntityLayout.CueTop(drawnTop, footprint.TopLeft.Y);
        DrawEntityIcons(batch, entityId, status, footprint, cueTop);

        // Unlike DrawEntityIcons (health bar/loot badge), the charging badge must show for the
        // player too -- drawn here, directly, rather than inside DrawEntityIcons' own early
        // player-skip guard.
        DrawChargingBadge(batch, entityId, footprint, cueTop);

        // Dodging is a temporary, brief immunity window (Combat Overhaul: Dodge) -- an inner-fade
        // glow framing the ground of the entity's own footprint, in the view's shape, on top of its sprite, not a sprite-opacity fade: a translucent
        // sprite read as the entity vanishing outright rather than as a status cue (confirmed live).
        // GlowRenderer's own default rings top out at 50% alpha on the outermost ring, fading to 10%
        // on the innermost -- tuned for a tile-selection cue looked at at leisure, not a fast, brief
        // (as little as 0.5s at low Dexterity) combat status cue -- DodgingGlowAlphaMultiplier boosts
        // the outer rings toward fully opaque so the fade is still visible at a glance, confirmed live
        // as too subtle to notice at the un-boosted default.
        if (status.IsDodging)
        {
            var ground = new TileGround(new Vector2(item.MapX, item.MapY) + item.SlideOffset, new Vector2(size.X, size.Y));
            TileGroundLines.DrawInwardFade(batch, _camera.Transform, ground, GlowRenderer.FadeRingCount, DodgingGlowColor * (GlowRenderer.FadeMaximumAlpha * DodgingGlowAlphaMultiplier));
        }
    }

    /// <summary>A red X across a corpse's footprint, unlit, under its loot badge; scaled by the tile, so a large corpse's lines are no thicker than a small one's.</summary>
    private static void DrawCorpseMarker<TTarget>(TTarget batch, TileFootprintScreen footprint)
        where TTarget : ISpriteDrawTarget
    {
        var tileExtent = Math.Min(Math.Min(footprint.TileScreenSize.X, footprint.TileScreenSize.Y), Math.Min(footprint.Size.X, footprint.Size.Y));
        var thickness = Math.Max(1f, tileExtent * CorpseMarkerThicknessFraction);
        CrossRenderer.Draw(batch, footprint.TopLeft, footprint.Size, tileExtent * CorpseMarkerInsetFraction, thickness, CorpseMarkerColor, SpriteDrawStyle.Plain);
    }

    /// <summary>
    /// The LootBag badge, shared by a corpse (DrawOccupants) and a live, still-Blocking
    /// container (DrawEntityIcons -- lootable while alive, unlike a corpse). Nothing when the
    /// entity carries no items; full color if its loot window has never been opened, desaturated
    /// once it has, as a corpse is -- except a container drawn open, which shows none (MapViewQuery.GetStatus). Small and single-tile-sized, anchored to the top-right corner of the entity's own full
    /// footprint rather than its origin tile, so a multi-tile corpse gets its badge on its actual
    /// top-right tile.
    /// </summary>
    private void DrawLootBagBadge<TTarget>(TTarget batch, LootBagState lootBag, TileFootprintScreen footprint)
        where TTarget : ISpriteDrawTarget
    {
        if (lootBag == LootBagState.None || _lootBagSprite is not { } lootBagSprite)
        {
            return;
        }

        var style = lootBag == LootBagState.Looted ? SpriteDrawStyle.Desaturated : SpriteDrawStyle.Plain;
        var badgeSize = footprint.TileScreenSize * LootBagBadgeSizeFraction;
        var badgePosition = new Vector2(footprint.TopLeft.X + footprint.Size.X - badgeSize.X, footprint.TopLeft.Y);

        SpriteOrGlyphRenderer.Draw(batch, _spriteSheetService, lootBagSprite, _badgeFontMeasurer, string.Empty, Color.White, badgePosition, badgeSize, SpriteFit.Contain, Color.White, outline: true, style: style);
    }

    /// <summary>
    /// While entityId is mid-windup on a Delayed action, draws that action's own sprite/glyph as a small badge centered
    /// above its footprint -- "put that action/item's sprite as a badge above their sprite on the map" (Combat Overhaul:
    /// Dodge, TODO.md). Positioned a full badge-height above cueTop -- the top of the drawn sprite, or the footprint's if
    /// that is higher -- so it never collides with DrawHealthBar's own bar, which sits inside the footprint's top edge.
    /// Called directly from DrawPrimaryOccupant, not from DrawEntityIcons, since the player must see their own charging
    /// badge too and DrawEntityIcons deliberately skips the player entirely.
    /// </summary>
    private void DrawChargingBadge<TTarget>(TTarget batch, int entityId, TileFootprintScreen footprint, float cueTop)
        where TTarget : ISpriteDrawTarget
    {
        if (!_mapView.TryGetChargingAction(entityId, out var action))
        {
            return;
        }

        var badgeSize = footprint.TileScreenSize * ChargingBadgeSizeFraction;
        var badgePosition = new Vector2(footprint.TopLeft.X + (footprint.Size.X - badgeSize.X) / 2f, cueTop - badgeSize.Y);

        SpriteView? actionSprite = action.SpriteId is { } spriteId && _spriteSheetService.Sprites.TryGetFirst(spriteId, out var icon) ? icon : null;
        SpriteOrGlyphRenderer.Draw(batch, _spriteSheetService, actionSprite, _badgeFontMeasurer, action.Glyph, action.GlyphColor, badgePosition, badgeSize, SpriteFit.Contain, Color.White, outline: true);
    }

    private void DrawEntityIcons<TTarget>(TTarget batch, int entityId, EntityStatusView status, TileFootprintScreen footprint, float cueTop)
        where TTarget : ISpriteDrawTarget
    {
        if (entityId == _mapView.PlayerEntityId)
        {
            return;
        }

        if (status.HealthFraction is { } healthFraction)
        {
            DrawHealthBar(batch, healthFraction, footprint, cueTop);
        }

        // A container is lootable while alive, unlike a creature (only lootable once dead, see
        // DrawOccupants' corpse call to the same badge helper) -- gated on IsContainer, not
        // just "carries items," since a live goblin/fairy/player also carries its own inventory
        // stacks and must not show a loot-bag badge for those.
        if (status.IsContainer)
        {
            DrawLootBagBadge(batch, status.LootBag, footprint);
        }
    }

    /// <summary>Thin bar at cueTop -- the top of the drawn sprite, or of the footprint if that is higher -- only drawn below full health (EntityStatusView.HealthFraction is null otherwise): the HUD bar's shape without its ticks (ResourceBarRenderer.DrawFill).</summary>
    private static void DrawHealthBar<TTarget>(TTarget batch, float healthFraction, TileFootprintScreen footprint, float cueTop)
        where TTarget : ISpriteDrawTarget
    {
        var barWidth = footprint.Size.X * HealthBarWidthFraction;
        var barX = footprint.TopLeft.X + (footprint.Size.X - barWidth) / 2f;
        var barY = cueTop;

        var bar = new Rectangle((int)barX, (int)barY, (int)barWidth, HealthBarHeightPixels);
        ResourceBarRenderer.DrawFill(batch, bar, healthFraction, HealthBarPalette.OutlineColor, HealthBarPalette.FractionColor(healthFraction));
    }

    /// <summary>The shadow for linkMask over its tile, translucent so it darkens whatever is drawn there and cancelled by the glow under it (SpriteDrawMode.Shadow): a soft shape joined to its shadowed neighbours (TileShadowShapes), or a plain dark fill of its tile's ground (ITileProjection.FillGround) with no device to make the shapes on.</summary>
    private void DrawShadow<TTarget>(TTarget batch, byte linkMask, TileFootprintScreen tile)
        where TTarget : ISpriteDrawTarget
    {
        var style = new SpriteDrawStyle(SpriteDrawMode.Shadow, LitByLight: _lightsDraws).WithGlowAtPixel();
        if (_renderService.GraphicsDevice is { } graphicsDevice)
        {
            _shadowShapes.Draw(batch, graphicsDevice, _camera.Projection, linkMask, tile, Color.Black * FlyingShadowOpacity, style);
            return;
        }

        _camera.Projection.FillGround(batch, tile, Color.Black * FlyingShadowOpacity, style);
    }

    /// <summary>Medium/large/huge glyph font, measured, by an entity's footprint width.</summary>
    private FontStashTextMeasurer FontMeasurerForSize(int sizeX) => sizeX switch
    {
        1 => _mediumFontMeasurer,
        2 => _largeFontMeasurer,
        _ => _hugeFontMeasurer,
    };

    private FontStashTextMeasurer BelowFontMeasurerForSize(int sizeX) => sizeX switch
    {
        1 => _mediumBelowFontMeasurer,
        2 => _largeBelowFontMeasurer,
        _ => _hugeBelowFontMeasurer,
    };
}
