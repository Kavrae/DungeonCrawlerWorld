using Microsoft.Xna.Framework;
using UIEngine.Rendering;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI.Selection;

/// <summary>The grip at the start of an editable list's row that selects the row, so a click on the row's own content only ever reaches its fields.</summary>
/// <remarks>It only shows and is clicked (Clicked, with InputModifiers): its owner keeps the selection (EditableRowSelection) and tells it what to show.</remarks>
public sealed class RowSelectionHandle(ElementServices services)
    : Element(services)
{
    public const float Width = 14f;

    /// <summary>What a handle's tooltip says.</summary>
    public const string Hint = "Select this row: Ctrl+click adds it, Shift+click selects up to it.\nDelete removes the selected rows, Ctrl+Up and Ctrl+Down move them.";

    private const int GripLineCount = 3;
    private const int GripLineSpacing = 4;
    private const int GripLineInset = 3;

    public bool IsSelected { get; private set; }

    /// <summary>Whether the row is marked as the one the keys move from.</summary>
    public bool ShowsFocus { get; private set; }

    /// <summary>A handle for a row of height, added to parent by the caller.</summary>
    /// <param name="takesFocus">Whether a click focuses the handle itself, for an owner that isn't a control of its own.</param>
    internal static RowSelectionHandle Create(ElementPoolService elementPool, Element parent, float height, bool takesFocus)
    {
        var handle = elementPool.CreateElement<RowSelectionHandle>(parent, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(Width, height), DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = takesFocus },
        });
        handle.TooltipText = Hint;
        return handle;
    }

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        IsSelected = false;
        ShowsFocus = false;
    }

    public void Show(bool isSelected, bool showsFocus)
    {
        IsSelected = isSelected;
        ShowsFocus = showsFocus;
    }

    /// <summary>Tab from a focused handle goes on to the next field.</summary>
    public override bool IsTabStart => Enabled && CanUserFocus;

    protected override bool OnContentClickAction(Point mousePosition) => true;

    protected internal override void AddHighlightsUnderContent(List<ElementHighlight> highlights)
    {
        if (IsSelected)
        {
            highlights.Add(ElementHighlight.Fill(WindowPalette.SelectedRowHandleColor));
        }
        else if (IsPointerOver)
        {
            highlights.Add(ElementHighlight.Fill(WindowPalette.SelectedRowHandleColor * 0.45f));
        }

        if (ShowsFocus)
        {
            highlights.Add(ElementHighlight.Outline(IsSelected ? WindowPalette.ControlLabelTextColor : WindowPalette.FocusAccentColor));
        }
    }

    public override void DrawContent(GameTime gameTime)
    {
        var gripColor = IsSelected ? WindowPalette.SelectedRowHandleGripColor : WindowPalette.GhostText;
        var top = (int)(ContentSize.Y - (GripLineCount - 1) * GripLineSpacing) / 2;
        for (var line = 0; line < GripLineCount; line++)
        {
            Render.Batch.FillRectangle(new Rectangle(GripLineInset, top + line * GripLineSpacing, (int)ContentSize.X - GripLineInset * 2, 1), gripColor);
        }
    }
}
