using Microsoft.Xna.Framework;

namespace Workshop.Palettes;

/// <summary>What the Debug tab draws with -- its graphs, gauge list, report browser and comparisons -- each named from WorkshopColors.</summary>
public static class DebugTabPalette
{
    /// <summary>Behind a graph and the gauge list.</summary>
    public static Color GraphBackground => WorkshopColors.Canvas;

    /// <summary>A frame within its budget, on the frame graph.</summary>
    public static Color FrameSeries => WorkshopColors.Success;

    /// <summary>A frame over its budget.</summary>
    public static Color SpikeSeries => WorkshopColors.Error;

    /// <summary>The frame budget's line across the frame graph.</summary>
    public static Color FrameBudgetLine => WorkshopColors.Error * 0.7f;

    /// <summary>A gauge that holds a level.</summary>
    public static Color LevelSeries => WorkshopColors.Success;

    /// <summary>A gauge that counts up, drawn as its change per frame.</summary>
    public static Color CumulativeSeries => WorkshopColors.Warning;

    /// <summary>A graph's own labels.</summary>
    public static Color GraphLabel => WorkshopColors.DimmedText;

    /// <summary>The line under the pointer across the graphs.</summary>
    public static Color Cursor => WorkshopColors.Text * 0.8f;

    /// <summary>Over the span of frames selected on a graph.</summary>
    public static Color SelectionWash => WorkshopColors.Accent * 0.3f;

    /// <summary>The text of a group's heading in the gauge list.</summary>
    public static Color GroupHeading => WorkshopColors.Information;

    /// <summary>The selected gauge's row, with a SelectedRowMarker bar at its left.</summary>
    public static Color SelectedRow => WorkshopColors.Selection;

    /// <summary>The bar at the left of the selected gauge's row.</summary>
    public static Color SelectedRowMarker => WorkshopColors.Accent;

    /// <summary>A line that warns: a launch that can't run as asked.</summary>
    public static Color WarningText => WorkshopColors.Warning;

    /// <summary>A launch option's checkbox while on.</summary>
    public static Color ToggleOn => WorkshopColors.Accent;

    /// <summary>A text box or number field the Debug tab fills or reads.</summary>
    public static Color FieldBackground => WorkshopColors.Control;

    /// <summary>The Debug tab's own section and view tiles.</summary>
    public static Color TileBackground => WorkshopColors.Control;

    public static Color TileText => WorkshopColors.Text;

    public static Color SelectedTileBackground => WorkshopColors.Accent;

    public static Color SelectedTileText => WorkshopColors.OnAccent;

    /// <summary>The baseline report's row in the report browser.</summary>
    public static Color BaselineRow => WorkshopColors.Success * 0.3f;

    /// <summary>The report compared with the baseline, in the report browser.</summary>
    public static Color ComparedRow => WorkshopColors.Accent * 0.3f;

    /// <summary>"Use as baseline" while a baseline is chosen.</summary>
    public static Color BaselineButton => WorkshopColors.Success;

    public static Color BaselineButtonText => WorkshopColors.OnAccent;

    /// <summary>"Compare with baseline" while a report is compared.</summary>
    public static Color ComparedButton => WorkshopColors.Accent;

    public static Color ComparedButtonText => WorkshopColors.OnAccent;

    /// <summary>A comparison row that got worse.</summary>
    public static Color Regression => WorkshopColors.Error * 0.3f;

    /// <summary>A comparison row that got better.</summary>
    public static Color Improvement => WorkshopColors.Success * 0.3f;

    /// <summary>The selected frame cost's highlight; the frame costs under it fade from this.</summary>
    public static Color FrameCostHighlight => WorkshopColors.Accent * 0.5f;

    /// <summary>A leak finding's symbol.</summary>
    public static Color LeakSymbol => WorkshopColors.Warning;
}
