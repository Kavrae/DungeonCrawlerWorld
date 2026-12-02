namespace Engine.Text;

/// <summary>One line of a TextLayout.</summary>
/// <param name="Start">The index of its first character in the text.</param>
/// <param name="Length">How many of the text's characters it shows; Ending isn't one.</param>
/// <param name="Width">How wide it measures, Ending included.</param>
/// <param name="Overhang">How far its last character can lean past Width.</param>
public readonly record struct TextLayoutLine(int Start, int Length, float Width, TextLineEnding Ending, float Overhang = 0f)
{
    /// <summary>The index just past its last character.</summary>
    public int End => Start + Length;
}
