namespace Engine.Text;

/// <summary>How a TextLayout fits its text to its width.</summary>
public enum TextLayoutMode : byte
{
    /// <summary>One line, however wide it is.</summary>
    SingleLine,

    /// <summary>One line, its end replaced with "..." when it is too wide; left whole when there is no width at all.</summary>
    SingleLineEllipsis,

    /// <summary>As many lines as it takes, a long word split with a hyphen: for text that is only read.</summary>
    WrapHyphenated,

    /// <summary>As many lines as it takes, showing only characters the text holds: for text being edited.</summary>
    WrapExact,
}
