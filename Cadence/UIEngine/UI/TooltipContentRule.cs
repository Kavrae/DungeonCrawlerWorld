namespace UIEngine.UI;

/// <summary>What may be in UiLayer.Tooltip: something only to be read, with no controls, context menu or tooltip of its own.</summary>
/// <remarks>
/// UiLayerStack.Add checks an element as it enters the layer. Until it leaves, the element refuses a child, a title button,
/// a tooltip or a right-click action (Element.ThrowIfInTooltipLayer). A tooltip with more than text to show hosts an
/// IElementContent that draws itself.
/// </remarks>
internal static class TooltipContentRule
{
    /// <summary>Why element can't be in UiLayer.Tooltip; null when it can.</summary>
    public static string? FindProblem(Element element)
    {
        if (element is not Window window || (element.GetType() != typeof(Window) && element.GetType() != typeof(TextWindow) && element is not Tooltip))
        {
            return $"a {element.GetType().Name} is a control; use a Tooltip, or a plain Window or TextWindow";
        }

        if (element.ChildElements.Count > 0)
        {
            return "it has child elements";
        }

        if (window.TitleButtons.Count > 0)
        {
            return "it has title buttons";
        }

        if (element.TooltipText is not null)
        {
            return "it has a tooltip of its own";
        }

        if (element.OnRightClicked is not null)
        {
            return "it has a right-click action";
        }

        return element.CanUserFocus || element.CanUserMove || element.CanUserResize || window.CanUserClose || window.CanUserMinimize
            ? "it can be focused, moved, resized, closed or minimized"
            : null;
    }
}
