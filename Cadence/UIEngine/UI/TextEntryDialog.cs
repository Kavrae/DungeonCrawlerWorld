using Engine.Text;
using Microsoft.Xna.Framework;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI;

/// <summary>What a text entry dialog asks: its title, a line saying what the text is for, the text it starts with, and the label of the button that keeps the text (Save when null).</summary>
public sealed record TextEntryRequest(FormattedText Title, FormattedText Prompt, string InitialText = "", FormattedText? SaveLabel = null);

/// <summary>
/// A modal dialog that takes a few lines of text: a prompt over a multi-line text box (Enter saves, Shift+Enter starts a
/// new line), then Save and Cancel. Save hands over the text as typed, empty included; Cancel, Escape or the close button
/// hand over nothing.
/// </summary>
/// <remarks>
/// The box starts two lines tall and the dialog grows with it as lines are added, up to MaximumBoxHeight, past which the
/// box scrolls. Knows nothing of what the text is for: notes, comments or names are its callers'.
/// </remarks>
public static class TextEntryDialog
{
    private const float Width = 420f;
    private const float PromptHeight = 22f;
    private const float PromptGap = 4f;
    private const float MaximumBoxHeight = 320f;
    private const float StartingBoxHeight = 48f;

    /// <summary>Opens the dialog over screenBounds and returns its text box, for the caller to focus; saved gets the text when Save is chosen, cancelled runs otherwise.</summary>
    public static TextBox Show(ElementPoolService elementPoolService, UiLayerStack layers, Rectangle screenBounds, TextEntryRequest request, Action<string> saved, Action? cancelled = null)
    {
        TextBox? box = null;
        var dialog = ModalDialog.Show(elementPoolService, layers, screenBounds, new ModalDialogRequest(request.Title,
            [
                new DialogButton(request.SaveLabel ?? "Save", () => saved(box?.OriginalText ?? request.InitialText)),
                new DialogButton("Cancel", () => cancelled?.Invoke()),
            ], CancelButtonIndex: 1)
        {
            BodySize = new Vector2(Width, PromptHeight + PromptGap + StartingBoxHeight),
            FillBody = body =>
            {
                var prompt = elementPoolService.CreateElement<Label>(body, new ElementOptions
                {
                    Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(Width, PromptHeight), DisplayMode = ElementDisplayMode.Fixed },
                    Text = new TextOptions { Text = request.Prompt, TextColor = WindowPalette.ControlLabelTextColor },
                });
                body.AddChild(prompt);

                box = elementPoolService.CreateElement<TextBox>(body, new ElementOptions
                {
                    Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0f, PromptHeight + PromptGap), Size = new Vector2(Width, StartingBoxHeight), MaximumSize = new Vector2(Width, MaximumBoxHeight), DisplayMode = ElementDisplayMode.Fixed },
                    Chrome = new ElementChromeOptions { ShowBorder = true, CanUserScrollVertical = true },
                    Content = new ElementContentOptions { ContentColor = WindowPalette.EditableControlBackground },
                    Text = new TextOptions { TextColor = WindowPalette.BodyTextColor, Multiline = true },
                });
                body.AddChild(box);
                box.SetText(request.InitialText);
            },
        });

        var shown = box!;
        dialog.SetBodyHeight(BodyHeightFor(shown));
        shown.TextChanged += _ => dialog.SetBodyHeight(BodyHeightFor(shown));
        shown.TextSubmitted += _ => dialog.Choose(0);
        return shown;
    }

    private static float BodyHeightFor(TextBox box) => PromptHeight + PromptGap + box.CurrentSize.Y;
}
