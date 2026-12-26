using Microsoft.Xna.Framework;

namespace Workshop.Palettes;

/// <summary>
/// The Workshop's master colours: every colour it draws with is one of these, named by a palette for what it is used for.
/// A dark scheme in 60-30-10 proportion -- a neutral charcoal base, a muted navy support, a violet accent.
/// </summary>
/// <remarks>
/// Checked against WCAG 2.2 AA: text at least 4.5:1 on every background it is drawn on, and the edges and marks of
/// controls and their states (field borders, focus, the selected row's bar, the open tab) at least 3:1. A palette
/// references these; a colour defined anywhere else is a second copy that can drift.
/// </remarks>
public static class WorkshopColors
{
    /// <summary>Behind everything: what no tab, panel or window covers; a lighter grey than the windows, so they stand out from it.</summary>
    public static readonly Color Backdrop = new(0x3A, 0x3B, 0x42);

    /// <summary>The darkest ground: graphs, sheet views, scrollbar tracks and the dark edge of a bevel.</summary>
    public static readonly Color Canvas = new(0x1B, 0x1C, 0x20);

    /// <summary>Lists, the inspector, details: the panels content is shown on.</summary>
    public static readonly Color Surface = new(0x24, 0x25, 0x2A);

    /// <summary>Tabs, buttons and fields: the controls on a surface.</summary>
    public static readonly Color Control = new(0x2F, 0x30, 0x36);

    /// <summary>The outline of a window or panel: decorative, so quieter than a control's edge.</summary>
    public static readonly Color Border = new(0x3E, 0x3F, 0x47);

    /// <summary>The edge of a field, button or checkbox: 3:1 against Surface and Control.</summary>
    public static readonly Color ControlBorder = new(0x78, 0x7A, 0x86);

    /// <summary>Body text.</summary>
    public static readonly Color Text = new(0xF2, 0xF0, 0xF5);

    /// <summary>Text that is dimmed but still read: a disabled record, a field holding its default, a placeholder.</summary>
    public static readonly Color DimmedText = new(0xB0, 0xAD, 0xB9);

    /// <summary>A disabled control's text and glyphs: quieter than DimmedText, as WCAG asks nothing of a control that can't be used.</summary>
    public static readonly Color DisabledText = new(0x85, 0x82, 0x8E);

    /// <summary>The tab strip and window title bars.</summary>
    public static readonly Color Header = new(0x1E, 0x2E, 0x44);

    /// <summary>Headings inside a panel: a section of the inspector, a group of the Debug tab.</summary>
    public static readonly Color HeaderRaised = new(0x2A, 0x3E, 0x5A);

    /// <summary>Text on Header and HeaderRaised.</summary>
    public static readonly Color HeaderText = new(0xE6, 0xEE, 0xF8);

    /// <summary>Quieter text on Header: the status line.</summary>
    public static readonly Color HeaderSecondaryText = new(0xA9, 0xBC, 0xD6);

    /// <summary>The selected row of a list, always with an Accent bar at its left -- the selection's 3:1 mark.</summary>
    public static readonly Color Selection = new(0x24, 0x3B, 0x5C);

    /// <summary>The bold accent, kept for focal points: the open tab, focus, the selected row's bar, a changed value, the main command.</summary>
    public static readonly Color Accent = new(0xA3, 0x74, 0xE8);

    /// <summary>Text on Accent.</summary>
    public static readonly Color OnAccent = new(0x17, 0x13, 0x1F);

    /// <summary>Behind what is hovered or wants attention, and the heading of a selected row of an editable list.</summary>
    public static readonly Color AccentTint = new(0x3A, 0x2D, 0x52);

    /// <summary>Text on AccentTint.</summary>
    public static readonly Color AccentTintText = new(0xE3, 0xD6, 0xF8);

    /// <summary>An error: its text, its symbol, a regression.</summary>
    public static readonly Color Error = new(0xEE, 0x80, 0x70);

    /// <summary>Behind an error's own message box.</summary>
    public static readonly Color ErrorBackground = new(0x4A, 0x25, 0x22);

    /// <summary>A warning: its text and symbol.</summary>
    public static readonly Color Warning = new(0xE2, 0xB4, 0x5A);

    /// <summary>A message that is neither an error nor a warning.</summary>
    public static readonly Color Information = new(0x7F, 0xA8, 0xE0);

    /// <summary>Something good or new: an improvement, an unsaved change kept, a healthy series.</summary>
    public static readonly Color Success = new(0x6F, 0xC2, 0x8B);

    /// <summary>Opaque black, for the dimming and outlines that sit over a map or sprite rather than on the UI.</summary>
    public static readonly Color Black = Color.Black;

    /// <summary>Opaque white, for a sprite drawn untinted and for marks over a map or sprite rather than on the UI.</summary>
    public static readonly Color White = Color.White;
}
