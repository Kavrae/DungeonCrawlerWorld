using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Rendering;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI;

/// <summary>One option of a RadioGroup: a circle, dotted while the option is the chosen one, with its label after it.</summary>
/// <remarks>
/// The group holds which option is chosen, so a button only asks it to choose. Tab stops at one button of a group (RadioGroup.TabStopIndex),
/// but leaves from any of them, since the owner may choose another option while one has focus.
/// The circle is discs one over the other, each in an opaque colour, so the ones under it don't show through.
/// </remarks>
public sealed class RadioButton(ElementServices services)
    : MarkedChoiceElement(services)
{
    private const float DotRadius = 3f;
    private const float OutlineThickness = 1f;

    private RadioGroup? _group;
    private int _optionIndex;
    private Color _onColor;
    private Color _offColor;

    public bool IsChosen => _group is { } group && group.SelectedIndex == _optionIndex;

    public override bool IsTabStop => Enabled && _group is { } group && group.TabStopIndex == _optionIndex;

    public override bool IsTabStart => Enabled;

    internal override bool SharesTabStopWith(Element other) => other is RadioButton button && button != this && button._group == _group;

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        _group = null;
    }

    internal void Configure(RadioGroup group, int optionIndex, Color onColor, Color offColor)
    {
        _group = group;
        _optionIndex = optionIndex;
        _onColor = onColor;
        _offColor = offColor;
    }

    protected override bool OnContentClickAction(Point mousePosition)
    {
        OnActivated();
        return true;
    }

    protected override void OnActivated() => _group?.Choose(_optionIndex);

    /// <summary>Up and Left choose and focus the enabled option before this one, Down and Right the one after it, wrapping.</summary>
    protected override bool OnKeyPressAction(Keys key)
    {
        var direction = key switch
        {
            Keys.Up or Keys.Left => -1,
            Keys.Down or Keys.Right => 1,
            _ => 0,
        };
        if (direction == 0 || _group is not { } group)
        {
            return base.OnKeyPressAction(key);
        }

        var nextIndex = group.NextEnabledIndex(_optionIndex, direction);
        var next = group.OptionButton(nextIndex);
        RequestFocus(next);
        next.BringIntoView();
        group.Choose(nextIndex);
        return true;
    }

    /// <summary>The circle in its outline, lit while any part of the control is hovered, with a dot while chosen.</summary>
    public override void DrawContent(GameTime gameTime)
    {
        var target = Render.Batch;
        var mark = MarkRectangle();
        var radius = mark.Width / 2f;
        var centre = new Vector2(mark.X + radius, mark.Y + radius);
        var isLit = IsHovered && ShowsHoverHighlight;

        var fill = IsChosen ? _onColor : _offColor;
        fill = Enabled ? fill : WindowPalette.DisabledBackground(fill);
        fill = isLit ? DrawnOver(WindowPalette.HoverDark, fill) : fill;
        var opacity = Enabled ? 1f : DisabledOpacity;
        target.FillDisc(centre, radius, DrawnOver(WindowPalette.BevelLightColor * opacity, fill), SpriteDrawStyle.Plain);
        target.FillDisc(centre, radius - OutlineThickness, fill, SpriteDrawStyle.Plain);

        if (IsChosen)
        {
            var dot = isLit ? HoverHighlight.TextColorOver(WindowPalette.CheckMarkColor) : WindowPalette.CheckMarkColor;
            target.FillDisc(centre, DotRadius, DrawnOver(dot * opacity, fill), SpriteDrawStyle.Plain);
        }
    }

    /// <summary>The one colour color makes when drawn over background.</summary>
    /// <param name="color">Premultiplied by its alpha, as every colour drawn is.</param>
    private static Color DrawnOver(Color color, Color background)
    {
        var shownThrough = background * (1f - color.A / (float)byte.MaxValue);
        return new Color(color.R + shownThrough.R, color.G + shownThrough.G, color.B + shownThrough.B, color.A + shownThrough.A);
    }
}
