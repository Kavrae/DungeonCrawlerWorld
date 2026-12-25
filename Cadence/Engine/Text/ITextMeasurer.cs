namespace Engine.Text;

/// <summary>Measures how wide text is drawn, in pixels.</summary>
/// <remarks>
/// Keeps text layout free of any font library: UIEngine's FontStashTextMeasurer is the real one. Takes a span, so part of
/// a string -- a word, a line -- is measured without copying it out. The widths of two neighbouring parts must add up to
/// the width of both together, since layout places each part where the one before it ends.
/// </remarks>
/// <cleanupVersion>1</cleanupVersion>
public interface ITextMeasurer
{
    /// <param name="text">Never starts or ends between the two halves of a surrogate pair (an emoji).</param>
    float MeasureWidth(ReadOnlySpan<char> text, TextEmphasis emphasis = TextEmphasis.None);

    /// <summary>How far text can be drawn past the right of its measured width: the lean of slanted letters, or 0.</summary>
    /// <remarks>Never part of a width, so the text that follows keeps its place; what holds the text leaves room for it at a line's end.</remarks>
    float MeasureOverhang(TextEmphasis emphasis);

    /// <summary>How wide an icon among the text is (TextStyle.Icon): the same whether its sprite or its character is drawn.</summary>
    float IconWidth { get; }
}
