using Microsoft.Xna.Framework;
using Presentation.UI.Content;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI;

/// <summary>How a grid cell shows its state, one look for item cells, action cells and currency rows alike.</summary>
public static class GridCellHighlights
{
    /// <summary>The glow of a cell that can join the comparison -- the green a better value is shown in, apart from the gold of a selected cell.</summary>
    public static readonly Color CompareEligibleGlowColor = Color.LightGreen;

    /// <summary>A white wash over the whole cell.</summary>
    public static ElementHighlight Hovered => ElementHighlight.Glow(WindowPalette.Hover, GlowMode.InteriorFull);

    /// <summary>A gold glow inside and out.</summary>
    public static ElementHighlight Selected => ElementHighlight.Glow(WindowPalette.AttentionGlow, GlowMode.InteriorAndExteriorFade);

    /// <summary>A sky-blue glow inside and out, while a context menu is open for the cell.</summary>
    public static ElementHighlight ContextMenuTarget => ElementHighlight.Glow(WindowPalette.ContextMenuTargetGlow, GlowMode.InteriorAndExteriorFade);

    /// <summary>A green glow inside and out, over any of the others.</summary>
    public static ElementHighlight CompareEligible => ElementHighlight.Glow(CompareEligibleGlowColor, GlowMode.InteriorAndExteriorFade);

    /// <summary>Adds the one state the cell shows -- its open menu, else that it is selected, else hovered -- then the comparison's glow, which shows with any of them.</summary>
    public static void AddTo(List<ElementHighlight> highlights, bool isContextMenuTarget, bool isSelected, bool isPointerOver, CellCompareState compareState)
    {
        if (isContextMenuTarget)
        {
            highlights.Add(ContextMenuTarget);
        }
        else if (isSelected)
        {
            highlights.Add(Selected);
        }
        else if (isPointerOver)
        {
            highlights.Add(Hovered);
        }

        if (compareState == CellCompareState.Eligible)
        {
            highlights.Add(CompareEligible);
        }
    }
}
