using Engine.Content;
using Engine.Text;

namespace Workshop.Editing;

/// <summary>How a content field's display name reads in an editor: the label, and a trailing hint in parentheses, which goes to the tooltip.</summary>
public static class ContentFieldLabels
{
    /// <summary>The field's label, without its hint -- what an edit, a path or a message names it by.</summary>
    public static string LabelOf(ContentField field) => Split(field.DisplayName).Label;

    /// <summary>"Action lock in frames (none: the entity's own)" as ("Action lock in frames", "none: the entity's own"); a name with no trailing hint as itself, with none.</summary>
    public static (string Label, string? Hint) Split(string displayName)
    {
        if (!displayName.EndsWith(')'))
        {
            return (displayName, null);
        }

        var open = displayName.LastIndexOf(" (", StringComparison.Ordinal);
        if (open <= 0)
        {
            return (displayName, null);
        }

        var hint = displayName[(open + 2)..^1].Trim();
        return hint.Length == 0 ? (displayName, null) : (displayName[..open].TrimEnd(), char.ToUpperInvariant(hint[0]) + hint[1..]);
    }

    /// <summary>
    /// A hint as a tooltip shows it: what it says, then what "none" means on a line of its own after an empty line, "None:" in
    /// bold -- "Pivot X (the pixel column ... None: the cell's centre)". A hint with no "none:" sentence is itself.
    /// </summary>
    public static FormattedText? HintText(string? hint)
    {
        if (hint is null)
        {
            return null;
        }

        var none = NoneSentenceStart(hint);
        if (none < 0)
        {
            return hint;
        }

        var meaning = hint[(none + NoneMarker.Length)..].Trim();
        var before = hint[..none].TrimEnd();
        return before.Length == 0
            ? FormattedText.Format($"[b]None:[/b] {meaning}")
            : FormattedText.Format($"{before}\n\n[b]None:[/b] {meaning}");
    }

    private const string NoneMarker = "none:";

    /// <summary>Where the hint's "none:" sentence starts: at its start, or after ". " or "; "; -1 when it has none.</summary>
    private static int NoneSentenceStart(string hint)
    {
        for (var index = hint.IndexOf(NoneMarker, StringComparison.OrdinalIgnoreCase); index >= 0; index = hint.IndexOf(NoneMarker, index + 1, StringComparison.OrdinalIgnoreCase))
        {
            if (index == 0 || index >= 2 && hint[index - 1] == ' ' && hint[index - 2] is '.' or ';')
            {
                return index;
            }
        }

        return -1;
    }
}
