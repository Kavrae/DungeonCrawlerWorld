namespace Engine.Text;

/// <summary>How a piece of text differs from the style of whatever shows it.</summary>
/// <remarks>The default value is Plain: no difference at all.</remarks>
/// <param name="Icon">The sprite each character in this style is drawn as, or null for text. The character itself is what is drawn when there is no such sprite. See FormattedTextBuilder.AppendIcon.</param>
public readonly record struct TextStyle(TextEmphasis Emphasis, TextColorReference Color = default, Guid? Icon = null)
{
    public static TextStyle Plain => default;

    public bool IsPlain => Emphasis == TextEmphasis.None && Color.IsNone && Icon is null;

    /// <summary>This style inside surroundingStyle: the emphasis of both, and this style's colour or, when it has none, surroundingStyle's. Only this style's own icon counts.</summary>
    public TextStyle Within(TextStyle surroundingStyle) =>
        new(Emphasis | surroundingStyle.Emphasis, Color.IsNone ? surroundingStyle.Color : Color, Icon);
}
