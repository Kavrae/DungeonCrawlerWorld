using Builders.Palettes;
using Engine.Text;
using Microsoft.Xna.Framework;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Builders.Browsing;

/// <summary>A symbol on a browser row after the record's name: a glyph (or a sprite, when it names one), its colour, and what it means, shown as its own tooltip under TooltipTitle when it has one.</summary>
public readonly record struct RecordRowMarker(string Glyph, Guid? SpriteId, Color Color, FormattedText Tooltip, FormattedText? TooltipTitle = null);

/// <summary>A browser row: the record's icon, its name, a few words of detail when it has any, and its marker symbols packed against the row's right end.</summary>
/// <remarks>
/// The row is one line laid out by its own tiling: the icon, the name taking what the rest leaves, the detail, then the symbols. A
/// name too long for that is cut short with "...", never a symbol, and carries the full name as its tooltip only while it
/// is cut. Each symbol is an element of its own carrying its tooltip. A dimmed row greys its name and blends its symbols
/// toward the same grey, so they still tell apart. A click on any child reaches the row.
/// </remarks>
public static class RecordRow
{
    public const float Height = 24f;

    private const float IconSize = 20f;

    /// <summary>Room at either end of the row, the selection bar inside it at the left.</summary>
    private const float SideInset = 4f;

    /// <summary>Between the icon and the name.</summary>
    private const float NameGap = 7f;

    private const float MarkerSize = 18f;
    private const float MarkerGap = 2f;

    /// <summary>How far a dimmed row's symbol colours move toward the dimmed text colour.</summary>
    private const float DimmedMarkerBlend = 0.6f;

    /// <summary>A row width wide, holding appearance, shown selected or not; added to parent by the caller; its icon and name start indent further in (a folder's records).</summary>
    public static Window Create(ElementPoolService elementPool, Element parent, float width, RecordRowAppearance appearance, bool isSelected, float indent = 0f)
    {
        var rowSize = new Vector2(width, Height);
        var row = elementPool.CreateElement<Window>(parent, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Horizontal, ChildCrossAlignment = ChildCrossAlignment.Center },
            Layout = new ElementLayoutOptions { Size = rowSize, MinimumSize = rowSize, MaximumSize = rowSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = BuildersPalette.Row },
        });
        row.ContentPadding = Vector2.Zero;
        AddSelectionBar(elementPool, row, indent);

        AddIcon(elementPool, row, appearance.SpriteId, appearance.Glyph, appearance.GlyphColor, IconSize, NameGap, tooltip: null, tooltipTitle: null);

        var name = elementPool.CreateElement<Label>(row, new ElementOptions
        {
            Layout = new ElementLayoutOptions { FillsRemaining = true, SpacingAfter = appearance.Detail is not null ? NameGap : appearance.Markers.Count == 0 ? SideInset : MarkerGap },
            Text = new TextOptions { Text = appearance.Name, TextColor = appearance.IsDimmed ? WindowPalette.DimmedRowTextColor : WindowPalette.BodyTextColor },
        });
        name.ShowsFullTextWhenCut = true;
        row.AddChild(name);

        if (appearance.Detail is { } detailText)
        {
            var detail = elementPool.CreateElement<Label>(row, new ElementOptions
            {
                Layout = new ElementLayoutOptions { DisplayMode = ElementDisplayMode.WrapContent, SpacingAfter = appearance.Markers.Count == 0 ? SideInset : MarkerGap },
                Text = new TextOptions { Text = detailText, TextColor = appearance.IsDimmed ? WindowPalette.DimmedRowTextColor : WindowPalette.DimmedLabelTextColor },
            });
            row.AddChild(detail);
        }

        for (var index = 0; index < appearance.Markers.Count; index++)
        {
            var marker = appearance.Markers[index];
            var color = appearance.IsDimmed ? Color.Lerp(marker.Color, WindowPalette.DimmedRowTextColor, DimmedMarkerBlend) : marker.Color;
            var isLast = index == appearance.Markers.Count - 1;
            AddIcon(elementPool, row, marker.SpriteId, marker.Glyph, color, MarkerSize, isLast ? SideInset : MarkerGap, marker.Tooltip, marker.TooltipTitle);
        }

        SetSelected(row, isSelected, isFocused: isSelected);
        return row;
    }

    /// <summary>Shows row selected (its fill) or not, and focused (the bar at its left: the record shown, keys moving from it) or not.</summary>
    public static void SetSelected(Window row, bool isSelected, bool isFocused)
    {
        row.SetContentColor(isSelected ? BuildersPalette.SelectedRow : BuildersPalette.Row);
        row.ChildElements[0].SetContentColor(isFocused ? BuildersPalette.SelectedRowMarker : isSelected ? BuildersPalette.SelectedRow : BuildersPalette.Row);
    }

    /// <summary>The bar at the row's left that marks it selected, at its edge whatever the indent.</summary>
    private static void AddSelectionBar(ElementPoolService elementPool, Window row, float indent)
    {
        var barSize = new Vector2(WindowPalette.ListSelectionMarkerWidth, Height);
        var bar = elementPool.CreateElement<Window>(row, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = barSize, MinimumSize = barSize, MaximumSize = barSize, DisplayMode = ElementDisplayMode.Fixed, SpacingAfter = SideInset - WindowPalette.ListSelectionMarkerWidth + indent },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = BuildersPalette.Row },
        });
        row.AddChild(bar);
    }

    private static void AddIcon(ElementPoolService elementPool, Window row, Guid? spriteId, string glyph, Color color, float size, float spacingAfter, FormattedText? tooltip, FormattedText? tooltipTitle)
    {
        var iconSize = new Vector2(size, size);
        var icon = elementPool.CreateElement<IconElement>(row, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = iconSize, DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true, SpacingAfter = spacingAfter },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
        });
        icon.Configure(spriteId, glyph, color, iconSize);
        icon.TooltipText = tooltip;
        icon.TooltipTitle = tooltipTitle;
        row.AddChild(icon);
    }
}
