using Engine.Text;

namespace UIEngine.UI;

/// <summary>
/// One row in a Dropdown -- Label left-aligned, HotkeyText (if any) right-aligned, e.g.
/// ("Copy", "Ctrl+C", ...). Named Option, not Item: a context menu entry is a menu command, and
/// "item" means a game's items in a host. IsHeader marks a non-interactive
/// section-label row instead (see Header, and Dropdown.Show's own per-row-kind branch) --
/// build one with plain positional construction for an ordinary clickable option, or via Header
/// for a section label.
/// </summary>
public sealed record DropdownOption(FormattedText Label, string? HotkeyText, bool Enabled, Action OnSelect, bool IsHeader = false)
{
    /// <summary>
    /// A non-interactive section-label row -- e.g. a subject's name ahead of its own
    /// options. Doubles as the visual separator
    /// between one contributor's group and the next in a stacked menu, so no separate blank-
    /// divider row concept is needed.
    /// </summary>
    public static DropdownOption Header(FormattedText text) => new(text, null, Enabled: false, OnSelect: static () => { }, IsHeader: true);

    /// <summary>A checkbox row, checked or not -- one of a list where several can be chosen (MultiChoiceField); null for an ordinary option. Choosing one turns it and keeps the list open.</summary>
    public bool? IsChecked { get; init; }

    /// <summary>A glyph before the label; null for none. When any row of a list has one, every row keeps its place, so the labels line up.</summary>
    public GlyphIcon? Icon { get; init; }

    /// <summary>What the row says when hovered; null for nothing.</summary>
    public FormattedText? TooltipText { get; init; }

    /// <summary>The options choosing this one opens beside the menu, in place of running OnSelect -- a submenu. Null for an ordinary option.</summary>
    public IReadOnlyList<DropdownOption>? Submenu { get; init; }

    /// <summary>An option that opens submenu beside its menu, marked as leading somewhere (see Dropdown.SubmenuMarker). Disabled when submenu has nothing to choose.</summary>
    public static DropdownOption Opening(FormattedText label, IReadOnlyList<DropdownOption> submenu) =>
        new(label, Dropdown.SubmenuMarker, Enabled: submenu.Count > 0, OnSelect: static () => { }) { Submenu = submenu };
}
