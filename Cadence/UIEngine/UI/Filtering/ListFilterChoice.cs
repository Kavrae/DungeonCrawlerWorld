using Engine.Text;

namespace UIEngine.UI.Filtering;

/// <summary>One choice a filter offers: a stable id, the label the host shows for it, and whether an item matches it.</summary>
/// <remarks>
/// The id names the choice wherever it is kept (a host's saved settings) and is never shown. The predicate is built once,
/// with the choice, and must not allocate, since a host tests every item against it whenever its list rebuilds.
/// </remarks>
public sealed class ListFilterChoice<TItem>(string id, FormattedText label, Func<TItem, bool> matches)
{
    public string Id { get; } = id;

    public FormattedText Label { get; } = label;

    public Func<TItem, bool> Matches { get; } = matches;

    /// <summary>What the menu row and the chip say when hovered; none by default.</summary>
    public FormattedText? TooltipText { get; init; }

    /// <summary>A glyph before the label on the menu row and the chip; none by default.</summary>
    public GlyphIcon? Icon { get; init; }
}
