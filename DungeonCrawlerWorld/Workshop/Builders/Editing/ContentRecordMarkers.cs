using Builders.Browsing;
using Builders.Palettes;
using Engine.Text;
using Microsoft.Xna.Framework;
using UIEngine.UI;
using Workshop.Editing;

namespace Builders.Editing;

/// <summary>One fact a record's browser row is marked with, in the order a row reads them.</summary>
public enum ContentRecordMarker
{
    Unsaved,
    Disabled,
    Replaced,
    Draft,
    Deleted,
    HasErrors,
    HasWarnings,
    Todo,
}

/// <summary>How a marker is drawn and what it says: a glyph (or a sprite once one is drawn for it), its colour, its tooltip, and the label its filter choice reads.</summary>
public sealed record ContentRecordMarkerSymbol(string Glyph, Guid? SpriteId, Color Color, string Tooltip, string Label)
{
    /// <summary>The glyph in its colour, as a filter menu row and a chip draw it.</summary>
    public GlyphIcon Icon => new(Glyph, Color);
}

/// <summary>How a record's state reads on its browser row: the marker symbols after its name, and whether the row is greyed.</summary>
/// <remarks>SymbolOf is the one place a marker's look and words live; the row and the browser filter's Show only choices both read it.</remarks>
public static class ContentRecordMarkers
{
    private static Color AttentionColor => BuildersPalette.AttentionMarker;
    private static Color UnsavedColor => BuildersPalette.UnsavedMarker;
    private static Color NoteColor => BuildersPalette.NoteMarker;
    private static Color WarningColor => BuildersPalette.WarningMarker;
    private static Color TodoColor => BuildersPalette.TodoMarker;

    private static readonly ContentRecordMarkerSymbol UnsavedSymbol = new("✎", null, UnsavedColor, "Unsaved changes", "Unsaved");
    private static readonly ContentRecordMarkerSymbol DisabledSymbol = new("🚫", null, AttentionColor, "Disabled: kept in master, never loaded", "Disabled");
    private static readonly ContentRecordMarkerSymbol ReplacedSymbol = new("↪", null, AttentionColor, "Replaced: disabled, another record loads in its place", "Replaced");
    private static readonly ContentRecordMarkerSymbol DraftSymbol = new("📄", null, NoteColor, "Draft: not published to master", "Draft");
    private static readonly ContentRecordMarkerSymbol DeletedSymbol = new("✕", null, AttentionColor, "Deleted: gone once the deletion is published or saved", "Deleted");
    private static readonly ContentRecordMarkerSymbol HasErrorsSymbol = new("⚠", null, AttentionColor, "Has errors", "Has errors");
    private static readonly ContentRecordMarkerSymbol HasWarningsSymbol = new("!", null, WarningColor, "Has warnings: flagged here, accepted by the game", "Has warnings");
    private static readonly ContentRecordMarkerSymbol TodoSymbol = new("📌", null, TodoColor, "TODO: marked to come back to", "TODO");

    /// <summary>marker's symbol.</summary>
    public static ContentRecordMarkerSymbol SymbolOf(ContentRecordMarker marker) => marker switch
    {
        ContentRecordMarker.Unsaved => UnsavedSymbol,
        ContentRecordMarker.Disabled => DisabledSymbol,
        ContentRecordMarker.Replaced => ReplacedSymbol,
        ContentRecordMarker.Draft => DraftSymbol,
        ContentRecordMarker.Deleted => DeletedSymbol,
        ContentRecordMarker.HasErrors => HasErrorsSymbol,
        ContentRecordMarker.HasWarnings => HasWarningsSymbol,
        ContentRecordMarker.Todo => TodoSymbol,
        _ => throw new ArgumentOutOfRangeException(nameof(marker), marker, null),
    };

    /// <summary>The markers state shows, in reading order.</summary>
    /// <remarks>A marker another one already says is left out: Replaced says Disabled, Unsaved stands for Draft, and Has errors for Has warnings. TODO comes last, beside any of them.</remarks>
    public static IReadOnlyList<ContentRecordMarker> MarkersOf(ContentRecordState state)
    {
        var markers = new List<ContentRecordMarker>(4);
        var isUnsaved = state.HasFlag(ContentRecordState.Unsaved);
        if (isUnsaved)
        {
            markers.Add(ContentRecordMarker.Unsaved);
        }

        if (state.HasFlag(ContentRecordState.Replaced))
        {
            markers.Add(ContentRecordMarker.Replaced);
        }
        else if (state.HasFlag(ContentRecordState.Disabled))
        {
            markers.Add(ContentRecordMarker.Disabled);
        }

        if (state.HasFlag(ContentRecordState.Draft) && !isUnsaved)
        {
            markers.Add(ContentRecordMarker.Draft);
        }

        if (state.HasFlag(ContentRecordState.Deleted))
        {
            markers.Add(ContentRecordMarker.Deleted);
        }

        if (state.HasFlag(ContentRecordState.HasErrors))
        {
            markers.Add(ContentRecordMarker.HasErrors);
        }
        else if (state.HasFlag(ContentRecordState.HasWarnings))
        {
            markers.Add(ContentRecordMarker.HasWarnings);
        }

        if (state.HasFlag(ContentRecordState.Todo))
        {
            markers.Add(ContentRecordMarker.Todo);
        }

        return markers;
    }

    /// <summary>The row symbols for state in reading order, Replaced's tooltip naming replacementName and TODO's, when todoNotes is given, reading them under the title "TODO".</summary>
    public static IReadOnlyList<RecordRowMarker> Of(ContentRecordState state, string? replacementName, FormattedText? todoNotes = null) =>
        [.. MarkersOf(state).Select(marker => RowMarkerOf(marker, replacementName, todoNotes))];

    /// <summary>A disabled or deleted record's row is greyed.</summary>
    public static bool IsDimmed(ContentRecordState state) => (state & (ContentRecordState.Disabled | ContentRecordState.Deleted)) != 0;

    private static RecordRowMarker RowMarkerOf(ContentRecordMarker marker, string? replacementName, FormattedText? todoNotes)
    {
        var symbol = SymbolOf(marker);
        return marker switch
        {
            ContentRecordMarker.Replaced when replacementName is not null => new RecordRowMarker(symbol.Glyph, symbol.SpriteId, symbol.Color, $"Replaced by {replacementName}"),
            ContentRecordMarker.Todo when todoNotes is { } notes => new RecordRowMarker(symbol.Glyph, symbol.SpriteId, symbol.Color, notes, TodoMark.TooltipTitle),
            _ => new RecordRowMarker(symbol.Glyph, symbol.SpriteId, symbol.Color, symbol.Tooltip),
        };
    }
}
