using UIEngine.UI.Content;

namespace Presentation.UI;

/// <summary>The cursor text for putting things down: "Drop" while a drop is armed, "Add" while it is over a container it would go into, or what a held drag would do instead -- "Bind" over a hotbar slot, "Unbind" off one, "Split" or "Combine" over the player's own inventory. Where either is refused, why (DropRefusalText) instead.</summary>
/// <remarks>
/// The one owner of these words on the shared CursorTextContent: it shows its own persistent text and hides only what it showed,
/// so another persistent message (Item Details Comparison's) isn't ended by a drop it never saw. Follows the armed drop through
/// ActionTargetingController.ArmedDropChanged and what it is over through SetArmedDropTarget (ArmedDropHover); a held
/// drag sets its own text through SetDragText, and why it is refused through SetDragRefusal (DragDropArming).
/// </remarks>
public sealed class DropCursorText
{
    public const string DropText = "Drop";

    public const string AddText = "Add";

    public const string UnbindText = "Unbind";

    public const string BindText = "Bind";

    public const string TakeAndBindText = "Take and bind";

    public const string TradeText = "Trade";

    public const string SplitText = "Split";

    public const string CombineText = "Combine";

    private readonly CursorTextContent _cursorText;
    private readonly ActionTargetingController _actionTargeting;
    private string? _dragRefusal;
    private string? _dragText;
    private string _armedDropText = DropText;
    private string? _armedDropRefusal;
    private string? _shownText;

    public DropCursorText(CursorTextContent cursorText, ActionTargetingController actionTargeting)
    {
        _cursorText = cursorText;
        _actionTargeting = actionTargeting;
        actionTargeting.ArmedDropChanged += OnArmedDropChanged;
    }

    /// <summary>Whether a held drag is only binding or unbinding a hotbar slot here, which takes no amount of the stack.</summary>
    public bool IsDragForHotbar => _dragText is BindText or UnbindText;

    /// <summary>What a held drag shows in place of the armed drop's text; null to show what the armed drop alone would.</summary>
    public void SetDragText(string? text)
    {
        _dragText = text;
        Refresh();
    }

    /// <summary>Why what a held drag is over refuses it, shown in place of anything else; null while nothing does.</summary>
    public void SetDragRefusal(string? reason)
    {
        _dragRefusal = reason;
        Refresh();
    }

    /// <summary>What the armed drop would do where it is held -- "Drop", "Add" to a container, "Trade" with a shop -- and why it is refused there, shown instead; null when it isn't.</summary>
    public void SetArmedDropTarget(string text, string? refusal)
    {
        _armedDropRefusal = refusal;
        _armedDropText = text;
        Refresh();
    }

    private void OnArmedDropChanged()
    {
        if (_actionTargeting.AimedDrop is null)
        {
            _armedDropText = DropText;
            _armedDropRefusal = null;
        }

        Refresh();
    }

    private void Refresh()
    {
        var text = _dragRefusal ?? _dragText ?? (_actionTargeting.AimedDrop is null ? null : _armedDropRefusal ?? _armedDropText);
        if (text == _shownText)
        {
            return;
        }

        _shownText = text;
        if (text is null)
        {
            _cursorText.HidePersistent(this);
            return;
        }

        _cursorText.ShowPersistent(this, text);
    }
}
