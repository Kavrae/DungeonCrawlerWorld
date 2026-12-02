namespace Engine.Text;

/// <summary>Reads markup into a FormattedText, with values inserted between pieces of it.</summary>
/// <remarks>
/// The tags open at the end of one piece of markup are still open for the values and markup after it, but a tag itself
/// is read within one piece. FormattedText.Parse and TryParse document the tags and the mistakes. Problem positions are
/// within the piece being read, so they mean something only when there is one piece; pass null problems otherwise.
/// </remarks>
/// <param name="knownColorNames">The only colour names that aren't mistakes; null accepts any.</param>
internal sealed class TextMarkupParser(List<TextMarkupProblem>? problems, IReadOnlySet<string>? knownColorNames = null)
{
    private const string ColorTagName = "color";

    private readonly FormattedTextBuilder _builder = new();
    private readonly Stack<OpenTag> _openTags = new();

    /// <param name="Style">The style of text directly inside the tag, the tags around it included.</param>
    private readonly record struct OpenTag(string Name, int Position, TextStyle Style);

    private TextStyle CurrentStyle => _openTags.TryPeek(out var innermostTag) ? innermostTag.Style : TextStyle.Plain;

    /// <summary>Reads markup on its own, adding its mistakes to problems, in order, when there is a list.</summary>
    public static FormattedText Parse(string markup, List<TextMarkupProblem>? problems, IReadOnlySet<string>? knownColorNames = null)
    {
        if (!markup.Contains('['))
        {
            return markup;
        }

        var parser = new TextMarkupParser(problems, knownColorNames);
        parser.ReadMarkup(markup);
        return parser.Finish();
    }

    public void ReadMarkup(ReadOnlySpan<char> markup)
    {
        var position = 0;
        while (position < markup.Length)
        {
            var textLength = markup[position..].IndexOf('[');
            if (textLength < 0)
            {
                _builder.AppendCharacters(markup[position..], CurrentStyle);
                return;
            }

            _builder.AppendCharacters(markup.Slice(position, textLength), CurrentStyle);
            position += textLength;
            position += ReadFromBracket(markup[position..], position);
        }
    }

    /// <summary>Adds value as it is, its own styles inside those of the open tags.</summary>
    public void InsertValue(FormattedText value) => _builder.Append(value, CurrentStyle);

    /// <summary>The text read so far, once every tag left open has been reported.</summary>
    public FormattedText Finish()
    {
        if (problems is not null)
        {
            foreach (var openTag in _openTags)
            {
                problems.Add(new TextMarkupProblem(openTag.Position, $"[{openTag.Name}] is never closed: add [/{openTag.Name}]."));
            }

            problems.Sort(static (left, right) => left.Position.CompareTo(right.Position));
        }

        return _builder.Build();
    }

    /// <summary>Reads what starts at markup's first character, a "[".</summary>
    /// <returns>How many characters were read.</returns>
    private int ReadFromBracket(ReadOnlySpan<char> markup, int position)
    {
        if (markup.Length > 1 && markup[1] == '[')
        {
            _builder.AppendCharacters("[", CurrentStyle);
            return 2;
        }

        var contentLength = markup[1..].IndexOfAny('[', ']');
        if (contentLength < 0 || markup[contentLength + 1] == '[')
        {
            problems?.Add(new TextMarkupProblem(position, "This tag has no \"]\". To show a \"[\", write \"[[\"."));
            _builder.AppendCharacters("[", CurrentStyle);
            return 1;
        }

        var tag = markup[..(contentLength + 2)];
        var tagContent = tag[1..^1];
        var wasRead = tagContent.StartsWith('/')
            ? TryCloseTag(tag, tagContent[1..], position)
            : TryOpenTag(tag, tagContent, position);
        if (!wasRead)
        {
            _builder.AppendCharacters(tag, CurrentStyle);
        }

        return tag.Length;
    }

    private bool TryOpenTag(ReadOnlySpan<char> tag, ReadOnlySpan<char> tagContent, int position)
    {
        if (TryGetEmphasis(tagContent, out var emphasisTagName, out var emphasis))
        {
            PushTag(emphasisTagName, new TextStyle(emphasis), position);
            return true;
        }

        if (tagContent.SequenceEqual(ColorTagName) || tagContent.StartsWith($"{ColorTagName}="))
        {
            var colorText = tagContent.Length > ColorTagName.Length ? tagContent[(ColorTagName.Length + 1)..] : [];
            if (TextColorReference.TryParse(colorText, out var color))
            {
                if (color.Name is { } name && knownColorNames?.Contains(name) == false)
                {
                    problems?.Add(new TextMarkupProblem(position, $"No colour is named \"{name}\": use #RRGGBB, #RRGGBBAA or one of {string.Join(", ", knownColorNames.Order(StringComparer.Ordinal))}."));
                }

                PushTag(ColorTagName, new TextStyle(TextEmphasis.None, color), position);
                return true;
            }

            problems?.Add(new TextMarkupProblem(position, $"\"{colorText}\" is not a colour: use a name (letters and digits, starting with a letter), #RRGGBB or #RRGGBBAA."));
            return false;
        }

        AddUnknownTagProblem(tag, position);
        return false;
    }

    private bool TryCloseTag(ReadOnlySpan<char> tag, ReadOnlySpan<char> closedTagName, int position)
    {
        if (!closedTagName.SequenceEqual(ColorTagName) && !TryGetEmphasis(closedTagName, out _, out _))
        {
            AddUnknownTagProblem(tag, position);
            return false;
        }

        if (!_openTags.TryPeek(out var innermostTag))
        {
            problems?.Add(new TextMarkupProblem(position, $"{tag} closes nothing: no tag is open here."));
            return false;
        }

        if (!closedTagName.SequenceEqual(innermostTag.Name))
        {
            problems?.Add(new TextMarkupProblem(position, $"{tag} can't be used here: [{innermostTag.Name}] is still open, and the last tag opened is closed first."));
            return false;
        }

        _openTags.Pop();
        return true;
    }

    private void PushTag(string tagName, TextStyle tagStyle, int position) =>
        _openTags.Push(new OpenTag(tagName, position, tagStyle.Within(CurrentStyle)));

    private void AddUnknownTagProblem(ReadOnlySpan<char> tag, int position) =>
        problems?.Add(new TextMarkupProblem(position, $"{tag} is not a tag. The tags are [b], [i], [u], [s] and [color=...], in lower case. To show a \"[\", write \"[[\"."));

    private static bool TryGetEmphasis(ReadOnlySpan<char> tagName, out string emphasisTagName, out TextEmphasis emphasis)
    {
        (emphasisTagName, emphasis) = tagName switch
        {
            "b" => ("b", TextEmphasis.Bold),
            "i" => ("i", TextEmphasis.Italic),
            "u" => ("u", TextEmphasis.Underline),
            "s" => ("s", TextEmphasis.Strikethrough),
            _ => (string.Empty, TextEmphasis.None),
        };

        return emphasis != TextEmphasis.None;
    }
}
