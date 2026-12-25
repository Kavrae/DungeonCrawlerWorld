using System.Globalization;
using Engine.Text;
using Microsoft.Xna.Framework;
using UIEngine.Fonts;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI;

/// <summary>What a NumberEntryPopup asks: its title, what its button says, and the whole numbers it takes, from Minimum (the one it opens with) to Maximum.</summary>
public sealed record NumberEntryRequest(FormattedText Title, FormattedText AcceptLabel, int Minimum, int Maximum)
{
    /// <summary>Text right after the number box -- "of 20"; null for none.</summary>
    public FormattedText? Suffix { get; init; }

    /// <summary>A line under the box that stays as it is -- why Maximum is what it is, say; null for none.</summary>
    public FormattedText? Note { get; init; }

    /// <summary>A line under the box saying what the number shown means, built again whenever it changes; null for none.</summary>
    public Func<int, FormattedText>? DescriptionOf { get; init; }
}

/// <summary>
/// A small window that takes a whole number between limits: one row of a number box with spinner buttons, the request's
/// suffix, and the button that accepts. It opens with the minimum selected, so typing replaces it. The button and Enter
/// hand over the number; Escape, the close button or a press outside the window closes it and hands over nothing.
/// </summary>
/// <remarks>
/// Opened only through Show, as a menu window. A number typed above the maximum becomes the maximum as it is typed, so what
/// is accepted is always what is shown; a box left empty, or holding less than the minimum, accepts nothing. The window has
/// closed by the time the number is handed over, on the update after it was accepted. Knows nothing of what is counted.
/// </remarks>
public sealed class NumberEntryPopup(ElementServices services)
    : Window(services), ILightDismissable
{
    private const float RowHeight = 24f;
    private const float BoxWidth = 64f;
    private const float Gap = 6f;
    private const float ButtonMinimumWidth = 56f;
    private const float ButtonTextPadding = 16f;
    private const float LineHeight = 20f;
    private const float MaximumContentWidth = 320f;

    private readonly FontStashTextMeasurer _textMeasurer = services.FontService.GetTextMeasurer(services.FontService.GetFont(FontChrome.DefaultFontSize));

    private NumberEntryRequest _request = null!;
    private Action<int> _accepted = null!;
    private Label? _descriptionLabel;
    private int? _acceptedNumber;

    public NumericField NumberBox { get; private set; } = null!;

    public Button AcceptButton { get; private set; } = null!;

    /// <summary>The line built from the number (NumberEntryRequest.DescriptionOf), or null when the request has none.</summary>
    public FormattedText? Description => _descriptionLabel?.FormattedText;

    public bool IsOpen { get; private set; }

    public bool CountsAsInside(Element element) => ReferenceEquals(element, this);

    public void Dismiss() => Close();

    /// <summary>Opens request centred in screenBounds, in front of every other window; accepted gets the number if one is accepted. The caller focuses NumberBox.</summary>
    public static NumberEntryPopup Show(ElementPoolService elementPoolService, UiLayerStack layers, Rectangle screenBounds, NumberEntryRequest request, Action<int> accepted)
    {
        var popup = elementPoolService.CreateElement<NumberEntryPopup>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(1, 1), MaximumSize = new Vector2(screenBounds.Width, screenBounds.Height), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = request.Title, ShowBorder = true, CanUserClose = true, CanUserMove = true, CanUserFocus = true },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
        });
        popup._request = request;
        popup._accepted = accepted;
        popup._acceptedNumber = null;
        popup._descriptionLabel = null;
        popup.IsOpen = true;
        popup.Closed += _ =>
        {
            popup.IsOpen = false;
            layers.Remove(UiLayer.DynamicHud, popup);
            layers.CloseLightDismiss(popup);
        };
        popup.Initialize();
        popup.SetRelativePosition(new Vector2(screenBounds.Center.X - popup.CurrentSize.X / 2f, screenBounds.Center.Y - popup.CurrentSize.Y / 2f));
        layers.Add(UiLayer.DynamicHud, popup);
        layers.OpenMenuWindow(popup);
        layers.OpenLightDismiss(popup);
        return popup;
    }

    public override void Initialize()
    {
        base.Initialize();

        var suffixWidth = WidthOf(_request.Suffix);
        var buttonWidth = System.Math.Max(ButtonMinimumWidth, WidthOf(_request.AcceptLabel) + ButtonTextPadding);
        var rowWidth = BoxWidth + Gap + suffixWidth + (suffixWidth > 0f ? Gap : 0f) + buttonWidth;
        var linesWidth = System.Math.Max(WidthOf(_request.Note), WidthOf(_request.DescriptionOf?.Invoke(_request.Maximum)));
        var wantedWidth = System.Math.Max(System.Math.Max(rowWidth, linesWidth), MinimumHeaderWidth());
        var contentWidth = System.Math.Max(rowWidth, System.Math.Min(wantedWidth, MaximumContentWidth));
        var lineCount = (_request.DescriptionOf is null ? 0 : 1) + (_request.Note is null ? 0 : 1);
        SetSize(new Vector2(contentWidth, RowHeight + lineCount * LineHeight) + (CurrentSize - ContentSize));

        AddNumberBox();
        if (_request.Suffix is { } suffix)
        {
            AddLabel(new Vector2(BoxWidth + Gap, 0f), new Vector2(suffixWidth, RowHeight), suffix, WindowPalette.ControlLabelTextColor);
        }

        AddAcceptButton(new Vector2(contentWidth - buttonWidth, 0f), new Vector2(buttonWidth, RowHeight));

        var lineTop = RowHeight;
        if (_request.DescriptionOf is { } descriptionOf)
        {
            _descriptionLabel = AddLabel(new Vector2(0f, lineTop), new Vector2(contentWidth, LineHeight), descriptionOf(_request.Minimum), WindowPalette.ControlLabelTextColor);
            lineTop += LineHeight;
        }

        if (_request.Note is { } note)
        {
            AddLabel(new Vector2(0f, lineTop), new Vector2(contentWidth, LineHeight), note, WindowPalette.DimmedLabelTextColor);
        }
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        if (_acceptedNumber is not { } number)
        {
            return;
        }

        _acceptedNumber = null;
        var accepted = _accepted;
        Close();
        accepted(number);
    }

    private void AddNumberBox()
    {
        NumberBox = ElementPoolService.CreateElement<NumericField>(this, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(BoxWidth, RowHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true },
            Content = new ElementContentOptions { ContentColor = WindowPalette.ControlBackground },
            Text = new TextOptions { TextColor = WindowPalette.ControlLabelTextColor },
        });
        NumberBox.Configure(_request.Minimum, _request.Minimum, _request.Maximum, showsSpinnerButtons: true);
        AddChild(NumberBox);
        NumberBox.SelectAll();
        NumberBox.TextChanged += HandleTextChanged;
        NumberBox.TextSubmitted += Accept;
    }

    private void AddAcceptButton(Vector2 position, Vector2 size)
    {
        AcceptButton = ElementPoolService.CreateElement<Button>(this, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true },
            Content = new ElementContentOptions { ContentColor = WindowPalette.ControlBackground },
            Text = new TextOptions { TextColor = WindowPalette.ControlLabelTextColor },
        });
        AcceptButton.SetText(_request.AcceptLabel);
        AcceptButton.Clicked += _ => Accept(NumberBox.OriginalText);
        AddChild(AcceptButton);
    }

    private Label AddLabel(Vector2 position, Vector2 size, FormattedText text, Color textColor)
    {
        var label = ElementPoolService.CreateElement<Label>(this, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = size, DisplayMode = ElementDisplayMode.Fixed },
            Text = new TextOptions { Text = text, TextColor = textColor },
        });
        label.ShowsFullTextWhenCut = true;
        AddChild(label);
        return label;
    }

    private void HandleTextChanged(string text)
    {
        if (IsAboveMaximum(text))
        {
            NumberBox.SetValue(_request.Maximum);
            return;
        }

        var isAcceptable = TryRead(text, out var number);
        AcceptButton.Enabled = isAcceptable;
        if (isAcceptable && _request.DescriptionOf is { } descriptionOf)
        {
            _descriptionLabel?.SetText(descriptionOf(number));
        }
    }

    private void Accept(string text)
    {
        if (TryRead(text, out var number))
        {
            _acceptedNumber = number;
        }
    }

    private bool IsAboveMaximum(string text) => text.Length > 0 && text.All(char.IsAsciiDigit) && (!TryParse(text, out var number) || number > _request.Maximum);

    private bool TryRead(string text, out int number) => TryParse(text, out number) && number >= _request.Minimum && number <= _request.Maximum;

    private static bool TryParse(string text, out int number) => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);

    private float WidthOf(FormattedText? text) => text is { } shown ? System.MathF.Ceiling(_textMeasurer.MeasureLineWidth(shown, TextStyle.Plain)) : 0f;
}
