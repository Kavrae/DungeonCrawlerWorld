using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI.ColorPalettes;
using UIEngine.UI.Fields;

namespace UIEngine.UI.Trees;

/// <summary>A search box over a tree of choices, opened under the control whose choices they are.</summary>
/// <remarks>
/// <para>
/// Opened only through Show. It opens above its owner instead when there is more room there, never over it, and moves with
/// it, closing once the owner is scrolled out of sight. A change is reported as it is made. A press outside, the owner
/// included, closes it, as Escape does and, where one can be chosen, choosing; focus inside it then goes back to its owner.
/// </para>
/// <para>
/// Not a menu window unless its owner is in one: it is a list a field opens, so nothing behind it dims.
/// </para>
/// </remarks>
public sealed class TreeChoicePopup(ElementServices services)
    : Window(services), ILightDismissable
{
    public const float RowHeight = FieldRow.RowHeight;

    private const float MinimumWidth = 260f;
    private const float Gap = 4f;
    private const float MinimumTreeHeight = 3 * RowHeight;
    private const string SearchGhostText = "Search";
    private const string NothingFoundText = "Nothing matches the search.";

    private HeldElement _owner;
    private Rectangle _placedForOwner;
    private Rectangle _placedOnScreen;
    private Func<Rectangle> _screenBounds = null!;
    private Label _nothingFound = null!;
    private IReadOnlyList<TreeChoiceNode> _nodes = [];
    private bool _allowsSeveral;
    private IReadOnlyList<int> _chosenAtOpening = [];
    private bool _closesOnUpdate;
    private Func<IReadOnlyList<int>, int>? _countOf;

    public TextBox SearchBox { get; private set; } = null!;

    public TreeView Tree { get; private set; } = null!;

    public bool IsOpen { get; private set; }

    /// <summary>Whether the search left no node to show, which a line in the tree's place then says.</summary>
    public bool ShowsNothingFound => _nothingFound.IsVisible;

    internal override Element FocusTarget => SearchBox;

    public bool CountsAsInside(Element element) => ReferenceEquals(element, this);

    public void Dismiss() => Close();

    /// <summary>Opens nodes under owner, at least as wide as it, its search box ready to be focused.</summary>
    /// <param name="screenBounds">The screen as it is now, asked again while the popup is open.</param>
    /// <param name="chosen">The chosen choices' indices.</param>
    /// <param name="choicesChanged">Given every chosen index after each change.</param>
    /// <param name="countOf">See TreeView.Configure.</param>
    internal static TreeChoicePopup Show(ElementPoolService elementPoolService, UiLayerStack layers, Func<Rectangle> screenBounds, Element owner, IReadOnlyList<TreeChoiceNode> nodes, bool allowsSeveral, IReadOnlyList<int> chosen, Action<IReadOnlyList<int>> choicesChanged, Func<IReadOnlyList<int>, int>? countOf = null)
    {
        var screen = screenBounds();
        var popup = elementPoolService.CreateElement<TreeChoicePopup>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = Vector2.One, MaximumSize = new Vector2(screen.Width, screen.Height), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = false, ShowBorder = true, CanUserClose = true, CanUserFocus = true },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
        });
        popup.ContentPadding = new Vector2(Gap);
        popup._owner = new HeldElement(owner);
        popup._screenBounds = screenBounds;
        popup._nodes = nodes;
        popup._allowsSeveral = allowsSeveral;
        popup._chosenAtOpening = chosen;
        popup._closesOnUpdate = false;
        popup._countOf = countOf;
        popup.IsOpen = true;
        popup.Closed += _ =>
        {
            popup.IsOpen = false;
            popup.GiveFocusBack();
            layers.Remove(UiLayer.DynamicHud, popup);
            layers.CloseLightDismiss(popup);
        };
        popup.Initialize();
        popup.Tree.ChoicesChanged += choicesChanged;
        popup.PlaceBesideOwner(owner);
        layers.Add(UiLayer.DynamicHud, popup);
        layers.OpenLightDismiss(popup);
        return popup;
    }

    /// <summary>Shows chosen as what is chosen, reporting nothing: the owner's data changed.</summary>
    public void SetChosen(IReadOnlyList<int> chosen) => Tree.SetChosen(chosen);

    /// <summary>Counts every row again: what is counted changed.</summary>
    public void RefreshCounts() => Tree.RefreshCounts();

    /// <summary>Closes because the owner is closing, so focus isn't given back to it.</summary>
    internal void CloseWithOwner()
    {
        _owner = default;
        Close();
    }

    public override void Initialize()
    {
        base.Initialize();

        var owner = _owner.Current!;
        var bounds = _screenBounds();
        var frame = CurrentSize - ContentSize;
        var roomBeside = System.Math.Max(bounds.Bottom - owner.Rectangle.Bottom, owner.Rectangle.Top - bounds.Top);
        var treeTop = RowHeight + Gap;
        var tallestTree = System.Math.Max(MinimumTreeHeight, System.Math.Min(DropdownField.ListMaximumHeight, roomBeside - frame.Y - treeTop));
        SetSize(new Vector2(System.Math.Max(MinimumWidth, owner.Rectangle.Width), treeTop + tallestTree + frame.Y));

        AddSearchBox();
        Tree = ElementPoolService.CreateElement<TreeView>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0f, treeTop), Size = new Vector2(ContentSize.X, tallestTree), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = false, ShowBorder = true },
            Content = new ElementContentOptions { ContentColor = WindowPalette.EditableControlBackground },
        });
        Tree.Configure(_nodes, _allowsSeveral, _chosenAtOpening, WindowPalette.BodyTextColor, RowHeight, _countOf);
        Tree.ChoicePressed += () => _closesOnUpdate = !_allowsSeveral;
        AddChild(Tree);
        FitHeightToTree(treeTop, tallestTree, frame.Y);

        _nothingFound = ElementPoolService.CreateElement<Label>(this, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(Gap, treeTop), Size = new Vector2(ContentSize.X - 2 * Gap, RowHeight), DisplayMode = ElementDisplayMode.Fixed, IsVisible = false },
            Text = new TextOptions { Text = NothingFoundText, TextColor = WindowPalette.GhostTextOnLightColor },
        });
        AddChild(_nothingFound);
    }

    /// <remarks>A choice closes the popup here, on the update after its press, never inside it: the press is still running in one of its rows.</remarks>
    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        if (_closesOnUpdate || _owner.Current is not { } owner || !IsInSight(owner))
        {
            Close();
            return;
        }

        if (owner.Rectangle != _placedForOwner || _screenBounds() != _placedOnScreen)
        {
            PlaceBesideOwner(owner);
        }
    }

    /// <summary>The search box, alone in a holder: Enter in a text box moves focus to its next sibling, where the same press would then choose a row.</summary>
    private void AddSearchBox()
    {
        var size = new Vector2(ContentSize.X, RowHeight);
        var holder = ElementPoolService.CreateElement<Window>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = size, DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
        });
        holder.ContentPadding = Vector2.Zero;
        AddChild(holder);
        SearchBox = ElementPoolService.CreateElement<TextBox>(holder, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true },
            Content = new ElementContentOptions { ContentColor = WindowPalette.EditableControlBackground },
            Text = new TextOptions { TextColor = WindowPalette.BodyTextColor },
        });
        SearchBox.GhostText = SearchGhostText;
        SearchBox.GhostTextColor = WindowPalette.GhostTextOnLightColor;
        SearchBox.TextChanged += Search;
        SearchBox.OnKeyPressed = MoveToTree;
        holder.AddChild(SearchBox);
    }

    private void Search(string text)
    {
        Tree.SetSearchText(text.Trim());
        _nothingFound.IsVisible = Tree.ShownNodes.Count == 0;
    }

    private bool MoveToTree(Keys key)
    {
        if (key != Keys.Down || Tree.TabStopIndex < 0)
        {
            return false;
        }

        SearchBox.PassFocusTo(Tree);
        return true;
    }

    /// <summary>Shrinks the tree and the popup to the rows when they all fit; the height then stays, however a search narrows them.</summary>
    private void FitHeightToTree(float treeTop, float tallestTree, float frameHeight)
    {
        var wholeTree = _nodes.Count * RowHeight + (Tree.CurrentSize.Y - Tree.ContentSize.Y);
        if (wholeTree >= tallestTree)
        {
            return;
        }

        Tree.SetSize(new Vector2(Tree.CurrentSize.X, wholeTree));
        SetSize(new Vector2(CurrentSize.X, treeTop + wholeTree + frameHeight));
    }

    private void PlaceBesideOwner(Element owner)
    {
        _placedForOwner = owner.Rectangle;
        _placedOnScreen = _screenBounds();
        SetRelativePosition(DropdownController.PlaceBelow(owner.Rectangle, CurrentSize, _placedOnScreen));
    }

    private void GiveFocusBack()
    {
        if (_owner.Current is not { } owner)
        {
            return;
        }

        if (SearchBox.IsFocused)
        {
            SearchBox.PassFocusTo(owner);
        }
        else
        {
            Tree.PassFocusOutTo(owner);
        }
    }

    /// <summary>Whether element is shown and not scrolled wholly out of anything holding it.</summary>
    private static bool IsInSight(Element element)
    {
        for (var ancestor = element; ancestor is not null; ancestor = ancestor.ParentElement)
        {
            var isScrolledOut = ancestor != element && (ancestor.CanUserScrollVertical || ancestor.CanUserScrollHorizontal) && !ancestor.ContentRectangle.Intersects(element.Rectangle);
            if (!ancestor.IsVisible || isScrolledOut)
            {
                return false;
            }
        }

        return true;
    }
}
