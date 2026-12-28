using Presentation.UI.Chrome;
using UIEngine.UI;

namespace Presentation.UI.Details;

/// <summary>One compare mode while it lasts, whatever it compares: the anchor on the Comparison window's left, and on its right what is hovered, or else what was chosen.</summary>
/// <remarks>ItemComparisonController and ActionComparisonController each own one, and decide themselves what can be compared.</remarks>
/// <param name="comparisonWindow">The window both sides are shown in.</param>
/// <param name="isSame">Whether two subjects are shown by the same cell.</param>
/// <param name="isGone">Whether the player no longer has a subject, so it can't come back to the right side.</param>
/// <param name="onEnded">Called as the comparison ends, before its window closes.</param>
internal sealed class ComparisonSession<TSubject, TContent>(
    ComparisonWindowController comparisonWindow,
    Func<TSubject, TSubject, bool> isSame,
    Func<TSubject, bool> isGone,
    Action onEnded)
    where TSubject : struct
    where TContent : class, IDetailsContent
{
    private Window? _anchorWindow;
    private (TSubject Subject, TContent Content)? _previewed;
    private (TSubject Subject, TContent Content)? _chosen;

    /// <summary>True from Start until End.</summary>
    public bool IsComparing { get; private set; }

    /// <summary>What everything is compared with, while comparing.</summary>
    public TContent? Anchor { get; private set; }

    public TSubject? Previewed => _previewed?.Subject;

    public TSubject? Chosen => _chosen?.Subject;

    /// <summary>Opens the Comparison window on anchor, below anchorWindow, whose closing ends the comparison.</summary>
    public void Start(TContent anchor, Window? anchorWindow, string emptyComparedText, IReadOnlyList<Window> gridWindows)
    {
        IsComparing = true;
        Anchor = anchor;
        _anchorWindow = anchorWindow;
        if (anchorWindow is not null)
        {
            anchorWindow.Closed += HandleAnchorWindowClosed;
        }

        comparisonWindow.Open(anchor, ComparisonChrome.ColumnWidth, emptyComparedText, gridWindows, anchorWindow);
        comparisonWindow.OnClosed = End;
    }

    /// <summary>Whether subject is what is hovered already.</summary>
    public bool IsPreviewing(TSubject subject) => _previewed is { } previewed && isSame(previewed.Subject, subject);

    /// <summary>Shows subject on the right while it is hovered; contentOf builds its content unless it is the chosen one.</summary>
    public void Preview(TSubject subject, Func<TContent> contentOf)
    {
        var content = _chosen is { } chosen && isSame(chosen.Subject, subject) ? chosen.Content : contentOf();
        _previewed = (subject, content);
        comparisonWindow.Preview(content);
    }

    /// <summary>The hover left the grid without a click: the chosen one goes back on the right, or the empty message once it is gone.</summary>
    public void EndPreview()
    {
        if (!IsComparing || _previewed is null)
        {
            return;
        }

        _previewed = null;
        if (_chosen is { } chosen && isGone(chosen.Subject))
        {
            _chosen = null;
            comparisonWindow.Choose(null);
            return;
        }

        comparisonWindow.EndPreview();
    }

    /// <summary>subject stays on the right until another is chosen.</summary>
    public void Choose(TSubject subject, Func<TContent> contentOf)
    {
        var content = _previewed is { } previewed && isSame(previewed.Subject, subject) ? previewed.Content : contentOf();
        _chosen = (subject, content);
        _previewed = null;
        comparisonWindow.Choose(content);
    }

    /// <summary>Ends the comparison and closes the Comparison window; does nothing while none is under way.</summary>
    public void End()
    {
        if (!IsComparing)
        {
            return;
        }

        IsComparing = false;
        onEnded();
        if (_anchorWindow is not null)
        {
            _anchorWindow.Closed -= HandleAnchorWindowClosed;
            _anchorWindow = null;
        }

        Anchor = null;
        _previewed = null;
        _chosen = null;
        comparisonWindow.Close();
    }

    /// <summary>Scrolls the shrunk anchor window so the anchor's cell shows.</summary>
    public void BringAnchorCellIntoView<TCell>(Func<TCell, bool> isAnchorCell)
        where TCell : Element
    {
        if (_anchorWindow is { } window && FindCell(window, isAnchorCell) is { } cell)
        {
            cell.BringIntoView();
        }
    }

    private static TCell? FindCell<TCell>(Element element, Func<TCell, bool> isWanted)
        where TCell : Element
    {
        foreach (var child in element.ChildElements)
        {
            if (!child.IsVisible)
            {
                continue;
            }

            if (child is TCell cell && isWanted(cell))
            {
                return cell;
            }

            if (FindCell(child, isWanted) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private void HandleAnchorWindowClosed(Element _) => End();
}
