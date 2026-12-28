using Engine.Text;
using FontStashSharp;
using Microsoft.Xna.Framework;

namespace UIEngine.UI;

/// <summary>A pressable choice drawn as a mark at its left with its children after it: a Toggle's checkbox, a RadioButton's circle.</summary>
/// <remarks>
/// Only the mark lights while the control is hovered and takes the focus border, though a click anywhere on it counts.
/// SetLabel adds the common child, a label filling the rest. What the mark looks like is DrawContent's, in MarkRectangle.
/// </remarks>
public abstract class MarkedChoiceElement(ElementServices services)
    : PressableElement(services)
{
    /// <summary>The mark's side, unless MarkSide is overridden.</summary>
    protected const float DefaultMarkSide = 14f;

    /// <summary>Gap between the mark and what follows it.</summary>
    protected const float DefaultMarkGap = 4f;

    /// <summary>How opaque the mark and the label are while the control is disabled.</summary>
    protected const float DisabledOpacity = 0.45f;

    private const int FocusBorderGap = 2;

    private Label? _label;

    /// <summary>The mark's side now.</summary>
    protected virtual float MarkSide => DefaultMarkSide;

    /// <summary>Tiled children start after the mark and its gap.</summary>
    protected override float LeadingTileInset => (int)(DefaultMarkSide + DefaultMarkGap);

    protected override bool HighlightsItsText => false;

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        _label = null;
    }

    /// <summary>Shows text from the left of the space after the mark, in font and color (dimmed while disabled); a later call changes the text shown.</summary>
    public Label SetLabel(FormattedText text, SpriteFontBase font, Color color)
    {
        if (_label is { } label)
        {
            label.TextColor = color;
            label.DisabledTextColor = color * DisabledOpacity;
            label.SetFont(font);
            label.SetText(text);
            return label;
        }

        label = ElementPoolService.CreateElement<Label>(this, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2((int)(ContentIndent + DefaultMarkSide + DefaultMarkGap), 0), DisplayMode = ElementDisplayMode.Fill },
            Text = new TextOptions { Text = text, TextColor = color },
        });
        label.DisabledTextColor = color * DisabledOpacity;
        label.SetFont(font);
        _label = label;
        AddChild(label);
        return label;
    }

    /// <summary>Around the mark, not the whole control.</summary>
    protected internal override Rectangle? FocusBorderRectangle
    {
        get
        {
            var mark = MarkRectangle();
            var origin = ContentDrawOrigin;
            var onScreen = new Rectangle(mark.X + (int)origin.X, mark.Y + (int)origin.Y, mark.Width, mark.Height);
            onScreen.Inflate(FocusBorderGap, FocusBorderGap);
            return onScreen;
        }
    }

    /// <summary>The mark's square at the content's left edge past ContentIndent, centred vertically, in content coordinates.</summary>
    internal Rectangle MarkRectangle()
    {
        var side = MarkSide;
        return new Rectangle((int)ContentIndent, (int)((ContentSize.Y - side) / 2f), (int)side, (int)side);
    }
}
