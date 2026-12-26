using Microsoft.Xna.Framework;
using UIEngine.UI.ColorPalettes;

namespace Workshop.Palettes;

/// <summary>What the Workshop's shell draws with -- the tab strip, the bottom panel, the background -- and the WindowPalette every control reads, each named from WorkshopColors.</summary>
public static class WorkshopPalette
{
    /// <summary>Behind everything: what no tab, panel or window covers.</summary>
    public static Color Background => WorkshopColors.Backdrop;

    /// <summary>The tab strip along the top.</summary>
    public static Color TabStripBackground => WorkshopColors.Header;

    /// <summary>The status line on the tab strip.</summary>
    public static Color StatusText => WorkshopColors.HeaderSecondaryText;

    /// <summary>A tab or command tile that isn't open.</summary>
    public static Color TileBackground => WorkshopColors.Control;

    /// <summary>A tile's label while it isn't open.</summary>
    public static Color TileText => WorkshopColors.Text;

    /// <summary>The open tab's tile.</summary>
    public static Color SelectedTileBackground => WorkshopColors.Accent;

    /// <summary>The open tab's label.</summary>
    public static Color SelectedTileText => WorkshopColors.OnAccent;

    /// <summary>The heading of a selected row of an editable list: violet, as the headings themselves are the navy Selection is close to.</summary>
    public static Color SelectedRowHeading => WorkshopColors.AccentTint;

    /// <summary>The handle of a selected row of an editable list.</summary>
    public static Color SelectedRowHandle => WorkshopColors.Accent;

    /// <summary>The grip lines on SelectedRowHandle.</summary>
    public static Color SelectedRowHandleGrip => WorkshopColors.OnAccent;

    /// <summary>An error in the Error List.</summary>
    public static Color ErrorSymbol => WorkshopColors.Error;

    /// <summary>A warning in the Error List.</summary>
    public static Color WarningSymbol => WorkshopColors.Warning;

    /// <summary>A message in the Error List that is neither.</summary>
    public static Color MessageSymbol => WorkshopColors.Information;

    /// <summary>
    /// Points every WindowPalette colour at the Workshop's: called once, before anything is built, by the Workshop's host.
    /// The game never calls it, so it keeps WindowPalette's own colours.
    /// </summary>
    public static void ApplyToWindowPalette()
    {
        WindowPalette.TitleTextColor = WorkshopColors.HeaderText;
        WindowPalette.HeaderBackground = WorkshopColors.Header;
        WindowPalette.PanelBackgroundColor = WorkshopColors.Surface;
        WindowPalette.PanelContentColor = WorkshopColors.Surface;
        WindowPalette.ListBackgroundColor = WorkshopColors.Surface;
        WindowPalette.ControlBackground = WorkshopColors.Control;
        WindowPalette.EditableControlBackground = WorkshopColors.Control;
        WindowPalette.GridSquareBase = WorkshopColors.Control;
        WindowPalette.FlatCheckboxBackground = WorkshopColors.Control;

        WindowPalette.BodyTextColor = WorkshopColors.Text;
        WindowPalette.ControlLabelTextColor = WorkshopColors.Text;
        WindowPalette.TabLabelColor = WorkshopColors.Text;
        WindowPalette.DimmedRowTextColor = WorkshopColors.DimmedText;
        WindowPalette.DimmedLabelTextColor = WorkshopColors.DimmedText;
        WindowPalette.GhostText = WorkshopColors.DimmedText;
        WindowPalette.GhostTextOnLightColor = WorkshopColors.DimmedText;
        WindowPalette.DisabledContentColor = WorkshopColors.DisabledText;
        WindowPalette.ProblemTextColor = WorkshopColors.Error;
        WindowPalette.WarningTextColor = WorkshopColors.Warning;

        WindowPalette.BorderColor = WorkshopColors.ControlBorder;
        WindowPalette.BevelLightColor = WorkshopColors.ControlBorder;
        WindowPalette.BevelDarkColor = WorkshopColors.Canvas;
        WindowPalette.SplitterLineColor = WorkshopColors.ControlBorder;

        WindowPalette.HighlightColor = WorkshopColors.Selection;
        WindowPalette.ListSelectionColor = WorkshopColors.Selection;
        WindowPalette.ListSelectionMarkerColor = WorkshopColors.Accent;
        WindowPalette.SelectedRowHeadingColor = SelectedRowHeading;
        WindowPalette.SelectedRowHandleColor = SelectedRowHandle;
        WindowPalette.SelectedRowHandleGripColor = SelectedRowHandleGrip;
        WindowPalette.ListAlternateRowColor = WorkshopColors.White * 0.03f;
        WindowPalette.TextSelectionColor = WorkshopColors.Accent * 0.45f;

        WindowPalette.FocusAccentColor = WorkshopColors.Accent;
        WindowPalette.AttentionGlow = WorkshopColors.Accent;
        WindowPalette.ContextMenuTargetGlow = WorkshopColors.Accent;
        WindowPalette.ChangedValueMarkerColor = WorkshopColors.Accent;
        WindowPalette.TooltipIndicatorColor = WorkshopColors.Accent;
        WindowPalette.TooltipGlow = WorkshopColors.ControlBorder;
        WindowPalette.Hover = WorkshopColors.HeaderText;
        WindowPalette.HoverDark = WorkshopColors.AccentTint;
        WindowPalette.HoverBorderColor = WorkshopColors.Accent;
        WindowPalette.HoverTextColor = WorkshopColors.Text;
        WindowPalette.ToggleOnColor = WorkshopColors.Accent;
        WindowPalette.CheckMarkColor = WorkshopColors.OnAccent;

        WindowPalette.ScrollbarTrackColor = WorkshopColors.Canvas;
        WindowPalette.ScrollbarThumbColor = WorkshopColors.ControlBorder;
        WindowPalette.ScrollbarThumbHoverColor = WorkshopColors.DimmedText;
        WindowPalette.ScrollbarThumbPressedColor = WorkshopColors.Text;
    }
}
