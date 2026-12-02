namespace Engine.Text;

/// <summary>The kinds of emphasis text can have; any of them combine.</summary>
[Flags]
public enum TextEmphasis : byte
{
    None = 0,
    Bold = 1,
    Italic = 2,
    Underline = 4,
    Strikethrough = 8,
}
