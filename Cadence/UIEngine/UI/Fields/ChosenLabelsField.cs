using Engine.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI.Fields;

/// <summary>A closed control showing the labels of what is chosen, joined by commas, left of a list arrow, that opens a list of its choices when pressed, or on Space, Enter or Down.</summary>
public abstract class ChosenLabelsField(ElementServices services)
    : Element(services)
{
    private static float HorizontalTextInset => WindowChrome.ControlTextInset;

    private FormattedText _placeholder;
    private FormattedText _chosenLabel;

    /// <summary>What the field shows -- the chosen labels, else the placeholder -- left of the arrow, cut with "..." to the room there.</summary>
    private Label? _shownText;

    /// <summary>Shown when nothing is chosen.</summary>
    public FormattedText Placeholder
    {
        get => _placeholder;
        set
        {
            _placeholder = value;
            RefreshShownText();
        }
    }

    public abstract bool IsListOpen { get; }

    public override bool IsTabStop => Enabled;

    /// <summary>The text starts past the left inset.</summary>
    protected override float LeadingTileInset => HorizontalTextInset;

    /// <summary>The list arrow's room, as a DropdownField keeps it, which the text never grows into.</summary>
    protected override float TrailingTileInset => DropdownField.ArrowReserve;

    protected internal override Rectangle? FocusBorderRectangle => Rectangle;

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        _placeholder = FormattedText.Empty;
        _chosenLabel = FormattedText.Empty;
        _shownText = null;
        _canContainChildren = true;
        _childrenTileMode = ChildElementTileMode.Horizontal;
        ContentPadding = Vector2.Zero;
    }

    /// <summary>Draws the list arrow, as a DropdownField does; the text is the label child's.</summary>
    public override void DrawContent(GameTime gameTime) => DropdownField.DrawArrow(Render.Batch, LocalContentRectangle);

    protected abstract void OpenList();

    /// <summary>Closes the list when it is open.</summary>
    protected abstract void CloseList();

    /// <summary>Shows labels as what is chosen, or the placeholder when there are none.</summary>
    protected void ShowChosenLabels(IEnumerable<FormattedText> labels)
    {
        _chosenLabel = FormattedText.Join(", ", labels);
        RefreshShownText();
    }

    protected override bool OnContentClickAction(Point mousePosition)
    {
        if (IsListOpen)
        {
            CloseList();
            return true;
        }

        OpenList();
        return true;
    }

    protected override bool OnKeyPressAction(Keys key)
    {
        if (key is Keys.Space or Keys.Enter or Keys.Down && !IsListOpen)
        {
            OpenList();
            return true;
        }

        return base.OnKeyPressAction(key);
    }

    /// <summary>The text label is built the first time there is something to show.</summary>
    private void RefreshShownText()
    {
        var hasChosen = !_chosenLabel.IsEmpty;
        var text = hasChosen ? _chosenLabel : _placeholder;
        if (_shownText is null)
        {
            if (text.IsEmpty)
            {
                return;
            }

            _shownText = ElementPoolService.CreateElement<Label>(this, new ElementOptions
            {
                Layout = new ElementLayoutOptions { DisplayMode = ElementDisplayMode.Fill, FillsRemaining = true },
                Chrome = new ElementChromeOptions { CanUserFocus = false },
                Text = new TextOptions { Text = text },
            });
            AddChild(_shownText);
        }

        _shownText.TextColor = hasChosen ? WindowPalette.BodyTextColor : WindowPalette.GhostTextOnLightColor;
        _shownText.SetText(text);
    }
}
