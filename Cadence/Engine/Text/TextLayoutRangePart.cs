namespace Engine.Text;

/// <summary>Where one line of a TextLayout shows part of a range of characters.</summary>
/// <param name="StartX">From the line's left.</param>
public readonly record struct TextLayoutRangePart(int LineIndex, float StartX, float EndX);
