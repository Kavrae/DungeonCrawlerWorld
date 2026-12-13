using Microsoft.Xna.Framework;
using UIEngine;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Workshop;

/// <summary>Shows a WorkshopQuestion as a modal dialog: its message over a scrolling list of its items, then OK (the default) and Cancel.</summary>
public static class WorkshopQuestionDialog
{
    private const float Width = 480f;
    private const float MessageHeight = 48f;
    private const float ListGap = 6f;
    private const float ItemHeight = 18f;
    private const float ListPadding = 8f;
    private const int ItemsShownBeforeScrolling = 10;

    public const string ConfirmLabel = "OK";
    public const string CancelLabel = "Cancel";

    /// <summary>Asks question over screenBounds: OK runs its Confirm and hands confirmed the status it returns; Cancel, Escape or the close button run cancelled.</summary>
    public static ModalDialog Ask(ElementPoolService elementPoolService, UiLayerStack layers, Rectangle screenBounds, WorkshopQuestion question, Action<string> confirmed, Action cancelled)
    {
        var listHeight = Math.Min(question.Items.Count, ItemsShownBeforeScrolling) * ItemHeight + ListPadding;
        return ModalDialog.Show(elementPoolService, layers, screenBounds, new ModalDialogRequest(question.Title,
            [
                new DialogButton(ConfirmLabel, () =>
                {
                    question.Answered?.Invoke();
                    confirmed(question.Confirm());
                }),
                new DialogButton(CancelLabel, () =>
                {
                    question.Answered?.Invoke();
                    cancelled();
                }),
            ], CancelButtonIndex: 1)
        {
            DefaultButtonIndex = 0,
            BodySize = new Vector2(Width, MessageHeight + ListGap + listHeight),
            FillBody = body =>
            {
                var message = elementPoolService.CreateElement<TextWindow>(body, new ElementOptions
                {
                    Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(Width, MessageHeight), DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
                    Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
                    Text = new TextOptions { Text = question.Message, TextColor = WindowPalette.BodyTextColor },
                });
                body.AddChild(message);

                var list = elementPoolService.CreateElement<TextWindow>(body, new ElementOptions
                {
                    Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0f, MessageHeight + ListGap), Size = new Vector2(Width, listHeight), DisplayMode = ElementDisplayMode.Fixed },
                    Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = false, CanUserFocus = false, CanUserScrollVertical = true },
                    Content = new ElementContentOptions { ContentColor = WindowPalette.EditableControlBackground },
                    Text = new TextOptions { Text = string.Join("\n", question.Items), TextColor = WindowPalette.BodyTextColor },
                });
                body.AddChild(list);
            },
        });
    }
}
