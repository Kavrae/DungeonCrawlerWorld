namespace Engine.Text;

/// <summary>A part of a laid-out line drawn in one style.</summary>
/// <param name="Text">What is drawn, its line's ending included when it is the line's last segment. An icon (TextStyle.Icon) is one character, always a segment of its own.</param>
/// <param name="Style">Its style inside the layout's base style.</param>
/// <param name="X">Where it starts, from the line's left.</param>
public readonly record struct TextLayoutSegment(int LineIndex, string Text, TextStyle Style, float X, float Width);
