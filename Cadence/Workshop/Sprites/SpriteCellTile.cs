using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.Rendering;
using UIEngine.UI;
using Workshop.Palettes;

namespace Workshop.Sprites;

/// <summary>What a cell picker's tile shows: one cell at the scale the game draws it, or smaller where it doesn't fit, its ratio kept and centred, outlined when it is the selected one or has a problem; an empty slot is a faint square, showing faintly and outlined the piece a tile needing it draws in its place when there is one.</summary>
/// <remarks>Content of a Button (SpriteCellPicker), which takes the hover, the press, the click and the tooltip.</remarks>
public sealed class SpriteCellTile(ElementServices services)
    : Element(services)
{
    private const int OutlineThickness = 2;
    private const float Inset = 3f;
    private const float FallbackAlpha = 0.35f;

    private SpriteCellDrawer _drawer = null!;
    private SpriteManifestPart _part = null!;
    private SpriteManifestCell? _cell;
    private SpriteManifestCell? _fallback;
    private bool _isSelected;
    private WorkshopProblemSeverity? _problem;
    private bool _isAtRealPixels;

    /// <summary>Shows part's cell (null: an empty slot, drawing fallback faintly when it has one), selected or not, outlined for its worst problem when it has one.</summary>
    /// <param name="isAtRealPixels">Whether the cell is drawn a screen pixel to each of its own (one of a sprite's sizes) rather than at the scale the map draws part.</param>
    public void Configure(SpriteCellDrawer drawer, SpriteManifestPart part, SpriteManifestCell? cell, SpriteManifestCell? fallback, bool isSelected, WorkshopProblemSeverity? problem, bool isAtRealPixels = false)
    {
        _drawer = drawer;
        _part = part;
        _cell = cell;
        _fallback = fallback;
        _isSelected = isSelected;
        _problem = problem;
        _isAtRealPixels = isAtRealPixels;
    }

    public override void DrawContent(GameTime gameTime)
    {
        var batch = Render.Batch;
        var area = new Rectangle(0, 0, (int)ContentSize.X, (int)ContentSize.Y);
        if (_cell is { } cell)
        {
            DrawCell(batch, cell, 1f);
        }
        else
        {
            batch.FillRectangle(area, SpritesTabPalette.EmptySlot, SpriteDrawStyle.Plain);
            if (_fallback is { } fallback)
            {
                DrawCell(batch, fallback, FallbackAlpha);
                SpriteCellDrawer.DrawOutline(batch, area, SpritesTabPalette.FallbackPiece, 1);
            }
        }

        var outline = _problem switch
        {
            WorkshopProblemSeverity.Error => SpritesTabPalette.TileError,
            WorkshopProblemSeverity.Warning => SpritesTabPalette.TileWarning,
            _ => _isSelected ? SpritesTabPalette.SelectedCell : (Color?)null,
        };
        if (outline is { } color)
        {
            SpriteCellDrawer.DrawOutline(batch, area, color, OutlineThickness);
        }

        if (_isSelected && _problem is not null)
        {
            SpriteCellDrawer.DrawOutline(batch, new Rectangle(area.X + OutlineThickness, area.Y + OutlineThickness, area.Width - OutlineThickness * 2, area.Height - OutlineThickness * 2), SpritesTabPalette.SelectedCell, OutlineThickness);
        }
    }

    private void DrawCell(SpriteEffectBatch batch, SpriteManifestCell cell, float alpha)
    {
        if (_drawer.Sheets.SheetOf(cell) is not { } sheet)
        {
            return;
        }

        var isQuarterTurned = cell.Rotation is 90 or 270;
        var sourceWidth = (float)(isQuarterTurned ? cell.SourceHeightOn(sheet) : cell.SourceWidthOn(sheet));
        var sourceHeight = (float)(isQuarterTurned ? cell.SourceWidthOn(sheet) : cell.SourceHeightOn(sheet));
        var room = new Vector2(ContentSize.X - Inset * 2, ContentSize.Y - Inset * 2);
        var scale = Math.Min(_isAtRealPixels ? 1f : SpriteGameScale.Of(_part, cell, sheet, _drawer.GameTileWidth), Math.Min(room.X / Math.Max(1f, sourceWidth), room.Y / Math.Max(1f, sourceHeight)));
        var size = new Vector2(sourceWidth * scale, sourceHeight * scale);
        _drawer.Draw(batch, cell, (ContentSize - size) / 2f, size, alpha);
    }
}
