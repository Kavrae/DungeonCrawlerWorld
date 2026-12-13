using Microsoft.Xna.Framework;
using Workshop.Palettes;

namespace Builders.Palettes;

/// <summary>What the game's Workshop tabs draw with -- browser rows and their markers, record problems, the Map tab -- each named from the Workshop's WorkshopColors.</summary>
public static class BuildersPalette
{
    /// <summary>A browser row.</summary>
    public static Color Row => WorkshopColors.Surface;

    /// <summary>The selected record's browser row, with a SelectedRowMarker bar at its left.</summary>
    public static Color SelectedRow => WorkshopColors.Selection;

    /// <summary>The bar at the left of the selected record's row.</summary>
    public static Color SelectedRowMarker => WorkshopColors.Accent;

    /// <summary>A marker that needs attention: disabled, replaced, failing.</summary>
    public static Color AttentionMarker => WorkshopColors.Error;

    /// <summary>A marker for something a tool flags but the game accepts: a warning.</summary>
    public static Color WarningMarker => WorkshopColors.Warning;

    /// <summary>A browser row's TODO marker: a green pin, told apart from the red PinnedMarker by its colour.</summary>
    public static Color TodoMarker => WorkshopColors.Success;

    /// <summary>The pin on the selected record's row when the filtered list doesn't hold it: a red pin, told apart from the green TodoMarker by its colour.</summary>
    public static Color PinnedMarker => WorkshopColors.Error;

    /// <summary>A record with unsaved changes.</summary>
    public static Color UnsavedMarker => WorkshopColors.Success;

    /// <summary>A marker that only notes something.</summary>
    public static Color NoteMarker => WorkshopColors.Text;

    /// <summary>Behind the selected record's problems, above the inspector.</summary>
    public static Color RecordProblemsBackground => WorkshopColors.ErrorBackground;

    /// <summary>The selected record's problems.</summary>
    public static Color RecordProblemsText => WorkshopColors.Text;

    /// <summary>The symbol before an area, palette or placement's name.</summary>
    public static Color MapRecordSymbol => WorkshopColors.DimmedText;

    /// <summary>A number field on the Map tab's toolbars.</summary>
    public static Color FieldBackground => WorkshopColors.Control;

    /// <summary>Behind a map before its cells are drawn, and off the map.</summary>
    public static Color MapBackground => WorkshopColors.Black;

    /// <summary>The tile grid over a map.</summary>
    public static Color MapGrid => WorkshopColors.Black * 0.35f;

    /// <summary>The hatching over cells an area leaves to generation.</summary>
    public static Color MapHatch => WorkshopColors.White * 0.27f;

    /// <summary>An area's marker badges and outline.</summary>
    public static Color AreaMark => WorkshopColors.Accent;

    /// <summary>The outline around a marker's badge.</summary>
    public static Color AreaMarkOutline => WorkshopColors.Black;

    /// <summary>A marker's label, and the outline of the area under the pointer.</summary>
    public static Color MapHighlight => WorkshopColors.White;

    /// <summary>Over a map while it loads or can't be shown.</summary>
    public static Color MapLoadingDim => WorkshopColors.Black * 0.6f;
}
