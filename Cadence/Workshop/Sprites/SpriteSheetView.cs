using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using SpriteFormat;
using UIEngine.Rendering;
using UIEngine.UI;
using Workshop.Palettes;

namespace Workshop.Sprites;

/// <summary>One spritesheet, zoomed, with the selected entry's grid and cells marked on it: a wall's face and top in their own colours.</summary>
/// <remarks>
/// It opens at the scale the game draws the sheet at. The wheel zooms (ZoomLevels) about the view's centre; a right-drag pans. A left press and release on one grid
/// cell is a click: on one of the entry's cells it selects that cell (CellClicked), anywhere else -- or anywhere with Shift held
/// -- it asks to place from there (PlaceRequested, start equal to end). A left drag across cells asks to place exactly the cells
/// dragged over, outlined while it lasts. The sheet is drawn as it is on disk -- a cell's turn, flip and tint are the previews'.
/// </remarks>
public sealed class SpriteSheetView(ElementServices services)
    : Element(services)
{
    /// <summary>What the wheel steps through, from whatever the sheet opened at to the next one.</summary>
    private static readonly float[] ZoomLevels = [0.125f, 0.25f, 0.5f, 0.75f, 1f, 1.5f, 2f, 3f, 4f, 6f, 8f, 12f, 16f];

    private const int CellOutlineThickness = 2;
    private const int PendingOutlineThickness = 2;

    private static Color GridColor => SpritesTabPalette.SheetGrid;
    private static readonly Color[] PartColors = SpritesTabPalette.PartOutlines;

    private static Color SelectedColor => SpritesTabPalette.SelectedCell;
    private const int SelectedOutlineThickness = 3;

    private readonly List<(SpriteSourceRectangle Source, Color Color, SpriteCellSelection Cell)> _markedCells = [];

    private SpriteCellDrawer _drawer = null!;
    private SpriteSheetRecord? _sheet;
    private SpriteCellSelection? _selected;
    private float _zoom = 1f;
    private float _openingZoom;
    private Vector2 _pan;
    private Vector2 _panAtDragStart;
    private (int Column, int Row)? _pressedCell;
    private Point _pressPosition;
    private (int Column, int Row) _draggedToCell;

    /// <summary>The zoom the sheet is drawn at: screen pixels per sheet pixel.</summary>
    public float Zoom => _zoom;

    /// <summary>The sheet shown; null for none.</summary>
    public SpriteSheetRecord? Sheet => _sheet;

    protected override bool RequiresContentViewport => true;

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);
        SetContentColor(options.Content?.ContentColor ?? SpritesTabPalette.ViewBackground);
    }

    public void Configure(SpriteCellDrawer drawer) => _drawer = drawer;

    /// <summary>Raised when a click lands on one of the entry's marked cells: the selected cell when it is one of those there, else the first listed.</summary>
    public event Action<SpriteCellSelection>? CellClicked;

    /// <summary>Raised when a press is released to place: with the grid cell pressed and the one released over (equal for a click).</summary>
    public event Action<(int Column, int Row), (int Column, int Row)>? PlaceRequested;

    /// <summary>Shows sheet, cut by its grid, with entry's cells on it marked and selected outlined; nothing marked when entry is null.</summary>
    /// <param name="gameScale">The scale the game draws it at (SpriteGameScale): what a different sheet than before, or the same one at a different scale, opens at.</param>
    public void Show(SpriteEntryView? entry, SpriteSheetRecord? sheet, SpriteCellSelection? selected, float gameScale)
    {
        var openingZoom = Math.Clamp(gameScale, ZoomLevels[0], ZoomLevels[^1]);
        var isOpening = sheet?.Path != _sheet?.Path || openingZoom != _openingZoom;
        _sheet = sheet;
        _selected = selected;
        _markedCells.Clear();
        if (isOpening)
        {
            _pan = Vector2.Zero;
            _openingZoom = openingZoom;
            _zoom = openingZoom;
        }

        if (entry is null || sheet is null)
        {
            return;
        }

        for (var partIndex = 0; partIndex < entry.Parts.Count; partIndex++)
        {
            var cells = entry.Parts[partIndex].Part.Cells;
            for (var cellIndex = 0; cellIndex < cells.Count; cellIndex++)
            {
                if (cells[cellIndex] is { } cell && cell.SheetId == sheet.Id)
                {
                    _markedCells.Add((cell.SourceRectangleOn(sheet), PartColors[partIndex % PartColors.Length], new SpriteCellSelection(partIndex, cellIndex)));
                }
            }
        }

        for (var sizeIndex = 0; sizeIndex < entry.Entry.Sizes.Count; sizeIndex++)
        {
            if (entry.Entry.Sizes[sizeIndex].Cell is var sizeCell && sizeCell.SheetId == sheet.Id)
            {
                _markedCells.Add((sizeCell.SourceRectangleOn(sheet), SpritesTabPalette.SizeOutline, SpriteCellSelection.OfSize(sizeIndex)));
            }
        }
    }

    public override void DrawContent(GameTime gameTime)
    {
        var spriteBatch = Render.Batch;

        if (_sheet is not { } sheet || _drawer.TextureOf(sheet) is not { } texture)
        {
            return;
        }

        var origin = new Point((int)_pan.X, (int)_pan.Y);
        var sheetWidth = Zoomed(texture.Width);
        var sheetHeight = Zoomed(texture.Height);
        spriteBatch.Draw(texture, new Rectangle(origin.X, origin.Y, sheetWidth, sheetHeight), Color.White);

        if (sheet.CellWidth > 0 && sheet.CellHeight > 0)
        {
            var columns = sheet.ColumnsAcross(texture.Width);
            for (var column = 0; column < columns; column++)
            {
                var left = sheet.LeftOf(column);
                spriteBatch.FillRectangle(new Rectangle(origin.X + Zoomed(left), origin.Y, 1, sheetHeight), GridColor);
                if (sheet.SpacingX > 0 || column == columns - 1)
                {
                    spriteBatch.FillRectangle(new Rectangle(origin.X + Zoomed(left + sheet.CellWidth), origin.Y, 1, sheetHeight), GridColor);
                }
            }

            var rows = sheet.RowsDown(texture.Height);
            for (var row = 0; row < rows; row++)
            {
                var top = sheet.TopOf(row);
                spriteBatch.FillRectangle(new Rectangle(origin.X, origin.Y + Zoomed(top), sheetWidth, 1), GridColor);
                if (sheet.SpacingY > 0 || row == rows - 1)
                {
                    spriteBatch.FillRectangle(new Rectangle(origin.X, origin.Y + Zoomed(top + sheet.CellHeight), sheetWidth, 1), GridColor);
                }
            }
        }

        foreach (var (source, color, cell) in _markedCells)
        {
            if (cell != _selected)
            {
                SpriteCellDrawer.DrawOutline(spriteBatch, ToView(origin, source), color, CellOutlineThickness);
            }
        }

        foreach (var (source, _, cell) in _markedCells)
        {
            if (cell == _selected)
            {
                SpriteCellDrawer.DrawOutline(spriteBatch, ToView(origin, source), SelectedColor, SelectedOutlineThickness);
            }
        }

        if (_pressedCell is { } pressed && _draggedToCell != pressed)
        {
            var left = Math.Min(pressed.Column, _draggedToCell.Column);
            var top = Math.Min(pressed.Row, _draggedToCell.Row);
            var columns = Math.Abs(pressed.Column - _draggedToCell.Column) + 1;
            var rows = Math.Abs(pressed.Row - _draggedToCell.Row) + 1;
            var pending = new SpriteSourceRectangle(sheet.LeftOf(left), sheet.TopOf(top), sheet.WidthOf(columns), sheet.HeightOf(rows));
            SpriteCellDrawer.DrawOutline(spriteBatch, ToView(origin, pending), SpritesTabPalette.PendingPlacement, PendingOutlineThickness);
        }
    }

    private Rectangle ToView(Point origin, SpriteSourceRectangle source) =>
        new(origin.X + Zoomed(source.X), origin.Y + Zoomed(source.Y), Zoomed(source.X + source.Width) - Zoomed(source.X), Zoomed(source.Y + source.Height) - Zoomed(source.Y));

    /// <summary>How many view pixels from the sheet's edge a sheet pixel is drawn.</summary>
    private int Zoomed(int sheetPixels) => (int)MathF.Round(sheetPixels * _zoom);

    /// <summary>The sheet pixel under a screen position; null when no sheet is shown.</summary>
    private Point? SheetPixelAt(Point screenPosition)
    {
        if (_sheet is null)
        {
            return null;
        }

        var local = ToContentLocal(new Vector2(screenPosition.X, screenPosition.Y)) - _pan;
        return new Point((int)Math.Floor(local.X / _zoom), (int)Math.Floor(local.Y / _zoom));
    }

    /// <summary>The grid cell under a screen position, held on the sheet when clamped; null off the sheet when not, or with no sheet.</summary>
    private (int Column, int Row)? GridCellAt(Point screenPosition, bool clamped)
    {
        if (SheetPixelAt(screenPosition) is not { } pixel || _sheet is not { CellWidth: > 0, CellHeight: > 0 } sheet || _drawer.TextureOf(sheet) is not { } texture)
        {
            return null;
        }

        var lastColumn = sheet.ColumnsAcross(texture.Width) - 1;
        var lastRow = sheet.RowsDown(texture.Height) - 1;
        var column = sheet.ColumnAt(pixel.X);
        var row = sheet.RowAt(pixel.Y);
        if (clamped)
        {
            return (Math.Clamp(column, 0, Math.Max(0, lastColumn)), Math.Clamp(row, 0, Math.Max(0, lastRow)));
        }

        return column < 0 || row < 0 || column > lastColumn || row > lastRow ? null : (column, row);
    }

    protected override bool IsPointerDragHandleAt(Point position) => GridCellAt(position, clamped: false) is not null;

    protected override MouseCursor PointerDragCursor => MouseCursor.Crosshair;

    protected override void OnPointerDragStartedAction(Point pressPosition)
    {
        _pressPosition = pressPosition;
        _pressedCell = GridCellAt(pressPosition, clamped: false);
        _draggedToCell = _pressedCell ?? default;
    }

    protected override void OnPointerDragAction(Vector2 totalMouseDelta)
    {
        if (_pressedCell is not null && GridCellAt(new Point(_pressPosition.X + (int)totalMouseDelta.X, _pressPosition.Y + (int)totalMouseDelta.Y), clamped: true) is { } cell)
        {
            _draggedToCell = cell;
        }
    }

    protected override void OnPointerDragEndedAction()
    {
        if (_pressedCell is not { } pressed)
        {
            return;
        }

        _pressedCell = null;
        var released = _draggedToCell;
        var placesAnyway = Keyboard.GetState().IsKeyDown(Keys.LeftShift) || Keyboard.GetState().IsKeyDown(Keys.RightShift);
        if (pressed == released && !placesAnyway && MarkedCellAt(_pressPosition) is { } clicked)
        {
            CellClicked?.Invoke(clicked);
            return;
        }

        PlaceRequested?.Invoke(pressed, released);
    }

    /// <summary>The entry's cell under a screen position: the selected one when it is among those there, else the first listed.</summary>
    private SpriteCellSelection? MarkedCellAt(Point screenPosition)
    {
        if (SheetPixelAt(screenPosition) is not { } sheetPixel)
        {
            return null;
        }

        SpriteCellSelection? hit = null;
        foreach (var (source, _, cell) in _markedCells)
        {
            if (sheetPixel.X >= source.X && sheetPixel.X < source.X + source.Width && sheetPixel.Y >= source.Y && sheetPixel.Y < source.Y + source.Height && (hit is null || cell == _selected))
            {
                hit = cell;
            }
        }

        return hit;
    }

    protected override bool OnMouseWheelAction(int notches)
    {
        var next = notches > 0
            ? Array.FindIndex(ZoomLevels, level => level > _zoom)
            : Array.FindLastIndex(ZoomLevels, level => level < _zoom);
        if (notches != 0 && next >= 0)
        {
            var zoom = ZoomLevels[next];
            var centre = ContentSize / 2f;
            _pan = centre - (centre - _pan) * zoom / _zoom;
            _zoom = zoom;
        }

        return true;
    }

    protected override void OnRightDragStartAction() => _panAtDragStart = _pan;

    protected override void OnRightDragAction(Vector2 totalPixelDeltaSinceStart) => _pan = _panAtDragStart + totalPixelDeltaSinceStart;
}
