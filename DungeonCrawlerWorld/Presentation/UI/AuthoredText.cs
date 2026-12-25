using Engine.Text;

namespace Presentation.UI;

/// <summary>Content's own words -- a summary or description -- as the game shows them: every damage type and status effect named in its colour has its icon before it.</summary>
/// <remarks>Both must match: "[color=Fire]fire[/color]" and "[color=Toxic]Poison[/color]" get one, "[color=Fire]lava[/color]" and a plain "fire" don't. So an author gives a word its icon by colouring it, and no record names one.</remarks>
public static class AuthoredText
{
    /// <summary>markup read (FormattedText.Parse), with its icons.</summary>
    public static FormattedText Parse(string markup) => WithIcons(FormattedText.Parse(markup));

    /// <summary>text, already read, with its icons.</summary>
    public static FormattedText WithIcons(FormattedText text)
    {
        FormattedTextBuilder? builder = null;
        var copiedEnd = 0;
        foreach (var range in text.StyleRanges)
        {
            if (range.Style.Color.Name is not { } colorName)
            {
                continue;
            }

            for (var wordStart = range.Start; wordStart < range.End; wordStart++)
            {
                if (!char.IsLetter(text.Text[wordStart]) || (wordStart > 0 && char.IsLetter(text.Text[wordStart - 1])))
                {
                    continue;
                }

                var wordEnd = WordEndAt(text.Text, wordStart);
                if (wordEnd > range.End || HeldEffectIcons.OfColoredName(text.Text.AsSpan(wordStart, wordEnd - wordStart), colorName) is not { } icon)
                {
                    continue;
                }

                builder ??= new FormattedTextBuilder();
                EffectFormatting.AppendIcon(builder.Append(text.Slice(copiedEnd, wordStart - copiedEnd)), icon);
                copiedEnd = wordStart;
            }
        }

        return builder is null ? text : builder.Append(text.Slice(copiedEnd, text.Length - copiedEnd)).Build();
    }

    private static int WordEndAt(string text, int start)
    {
        var end = start;
        while (end < text.Length && char.IsLetter(text[end]))
        {
            end++;
        }

        return end;
    }
}
