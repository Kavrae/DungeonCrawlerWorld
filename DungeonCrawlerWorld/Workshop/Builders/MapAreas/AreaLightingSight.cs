using Engine.Math;
using Game.Modules.Sight;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using UIEngine.TileMaps;

namespace Builders.MapAreas;

/// <summary>A preview's light as the map would show it with every tile in view: lit tiles seen in their light, the rest dark; every entity drawn.</summary>
/// <remarks>
/// PLAN-field-of-view-and-darkness.md, Decision 12: the Map tab's Lighting toggle. The build's own light sources (wall
/// torches, lava) and the ambient level light it, worked out over the scene's rectangle -- the area's box, or the whole map
/// for a neighborhood -- through the session's LightPreview (GameSessionInternals), since a preview has no player. Entities
/// stay drawn wherever they are, so a designer sees what stands in the dark. With no player's side to read, a wall shows the
/// light of the tile its face is drawn toward (the camera's projection, one step screen-down: LightPreview.LightAt), never
/// light from behind it.
/// </remarks>
public sealed class AreaLightingSight(LightPreview preview, TileMapCamera camera, int minX, int minY, int width, int height) : IMapSight
{
    private int _version;
    private Point _wallFaceStep = camera.Projection.GridStepFor(ScreenDirection.Down);

    public int Version => _version;

    public float SeenLightLevel => preview.SeenLightLevel;

    /// <summary>Works the light out again for layer if anything that decides it changed, or the side walls face did.</summary>
    public void Refresh(int layer)
    {
        var wallFaceStep = camera.Projection.GridStepFor(ScreenDirection.Down);
        var faceChanged = wallFaceStep != _wallFaceStep;
        _wallFaceStep = wallFaceStep;
        if (preview.Refresh(minX, minY, width, height, layer) || faceChanged)
        {
            _version++;
        }
    }

    public MapTileSight At(int x, int y, int layer)
    {
        var light = preview.LightAt(new Vector3Int(x, y, layer), _wallFaceStep.X, _wallFaceStep.Y);
        return light.Level >= preview.SeenLightLevel
            ? new MapTileSight(MapTileSightState.Seen, light.Level, light.Color)
            : MapTileSight.Unexplored;
    }

    public bool CanSee(int entityId) => true;
}
