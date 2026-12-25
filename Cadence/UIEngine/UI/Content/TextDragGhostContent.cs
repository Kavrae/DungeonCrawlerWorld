using Engine.Text;
using Microsoft.Xna.Framework;
using UIEngine.Fonts;
using UIEngine.Geometry;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI.Content;

/// <summary>What a content drag carries, as boxed text beside the cursor, while its payload is an ITextDragPayload.</summary>
/// <remarks>Hosted by a zero-size, transparent window in UiLayer.User, as CursorTextContent is.</remarks>
public sealed class TextDragGhostContent(PointerState pointerState, FontService fontService) : IElementContent
{
    private static readonly Vector2 CursorOffset = new(14, 10);
    private static readonly Vector2 TextPadding = new(5, 3);

    private readonly FontStashTextMeasurer _fontMeasurer = fontService.GetTextMeasurer(fontService.GetFont(FontChrome.DefaultFontSize));
    private readonly TextLayoutCache _textLayout = new();
    private Window _hostWindow = null!;

    /// <summary>The text at the cursor now; null when there is none.</summary>
    public FormattedText? ShownText => pointerState.ContentDrag is { Visible: true, Payload: ITextDragPayload payload } ? payload.DragText : (FormattedText?)null;

    public void Initialize(Window hostWindow) => _hostWindow = hostWindow;

    public void Update(GameTime gameTime) { }

    public void DrawContent(GameTime gameTime)
    {
        if (ShownText is not { } text)
        {
            return;
        }

        var render = _hostWindow.Render;
        var textLayout = _textLayout.Get(_fontMeasurer, text, float.PositiveInfinity, TextLayoutMode.WrapHyphenated);
        var size = new Vector2(textLayout.DrawnWidth, textLayout.Height) + TextPadding * 2;
        var cursor = pointerState.CursorPosition;
        var position = _hostWindow.ToContentLocal(RectangleClamp.ClampInside(new Vector2(cursor.X, cursor.Y) + CursorOffset, size, render.ScreenSize));
        render.Batch.FillRectangle(new Rectangle((int)position.X, (int)position.Y, (int)size.X, (int)size.Y), WindowPalette.PanelBackgroundColor);
        TextLayoutRenderer.Draw(render.Batch, _fontMeasurer, _hostWindow.Services.TextColors, _hostWindow.Services.SpriteSheetService, textLayout, position + TextPadding, WindowPalette.BodyTextColor, alphaMultiplier: 1f);
    }
}
