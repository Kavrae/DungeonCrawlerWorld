using Microsoft.Xna.Framework;

namespace Presentation.UI.Chrome;

/// <summary>The Settings window's sizes -- see HudChrome's own doc comment for why these are plain mutable fields rather than readonly.</summary>
public static class SettingsChrome
{
    /// <summary>A tab taller than this leaves scrolls.</summary>
    public static Vector2 WindowSize = new(560, 384);

    /// <summary>The space around a tab's rows.</summary>
    public static float Padding = 12f;

    /// <summary>How far from a row's left edge its control starts, after the setting's name.</summary>
    public static float ControlLeft = 200f;

    public static float LineHeight = 24f;

    /// <summary>The space between two settings, unless both are one line.</summary>
    public static float RowGap = 16f;

    public static float HeadingHeight = 20f;

    /// <summary>How far right of a heading the settings under it start.</summary>
    public static float HeadingIndent = 16f;

    /// <summary>The space between two settings of one line each: a checkbox, a slider, a number.</summary>
    public static float OneLineRowGap = 4f;

    /// <summary>The space between the parts of one setting's row.</summary>
    public static float PartGap = 6f;

    /// <summary>How tall the note under a setting is: three lines of NoteFontSize.</summary>
    public static float NoteHeight = 54f;

    public static float NumberWidth = 70f;

    /// <summary>The largest body of the question Move Existing asks.</summary>
    public static Vector2 MoveQuestionSize = new(520, 260);

    /// <summary>A key's field; while it waits for a key it takes the whole row.</summary>
    public static float KeybindWidth = 150f;

    /// <summary>The Clear and Reset buttons after a key's field.</summary>
    public static float KeybindButtonWidth = 54f;

    /// <summary>The largest body of a question the Keybinds tab asks.</summary>
    public static Vector2 KeybindQuestionSize = new(420, 60);

    public static Vector2 ResetButtonSize = new(150, 28);

    /// <summary>The space between the Reset button and the text at its right.</summary>
    public static float ResetTextGap = 12f;

    public static int FontSize = 14;
    public static int NoteFontSize = 12;
}
