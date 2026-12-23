using Engine.Text;
using Microsoft.Xna.Framework;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI.Folders;

/// <summary>A folder's heading in a FolderedList: whether it is open, its name, cut short with "..." when it doesn't fit, and how many items it holds.</summary>
/// <remarks>It only shows: its FolderedList opens and closes the folder when it is clicked.</remarks>
public sealed class ListFolderHeader(ElementServices services) : Element(services)
{
    public const float Height = 24f;

    private const float SideInset = 5f;
    private const float MarkerWidth = 14f;
    private const float CountGap = 6f;
    private const string OpenMarker = "-";
    private const string ClosedMarker = "+";

    private Label _name = null!;

    /// <summary>The folder this heads.</summary>
    public ListFolder Folder { get; private set; } = null!;

    public bool IsOpen { get; private set; }

    /// <summary>The count as shown: "(62)", or "(4 of 62)" while the list is narrowed.</summary>
    public FormattedText CountText { get; private set; }

    /// <summary>The name as drawn, cut short when it doesn't fit.</summary>
    public FormattedText ShownName => _name.ShownText;

    /// <summary>Makes a heading width wide for folder; added to parent by the caller.</summary>
    /// <param name="matchingCount">How many of the folder's items a narrowed list lists; null when nothing narrows it.</param>
    internal static ListFolderHeader Create(ElementPoolService elementPool, Element parent, float width, ListFolder folder, bool isOpen, int itemCount, int? matchingCount)
    {
        var size = new Vector2(width, Height);
        var header = elementPool.CreateElement<ListFolderHeader>(parent, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Horizontal, ChildCrossAlignment = ChildCrossAlignment.Center },
            Layout = new ElementLayoutOptions { Size = size, MinimumSize = size, MaximumSize = size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = WindowPalette.ControlBackground },
        });
        header.ContentPadding = new Vector2(SideInset, 0f);
        header.Folder = folder;
        header.IsOpen = isOpen;
        header.CountText = matchingCount is { } matching ? $"({matching} of {itemCount})" : $"({itemCount})";

        header.AddLabel(isOpen ? OpenMarker : ClosedMarker, new ElementLayoutOptions { Size = new Vector2(MarkerWidth, Height), DisplayMode = ElementDisplayMode.Fixed });
        header._name = header.AddLabel(folder.Name, new ElementLayoutOptions { FillsRemaining = true, SpacingAfter = CountGap });
        header._name.ShowsFullTextWhenCut = true;
        header.AddLabel(header.CountText, new ElementLayoutOptions());
        return header;
    }

    private Label AddLabel(FormattedText text, ElementLayoutOptions layout)
    {
        var label = ElementPoolService.CreateElement<Label>(this, new ElementOptions
        {
            Layout = layout,
            Text = new TextOptions { Text = text, TextColor = WindowPalette.ControlLabelTextColor },
        });
        AddChild(label);
        return label;
    }
}
