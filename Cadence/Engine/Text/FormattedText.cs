namespace Engine.Text;

/// <summary>Text whose characters can each have their own style.</summary>
/// <remarks>
/// <para>
/// Immutable: the plain text, which never holds tags, and the ranges of it that have a style. A string converts to one
/// with no ranges, allocating nothing, and is never read as markup: only Parse, TryParse and the literal parts of a
/// Format string are. The default value is the empty text.
/// </para>
/// <para>
/// A string? converts only to a FormattedText?, where null stays null: no text, not an empty one. Where a FormattedText
/// and null meet in one expression, its type has to be FormattedText? ("condition ? text : default(FormattedText?)"):
/// written with "null", it would be the empty text, which the compiler reports as a nullable warning.
/// </para>
/// <para>
/// The ranges are in order, never overlap, are never empty or plain, and two that touch have different styles. So the
/// same text in the same styles is always the same value, however it was made, and equality compares both.
/// </para>
/// </remarks>
public readonly struct FormattedText : IEquatable<FormattedText>
{
    private readonly string? _text;
    private readonly TextStyleRange[]? _styleRanges;

    /// <param name="styleRanges">As the type's remarks describe, or null for none; kept, not copied.</param>
    internal FormattedText(string text, TextStyleRange[]? styleRanges)
    {
        _text = text;
        _styleRanges = styleRanges;
    }

    public static FormattedText Empty => default;

    /// <summary>The characters alone, with no formatting.</summary>
    public string Text => _text ?? string.Empty;

    public int Length => Text.Length;

    public bool IsEmpty => Length == 0;

    /// <summary>Whether any character has a style of its own.</summary>
    public bool HasFormatting => _styleRanges is not null;

    /// <summary>The ranges that have a style, in order; the characters between them are plain.</summary>
    public ReadOnlySpan<TextStyleRange> StyleRanges => _styleRanges;

    public static implicit operator FormattedText(string text) => new(text, null);

    /// <summary>No text for null, else the text with no ranges.</summary>
    public static implicit operator FormattedText?(string? text) => text is null ? default(FormattedText?) : new FormattedText(text, null);

    /// <summary>Reads markup, showing any mistake in it as written.</summary>
    /// <remarks>
    /// The tags are [b], [i], [u], [s] and [color=...] (a name, "#RRGGBB" or "#RRGGBBAA"), in lower case, each closed by
    /// its own name ([/b]). Different tags combine; an inner colour replaces an outer one until it is closed. "[[" is one
    /// "[", and a "]" outside a tag is itself. Never give this text from a player or the game's data: put it into a
    /// Format string instead, or through EscapeMarkup when what is being made is markup. See TryParse for what counts as
    /// a mistake.
    /// </remarks>
    public static FormattedText Parse(string markup) => TextMarkupParser.Parse(markup, null);

    /// <summary>Reads markup as Parse does, and lists the mistakes in it, in order.</summary>
    /// <remarks>
    /// text is always usable. An unknown or unfinished tag, a bad colour, and a closing tag that doesn't match the last
    /// tag still open are mistakes, shown as written. A tag never closed is one too: its formatting runs to the end. So
    /// is a colour name missing from knownColorNames, but its tag is still read.
    /// </remarks>
    /// <param name="knownColorNames">The colour names that can be used; null for any.</param>
    /// <returns>Whether markup has no mistakes.</returns>
    public static bool TryParse(string markup, out FormattedText text, out IReadOnlyList<TextMarkupProblem> problems, IReadOnlySet<string>? knownColorNames = null)
    {
        if (!markup.Contains('['))
        {
            text = markup;
            problems = [];
            return true;
        }

        var foundProblems = new List<TextMarkupProblem>();
        text = TextMarkupParser.Parse(markup, foundProblems, knownColorNames);
        problems = foundProblems;
        return foundProblems.Count == 0;
    }

    /// <summary>The markup that shows text exactly as it is: for putting a name into markup that is kept as a string.</summary>
    /// <remarks>Text that is shown rather than kept as markup is put together with Format, which needs no escaping.</remarks>
    public static string EscapeMarkup(string text) => text.Replace("[", "[[");

    /// <summary>Reads the literal parts of an interpolated string as markup, and inserts its values exactly as they are.</summary>
    /// <remarks>
    /// A value's text is never read as tags, so a player's name is safe here; a FormattedText value keeps its own
    /// formatting inside the formatting around it. A tag must be whole within one literal part: in "[color={name}]" it
    /// isn't, so it is shown as written. Mistakes are handled as Parse handles them.
    /// </remarks>
    public static FormattedText Format(FormattedTextInterpolatedStringHandler markup) => markup.Build();

    /// <summary>The texts one after another, each with its own styles, and separator between them.</summary>
    public static FormattedText Join(string separator, IEnumerable<FormattedText> texts)
    {
        var joined = new FormattedTextBuilder();
        var isFirst = true;
        foreach (var text in texts)
        {
            if (!isFirst)
            {
                joined.Append(separator);
            }

            joined.Append(text);
            isFirst = false;
        }

        return joined.Build();
    }

    /// <summary>The style of the character at index.</summary>
    /// <exception cref="ArgumentOutOfRangeException">No character is at index.</exception>
    public TextStyle StyleAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Length);

        StyleEndAt(index, out var style);
        return style;
    }

    /// <summary>The style at index, and where the run of characters in it ends.</summary>
    internal int StyleEndAt(int index, out TextStyle style)
    {
        foreach (var styleRange in StyleRanges)
        {
            if (index < styleRange.Start)
            {
                style = TextStyle.Plain;
                return styleRange.Start;
            }

            if (index < styleRange.End)
            {
                style = styleRange.Style;
                return styleRange.End;
            }
        }

        style = TextStyle.Plain;
        return Length;
    }

    /// <summary>Part of this text, with the styles its characters have here.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The part isn't wholly within the text.</exception>
    public FormattedText Slice(int start, int length)
    {
        ThrowIfOutside(start, length);

        if (length == Length)
        {
            return this;
        }

        if (!HasFormatting)
        {
            return Text.Substring(start, length);
        }

        return new FormattedTextBuilder().AppendPart(this, start, length, TextStyle.Plain).Build();
    }

    /// <summary>This text with the given part removed and insertedText, which is never read as markup, put in its place.</summary>
    /// <remarks>insertedText takes the style of the character before it, or none at the start of the text: what typing there does. After an icon it takes the icon's emphasis and colour, and is text. Characters that stay keep their styles.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The part isn't wholly within the text.</exception>
    public FormattedText ReplaceText(int start, int length, string insertedText)
    {
        ThrowIfOutside(start, length);

        var end = start + length;
        if (!HasFormatting)
        {
            return string.Concat(Text.AsSpan(0, start), insertedText, Text.AsSpan(end));
        }

        var insertedStyle = start == 0 ? TextStyle.Plain : StyleAt(start - 1) with { Icon = null };
        return new FormattedTextBuilder()
            .AppendPart(this, 0, start, TextStyle.Plain)
            .Append(insertedText, insertedStyle)
            .AppendPart(this, end, Length - end, TextStyle.Plain)
            .Build();
    }

    public bool Equals(FormattedText other) =>
        string.Equals(Text, other.Text, StringComparison.Ordinal) &&
        (ReferenceEquals(_styleRanges, other._styleRanges) || StyleRanges.SequenceEqual(other.StyleRanges));

    public override bool Equals(object? obj) => obj is FormattedText other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Text, StringComparer.Ordinal);
        foreach (var styleRange in StyleRanges)
        {
            hash.Add(styleRange);
        }

        return hash.ToHashCode();
    }

    /// <summary>The characters alone, as Text.</summary>
    public override string ToString() => Text;

    public static bool operator ==(FormattedText left, FormattedText right) => left.Equals(right);

    public static bool operator !=(FormattedText left, FormattedText right) => !left.Equals(right);

    private void ThrowIfOutside(int start, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, Length);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, Length - start);
    }
}
