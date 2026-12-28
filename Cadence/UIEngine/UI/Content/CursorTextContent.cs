using Engine.Text;
using Engine.Utilities;
using Microsoft.Xna.Framework;
using UIEngine.Fonts;
using UIEngine.Geometry;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI.Content;

/// <summary>Everything written at the mouse cursor: a message beside it, brief or held, and a label above it.</summary>
/// <remarks>
/// <para>
/// The message is the cursor's toast: Show(text) fades after a second (TextBox's "Copied"), ShowPersistent holds until its
/// owner hides it (a drop's "Drop"). The two share one line: a brief message is drawn in place of the held one while it
/// lasts, then the held one comes back. Showing or hiding a held message never touches a brief one.
/// It is outlined in black, as it is drawn over whatever is under the cursor; the label has its own background instead.
/// </para>
/// <para>
/// The label is a boxed line above the cursor while its owner keeps it shown -- the name of what's hovered. It is
/// independent of the message, and showing the same text every update measures nothing.
/// </para>
/// <para>
/// The held message and the label are each owner-checked (PopupOwnership), as the shared tooltip is. Hosted in a
/// zero-size, fully transparent User-tier window, like a drag ghost: it draws at the live mouse position rather than
/// relative to any window, and User is the topmost tier.
/// </para>
/// </remarks>
public sealed class CursorTextContent(PointerState pointerState, FontService fontService) : IElementContent
{
    /// <summary>Total time a brief message stays visible, including the fade -- roughly a standard toast duration.</summary>
    private static readonly int DisplayFrames = GameTiming.FramesForSeconds(1.0f);

    /// <summary>How much of DisplayFrames, at the end, is spent fading to transparent rather than fully opaque.</summary>
    private static readonly int FadeFrames = GameTiming.FramesForSeconds(0.3f);

    /// <summary>The message's offset from the live cursor position -- drawn near, not directly under, the pointer hotspot.</summary>
    private static readonly Vector2 MessageOffset = new(12, 12);

    /// <summary>Gap between the label's bottom edge and the cursor's hotspot.</summary>
    private const float LabelGapAboveCursor = 4f;

    /// <summary>The label's background margin around its text on every side.</summary>
    private static readonly Vector2 LabelTextPadding = new(4, 2);

    private static readonly Color TextColor = Color.White;

    private readonly FontStashTextMeasurer _messageFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont(FontChrome.CursorTextFontSize));
    private readonly FontStashTextMeasurer _labelFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont(FontChrome.DefaultFontSize));
    private readonly TextLayoutCache _messageLayout = new();
    private readonly TextLayoutCache _labelLayout = new();

    private Window _hostWindow = null!;

    private FormattedText _briefMessageText;
    private int _briefMessageRemainingFrames;

    private FormattedText _heldMessageText;
    private PopupOwnership _heldMessageOwnership;

    private FormattedText _labelText;
    private PopupOwnership _labelOwnership;

    /// <summary>Starts (or restarts) the display/fade countdown with the given text -- e.g. TextBox calling Show("Copied") after a successful Ctrl+C/Ctrl+X.</summary>
    /// <remarks>Drawn over a held message until it has faded.</remarks>
    public void Show(FormattedText text)
    {
        _briefMessageText = text;
        _briefMessageRemainingFrames = DisplayFrames;
    }

    /// <summary>Shows text beside the cursor on owner's behalf, with no countdown or fade, until that owner's HidePersistent; a brief message is drawn over it while it lasts.</summary>
    public void ShowPersistent(object owner, FormattedText text)
    {
        _heldMessageText = text;
        _heldMessageOwnership.Take(owner);
    }

    /// <summary>Ends the held message if owner is the one showing it; nothing happens otherwise.</summary>
    public void HidePersistent(object owner) => _heldMessageOwnership.TryRelease(owner);

    private bool IsBriefMessageShown => _briefMessageRemainingFrames > 0;

    /// <summary>The message showing now, or empty -- for tests.</summary>
    internal string ShownText => IsBriefMessageShown ? _briefMessageText.Text : _heldMessageOwnership.IsHeld ? _heldMessageText.Text : string.Empty;

    /// <summary>Shows text above the cursor on owner's behalf, taking the label over from whoever showed it before.</summary>
    public void ShowLabel(object owner, FormattedText text)
    {
        _labelOwnership.Take(owner);
        _labelText = text;
    }

    /// <summary>Hides the label if owner is the one showing it; nothing happens otherwise.</summary>
    public void HideLabel(object owner) => _labelOwnership.TryRelease(owner);

    /// <summary>The label showing now, or empty -- for tests.</summary>
    public string ShownLabelText => _labelOwnership.IsHeld ? _labelText.Text : string.Empty;

    public void Initialize(Window hostWindow) => _hostWindow = hostWindow;

    public void Update(GameTime gameTime)
    {
        if (IsBriefMessageShown)
        {
            _briefMessageRemainingFrames--;
        }
    }

    public void DrawContent(GameTime gameTime)
    {
        DrawMessage();
        DrawLabel();
    }

    private void DrawMessage()
    {
        if (!IsBriefMessageShown && !_heldMessageOwnership.IsHeld)
        {
            return;
        }

        var text = IsBriefMessageShown ? _briefMessageText : _heldMessageText;
        var alpha = IsBriefMessageShown && _briefMessageRemainingFrames < FadeFrames ? (float)_briefMessageRemainingFrames / FadeFrames : 1f;
        var cursor = pointerState.CursorPosition;
        var position = _hostWindow.ToContentLocal(new Vector2(cursor.X, cursor.Y)) + MessageOffset;
        DrawText(_messageFontMeasurer, LayOut(_messageLayout, _messageFontMeasurer, text), position, alpha, isOutlined: true);
    }

    private void DrawLabel()
    {
        if (!_labelOwnership.IsHeld || _labelText.IsEmpty)
        {
            return;
        }

        var labelLayout = LayOut(_labelLayout, _labelFontMeasurer, _labelText);
        var backgroundSize = new Vector2(labelLayout.DrawnWidth, labelLayout.Height) + LabelTextPadding * 2;
        var cursor = pointerState.CursorPosition;
        var screenPosition = new Vector2(cursor.X - backgroundSize.X / 2f, cursor.Y - LabelGapAboveCursor - backgroundSize.Y);
        screenPosition = RectangleClamp.ClampInside(screenPosition, backgroundSize, _hostWindow.Render.ScreenSize);

        var position = _hostWindow.ToContentLocal(screenPosition);
        var background = new Rectangle((int)position.X, (int)position.Y, (int)backgroundSize.X, (int)backgroundSize.Y);
        _hostWindow.Render.Batch.FillRectangle(background, WindowPalette.PanelBackgroundColor);
        DrawText(_labelFontMeasurer, labelLayout, position + LabelTextPadding, alphaMultiplier: 1f, isOutlined: false);
    }

    /// <summary>Lays text out, breaking lines only where it does.</summary>
    private static TextLayout LayOut(TextLayoutCache textLayoutCache, FontStashTextMeasurer fontMeasurer, FormattedText text) =>
        textLayoutCache.Get(fontMeasurer, text, float.PositiveInfinity, TextLayoutMode.WrapHyphenated);

    private void DrawText(FontStashTextMeasurer fontMeasurer, TextLayout textLayout, Vector2 position, float alphaMultiplier, bool isOutlined) =>
        TextLayoutRenderer.Draw(_hostWindow.Render.Batch, fontMeasurer, _hostWindow.Services.TextColors, _hostWindow.Services.SpriteSheetService, textLayout, position, TextColor, isOutlined, alphaMultiplier);
}
