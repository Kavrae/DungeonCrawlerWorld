namespace Engine.Text;

/// <summary>A run of characters in a FormattedText that share one style.</summary>
/// <param name="Start">The index of the first character in FormattedText.Text.</param>
public readonly record struct TextStyleRange(int Start, int Length, TextStyle Style)
{
    /// <summary>The index just past the last character.</summary>
    public int End => Start + Length;
}
