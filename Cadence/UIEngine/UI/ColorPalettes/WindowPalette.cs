using Microsoft.Xna.Framework;

namespace UIEngine.UI.ColorPalettes;

/// <summary>
/// Shared chrome-color defaults so windows read as one consistent UI instead of each hardcoding
/// its own Title/Header/Body/Border colors -- every consumer below still takes its own
/// ElementChromeOptions/ElementContentOptions/TextOptions color first and only falls back to
/// these, so an individual window can still override any of them. Plain mutable fields, not
/// readonly -- a future data-driven theme loader needs to be able to overwrite them at startup.
/// </summary>
public static class WindowPalette
{
    /// <summary>Window title bar text.</summary>
    public static Color TitleTextColor = Color.White;

    /// <summary>Universal window content-area background, fully opaque -- every Element/Window defaults to this (see Element.Build's ContentColor fallback).</summary>
    public static Color PanelBackgroundColor = new(45, 45, 45);

    /// <summary>Light content areas set against PanelBackgroundColor's dark chrome -- a folder's tiles use this, so a management-style panel's inner content reads consistently wherever it appears.</summary>
    public static Color PanelContentColor = Color.LightGray;

    /// <summary>Default content text color.</summary>
    public static Color BodyTextColor = Color.Black;

    /// <summary>Default flat border color. Outset/Inset's raised/pressed bevel look (see BorderRenderer) is a separate two-color light/dark shading effect, not a single overridable color, so it stays independent of this.</summary>
    public static Color BorderColor = Color.Black;

    /// <summary>Translucent hover-highlight overlay, drawn under content that's currently under the cursor (a column header, say) -- alpha kept low enough that whatever it's drawn over still reads through it.</summary>
    public static Color HighlightColor = Color.Gold * 0.5f;

    /// <summary>The selected row of a list on a light panel (PanelContentColor): Windows 11's light blue, so dark text -- and dimmed text -- reads on it.</summary>
    public static Color ListSelectionColor = new(204, 232, 255);

    /// <summary>Text of a row that is out of play (a disabled record) on a light panel: lighter than BodyTextColor, still readable on ListSelectionColor.</summary>
    public static Color DimmedRowTextColor = new(90, 90, 90);

    /// <summary>Universal window title-bar/header background -- fixed regardless of focus; a focused window is shown via FocusAccentColor on its border instead of a header-color swap.</summary>
    public static Color HeaderBackground = new(22, 22, 22);

    /// <summary>Border accent shown on the currently-focused window.</summary>
    public static Color FocusAccentColor = Color.Gold;

    /// <summary>Generic white accent glow -- grid-square hover, an icon slot's vignette.</summary>
    public static Color Hover = Color.White;

    /// <summary>Unified base fill for grid-square chrome shared by map tiles and item cells.</summary>
    public static Color GridSquareBase = new(90, 90, 90);

    /// <summary>Generic dark control background -- icon slots, GridControl's tiles and buttons, TabbedContent's tab tiles.</summary>
    public static Color ControlBackground = new(45, 45, 45);

    /// <summary>How far a disabled control's content background is darkened toward black, as Windows greys a disabled box or checkbox.</summary>
    public static float DisabledDarkening = 0.3f;

    /// <summary>background darkened by DisabledDarkening, its alpha kept: what a disabled text box or checkbox fills with.</summary>
    public static Color DisabledBackground(Color background)
    {
        var darkened = Color.Lerp(background, Color.Black, DisabledDarkening);
        darkened.A = background.A;
        return darkened;
    }

    /// <summary>Scrollbar track, and the corner square where two tracks meet.</summary>
    public static Color ScrollbarTrackColor = new(25, 25, 25);

    /// <summary>Scrollbar thumb.</summary>
    public static Color ScrollbarThumbColor = new(120, 120, 120);

    /// <summary>Scrollbar thumb under the cursor.</summary>
    public static Color ScrollbarThumbHoverColor = new(160, 160, 160);

    /// <summary>Scrollbar thumb being dragged.</summary>
    public static Color ScrollbarThumbPressedColor = new(200, 200, 200);

    /// <summary>Generic placeholder/ghost text color -- TextBox and GridControl's own search box both used an independently-declared LightGray for this.</summary>
    public static Color GhostText = Color.LightGray;

    /// <summary>Generic "darken on hover" overlay -- Button's own hover feedback; the darkening counterpart to Hover (white/brighten) above.</summary>
    public static Color HoverDark = Color.Black * 0.15f;

    /// <summary>Generic "draw attention to this" gold glow -- an unread notification badge/folder, an armed slot, a drag-drop target slot inviting a drop. Deliberately its own field, not FocusAccentColor (also Gold) -- that one specifically means "this window is focused," a different signal that shouldn't move just because this one does, even though both happen to be Gold today.</summary>
    public static Color AttentionGlow = Color.Gold;

    /// <summary>Over the heading a drop would land under, while a drag is held over it: see-through, so it still reads.</summary>
    public static Color DropTargetOverlayColor = Color.Gold * 0.35f;

    /// <summary>Over the rows a drop would join, under the heading DropTargetOverlayColor marks: weaker, so the heading stands out.</summary>
    public static Color DropTargetItemOverlayColor = Color.Gold * 0.12f;

    /// <summary>What an open context menu acts on (an item cell, a hotbar slot): distinct from the gold of selection and the white of hover.</summary>
    public static Color ContextMenuTargetGlow = Color.DeepSkyBlue;

    /// <summary>Around every tooltip, so one over a window of its own colours still stands apart from it.</summary>
    public static Color TooltipGlow = Color.White;

    /// <summary>Generic label text drawn on ControlBackground -- GridControl's count label, sort button, and toggle labels.</summary>
    public static Color ControlLabelTextColor = Color.White;

    /// <summary>Label text on a dark background that is dimmed but still read -- a field showing only its default.</summary>
    public static Color DimmedLabelTextColor = new(150, 150, 150);

    /// <summary>Placeholder text on a light control (PanelContentColor), where GhostText would vanish.</summary>
    public static Color GhostTextOnLightColor = new(105, 105, 105);

    /// <summary>The background of an editable control set on a dark panel -- a text box, number, dropdown or checkbox in an editor's rows: light, with BodyTextColor text.</summary>
    public static Color EditableControlBackground = Color.LightGray;

    /// <summary>The bar at the left of an editor row whose value differs from the version it is compared with -- never red or green, which read as a verdict.</summary>
    public static Color ChangedValueMarkerColor = new(86, 156, 214);

    /// <summary>How wide that bar is.</summary>
    public const int ChangedValueMarkerWidth = 3;

    /// <summary>The "*" in the top-right corner of an element that says it has a tooltip (Element.ShowsTooltipIndicator): read on light and dark panels alike.</summary>
    public static Color TooltipIndicatorColor = new(214, 140, 40);

    /// <summary>The body of a list, a dropdown field and a tabbed panel, unless its owner gives one.</summary>
    public static Color ListBackgroundColor = Color.White;

    /// <summary>The shade over every other row of a list.</summary>
    public static Color ListAlternateRowColor = Color.Black * 0.04f;

    /// <summary>A bar at the left of a list's selected row, so the selection shows by more than its fill; transparent for none.</summary>
    public static Color ListSelectionMarkerColor = Color.Transparent;

    /// <summary>How wide that bar is.</summary>
    public const int ListSelectionMarkerWidth = 3;

    /// <summary>The outline around a list's focused row -- the one keys move from -- while several rows are selected.</summary>
    public static Color ListFocusOutlineColor = Color.DimGray;

    /// <summary>The heading of a selected row of an editable list: a hue of its own, since HighlightColor is close to HeaderBackground in the Workshop.</summary>
    public static Color SelectedRowHeadingColor = Color.Gold * 0.5f;

    /// <summary>The handle of a selected row of an editable list, filled so each selected row shows by more than its heading.</summary>
    public static Color SelectedRowHandleColor = Color.Gold;

    /// <summary>The grip lines on SelectedRowHandleColor.</summary>
    public static Color SelectedRowHandleGripColor = Color.Black;

    /// <summary>Behind the selected part of a text box's text.</summary>
    public static Color TextSelectionColor = Color.CornflowerBlue * 0.4f;

    /// <summary>A label naming a problem: an editor row whose value fails.</summary>
    public static Color ProblemTextColor = Color.IndianRed;

    /// <summary>A label naming a warning: an editor row whose value is allowed but questionable.</summary>
    public static Color WarningTextColor = Color.Goldenrod;

    /// <summary>A checkbox's fill while on.</summary>
    public static Color ToggleOnColor = new(80, 68, 30);

    /// <summary>The mark in a checkbox that is on (or the bar in one that is mixed).</summary>
    public static Color CheckMarkColor = Color.White;

    /// <summary>A flat checkbox's fill -- the one a menu row shows.</summary>
    public static Color FlatCheckboxBackground = Color.White;

    /// <summary>The line down a split pane's splitter.</summary>
    public static Color SplitterLineColor = Color.Black;

    /// <summary>A disabled control's text and glyphs.</summary>
    public static Color DisabledContentColor = Color.Gray;

    /// <summary>The lit edges of a raised or pressed border (BorderStyle.Outset and Inset).</summary>
    public static Color BevelLightColor = Color.White;

    /// <summary>The shaded edges of a raised or pressed border (BorderStyle.Outset and Inset).</summary>
    public static Color BevelDarkColor = Color.Black;

    /// <summary>An outline around a hovered control, so hover shows by more than its shade; transparent for none.</summary>
    public static Color HoverBorderColor = Color.Transparent;

    /// <summary>Text in a hovered control, where HoverDark replaces the control's own fill rather than shading it; transparent keeps the control's own text colour.</summary>
    public static Color HoverTextColor = Color.Transparent;

    /// <summary>A tab's label in a tabbed panel.</summary>
    public static Color TabLabelColor = Color.White;
}
