using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace UIEngine.UI;

/// <summary>What makes a control pressable: hovered and pressed as one control, clicked, disabled as a whole, and activated from the keyboard while focused.</summary>
/// <remarks>
/// What it shows is its children, laid out by its tiling like any element's (Floating unless built otherwise), with no
/// padding of their own. UiInputController hovers and presses the nearest pressable above whatever was hit, so a label
/// or icon inside one lights and presses it, and a click on a child is handled by it unless the child handles the click
/// itself. A disabled pressable is never hovered or pressed, and none of its children take the pointer. Button (an
/// action) and Toggle (a choice) build on it.
/// </remarks>
public abstract class PressableElement(ElementServices services) : Element(services)
{
    /// <summary>Whether the pointer is over this control or anything inside it; set by UiInputController.</summary>
    public bool IsHovered { get; set; }

    /// <summary>Whether the left button went down on this control and is still held; set through SetPressed by UiInputController.</summary>
    public bool IsPressed { get; private set; }

    /// <summary>Whether the control shows a highlight while hovered (HoverHighlight); true unless its holder draws which of its controls is current itself (a Dropdown's rows).</summary>
    public bool ShowsHoverHighlight { get; set; }

    protected override bool IsHitTestable => base.IsHitTestable && Enabled;

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        _canContainChildren = true;
        ContentPadding = Vector2.Zero;
        IsHovered = false;
        IsPressed = false;
        ShowsHoverHighlight = true;
    }

    /// <summary>The hover highlight over the control's own fill, under what it shows, while it is hovered and shows one.</summary>
    /// <remarks>A control whose highlight doesn't cover its text lights only a part of itself, which its DrawContent draws.</remarks>
    protected internal override void AddHighlightsUnderContent(List<ElementHighlight> highlights)
    {
        base.AddHighlightsUnderContent(highlights);
        if (IsHovered && ShowsHoverHighlight && HighlightsItsText)
        {
            HoverHighlight.AddTo(highlights);
        }
    }

    /// <summary>Draws the hover highlight over area, in content coordinates, while the control is hovered and shows one: the part of it that lights (a checkbox's box).</summary>
    protected void DrawHoverHighlight(Rectangle area)
    {
        if (IsHovered && ShowsHoverHighlight)
        {
            HoverHighlight.Draw(Render.Batch, area);
        }
    }

    /// <summary>Whether the text inside the control takes WindowPalette.HoverTextColor while it is lit; false for a control whose highlight doesn't cover its text.</summary>
    protected virtual bool HighlightsItsText => true;

    /// <summary>Whether the nearest pressable control holding element is hovered and showing its highlight; false when none holds it.</summary>
    /// <remarks>How text inside a control knows to draw itself in WindowPalette.HoverTextColor.</remarks>
    public static bool IsHeldByHighlightedControl(Element element)
    {
        for (var ancestor = element.ParentElement; ancestor is not null; ancestor = ancestor.ParentElement)
        {
            if (ancestor is PressableElement pressable)
            {
                return pressable.IsHovered && pressable.ShowsHoverHighlight && pressable.Enabled && pressable.HighlightsItsText;
            }
        }

        return false;
    }

    /// <summary>Shows this control pressed in or released.</summary>
    public void SetPressed(bool isPressed)
    {
        IsPressed = isPressed;
        OnPressedChanged();
    }

    /// <summary>No-op by default; Button sinks its bevel while pressed.</summary>
    protected virtual void OnPressedChanged() { }

    /// <summary>Space activates a focused, enabled control.</summary>
    protected override bool OnKeyPressAction(Keys key)
    {
        if (key != Keys.Space)
        {
            return base.OnKeyPressAction(key);
        }

        if (Enabled)
        {
            OnActivated();
        }

        return true;
    }

    /// <summary>The end of the text of the label filling the control (a menu row's), else of its first label; null when it shows none.</summary>
    protected internal override Vector2? TextEndPosition
    {
        get
        {
            Label? firstLabel = null;
            foreach (var child in ChildElements)
            {
                if (child is not Label label)
                {
                    continue;
                }

                if (label.FillsRemaining)
                {
                    return label.TextEndPosition;
                }

                firstLabel ??= label;
            }

            return firstLabel?.TextEndPosition;
        }
    }

    /// <summary>What the keyboard activation does; nothing by default.</summary>
    protected virtual void OnActivated() { }

    /// <summary>Whether the nearest pressable control holding element is disabled; false when none holds it.</summary>
    /// <remarks>How content drawn inside a control (a label, an icon) knows to draw itself disabled.</remarks>
    public static bool IsHeldByDisabledControl(Element element)
    {
        for (var ancestor = element.ParentElement; ancestor is not null; ancestor = ancestor.ParentElement)
        {
            if (ancestor is PressableElement pressable)
            {
                return !pressable.Enabled;
            }
        }

        return false;
    }
}
