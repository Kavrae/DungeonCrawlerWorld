using Microsoft.Xna.Framework;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;
using UIEngine.UI.Folders;
using UIEngine.UI.Selection;

namespace Workshop;

/// <summary>The gallery's list in folders: plain names, no records and no undo, as any host's list would be.</summary>
public sealed partial class ControlGalleryTab
{
    private const float FolderedRowTextInset = 6f;

    private static readonly string[] FolderedFruit =
        ["Apple", "Apricot", "Banana", "Blackberry", "Blueberry", "Cherry", "Fig", "Grape", "Lemon", "Lime", "Mango", "Orange", "Peach", "Pear", "Plum", "Raspberry", "A fruit whose name is much too long to fit across the whole of this list"];

    private readonly ListFolders<string> _fruitFolders = new();
    private FolderedList<string, string>? _folderedFruit;

    private void AddFolderedList(ref float y)
    {
        if (_fruitFolders.InNameOrder.Count == 0)
        {
            FillFruitFolders();
        }

        AddCaption(y, "List in folders");
        var size = new Vector2(WideControlWidth, RowHeight * 10);
        var list = _context.UiEngine.ElementPoolService.CreateElement<Window>(_window, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(CaptionWidth, y), Size = size, MaximumSize = size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = false, CanUserFocus = false, CanUserScrollVertical = true },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelContentColor },
        });
        list.ContentPadding = Vector2.Zero;
        _window.AddChild(list);
        y += size.Y + RowGap;

        var selection = new ListSelection<string> { Mode = SelectionMode.Multiple };
        FolderedList<string, string> foldered = null!;
        foldered = new FolderedList<string, string>(_context.UiEngine.ElementPoolService, list, _fruitFolders, static fruit => fruit, (parent, fruit, width, indent) => CreateFruitRow(parent, fruit, width, indent, selection, foldered));
        foldered.SetItems(FolderedFruit);
        selection.Changed += foldered.RefreshRows;
        foldered.HeaderRightClicked += (folderId, position) => OpenMenu(position, MenuFor(foldered).OptionsForHeading(folderId));
        list.OnRightClicked = position => OpenMenu(position, MenuFor(foldered).OptionsForEmptySpace());
        _context.AddContentDropHandler(new FolderedListDragging<string, string>(foldered, _fruitFolders, new FruitFolderEdits(_fruitFolders, _context.Status), static fruit => fruit,
            fruit => selection.IsSelected(fruit) ? [.. selection.Selected] : [fruit],
            static dragged => dragged.Count == 1 ? dragged[0] : $"{dragged.Count} fruits",
            selection.ContextClick));
        _folderedFruit = foldered;
        foldered.Update();
    }

    private void FillFruitFolders()
    {
        var edits = new DirectListFolderEdits<string>(_fruitFolders);
        edits.Create("Berries", ["Blackberry", "Blueberry", "Raspberry"]);
        edits.Create("Citrus", ["Lemon", "Lime", "Orange"]);
        edits.Create("Stone fruit", ["Apricot", "Cherry", "Mango", "Peach", "Plum"]);
    }

    private Element CreateFruitRow(Element parent, string fruit, float width, float indent, ListSelection<string> selection, FolderedList<string, string> foldered)
    {
        var elementPool = _context.UiEngine.ElementPoolService;
        var size = new Vector2(width, RowHeight);
        var row = elementPool.CreateElement<Window>(parent, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Horizontal, ChildCrossAlignment = ChildCrossAlignment.Center, ContentIndent = FolderedRowTextInset + indent },
            Layout = new ElementLayoutOptions { Size = size, MinimumSize = size, MaximumSize = size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = selection.IsSelected(fruit) ? WindowPalette.ListSelectionColor : WindowPalette.PanelContentColor },
        });
        row.ContentPadding = Vector2.Zero;
        var name = elementPool.CreateElement<Label>(row, new ElementOptions
        {
            Layout = new ElementLayoutOptions { FillsRemaining = true, SpacingAfter = FolderedRowTextInset },
            Text = new TextOptions { Text = fruit, TextColor = WindowPalette.BodyTextColor },
        });
        name.ShowsFullTextWhenCut = true;
        row.AddChild(name);

        row.Clicked += clicked => selection.Click(fruit, clicked.InputModifiers, foldered.ShownItems);
        row.OnRightClicked = position =>
        {
            selection.ContextClick(fruit);
            OpenMenu(position, MenuFor(foldered).OptionsForItems([.. selection.Selected]));
        };
        return row;
    }

    private ListFolderMenu<string> MenuFor(FolderedList<string, string> foldered) =>
        new(_fruitFolders, new FruitFolderEdits(_fruitFolders, _context.Status), foldered, (request, saved) => _context.FocusElement(TextEntryDialog.Show(_context.UiEngine.ElementPoolService, _context.Layers, _tabArea, request, saved)));

    private void OpenMenu(Point position, IReadOnlyList<DropdownOption> options) => _context.ContextMenuController.Open(new Vector2(position.X, position.Y), options);

    public void Update(GameTime gameTime) => _folderedFruit?.Update();

    /// <summary>The direct edits, each saying on the status line what it did.</summary>
    private sealed class FruitFolderEdits(ListFolders<string> folders, IWorkshopStatus status) : IListFolderEdits<string>
    {
        private readonly DirectListFolderEdits<string> _edits = new(folders);

        public Guid Create(string name, IReadOnlyList<string> keys)
        {
            var folderId = _edits.Create(name, keys);
            status.Show(keys.Count == 0 ? $"List in folders: made {name}" : $"List in folders: made {name} with {keys.Count} in it");
            return folderId;
        }

        public void Rename(Guid folderId, string name)
        {
            var oldName = folders.Find(folderId)?.Name;
            _edits.Rename(folderId, name);
            status.Show($"List in folders: renamed {oldName} to {name}");
        }

        public void Delete(Guid folderId)
        {
            var (name, count) = (folders.Find(folderId)?.Name, folders.KeysIn(folderId).Count);
            _edits.Delete(folderId);
            status.Show($"List in folders: deleted {name}, {count} now outside folders");
        }

        public void Move(IReadOnlyList<string> keys, Guid? folderId)
        {
            _edits.Move(keys, folderId);
            status.Show($"List in folders: moved {keys.Count} {(folderId is { } id ? $"to {folders.Find(id)?.Name}" : "out of folders")}");
        }
    }
}
