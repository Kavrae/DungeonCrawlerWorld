using Engine.Text;
using Microsoft.Xna.Framework;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI;

/// <summary>What a text entry dialog asks: its title, a line saying what the text is for, the text it starts with, and the label of the button that keeps the text (Save when null).</summary>
public sealed record TextEntryRequest(FormattedText Title, FormattedText Prompt, string InitialText = "", FormattedText? SaveLabel = null)
{
    /// <summary>One line of text, a name say, rather than several.</summary>
    public bool IsSingleLine { get; init; }

    /// <summary>Why the text can't be saved, or null when it can; null for text that is always allowed.</summary>
    /// <remarks>Save is disabled while there is a problem, and Enter does nothing; asked again as Save is chosen, since the answer may have changed with the text the same. The problem is shown once the user has typed, never over the text the dialog opened with.</remarks>
    public Func<string, FormattedText?>? ProblemOf { get; init; }
}

/// <summary>
/// A modal dialog that takes text: a prompt over a text box, of several lines (Enter saves, Shift+Enter starts a new line)
/// or one, then Save and Cancel. Save hands over the text as typed, empty included unless the request refuses it; Cancel,
/// Escape or the close button hand over nothing.
/// </summary>
/// <remarks>
/// A box of several lines starts two lines tall and the dialog grows with it as lines are added, up to MaximumBoxHeight,
/// past which the box scrolls. Knows nothing of what the text is for: notes, comments or names are its callers'.
/// </remarks>
public static class TextEntryDialog
{
    private const float Width = 420f;
    private const float PromptHeight = 22f;
    private const float PromptGap = 4f;
    private const float MaximumBoxHeight = 320f;
    private const float StartingBoxHeight = 48f;
    private const float SingleLineBoxHeight = 26f;
    private const float ProblemHeight = 22f;

    /// <summary>Opens the dialog over screenBounds and returns its text box, for the caller to focus; saved gets the text when Save is chosen, cancelled runs otherwise.</summary>
    public static TextBox Show(ElementPoolService elementPoolService, UiLayerStack layers, Rectangle screenBounds, TextEntryRequest request, Action<string> saved, Action? cancelled = null)
    {
        TextBox? box = null;
        Label? problemLabel = null;
        Func<bool>? canSave = null;
        var startingBoxHeight = request.IsSingleLine ? SingleLineBoxHeight : StartingBoxHeight;
        var problemSpace = request.ProblemOf is null ? 0f : ProblemHeight;
        var dialog = ModalDialog.Show(elementPoolService, layers, screenBounds, new ModalDialogRequest(request.Title,
            [
                new DialogButton(request.SaveLabel ?? "Save", () => saved(box?.OriginalText ?? request.InitialText)) { CanChoose = () => canSave?.Invoke() ?? true },
                new DialogButton("Cancel", () => cancelled?.Invoke()),
            ], CancelButtonIndex: 1)
        {
            BodySize = new Vector2(Width, PromptHeight + PromptGap + startingBoxHeight + problemSpace),
            FillBody = body =>
            {
                body.AddChild(CreateLabel(elementPoolService, body, Vector2.Zero, PromptHeight, request.Prompt, WindowPalette.ControlLabelTextColor));

                box = elementPoolService.CreateElement<TextBox>(body, new ElementOptions
                {
                    Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0f, PromptHeight + PromptGap), Size = new Vector2(Width, startingBoxHeight), MaximumSize = new Vector2(Width, MaximumBoxHeight), DisplayMode = ElementDisplayMode.Fixed },
                    Chrome = new ElementChromeOptions { ShowBorder = true, CanUserScrollVertical = !request.IsSingleLine },
                    Content = new ElementContentOptions { ContentColor = WindowPalette.EditableControlBackground },
                    Text = new TextOptions { TextColor = WindowPalette.BodyTextColor, Multiline = !request.IsSingleLine },
                });
                body.AddChild(box);
                box.SetText(request.InitialText);

                if (request.ProblemOf is not null)
                {
                    problemLabel = CreateLabel(elementPoolService, body, new Vector2(0f, PromptHeight + PromptGap + startingBoxHeight), ProblemHeight, FormattedText.Empty, WindowPalette.ProblemTextColor);
                    problemLabel.ShowsFullTextWhenCut = true;
                    body.AddChild(problemLabel);
                }
            },
        });

        var shown = box!;
        canSave = () => CheckText(showsProblem: true);
        FitDialog();
        CheckText(showsProblem: false);
        shown.TextChanged += _ =>
        {
            FitDialog();
            CheckText(showsProblem: true);
        };
        shown.TextSubmitted += _ =>
        {
            if (request.ProblemOf?.Invoke(shown.OriginalText) is null)
            {
                dialog.Choose(0);
            }
        };
        return shown;

        void FitDialog()
        {
            var boxBottom = PromptHeight + PromptGap + shown.CurrentSize.Y;
            problemLabel?.SetRelativePosition(new Vector2(0f, boxBottom));
            dialog.SetBodyHeight(boxBottom + problemSpace);
        }

        bool CheckText(bool showsProblem)
        {
            var problem = request.ProblemOf?.Invoke(shown.OriginalText);
            dialog.Buttons[0].Enabled = problem is null;
            problemLabel?.SetText(showsProblem && problem is { } text ? text : FormattedText.Empty);
            return problem is null;
        }
    }

    private static Label CreateLabel(ElementPoolService elementPoolService, Window body, Vector2 position, float height, FormattedText text, Color textColor) =>
        elementPoolService.CreateElement<Label>(body, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = new Vector2(Width, height), DisplayMode = ElementDisplayMode.Fixed },
            Text = new TextOptions { Text = text, TextColor = textColor },
        });
}
