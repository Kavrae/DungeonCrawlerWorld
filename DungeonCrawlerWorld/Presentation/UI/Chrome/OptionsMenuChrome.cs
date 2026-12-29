using Microsoft.Xna.Framework;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI.Chrome;

/// <summary>The options menu's sizes and colours -- see HudChrome's own doc comment for why these are plain mutable fields rather than readonly.</summary>
public static class OptionsMenuChrome
{
    public static Vector2 RowSize = new(240, 32);
    public static float RowGap = 4f;

    /// <summary>The inset of a row's icon and key from its ends.</summary>
    public static float RowPadding = 8f;

    public static float IconSide = 24f;
    public static float IconGap = 8f;

    /// <summary>The least space between an entry's name and its key.</summary>
    public static float KeyGap = 12f;

    public static int FontSize = 14;

    /// <summary>A heading's or dividing line's height.</summary>
    public static float DividerHeight = 20f;

    /// <summary>The space inside the menu's edges.</summary>
    public static float Padding = 8f;

    /// <summary>The space between the menu and the window beside it.</summary>
    public static float WindowGap = 12f;

    /// <summary>The least space between the edge of the screen and the menu or the window beside it.</summary>
    public static float ScreenMargin = 8f;

    public static Color RowColor = WindowPalette.PanelContentColor;

    /// <summary>The entry whose window is open beside the menu.</summary>
    public static Color OpenRowColor = WindowPalette.ListSelectionColor;
}
