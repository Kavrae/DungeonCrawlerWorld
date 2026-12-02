namespace Engine.Text;

/// <summary>A mistake in markup.</summary>
/// <param name="Position">The index in the markup of the "[" that starts the tag at fault.</param>
/// <param name="Message">What is wrong and, where there is one, how to fix it.</param>
public readonly record struct TextMarkupProblem(int Position, string Message)
{
    /// <summary>The problem and where it is in markup, which it was found in: "character 12: ...", or "line 2, character 5: ..." when markup has several lines.</summary>
    public string DescribeIn(string markup)
    {
        var textBefore = markup.AsSpan(0, Position);
        var lineStart = textBefore.LastIndexOf('\n') + 1;
        var character = Position - lineStart + 1;
        return markup.Contains('\n')
            ? $"line {textBefore.Count('\n') + 1}, character {character}: {Message}"
            : $"character {character}: {Message}";
    }
}
