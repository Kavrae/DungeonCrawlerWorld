using Microsoft.Xna.Framework;
using UIEngine.Rendering;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI;

/// <summary>
/// A choice: a pressable control holding IsOn, flipped by a click anywhere on it or Space while focused, drawing its
/// checkbox first in its content and showing its children after it. SetLabel adds the common child, a label filling
/// the rest.
/// </summary>
/// <remarks>
/// Owns its state and look; a caller wires what happens on a flip through Configure's onToggled, called with the new
/// state. A disabled toggle keeps its state, draws its checkbox darkened (WindowPalette.DisabledBackground) with its
/// mark, border and label dimmed, and takes a click without flipping.
/// </remarks>
public sealed class Toggle(ElementServices services)
    : MarkedChoiceElement(services)
{
    /// <summary>Side length of the checkbox square -- public so a caller sizing its own row can compute how much width a label needs beside it.</summary>
    public const float CheckboxSize = DefaultMarkSide;

    /// <summary>Gap between the checkbox square and what follows it.</summary>
    public const float LabelGap = DefaultMarkGap;

    /// <summary>How far the on-state X's four endpoints sit in from the checkbox square's own edges -- keeps the mark from touching/overlapping the checkbox's own border.</summary>
    private const float CheckMarkInset = 2f;

    private const float CheckMarkThickness = 2f;
    private static Color CheckMarkColor => WindowPalette.CheckMarkColor;

    private Color _onColor;
    private Color _offColor;
    private Action<bool>? _onToggled;

    public bool IsOn { get; private set; }

    public override bool IsTabStop => Enabled;

    /// <summary>How the checkbox is drawn; Raised unless set.</summary>
    public ToggleCheckboxStyle CheckboxStyle { get; set; }

    /// <summary>The flat checkbox's side.</summary>
    public const float FlatCheckboxSize = 12f;

    /// <summary>The flat checkbox's side and the gap after it.</summary>
    private const float FlatCheckboxReserve = FlatCheckboxSize + 6f;

    /// <summary>How opaque a flat checkbox is while disabled.</summary>
    private const float FlatDisabledOpacity = 0.5f;

    /// <summary>Tiled children start after the checkbox and its gap, so a menu row's icon and text follow it.</summary>
    protected override float LeadingTileInset =>
        CheckboxStyle == ToggleCheckboxStyle.Flat ? FlatCheckboxReserve : base.LeadingTileInset;

    protected override float MarkSide => CheckboxStyle == ToggleCheckboxStyle.Flat ? FlatCheckboxSize : CheckboxSize;

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        CheckboxStyle = ToggleCheckboxStyle.Raised;
        IsIndeterminate = false;
    }

    /// <summary>Whether the toggle shows neither on nor off -- an "All" toggle over items some of which are on; IsOn is false meanwhile.</summary>
    public bool IsIndeterminate { get; private set; }

    /// <summary>Shows isOn without notifying onToggled -- for a caller that keeps several toggles in step (an "All" toggle and the ones it covers).</summary>
    public void SetIsOn(bool isOn)
    {
        IsOn = isOn;
        IsIndeterminate = false;
    }

    /// <summary>Shows the toggle as neither on nor off, without notifying onToggled; a click or SetIsOn ends it, a click turning it on.</summary>
    public void SetIndeterminate()
    {
        IsOn = false;
        IsIndeterminate = true;
    }

    /// <summary>Sets the state, the checkbox's colours and what a flip calls; called after CreateElement, before the toggle is added.</summary>
    public void Configure(bool defaultOn, Color onColor, Color offColor, Action<bool> onToggled)
    {
        _onColor = onColor;
        _offColor = offColor;
        _onToggled = onToggled;
        IsOn = defaultOn;
        IsIndeterminate = false;
        Enabled = true;
    }

    /// <summary>Flips the state and notifies onToggled.</summary>
    protected override bool OnContentClickAction(Point mousePosition)
    {
        Flip();
        return true;
    }

    protected override void OnActivated() => Flip();

    private void Flip()
    {
        IsOn = IsIndeterminate || !IsOn;
        IsIndeterminate = false;
        _onToggled?.Invoke(IsOn);
    }

    /// <summary>The checkbox, lit while any part of the control is hovered, under its mark.</summary>
    public override void DrawContent(GameTime gameTime)
    {
        var spriteBatch = Render.Batch;
        var checkboxRectangle = MarkRectangle();
        var thickness = BorderThickness.Uniform(Vector2.One);
        var (top, bottom, left, right) = BorderThickness.GetEdgeRectangles(checkboxRectangle, thickness);
        var checkboxCorner = new Vector2(checkboxRectangle.X, checkboxRectangle.Y);
        var checkboxSize = new Vector2(checkboxRectangle.Width, checkboxRectangle.Height);

        if (CheckboxStyle == ToggleCheckboxStyle.Flat)
        {
            var flatOpacity = Enabled ? 1f : FlatDisabledOpacity;
            spriteBatch.FillRectangle(checkboxRectangle, WindowPalette.FlatCheckboxBackground * flatOpacity);
            BorderRenderer.Draw(spriteBatch, BorderStyle.Flat, WindowPalette.BorderColor * flatOpacity, top, bottom, left, right);
            DrawHoverHighlight(checkboxRectangle);
            if (IsOn)
            {
                CrossRenderer.Draw(spriteBatch, checkboxCorner, checkboxSize, CheckMarkInset, CheckMarkThickness, WindowPalette.BodyTextColor * flatOpacity);
            }
            else if (IsIndeterminate)
            {
                spriteBatch.FillRectangle(IndeterminateBar(checkboxRectangle), WindowPalette.BodyTextColor * flatOpacity);
            }

            return;
        }

        var opacity = Enabled ? 1f : DisabledOpacity;
        var checkboxColor = IsOn ? _onColor : _offColor;
        spriteBatch.FillRectangle(checkboxRectangle, Enabled ? checkboxColor : WindowPalette.DisabledBackground(checkboxColor));
        BorderRenderer.Draw(spriteBatch, IsOn ? BorderStyle.Inset : BorderStyle.Outset, WindowPalette.BevelLightColor * opacity, top, bottom, left, right);
        var markColor = IsHovered && ShowsHoverHighlight ? HoverHighlight.TextColorOver(CheckMarkColor) : CheckMarkColor;
        DrawHoverHighlight(checkboxRectangle);
        if (IsOn)
        {
            CrossRenderer.Draw(spriteBatch, checkboxCorner, checkboxSize, CheckMarkInset, CheckMarkThickness, markColor * opacity);
        }
        else if (IsIndeterminate)
        {
            spriteBatch.FillRectangle(IndeterminateBar(checkboxRectangle), markColor * opacity);
        }
    }

    /// <summary>The indeterminate mark: a bar across the middle of the checkbox, inside the mark inset.</summary>
    private static Rectangle IndeterminateBar(Rectangle checkboxRectangle)
    {
        var inset = (int)CheckMarkInset + 1;
        var thickness = (int)CheckMarkThickness;
        return new Rectangle(checkboxRectangle.X + inset, checkboxRectangle.Y + (checkboxRectangle.Height - thickness) / 2, checkboxRectangle.Width - inset * 2, thickness);
    }
}
