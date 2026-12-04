using Engine.Text;
using Microsoft.Xna.Framework;

namespace UIEngine.UI;

/// <summary>
/// Text-bearing content, independently combinable with any WindowOptions -- replaces
/// TextWindowOptions (a WindowOptions subclass). Any window can carry a Text block without
/// needing its own options subclass, which is what let SelectionWindowContent
/// host TextWindow children without adding new options types for each.
/// </summary>
public sealed class TextOptions
{
    /// <summary>Text to display; a string is shown as written.</summary>
    public FormattedText? Text { get; init; }

    public Color? TextColor { get; init; }

    /// <summary>TextBox only -- whether Shift+Enter inserts a newline (true) or is treated the same as a plain Enter (false, the default). See TextBox.OnHotkeysAction.</summary>
    public bool? Multiline { get; init; }

    /// <summary>TextWindow only -- see TextWindow.Bold.</summary>
    public bool? Bold { get; init; }

    /// <summary>TextWindow only -- see TextWindow.SingleLine.</summary>
    public bool? SingleLine { get; init; }
}