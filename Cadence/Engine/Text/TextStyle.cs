namespace Engine.Text;

/// <summary>How a piece of text differs from the style of whatever shows it.</summary>
/// <remarks>The default value is Plain: no difference at all.</remarks>
public readonly record struct TextStyle(TextEmphasis Emphasis, TextColorReference Color = default)
{
    public static TextStyle Plain => default;

    public bool IsPlain => Emphasis == TextEmphasis.None && Color.IsNone;

    /// <summary>This style inside surroundingStyle: the emphasis of both, and this style's colour or, when it has none, surroundingStyle's.</summary>
    public TextStyle Within(TextStyle surroundingStyle) =>
        new(Emphasis | surroundingStyle.Emphasis, Color.IsNone ? surroundingStyle.Color : Color);
}
