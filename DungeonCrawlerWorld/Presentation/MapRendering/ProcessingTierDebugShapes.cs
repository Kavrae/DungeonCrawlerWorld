using System.Globalization;
using Game.Modules.ProcessingTier;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.UI.ColorPalettes;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>Adds the processing tiers' boundaries to the map's debug shapes: the neighborhood borders in view, with each side's coordinate and tier, and the two Local squares.</summary>
/// <remarks>The same on every MapLayer, as tiers are.</remarks>
public sealed class ProcessingTierDebugShapes(ProcessingTierView processingTierView)
{
    private static readonly string LocalAreaText = string.Create(CultureInfo.InvariantCulture, $"Local ({ProcessingTierResolver.LocalRadiusTiles})");
    private static readonly string LocalExitAreaText = string.Create(CultureInfo.InvariantCulture, $"Local until ({ProcessingTierResolver.LocalExitRadiusTiles})");

    private readonly Dictionary<(int CellX, int CellY), (NeighborhoodTierState State, string Text)> _neighborhoodTexts = [];

    public void AddTo(MapDebugShapes debugShapes, TileRegion visibleTiles)
    {
        AddNeighborhoodBorders(debugShapes, visibleTiles);

        if (processingTierView.LocalExitArea is { } localExitArea)
        {
            debugShapes.AddOutline(localExitArea, MapDebugPalette.LocalExitAreaColor);
            debugShapes.AddLabelsInside(localExitArea, LocalExitAreaText, MapDebugPalette.LocalAreaColor);
        }

        if (processingTierView.LocalArea is { } localArea)
        {
            debugShapes.AddOutline(localArea, MapDebugPalette.LocalAreaColor);
            debugShapes.AddLabelsInside(localArea, LocalAreaText, MapDebugPalette.LocalAreaColor);
        }
    }

    /// <summary>Each border in view as one line per neighborhood it runs along, so that both arms of a corner are labelled.</summary>
    private void AddNeighborhoodBorders(MapDebugShapes debugShapes, TileRegion visibleTiles)
    {
        if (visibleTiles.MinX >= visibleTiles.MaxXExclusive)
        {
            return;
        }

        var firstCellX = Neighborhoods.CellOf(visibleTiles.MinX);
        var lastCellX = Neighborhoods.CellOf(visibleTiles.MaxXExclusive - 1);
        var firstCellY = Neighborhoods.CellOf(visibleTiles.MinY);
        var lastCellY = Neighborhoods.CellOf(visibleTiles.MaxYExclusive - 1);

        for (var borderX = FirstBorderFrom(visibleTiles.MinX); borderX <= visibleTiles.MaxXExclusive; borderX += Neighborhoods.SizeTiles)
        {
            var cellX = Neighborhoods.CellOf(borderX);
            for (var cellY = firstCellY; cellY <= lastCellY; cellY++)
            {
                AddBorder(
                    debugShapes,
                    new Vector2(borderX, System.Math.Max(visibleTiles.MinY, Neighborhoods.OriginOf(cellY))),
                    new Vector2(borderX, System.Math.Min(visibleTiles.MaxYExclusive, Neighborhoods.OriginOf(cellY + 1))),
                    Vector2.UnitX,
                    TextOf(cellX - 1, cellY),
                    TextOf(cellX, cellY));
            }
        }

        for (var borderY = FirstBorderFrom(visibleTiles.MinY); borderY <= visibleTiles.MaxYExclusive; borderY += Neighborhoods.SizeTiles)
        {
            var cellY = Neighborhoods.CellOf(borderY);
            for (var cellX = firstCellX; cellX <= lastCellX; cellX++)
            {
                AddBorder(
                    debugShapes,
                    new Vector2(System.Math.Max(visibleTiles.MinX, Neighborhoods.OriginOf(cellX)), borderY),
                    new Vector2(System.Math.Min(visibleTiles.MaxXExclusive, Neighborhoods.OriginOf(cellX + 1)), borderY),
                    Vector2.UnitY,
                    TextOf(cellX, cellY - 1),
                    TextOf(cellX, cellY));
            }
        }
    }

    private static void AddBorder(MapDebugShapes debugShapes, Vector2 start, Vector2 end, Vector2 towardFartherNeighborhood, string nearerText, string fartherText)
    {
        debugShapes.AddLine(start, end, MapDebugPalette.NeighborhoodBorderColor);
        debugShapes.AddLabel(start, end, -towardFartherNeighborhood, nearerText, MapDebugPalette.NeighborhoodBorderColor);
        debugShapes.AddLabel(start, end, towardFartherNeighborhood, fartherText, MapDebugPalette.NeighborhoodBorderColor);
    }

    /// <summary>The first neighborhood border at or past tile.</summary>
    private static int FirstBorderFrom(int tile) => Neighborhoods.OriginOf(Neighborhoods.CellOf(tile + Neighborhoods.SizeTiles - 1));

    private string TextOf(int cellX, int cellY)
    {
        var state = processingTierView.NeighborhoodStateOf(cellX, cellY);
        if (_neighborhoodTexts.TryGetValue((cellX, cellY), out var known) && known.State == state)
        {
            return known.Text;
        }

        var text = string.Create(CultureInfo.InvariantCulture, $"({cellX}, {cellY}) {Describe(state)}");
        _neighborhoodTexts[(cellX, cellY)] = (state, text);
        return text;
    }

    private static string Describe(NeighborhoodTierState state) => state switch
    {
        { IsLoaded: false } => "not loaded",
        { Tier: null } => "no tier yet",
        { IsChangingTier: true } => $"{state.Tier}, changing",
        { IsSimulated: false } => $"{state.Tier}, frozen",
        _ => $"{state.Tier}",
    };
}
