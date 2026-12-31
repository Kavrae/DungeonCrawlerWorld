using Engine.Text;
using FontStashSharp;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Fonts;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;
using TextStyle = Engine.Text.TextStyle;

namespace UIEngine.UI;

/// <summary>A ModalDialog button: its label and what choosing it does.</summary>
public sealed record DialogButton(FormattedText Label, Action OnChosen)
{
    /// <summary>Asked as the button is chosen: false leaves the dialog open and runs nothing. Null, the default, for a button that can always be chosen.</summary>
    public Func<bool>? CanChoose { get; init; }
}

/// <summary>What a ModalDialog asks: its title, its buttons (the cancel one is what Escape or the close button means), and its body -- a message, or content the caller fills.</summary>
/// <param name="CancelButtonIndex">The button closing the dialog any other way counts as.</param>
public sealed record ModalDialogRequest(FormattedText Title, IReadOnlyList<DialogButton> Buttons, int CancelButtonIndex)
{
    /// <summary>Text shown as the body when FillBody is null.</summary>
    public FormattedText? Message { get; init; }

    /// <summary>The size of the body above the buttons; for a Message, the most it takes, the dialog being only as large as its message, title and buttons need.</summary>
    public Vector2 BodySize { get; init; } = new(360, 80);

    /// <summary>The screen rectangle the dialog opens under, or over where there is no room; null for the middle of the screen.</summary>
    public Rectangle? Anchor { get; init; }

    /// <summary>Fills the body window with content of the caller's own -- a list to pick a replacement from.</summary>
    public Action<Window>? FillBody { get; init; }

    /// <summary>The button Enter chooses while nothing in the dialog takes Enter itself; null for none.</summary>
    public int? DefaultButtonIndex { get; init; }
}

/// <summary>
/// A question the rest of the window set waits on -- a body and a row of buttons, opened as a menu window so everything
/// behind it is dimmed and out of reach until one is chosen. Exactly one button's action runs: the one chosen, or the
/// cancel button's when the dialog is closed with Escape or its close button. Enter chooses the default button, if the request
/// names one (its label bold), unless something focused in the dialog takes Enter itself (a text box submits, a focused
/// button presses itself).
/// </summary>
/// <remarks>Opened only through Show. A chosen button closes the dialog on the update after the click, then runs.</remarks>
public sealed class ModalDialog(ElementServices services)
    : Window(services)
{
    public const float ButtonHeight = 26f;
    private const float ButtonMinimumWidth = 80f;
    private const float ButtonGap = 6f;
    private const float ButtonTextPadding = 16f;
    private const float BodyGap = 8f;

    private readonly SpriteFontBase _font = services.FontService.GetFont(FontChrome.DefaultFontSize);

    private ModalDialogRequest _request = null!;
    private bool _answered;
    private int? _pendingChoice;

    public Window Body { get; private set; } = null!;

    /// <summary>The button row, in the request's order.</summary>
    public IReadOnlyList<Button> Buttons => _buttons;

    private readonly List<Button> _buttons = [];

    /// <summary>Opens request as a dialog in screenBounds, centred or at its Anchor, in front of every other window.</summary>
    public static ModalDialog Show(ElementPoolService elementPoolService, UiLayerStack layers, Rectangle screenBounds, ModalDialogRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegative(request.CancelButtonIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(request.CancelButtonIndex, request.Buttons.Count);
        if (request.DefaultButtonIndex is { } defaultButtonIndex)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(defaultButtonIndex);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(defaultButtonIndex, request.Buttons.Count);
        }

        var dialog = elementPoolService.CreateElement<ModalDialog>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(1, 1), MaximumSize = new Vector2(screenBounds.Width, screenBounds.Height), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = request.Title, ShowBorder = true, CanUserClose = true, CanUserMove = true },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelContentColor },
        });
        dialog._request = request;
        dialog._answered = false;
        dialog._pendingChoice = null;
        dialog.Closed += _ =>
        {
            layers.Remove(UiLayer.DynamicHud, dialog);
            layers.CloseMenuWindow(dialog);
            dialog.AnswerOnce(request.CancelButtonIndex);
        };
        dialog.Initialize();
        dialog.Place(screenBounds);
        layers.Add(UiLayer.DynamicHud, dialog);
        layers.OpenMenuWindow(dialog);
        return dialog;
    }

    public override void Initialize()
    {
        base.Initialize();

        _buttons.Clear();
        var fontMeasurer = FontService.GetTextMeasurer(_font);
        var buttonWidths = _request.Buttons.Select((button, buttonIndex) =>
        {
            var labelStyle = buttonIndex == _request.DefaultButtonIndex ? new TextStyle(TextEmphasis.Bold) : TextStyle.Plain;
            return System.Math.Max(ButtonMinimumWidth, fontMeasurer.MeasureLineWidth(button.Label, labelStyle) + ButtonTextPadding);
        }).ToArray();
        var buttonRowWidth = buttonWidths.Sum() + ButtonGap * (buttonWidths.Length - 1);
        var bodySize = _request.BodySize;
        if (_request is { FillBody: null, Message: { } fittedMessage })
        {
            bodySize = TextWindow.SizeFitting(fontMeasurer, fittedMessage, bodySize);
            bodySize.X = System.Math.Max(bodySize.X, System.MathF.Ceiling(MinimumHeaderWidth()));
        }

        var contentSize = new Vector2(System.Math.Max(bodySize.X, buttonRowWidth), bodySize.Y + BodyGap + ButtonHeight);
        SetSize(contentSize + (CurrentSize - ContentSize));

        Body = ElementPoolService.CreateElement<Window>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(contentSize.X, bodySize.Y), DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
        });
        Body.ContentPadding = Vector2.Zero;
        AddChild(Body);

        if (_request.FillBody is { } fillBody)
        {
            fillBody(Body);
        }
        else if (_request.Message is { } message)
        {
            AddMessage(message, new Vector2(contentSize.X, bodySize.Y));
        }

        var x = contentSize.X - buttonRowWidth;
        for (var buttonIndex = 0; buttonIndex < _request.Buttons.Count; buttonIndex++)
        {
            var capturedIndex = buttonIndex;
            var button = ElementPoolService.CreateElement<Button>(this, new ElementOptions
            {
                Layout = new ElementLayoutOptions { RelativePosition = new Vector2(x, bodySize.Y + BodyGap), Size = new Vector2(buttonWidths[buttonIndex], ButtonHeight), DisplayMode = ElementDisplayMode.Fixed },
            });
            var buttonLabel = button.SetText(_request.Buttons[buttonIndex].Label);
            buttonLabel.IsBold = buttonIndex == _request.DefaultButtonIndex;
            button.Clicked += _ => _pendingChoice = capturedIndex;
            AddChild(button);
            _buttons.Add(button);
            x += buttonWidths[buttonIndex] + ButtonGap;
        }
    }

    /// <summary>Makes the body height tall, moving the buttons below it and growing or shrinking the dialog from its top: a body whose content grows (a text box gaining lines) keeps the dialog fitted.</summary>
    public void SetBodyHeight(float height)
    {
        if (height == Body.CurrentSize.Y)
        {
            return;
        }

        var contentSize = new Vector2(ContentSize.X, height + BodyGap + ButtonHeight);
        SetSize(contentSize + (CurrentSize - ContentSize));
        Body.SetSize(new Vector2(Body.CurrentSize.X, height));
        foreach (var button in _buttons)
        {
            button.SetRelativePosition(new Vector2(button.RelativePosition.X, height + BodyGap));
        }
    }

    private void AddMessage(FormattedText message, Vector2 size)
    {
        var text = ElementPoolService.CreateElement<TextWindow>(Body, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = size, DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Text = new TextOptions { Text = message, TextColor = WindowPalette.BodyTextColor },
        });
        text.ContentFont = _font;
        Body.AddChild(text);
    }

    private void Place(Rectangle screenBounds) =>
        SetRelativePosition(_request.Anchor is { } anchor
            ? PopupPositioning.GetPositionWithinBounds(anchor, CurrentSize, PopupAnchor.South, Vector2.Zero, screenBounds)
            : new Vector2(screenBounds.Center.X - CurrentSize.X / 2f, screenBounds.Center.Y - CurrentSize.Y / 2f));

    /// <summary>Enter chooses the default button, when the request names one.</summary>
    protected override bool OnKeyPressAction(Keys key)
    {
        if (key == Keys.Enter && _request.DefaultButtonIndex is { } defaultButtonIndex)
        {
            Choose(defaultButtonIndex);
            return true;
        }

        return base.OnKeyPressAction(key);
    }

    /// <summary>Chooses buttonIndex as a click on it would.</summary>
    public void Choose(int buttonIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(buttonIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(buttonIndex, _request.Buttons.Count);

        _pendingChoice = buttonIndex;
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        if (_pendingChoice is not { } choice)
        {
            return;
        }

        _pendingChoice = null;
        if (_request.Buttons[choice].CanChoose?.Invoke() == false)
        {
            return;
        }

        AnswerOnce(choice);
        Close();
    }

    private void AnswerOnce(int buttonIndex)
    {
        if (_answered)
        {
            return;
        }

        _answered = true;
        _request.Buttons[buttonIndex].OnChosen();
    }
}
