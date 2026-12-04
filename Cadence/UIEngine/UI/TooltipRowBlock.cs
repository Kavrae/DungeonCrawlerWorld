using Microsoft.Xna.Framework;
using UIEngine.Fonts;
using UIEngine.Rendering;

namespace UIEngine.UI;

/// <summary>A block of TooltipRows as shown: its own copy of the rows and what was laid out from them when they were set.</summary>
/// <remarks>
/// The rows are copied, so a caller reusing and refilling its own list can't change what was laid out behind its back. Each
/// row's texts and the middle column's start are laid out once per Set, not per draw. The shared Tooltip and
/// TooltipRowsElement each hold one.
/// </remarks>
public sealed class TooltipRowBlock
{
    private readonly List<TooltipRow> _rows = [];
    private readonly List<TooltipRowLayouts> _rowLayouts = [];
    private float _middleColumnLeft;

    public int Count => _rows.Count;

    /// <summary>The rows shown, in order.</summary>
    public IReadOnlyList<TooltipRow> Rows => _rows;

    /// <summary>Whether rows are exactly the rows shown; null counts as none.</summary>
    public bool Shows(IReadOnlyList<TooltipRow>? rows)
    {
        if (_rows.Count != (rows?.Count ?? 0))
        {
            return false;
        }

        for (var index = 0; index < _rows.Count; index++)
        {
            if (_rows[index] != rows![index])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Shows rows, laid out in fontMeasurer's font; null or empty shows none.</summary>
    public void Set(FontStashTextMeasurer fontMeasurer, IReadOnlyList<TooltipRow>? rows)
    {
        _rows.Clear();
        if (rows is not null)
        {
            for (var index = 0; index < rows.Count; index++)
            {
                _rows.Add(rows[index]);
            }
        }

        TooltipRowDrawing.LayOutRows(fontMeasurer, _rows, _rowLayouts);
        _middleColumnLeft = TooltipRowDrawing.MeasureMiddleColumnLeft(_rows, _rowLayouts);
    }

    /// <summary>Draws the rows from topLeft down, each rowWidth wide, in the font they were laid out in.</summary>
    /// <param name="elapsedSinceRowGlowPulseStart">How long the rows' glows have been pulsing; null draws every glow steady at full strength.</param>
    public void Draw<TTarget>(TTarget target, FontStashTextMeasurer fontMeasurer, TextColorPalette textColors, Vector2 topLeft, float rowWidth, TimeSpan? elapsedSinceRowGlowPulseStart)
        where TTarget : ISpriteDrawTarget
    {
        if (_rows.Count == 0)
        {
            return;
        }

        TooltipRowDrawing.Draw(target, fontMeasurer, textColors, _rows, _rowLayouts, _middleColumnLeft, topLeft, rowWidth, elapsedSinceRowGlowPulseStart);
    }
}
