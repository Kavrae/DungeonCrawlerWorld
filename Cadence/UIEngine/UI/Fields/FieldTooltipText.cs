using Engine.Text;

namespace UIEngine.UI.Fields;

/// <summary>Puts together the tooltip of a FieldRow or a FieldSectionHeader.</summary>
internal static class FieldTooltipText
{
    /// <summary>Each part that has text, on a line of its own; null when none has.</summary>
    public static FormattedText? Compose(params ReadOnlySpan<FormattedText?> parts)
    {
        var partsWithText = new List<FormattedText>();
        foreach (var part in parts)
        {
            if (part is { IsEmpty: false } text)
            {
                partsWithText.Add(text);
            }
        }

        if (partsWithText.Count == 0)
        {
            return null;
        }

        return FormattedText.Join("\n", partsWithText);
    }
}
