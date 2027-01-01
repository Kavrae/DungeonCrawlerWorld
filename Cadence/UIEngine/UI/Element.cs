using Engine.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using System.Diagnostics;
using UIEngine.Fonts;
using UIEngine.Geometry;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI;

/// <summary>
/// The common base every interactive UI box derives from -- hierarchy, geometry/sizing,
/// border, glow, focus, click hit-testing, scrolling, input routing, and a generic header
/// region (reserved space above content, always drawn regardless of Minimized state when
/// ShowHeaderWhenMinimized). Window is Element plus a *text* header (title bar: text, buttons,
/// colors), pluggable IWindowContent, and close/minimize chrome. Folder is Element plus an
/// *icon* header -- see Folder.DrawHeader/OnHeaderClickAction -- with no need for any of
/// Window's title-text/content-hosting/chrome-behavior machinery. Button is Element plus a
/// single filled+bordered region with centered text, reusing Element's own geometry/border/
/// content state directly rather than a parallel copy (see Button.cs).
/// </summary>
public class Element(ElementServices services)
{
    /// <summary>The services this element was built with.</summary>
    public ElementServices Services { get; } = services;

    /// <summary>The fonts this element measures and draws text with.</summary>
    /// <remarks>Public so chrome behaviors (IChromeBehavior), which live outside the element hierarchy, can build a title Button through the host's pool.</remarks>
    public FontService FontService => Services.FontService;

    /// <summary>The pool this element creates its children through.</summary>
    /// <remarks>Public for the same reason as FontService.</remarks>
    public ElementPoolService ElementPoolService => Services.ElementPoolService;

    /// <summary>What this element draws with: the device, the batch, the unit rectangle and the render-state stack.</summary>
    /// <remarks>Public so content an element hosts (IElementContent) draws through its host's.</remarks>
    public UiRenderService Render => Services.RenderService;

    public Guid ElementId { get; } = Guid.NewGuid();

    /// <summary>Raised once the element has completed its initial setup.</summary>
    public event Action<Element>? Opened;

    /// <summary>Raised when the element is closed (before it's returned to ElementPoolService's pool).</summary>
    public event Action<Element>? Closed;

    /// <summary>
    /// Raised when the element's current size actually changes. Fires during the Measure
    /// pass, which runs across the whole subtree before Arrange (see Measure/Arrange) --
    /// so every node's Resized fires before any node's Moved, not interleaved node-by-node
    /// the way they were before the two-pass split.
    /// </summary>
    public event Action<Element>? Resized;

    /// <summary>Raised when ContentSize actually changes, including when a scrollbar gutter appears or disappears without the element itself resizing.</summary>
    /// <remarks>Fires at the end of Measure, after Resized. A consumer that lays children out from ContentSize (e.g. a grid choosing its column count) should listen to this rather than Resized.</remarks>
    public event Action<Element>? ContentResized;

    /// <summary>Raised when the element's absolute screen position actually changes.</summary>
    public event Action<Element>? Moved;

    /// <summary>Raised as the user lets go of a drag that moved or resized this element, with what the drag changed; never for a change code makes.</summary>
    public event Action<Element, PlacementChange>? PlacedByUser;

    /// <summary>Raises PlacedByUser: UiInputController's, as the drag ends.</summary>
    internal void NotifyPlacedByUser(PlacementChange change) => PlacedByUser?.Invoke(this, change);

    /// <summary>
    /// Raised whenever this element's content area is clicked, after OnContentClickAction
    /// (so subclass overrides like TextWindow's own click handling still run
    /// first). Fired from HandleContentClick directly, not from the virtual
    /// OnContentClickAction, so subclasses that override it without calling base still raise
    /// this -- letting external code react to a click without
    /// needing a dedicated Window subclass just to hook one in.
    /// </summary>
    public event Action<Element>? Clicked;

    /// <summary>Raised when this element's content area is double-clicked, after OnContentDoubleClickAction, in place of a second Clicked.</summary>
    /// <remarks>The first click of the pair has already raised Clicked (UiInputController never holds a click back), so an element that takes double-clicks makes its single click harmless as the first half of one.</remarks>
    public event Action<Element>? DoubleClicked;

    /// <summary>How many times this element has gone back to its pool, counted by ElementPoolService.CloseElement for every element a close reaches, children included.</summary>
    /// <remarks>Tells a pooled instance's later use from the one something remembered (UiInputController's double-click candidate) -- Closed can't, since it fires only for the element Close was called on.</remarks>
    internal int PoolReturnCount { get; set; }

    /// <summary>
    /// Raised whenever this window's WindowDisplayMode actually changes, regardless of what
    /// triggered it -- not just its own chrome buttons. Lets external code (e.g. a future
    /// "minimize all" action, or a chrome behavior reacting to a mode it didn't itself set)
    /// react to the change without needing to be the one that called SetWindowDisplayMode.
    /// </summary>
    public event Action<Element>? DisplayModeChanged;

    /// <summary>Raised by a window that can't move focus itself (e.g. a TextBox submitting via Enter) to ask UiInputController to move it elsewhere -- see UiInputController.SetFocus, which subscribes/unsubscribes this the same way it does Closed.</summary>
    public event Action<Element>? FocusRequested;

    /// <summary>Events can only be raised from their declaring class, so subclasses (e.g. TextBox) go through this instead of invoking FocusRequested directly.</summary>
    protected void RequestFocus(Element targetElement) => FocusRequested?.Invoke(targetElement);

    /// <summary>RequestFocus, asked by what holds this element rather than by the element itself; nothing unless this element has focus.</summary>
    public void PassFocusTo(Element targetElement) => RequestFocus(targetElement);

    /*========Hierarchy========*/
    protected Element? _parent;
    public Element? ParentElement => _parent;

    /// <summary>The top-level ancestor of this element; itself when it has no parent.</summary>
    public Element RootElement
    {
        get
        {
            var rootElement = this;
            while (rootElement._parent is not null)
            {
                rootElement = rootElement._parent;
            }

            return rootElement;
        }
    }

    /// <summary>This element, or the nearest ancestor, that matches holds for; null when none does.</summary>
    /// <remarks>How an input is offered up the tree: to what was hit, then to each ancestor until one takes it. matches should be a static lambda, with what it needs passed as state.</remarks>
    public Element? FirstSelfOrAncestor<TState>(TState state, Func<Element, TState, bool> matches)
    {
        for (var candidate = this; candidate is not null; candidate = candidate._parent)
        {
            if (matches(candidate, state))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Scrolls vertically, as little as it takes, so the span from top to bottom of this element's content is in view.</summary>
    /// <param name="top">The span's top, in content coordinates before scrolling.</param>
    /// <param name="bottom">The span's bottom, in the same coordinates.</param>
    /// <param name="pinnedTopHeight">The height of anything drawn fixed over the top of the content (a list's header row), which the span must clear.</param>
    public void ScrollIntoView(float top, float bottom, float pinnedTopHeight = 0f)
    {
        if (top - pinnedTopHeight < _scrollOffset.Y)
        {
            ScrollTo(new Vector2(_scrollOffset.X, top - pinnedTopHeight));
            return;
        }

        if (bottom > _scrollOffset.Y + _contentState.Size.Y)
        {
            ScrollTo(new Vector2(_scrollOffset.X, bottom - _contentState.Size.Y));
        }
    }

    protected bool _canContainChildren;
    public bool CanContainChildren => _canContainChildren;

    protected ChildElementTileMode _childrenTileMode;
    public ChildElementTileMode ChildElementTileMode => _childrenTileMode;

    private float _childGap;

    /// <summary>The space between each pair of tiled children, on top of each one's own SpacingAfter.</summary>
    public float ChildGap => _childGap;

    private ChildCrossAlignment _childCrossAlignment;

    /// <summary>Whether a child marked FillsRemaining was ever added since Build, so a parent without one never looks for it.</summary>
    private bool _hasAddedFillsRemainingChild;

    /// <summary>Where tiled children sit across the tiling axis.</summary>
    public ChildCrossAlignment ChildCrossAlignment => _childCrossAlignment;

    /// <summary>Whether this element takes the main-axis space its tiled parent's other children leave.</summary>
    public bool FillsRemaining => _geometry.FillsRemaining;

    private float _contentIndent;

    /// <summary>Space at the start of the tiling axis before everything this element shows -- what it draws itself (a toggle's checkbox) and its tiled children alike; none unless set.</summary>
    public float ContentIndent => _contentIndent;

    /// <summary>Space at the start of the tiling axis this element keeps for what it draws itself before its tiled children (a toggle's checkbox), after ContentIndent; none by default.</summary>
    protected virtual float LeadingTileInset => 0f;

    /// <summary>Space at the end of the tiling axis this element keeps for what it draws itself after its tiled children (a dropdown's arrow), which a filler never grows into; none by default.</summary>
    protected virtual float TrailingTileInset => 0f;

    /// <summary>Where the first tiled child starts on the tiling axis: past ContentIndent and LeadingTileInset.</summary>
    private float FirstTileOffset => _contentIndent + LeadingTileInset;

    protected List<Element> _children = [];
    public IReadOnlyList<Element> ChildElements => _children;

    /// <summary>
    /// Position/size/display-mode bookkeeping grouped into one object -- see
    /// ElementGeometryState -- rather than several independent fields, so a future
    /// WindowMoveBehavior/WindowResizeBehavior (attached the same way CloseBehavior is)
    /// has a single cohesive surface to read/mutate instead of reaching into many.
    /// </summary>
    private protected readonly ElementGeometryState _geometry = new();

    public ElementDisplayMode DisplayMode => _geometry.DisplayMode;
    public ElementDisplayMode PreviousDisplay => _geometry.PreviousDisplayMode;
    public Vector2 AbsolutePosition => _geometry.AbsolutePosition;
    public Vector2 RelativePosition => _geometry.RelativePosition;
    public Vector2 OriginalSize => _geometry.OriginalSize;
    public Vector2 CurrentSize => _geometry.CurrentSize;
    public Vector2 MinimumSize => _geometry.MinimumSize;
    /// <summary>The cap this element's author set, or the screen when none was set.</summary>
    public Vector2 MaximumSize => _geometry.AuthoredMaximumSize ?? Render.ScreenSize;

    /// <summary>The space the last measure offered this element.</summary>
    public Vector2 AvailableSize => _geometry.AvailableSize;

    /// <summary>The largest this element may be now: the smaller of its MaximumSize and the space its parent last offered it.</summary>
    /// <remarks>A root is offered exactly its MaximumSize, so for a root this follows SetMaximumSize and a resized screen before any re-measure.</remarks>
    public Vector2 EffectiveMaximumSize => _parent is null ? MaximumSize : Vector2.Min(MaximumSize, _geometry.AvailableSize);

    public Rectangle Rectangle => _geometry.Rectangle;

    protected bool _isVisible = true;

    /// <summary>Whether this element is drawn, updated and given space in its parent's layout.</summary>
    /// <remarks>A change re-lays out the parent (OnChildLayoutChanged): an invisible child takes no space when tiled or wrapped around, and none of the scroll range. Shown again, the element is measured first, since a measure skips it while hidden.</remarks>
    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            if (_isVisible == value)
            {
                return;
            }

            _isVisible = value;
            MarkTreeChanged();

            if (_parent is null)
            {
                return;
            }

            if (value)
            {
                _hasUnreportedLayoutChange = true;
                MeasureAndArrange();
                return;
            }

            _parent.OnChildLayoutChanged();
        }
    }

    /// <summary>Set when this element was attached or moved since its parent last heard of it, so its next MeasureAndArrange reports it even if its size is unchanged.</summary>
    private bool _hasUnreportedLayoutChange;

    /// <summary>Hides this element as it goes back to its pool, laying out nothing.</summary>
    /// <remarks>Its parent is told once that it left (RemoveChild, or OnChildrenDetached after several), not again for the hiding.</remarks>
    internal void HideForPool()
    {
        if (!_isVisible)
        {
            return;
        }

        _isVisible = false;
        MarkTreeChanged();
    }

    /// <summary>Whether the pointer is over this element or one of its descendants, as UiInputController's hit test last found it -- topmost only, so an element under another window, outside its scrolled viewport or behind menu mode is never over.</summary>
    /// <remarks>Set by UiInputController for the hovered element and every ancestor; not refreshed during a window move, resize or scrollbar drag. Cleared when the element is built from its pool.</remarks>
    public bool IsPointerOver { get; internal set; }

    /// <summary>Where the pointer was when UiInputController last found this element under it; meaningful only while IsPointerOver.</summary>
    public Point PointerOverPosition { get; internal set; }

    /// <summary>Whether Tab stops here: a control the player edits or chooses with, enabled and not read-only. None by default.</summary>
    /// <remarks>Tab from one tab stop moves focus to the next in the same root window, in tree order, skipping labels, disabled and read-only controls and anything hidden.</remarks>
    public virtual bool IsTabStop => false;

    /// <summary>Whether Tab, pressed while this has focus, goes to the tab stop after it (Shift+Tab, before it) rather than to the next window. Every tab stop by default.</summary>
    /// <remarks>Also true of a control a click focuses but Tab skips: a read-only text box, a list.</remarks>
    public virtual bool IsTabStart => IsTabStop;

    /// <summary>Whether this and other are parts of one control Tab stops at once, so Tab from this passes over other.</summary>
    internal virtual bool SharesTabStopWith(Element other) => false;

    /// <summary>What takes focus given to this element: itself, unless it is a group that passes focus to one of its parts.</summary>
    internal virtual Element FocusTarget => this;

    private static readonly BorderThickness FocusIndicatorThickness = BorderThickness.Uniform(new Vector2(2, 2));

    /// <summary>Where the focus border is drawn on screen while this element has focus; null for an element that shows none.</summary>
    protected internal virtual Rectangle? FocusBorderRectangle => null;

    /// <summary>The focus border's colour; WindowPalette.FocusAccentColor unless set. A RadioGroup's is its options'.</summary>
    public Color FocusBorderColor { get; set; }

    /// <summary>The focused control's mark: a border around screenRectangle.</summary>
    private void DrawFocusBorder(Rectangle screenRectangle)
    {
        var (top, bottom, left, right) = BorderThickness.GetEdgeRectangles(screenRectangle, FocusIndicatorThickness);
        BorderRenderer.Draw(Render.Batch, BorderStyle.Flat, FocusBorderColor, top, bottom, left, right);
    }

    /// <summary>Scrolls every scrolling ancestor, as little as it takes on each axis, so this element is in view.</summary>
    /// <remarks>Innermost first; a scroll arranges at once, so each outer ancestor reads where the inner scroll left this element.</remarks>
    public void BringIntoView()
    {
        for (var ancestor = _parent; ancestor is not null; ancestor = ancestor._parent)
        {
            if (ancestor.CanUserScrollVertical)
            {
                var top = AbsolutePosition.Y - ancestor.ContentAbsolutePosition.Y + ancestor.ScrollOffset.Y;
                ancestor.ScrollIntoView(top, top + CurrentSize.Y);
            }

            if (ancestor.CanUserScrollHorizontal)
            {
                var left = AbsolutePosition.X - ancestor.ContentAbsolutePosition.X + ancestor.ScrollOffset.X;
                ancestor.ScrollIntoViewHorizontally(left, left + CurrentSize.X);
            }
        }
    }

    /// <summary>Scrolls the nearest ancestor that scrolls vertically so this element's top is the top of its view, as far as that ancestor can scroll.</summary>
    public void BringToTopOfView()
    {
        for (var ancestor = _parent; ancestor is not null; ancestor = ancestor._parent)
        {
            if (ancestor.CanUserScrollVertical)
            {
                var top = AbsolutePosition.Y - ancestor.ContentAbsolutePosition.Y + ancestor.ScrollOffset.Y;
                ancestor.ScrollTo(new Vector2(ancestor.ScrollOffset.X, top));
                return;
            }
        }
    }

    /// <summary>Scrolls horizontally as little as it takes so the content between left and right is in view, left winning when it can't all fit.</summary>
    public void ScrollIntoViewHorizontally(float left, float right)
    {
        if (left < _scrollOffset.X)
        {
            ScrollTo(new Vector2(left, _scrollOffset.Y));
            return;
        }

        if (right > _scrollOffset.X + _contentState.Size.X)
        {
            ScrollTo(new Vector2(right - _contentState.Size.X, _scrollOffset.Y));
        }
    }

    private static int _treeVersion;

    /// <summary>Changes whenever any element gains or loses a child, changes visibility, or -- while visible -- moves or changes size (RecalculateRectangles) -- UiInputController hit-tests again when it does, so content rebuilt, scrolled or re-laid out under a still mouse is hovered the same frame it would be after a move.</summary>
    internal static int TreeVersion => Volatile.Read(ref _treeVersion);

    private static void MarkTreeChanged() => Interlocked.Increment(ref _treeVersion);

    /// <summary>Whether this element can be found by hit-testing (FindTopmostHit/TryHitTestInteraction) as itself -- defaults to just IsVisible; PressableElement (Button, Toggle) and TextBox override this to also require Enabled, so a disabled one is never hovered or pressed as itself.</summary>
    /// <remarks>A visible, disabled element is still what a press on it lands on: it takes the press and does nothing with it, so the press never reaches what is under it (a heading behind a disabled button).</remarks>
    protected virtual bool IsHitTestable => _isVisible;

    /// <summary>
    /// Free-form consumer-defined association, the same role WPF's FrameworkElement.Tag or
    /// WinForms' Control.Tag plays -- lets a caller mark "this element belongs to/represents X"
    /// without X needing to be this element's own IElementContent (a host window whose content is
    /// driven manually, never assigned via SetContent, so Window.Content alone can't identify it).
    /// Reset to null on Build (see its own doc comment on pooled reuse) so a reused instance never
    /// inherits a stale reference from whatever it was last used for.
    /// </summary>
    public object? Tag { get; set; }

    /// <summary>What a content drop on this element lands on, for an element that isn't an IContentDropTarget itself -- a window whose content is driven manually. Reset on Build.</summary>
    public IContentDropTarget? DropTarget { get; set; }

    /// <summary>What a press on this element picks up, for an element that isn't an IContentDragSource itself -- a list's row, whose list knows what it holds. Reset on Build.</summary>
    public IContentDragSource? DragSource { get; set; }

    protected bool _isTransparent;
    public bool IsTransparent => _isTransparent;

    /// <summary>Whether this element can be used; true from each Build until something disables it.</summary>
    /// <remarks>Element itself does nothing with it: each element decides what being disabled means (a Button, Toggle or TextBox greys itself and is never hit).</remarks>
    public bool Enabled { get; set; } = true;

    private ElementGlow _glow;
    public bool IsGlowing => _glow.IsGlowing;
    public Color GlowColor => _glow.Color;
    public GlowMode GlowMode => _glow.Mode;
    public GlowAnimation GlowAnimation => _glow.Animation;

    /// <summary>Turns the glow (see GlowRenderer) on/off around this window's border -- e.g. a folder with something unread. Drawn before the content background fill/DrawContent/children (see Draw), so an interior-facing mode here would just get painted over -- use SetOverlayGlow instead for a glow that needs to sit on top of content.</summary>
    /// <remarks>A pulse starts when the glow turns on or its animation changes; setting the same glow again leaves it running. RestartGlowPulse starts it over.</remarks>
    public void SetGlow(bool isGlowing, Color? color = null, GlowMode mode = GlowMode.ExteriorFade, GlowAnimation animation = default) =>
        _glow.Set(isGlowing, color, mode, animation);

    /// <summary>Starts the glow's pulse over, from the next draw -- something new arrived while it was already glowing.</summary>
    public void RestartGlowPulse() => _glow.RestartPulse();

    /// <summary>Starts the glow's pulse at presentationTime if it is waiting to start, as Draw does before drawing the glow.</summary>
    public void StartPendingGlowPulseAt(TimeSpan presentationTime) => _glow.StartPendingPulseAt(presentationTime);

    /// <summary>The glow's strength at presentationTime; full while its pulse waits to start.</summary>
    public float GlowStrengthAt(TimeSpan presentationTime) => _glow.StrengthAt(presentationTime);

    /// <summary>A see-through colour drawn over everything this element shows -- a row a drop would land in; null for none. Reset on Build.</summary>
    public Color? OverlayFillColor { get; set; }

    private ElementGlow _overlayGlow;

    /// <summary>Turns a glow drawn over this element's content area on/off, after the content background fill and every child has drawn (see Draw) -- e.g. column panels, where a white InteriorFade vignette needs to sit on top of the dark panel fill and its rows, not get erased by them.</summary>
    /// <remarks>Its pulse starts and restarts as SetGlow's does.</remarks>
    public void SetOverlayGlow(bool isGlowing, Color? color = null, GlowMode mode = GlowMode.InteriorFade, GlowAnimation animation = default) =>
        _overlayGlow.Set(isGlowing, color, mode, animation);

    /// <summary>Starts the overlay glow's pulse over, from the next draw.</summary>
    public void RestartOverlayGlowPulse() => _overlayGlow.RestartPulse();

    /// <summary>Starts the overlay glow's pulse at presentationTime if it is waiting to start, as Draw does before drawing the overlay glow.</summary>
    public void StartPendingOverlayGlowPulseAt(TimeSpan presentationTime) => _overlayGlow.StartPendingPulseAt(presentationTime);

    /// <summary>The overlay glow's strength at presentationTime; full while its pulse waits to start.</summary>
    public float OverlayGlowStrengthAt(TimeSpan presentationTime) => _overlayGlow.StrengthAt(presentationTime);

    /*========Focus========*/
    public event Action<Element>? FocusChanged;

    protected bool _isFocused;

    /// <summary>True while this window holds input focus -- set by UiInputController, not this window itself.</summary>
    public bool IsFocused => _isFocused;

    protected bool _isActiveWindow;

    /// <summary>
    /// True for whichever top-level (root-ancestor) element was most recently clicked into --
    /// distinct from IsFocused, which only tracks keyboard-input routing and often stays false
    /// for an entire window: HandleMousePress skips SetFocus for a button click, and clears focus
    /// to null for a click on any non-focusable content (most rows/cells/columns explicitly opt
    /// out via CanUserFocus = false), so a menu window's own IsFocused rarely reflects "the
    /// window the player is actively working in" the way this does. Set by
    /// UiInputController.RaiseToFront, which (unlike SetFocus) runs unconditionally for every
    /// click that hits anything at all -- e.g. Window uses this (not IsFocused) to decide whether
    /// to show its focus-accent border.
    /// </summary>
    public bool IsActiveWindow => _isActiveWindow;

    internal void SetIsActiveWindow(bool isActiveWindow) => _isActiveWindow = isActiveWindow;

    /*========Header========*/
    /// <summary>
    /// Generic header-region bookkeeping -- see ElementHeaderState's own doc comment. Window's
    /// title text/buttons/colors and Folder's icon are drawn by their own DrawHeader override;
    /// this only holds what the shared Measure/Arrange/Draw/click-routing pipeline needs.
    /// </summary>
    private protected readonly ElementHeaderState _headerState = new();

    public bool ShowHeader => _headerState.ShowHeader;
    public bool ShowHeaderWhenMinimized => _headerState.ShowHeaderWhenMinimized;
    public Vector2 OriginalHeaderSize => _headerState.OriginalSize;
    public Vector2 HeaderSize => _headerState.Size;
    public Vector2 HeaderAbsolutePosition => _headerState.AbsolutePosition;
    public Rectangle HeaderRectangle => _headerState.Rectangle;

    /// <summary>Header height if shown, else zero -- see BorderInset for the analogous border helper.</summary>
    protected float HeaderInsetHeight =>
        _headerState.ShowHeader
            ? _headerState.Size.Y
            : 0;

    /// <summary>Natural width the header needs for its own content, independent of the element's own content area -- e.g. Window measures its title text plus buttons; a header-less Element (or Folder, whose icon never needs more width than its content already provides) keeps the default of zero.</summary>
    protected virtual float MinimumHeaderWidth() => 0f;

    /*========Footer========*/
    /// <summary>
    /// Fixed-height region reserved at the bottom of this element's own (already padded) content
    /// area -- see Window.SetFooterContent, the only setter. Unlike the header, a footer has no
    /// AbsolutePosition/Rectangle/DrawFooter of its own: its content is hosted as an ordinary
    /// child Window (see Window.OnChildrenInitialized), which draws/hit-tests/scrolls-immune
    /// itself through the same pipeline every other child already uses -- there is nothing here
    /// that needs its own header-style escape hatch. Only meaningful for Fixed/Fill display
    /// modes -- RecalculateWrapContentSize's own content-size-from-children scan already includes
    /// the footer host window as an ordinary child, so adding FooterHeight on top the way header
    /// does would double-count it; no current consumer is WrapContent, so this is left
    /// unsupported rather than solved speculatively. Also only correct while this element itself
    /// is not scrollable (CanUserScrollVertical/Horizontal false) -- Draw's children clip
    /// intersects with ContentRectangle, which by construction ends exactly where the footer
    /// begins, so a scrollable element's own footer would be clipped away entirely; neither
    /// current consumer's outer window scrolls itself, only an inner content window does.
    /// </summary>
    public float FooterHeight { get; private protected set; }

    public bool ShowFooter => FooterHeight > 0f;

    /// <summary>Draws this element's header region -- Window's title bar (background/text/buttons) and Folder's icon are both just their own override of this, called from Draw whenever the header is shown (see the ShowHeader/ShowHeaderWhenMinimized gate there). No-op by default. Overrides needing the batch or Texture2D read them from Render rather than taking them as parameters.</summary>
    protected virtual void DrawHeader(GameTime gameTime) { }

    /// <summary>Extra per-frame Initialize work the header needs -- Window initializes its title buttons here. No-op by default.</summary>
    protected virtual void InitializeHeaderExtras() { }

    /// <summary>Extra per-frame Update work the header needs -- Window updates its title buttons here. No-op by default.</summary>
    protected virtual void UpdateHeaderExtras(GameTime gameTime) { }

    /// <summary>Extra per-Arrange work the header needs -- Window re-tiles its title buttons here (see RepositionTitleButtons), since the header's own width can change (e.g. minimizing shrinks it to fit just its text). No-op by default.</summary>
    protected virtual void RecalculateHeaderExtras() { }

    /*========Border========*/
    /// <summary>Border bookkeeping -- see ElementGeometryState's doc comment for the same "grouped, plain fields" rationale.</summary>
    private protected readonly ElementBorderState _border = new();

    public bool ShowBorder => _border.Show;

    /// <summary>
    /// Border thickness on one edge if the border is shown, else zero -- the one source
    /// of truth for how much border eats into title/content space.
    /// </summary>
    protected Vector2 BorderInset =>
        _border.Show
            ? new Vector2(_border.Thickness.Left, _border.Thickness.Top)
            : Vector2.Zero;

    /// <summary>Border thickness on both edges of an axis (e.g. left+right) if shown, else zero.</summary>
    protected Vector2 BorderInsetDoubled =>
        _border.Show
            ? new Vector2(_border.Thickness.Horizontal, _border.Thickness.Vertical)
            : Vector2.Zero;

    /// <summary>
    /// ContentPadding if this element is capable of containing children at all, else zero -- a
    /// leaf element (CanContainChildren false) draws its own self-drawn content flush against its
    /// content edges, unaffected by ContentPadding (see its own doc comment). Gated on
    /// CanContainChildren alone, not "and currently has at least one child" -- a container is
    /// structurally committed to eventually holding padded children the moment it's built that
    /// way, and reading ContentSize/ContentAbsolutePosition while transiently childless (e.g. the
    /// gap between ClearAllChildren and repopulating) must already reflect that, or the first
    /// child added back gets sized/positioned against a stale, wider box than the one it actually
    /// ends up in once its own presence flips the gate.
    /// </summary>
    protected Vector2 ChildContentPadding =>
        _canContainChildren
            ? ContentPadding
            : Vector2.Zero;

    /// <summary>ChildContentPadding on both edges of each axis -- see its own doc comment.</summary>
    protected Vector2 ChildContentPaddingDoubled => ChildContentPadding * 2;

    public Rectangle BorderTopRectangle => _border.TopRectangle;
    public Rectangle BorderBottomRectangle => _border.BottomRectangle;
    public Rectangle BorderLeftRectangle => _border.LeftRectangle;
    public Rectangle BorderRightRectangle => _border.RightRectangle;
    public BorderStyle BorderStyle { get => _border.Style; set => _border.Style = value; }
    public Color BorderColor => _border.Color;

    /// <summary>What the border's alpha is multiplied by; an element that fades as a whole lowers it.</summary>
    protected internal virtual float BorderOpacity => 1f;

    /*========Content========*/
    /// <summary>Content-area bookkeeping (ElementContentState). Named _contentState, not _content, to avoid colliding with the name of Window's own pluggable IElementContent field.</summary>
    private protected readonly ElementContentState _contentState = new();

    public Vector2 ContentAbsolutePosition => _contentState.AbsolutePosition;
    public Vector2 ContentSize => _contentState.Size;
    public Rectangle ContentRectangle => _contentState.Rectangle;
    /// <summary>
    /// Uniform inset between this element's own edges and its children's content area (see
    /// RecalculateAbsolutePositions/RecalculateFillSize) -- also independently used by TextBox/
    /// TextWindow for their own text-wrap-width math, which is unaffected by the has-children
    /// gate below since neither has children. Defaults to the generic Chrome.WindowChrome.Padding
    /// value, not a literal, so a future data-driven theme loader can retune it globally.
    /// </summary>
    public Vector2 ContentPadding { get; set; } = new(WindowChrome.Padding);
    public Color ContentColor => _contentState.BackgroundColor;

    /// <summary>Changes the content background color after creation -- ElementContentOptions.ContentColor only ever sets it once, at CreateElement time; this is for a control that needs its own background to react to later state changes (e.g. GridControl's toggle buttons tinting differently once on).</summary>
    public void SetContentColor(Color color) => _contentState.BackgroundColor = color;

    /// <summary>The colour the content background is filled with: ContentColor, unless a control's state changes how it looks (a disabled text box darkens it).</summary>
    protected virtual Color ContentBackgroundColor => _contentState.BackgroundColor;

    /// <summary>The colour the header is filled with, under what DrawHeader draws; null for no fill. A transparent element's header isn't filled.</summary>
    protected internal virtual Color? HeaderBackgroundColor => null;

    /// <summary>Changes the gap tiled after this element (see RetileChildren) after creation -- ElementLayoutOptions.SpacingAfter only ever sets it once, at CreateElement time; this is for a pooled/reused element whose spacing needs to change later.</summary>
    public void SetSpacingAfter(float spacingAfter) => _geometry.SpacingAfter = spacingAfter;

    /*========User Controls========*/
    public bool CanUserMove { get; set; }
    public bool CanUserResize { get; set; }
    public bool CanUserScrollHorizontal { get; set; }
    public bool CanUserScrollVertical { get; set; }

    /// <summary>Unlike the other CanUserXxx flags (opt-in, default false), this defaults to true -- every window participates in focus unless explicitly opted out.</summary>
    public bool CanUserFocus { get; set; }

    /// <summary>Shown in the shared tooltip once the pointer has rested on this element for HoverActionDelay.Immediate (UiInputController); null shows nothing.</summary>
    /// <exception cref="InvalidOperationException">Set while this element is in the Tooltip layer.</exception>
    public FormattedText? TooltipText
    {
        get => _tooltipText;
        set
        {
            if (value is not null)
            {
                ThrowIfInTooltipLayer("a tooltip of its own");
            }

            _tooltipText = value;
        }
    }

    private FormattedText? _tooltipText;

    /// <summary>The title its tooltip shows above TooltipText, in the tooltip's header; null for none. Shown only while TooltipText is set.</summary>
    public FormattedText? TooltipTitle { get; set; }

    /// <summary>Whether this is a root in UiLayer.Tooltip, set by UiLayerStack; see TooltipContentRule.</summary>
    internal bool IsInTooltipLayer { get; set; }

    /// <param name="addition">What was about to be added, to finish "A tooltip can't have ...".</param>
    private protected void ThrowIfInTooltipLayer(string addition)
    {
        if (IsInTooltipLayer)
        {
            throw new InvalidOperationException($"A tooltip can't have {addition}: it is only to be read.");
        }
    }

    /// <summary>Whether a "*" just after this element's text (TextEndPosition; its top-right corner when it has none) says it has a tooltip, drawn while TooltipText is set.</summary>
    /// <remarks>Opted into per use, for menus and panels where nothing else says a tooltip is there; never on what the player hovers anyway (item grids, the hotbar, the map).</remarks>
    public bool ShowsTooltipIndicator { get; set; }

    /// <summary>The glyph ShowsTooltipIndicator draws.</summary>
    public const string TooltipIndicatorGlyph = "*";

    protected virtual bool RequiresContentViewport => CanUserScrollHorizontal || CanUserScrollVertical;

    /*========Scroll========*/
    private Vector2 _scrollOffset;
    public Vector2 ScrollOffset => _scrollOffset;
    protected Vector2 _maxScrollOffset;
    public Vector2 MaxScrollOffset => _maxScrollOffset;

    /*========Scrollbars========*/
    private protected readonly ElementScrollbarState _scrollbars = new();

    public ScrollbarVisibility ScrollbarVisibility { get => _scrollbars.Visibility; set => _scrollbars.Visibility = value; }
    public bool ShowVerticalScrollbar => _scrollbars.ShowVertical;
    public bool ShowHorizontalScrollbar => _scrollbars.ShowHorizontal;
    public Rectangle VerticalScrollbarTrackRectangle => _scrollbars.VerticalTrackRectangle;
    public Rectangle VerticalScrollbarThumbRectangle => _scrollbars.VerticalThumbRectangle;
    public Rectangle HorizontalScrollbarTrackRectangle => _scrollbars.HorizontalTrackRectangle;
    public Rectangle HorizontalScrollbarThumbRectangle => _scrollbars.HorizontalThumbRectangle;

    /// <summary>Space the shown scrollbars take out of the content area: X for a vertical bar, Y for a horizontal one.</summary>
    public Vector2 ScrollbarGutterSize => new(
        _scrollbars.ShowVertical ? WindowChrome.ScrollbarThickness : 0f,
        _scrollbars.ShowHorizontal ? WindowChrome.ScrollbarThickness : 0f);

    /// <summary>How much larger this element is than its content area on each axis -- border, header, padding, footer and the scrollbars shown -- whatever its current size, so a caller can size it to fit content it knows the size of.</summary>
    public Vector2 ContentInset => BorderInsetDoubled + ChildContentPaddingDoubled + new Vector2(0, HeaderInsetHeight + FooterHeight) + ScrollbarGutterSize;

    /// <summary>Overflow below this many pixels doesn't earn a scrollbar.</summary>
    private const float ScrollbarOverflowThreshold = 0.5f;

    /// <summary>Re-measures Measure may run after the first to settle which bars show -- one per axis.</summary>
    private const int MaximumScrollbarSettlePasses = 2;

    /// <summary>How many of this element's own Measure calls are in progress; a scrollbar change found by a child event while measuring is left to Measure's own settle loop.</summary>
    private int _measureDepth;

    public virtual void Build(Element? parent, ElementOptions options)
    {
        var hierarchy = options.Hierarchy;
        var layout = options.Layout;
        var chrome = options.Chrome;
        var content = options.Content;

        /*========Hierarchy========*/
        _parent = parent;
        _canContainChildren = hierarchy?.CanContainChildren ?? false;
        _childrenTileMode = hierarchy?.ChildrenTileMode ?? ChildElementTileMode.Floating;
        _childGap = hierarchy?.ChildGap ?? 0f;
        _contentIndent = hierarchy?.ContentIndent ?? 0f;
        ContentPadding = new Vector2(WindowChrome.Padding);
        _childCrossAlignment = hierarchy?.ChildCrossAlignment ?? ChildCrossAlignment.Start;
        _hasAddedFillsRemainingChild = false;
        _children = [];

        // Pooled elements must not inherit a stale Tag reference from whatever they were last
        // used for -- see Tag's own doc comment.
        Tag = null;
        DropTarget = null;
        DragSource = null;
        OverlayFillColor = null;
        IsInTooltipLayer = false;
        TooltipText = null;
        TooltipTitle = null;
        ShowsTooltipIndicator = false;
        FocusBorderColor = WindowPalette.FocusAccentColor;

        /*========Display========*/
        _geometry.DisplayMode = layout?.DisplayMode ?? ElementDisplayMode.Fixed;
        _geometry.RelativePosition = layout?.RelativePosition ?? new Vector2();
        _geometry.AbsolutePosition = _parent != null
            ? _parent.ContentAbsolutePosition + _geometry.RelativePosition
            : _geometry.RelativePosition;

        _geometry.MinimumSize = layout?.MinimumSize ?? new Vector2(0, 0);
        _geometry.AuthoredMaximumSize = layout?.MaximumSize;
        _geometry.AvailableSize = MaximumSize;
        _geometry.OriginalSize = layout?.Size ?? new Vector2(0, 0);
        _geometry.CurrentSize = _geometry.OriginalSize;
        _geometry.SpacingAfter = layout?.SpacingAfter ?? 0f;
        _geometry.FillsRemaining = layout?.FillsRemaining ?? false;

        _isVisible = layout?.IsVisible ?? true;
        IsPointerOver = false;
        _isTransparent = layout?.IsTransparent ?? false;

        // Pooled windows must not inherit a stale glow from whatever they were last used for --
        // same rationale as _isFocused reset below.
        _glow.Reset(GlowMode.ExteriorFade);
        _overlayGlow.Reset(GlowMode.InteriorFade);
        Enabled = true;

        /*========Focus========*/
        // Pooled windows (see WindowService) must not inherit a stale focused look from
        // whatever they were last used for.
        _isFocused = false;
        _isActiveWindow = false;

        /*========Header========*/
        // Only the generic visibility flags -- a header's actual size (text-measured for
        // Window, icon-sized for Folder) is set by the concrete subclass's own BuildWindow
        // override afterward, the same "call base then override" pattern Folder already used
        // even before this generalization.
        _headerState.ShowHeader = chrome?.ShowTitle ?? false;
        _headerState.ShowHeaderWhenMinimized = chrome?.ShowTitleWhenMinimized ?? false;

        /*========Border========*/
        _border.Show = chrome?.ShowBorder ?? false;
        _border.Thickness = BorderThickness.Uniform(chrome?.BorderSize ?? new Vector2(1, 1));
        _border.Style = chrome?.BorderStyle ?? BorderStyle.Flat;
        _border.Color = chrome?.BorderColor ?? WindowPalette.BorderColor;

        /*========Content========*/
        _contentState.BackgroundColor = content?.ContentColor ?? WindowPalette.PanelBackgroundColor;

        /*========User Controls========*/
        CanUserMove = chrome?.CanUserMove ?? false;
        CanUserResize = chrome?.CanUserResize ?? false;
        CanUserScrollHorizontal = chrome?.CanUserScrollHorizontal ?? false;
        CanUserScrollVertical = chrome?.CanUserScrollVertical ?? false;
        CanUserFocus = chrome?.CanUserFocus ?? true;

        /*========Scroll========*/
        _scrollOffset = Vector2.Zero;
        _maxScrollOffset = Vector2.Zero;

        /*========Scrollbars========*/
        _scrollbars.Visibility = chrome?.ScrollbarVisibility ?? ScrollbarVisibility.Auto;
        _scrollbars.ShowVertical = false;
        _scrollbars.ShowHorizontal = false;
        _scrollbars.HoveredPart = ScrollbarPart.None;
        _scrollbars.PressedPart = ScrollbarPart.None;
    }

    public virtual void Initialize()
    {
        // Under a Minimized parent this measures nothing (see MeasureAndArrange): the element keeps
        // its Build-time CurrentSize/RelativePosition until the parent's next real (non-Minimized)
        // Measure/Arrange pass reaches it. Under a WrapContent parent it also re-fits the parent.
        MeasureAndArrange();

        InitializeHeaderExtras();

        foreach (var childElement in _children)
        {
            childElement.Initialize();
        }

        // Runs after the loop above (not before): content that adds its own child windows
        // does so via AddChild, which already initializes each
        // window it adds -- running this first would let its children get caught by the loop
        // above and initialized a second time. And before Opened (not after): Opened is meant
        // to signal the element is fully set up, content included.
        OnChildrenInitialized();

        Opened?.Invoke(this);
    }

    /// <summary>No-op by default; Window overrides this to initialize its pluggable IElementContent.</summary>
    protected virtual void OnChildrenInitialized() { }

    /// <summary>
    /// Scrolls this window's content by delta, clamped to [0, MaxScrollOffset] -- an axis
    /// CanUserScrollHorizontal/Vertical doesn't allow is held at zero regardless of delta, so
    /// a window that only opts into vertical scrolling (the common case -- see TextWindow,
    /// where word-wrap already keeps lines within the content width) simply ignores any
    /// horizontal delta a caller passes. Folded into ContentDrawOrigin rather than requiring every
    /// DrawContent implementation to manually offset its own draw calls -- content keeps drawing in
    /// the same local coordinates it always has.
    /// </summary>
    public void ScrollBy(Vector2 delta) => TryApplyScrollOffset(_scrollOffset + delta);

    /// <summary>Moves ScrollOffset to desiredOffset, clamped as ScrollBy clamps; returns whether it changed.</summary>
    /// <remarks>An unchanged offset arranges nothing: no child moved.</remarks>
    private bool TryApplyScrollOffset(Vector2 desiredOffset)
    {
        var clampedOffset = new Vector2(
            CanUserScrollHorizontal
                ? MathHelper.Clamp(desiredOffset.X, 0, _maxScrollOffset.X)
                : 0,
            CanUserScrollVertical
                ? MathHelper.Clamp(desiredOffset.Y, 0, _maxScrollOffset.Y)
                : 0);
        if (clampedOffset == _scrollOffset)
        {
            return false;
        }

        _scrollOffset = clampedOffset;

        // Child windows (as opposed to DrawContent, e.g. TextWindow's own wrapped text) aren't
        // drawn at the content's offset at all -- see Draw's child-window loop, which keeps the
        // inherited draw offset and only clips -- so
        // ScrollOffset only moves them at all because RecalculateAbsolutePositions folds it in
        // directly. Re-arranging here is what actually pushes a scroll into their positions.
        Arrange();
        return true;
    }

    /// <summary>
    /// Sets how far this window's content can scroll (see ScrollBy) and re-clamps the current
    /// ScrollOffset into the new bounds -- e.g. TextWindow calls this whenever its wrapped text
    /// or content size changes, since a resize or text update can shrink MaxScrollOffset below
    /// wherever the window was previously scrolled to.
    /// </summary>
    /// <remarks>A range that leaves ScrollOffset where it is moves no child, so only the scrollbar thumbs are recalculated.</remarks>
    protected void SetMaxScrollOffset(Vector2 maxScrollOffset)
    {
        var clampedMaxScrollOffset = Vector2.Max(Vector2.Zero, maxScrollOffset);
        if (clampedMaxScrollOffset == _maxScrollOffset)
        {
            return;
        }

        _maxScrollOffset = clampedMaxScrollOffset;
        if (!TryApplyScrollOffset(_scrollOffset))
        {
            RecalculateScrollbarRectangles();
        }
    }

    public virtual void Update(GameTime gameTime)
    {
        UpdateHeaderExtras(gameTime);

        // A Minimized element's children are neither drawn nor hit-tested (see Draw and
        // TryHitTestInteraction), so they don't tick either until it is restored.
        if (_geometry.DisplayMode == ElementDisplayMode.Minimized)
        {
            return;
        }

        // By index, since a child's own Update may add or remove its siblings.
        for (var childIndex = 0; childIndex < _children.Count; childIndex++)
        {
            var childElement = _children[childIndex];

            // Gated here, at the caller, rather than inside Update() itself -- subclasses
            // (Window among them) call base.Update() and then do
            // their own additional work afterward, which an early-return guard at the top of
            // this base method couldn't prevent. Skipping the call entirely, before it's ever
            // made, is airtight regardless of what an override's own Update body does.
            //
            // Root elements are deliberately NOT covered by this -- see
            // UiLayerHost.Update, which still calls Update on every root window
            // regardless of IsVisible. A persistent Tooltip is toggled
            // via IsVisible while staying in UiLayer.Tooltip's root list and is driven externally,
            // so its Update is a no-op either way. The exclusion is the conservative default: a genuine parent/child relationship (this loop)
            // never has a self-polling shape (a hidden child is driven by whatever explicitly
            // toggled it), so excluding it from Update is safe there specifically; a root
            // element's own Update contract isn't guaranteed the same way, so this doesn't assume
            // every current or future root element is equally safe to skip.
            if (!childElement.IsVisible)
            {
                continue;
            }

            childElement.Update(gameTime);
        }
    }

    /// <summary>Draws the element and its children, every part in one fixed order.</summary>
    /// <remarks>
    /// Border, glow, header fill, header, background, highlights under the content, content, children, overlay fill, overlay glow,
    /// highlights over the content, labels, scrollbars, tooltip indicator, focus border. Never overridden: an element says what each step
    /// shows through that step's own member (BorderOpacity, SetGlow, HeaderBackgroundColor, DrawHeader, ContentBackgroundColor,
    /// AddHighlightsUnderContent, DrawContent, OverlayFillColor, SetOverlayGlow, AddHighlightsOverContent, HasLabels with DrawLabels,
    /// FocusBorderRectangle). Every step reads the batch from Render.
    /// </remarks>
    public void Draw(GameTime gameTime)
    {
        if (!_isVisible)
        {
            return;
        }

        var spriteBatch = Render.Batch;

        if (_border.Show)
        {
            BorderRenderer.Draw(spriteBatch, _border.Style, _border.Color, _border.TopRectangle, _border.BottomRectangle, _border.LeftRectangle, _border.RightRectangle, BorderOpacity);
        }

        _glow.Draw(spriteBatch, _geometry.Rectangle, gameTime.TotalGameTime);

        if ((_geometry.DisplayMode != ElementDisplayMode.Minimized && _headerState.ShowHeader) || (_geometry.DisplayMode == ElementDisplayMode.Minimized && _headerState.ShowHeaderWhenMinimized))
        {
            if (!_isTransparent && HeaderBackgroundColor is { } headerBackgroundColor)
            {
                spriteBatch.FillRectangle(HeaderRectangle, headerBackgroundColor);
            }

            DrawHeader(gameTime);
        }

        if (_geometry.DisplayMode != ElementDisplayMode.Minimized)
        {
            if (!_isTransparent)
            {
                // BackgroundRectangle, not Rectangle -- this element's own fill covers its full
                // content area edge-to-edge; ContentPadding only insets where CHILDREN sit within
                // that area (see ElementContentState's own doc comment), so filling just Rectangle
                // would leave the padding band itself unpainted, a visible gap of whatever's behind
                // this element between its border and its (deliberately smaller) content fill.
                spriteBatch.FillRectangle(_contentState.BackgroundRectangle, ContentBackgroundColor);
            }

            var highlights = Render.ElementHighlights;
            highlights.Clear();
            AddHighlightsUnderContent(highlights);
            DrawHighlights(spriteBatch, highlights);

            // The content is drawn in local coordinates, offset to ContentDrawOrigin, and a scrollable element's is
            // clipped to its viewport within whatever clip is already in force. Pushed/popped through Render, so an
            // Element nested inside another hands back the exact state it inherited.
            var contentRenderState = RequiresContentViewport ? Render.CurrentRenderState.ClippedTo(_contentState.Rectangle) : Render.CurrentRenderState;
            contentRenderState = contentRenderState with { DrawOffset = ContentDrawOrigin };
            Render.PushRenderState(contentRenderState);
            DrawContent(gameTime);
            Render.PopRenderState();

            if (RequiresContentViewport && _children.Count > 0)
            {
                // Unlike the content above, children draw in absolute screen coordinates (ScrollBy folds the scroll into
                // their positions), so they keep the inherited offset and only need clipping -- a child scrolled out of
                // view would otherwise draw in full wherever that puts it. Intersected with whatever clip is already in
                // force, since scrollable windows nest (TabbedContent's scrollable body hosting a scrollable grid).
                var childrenRenderState = Render.CurrentRenderState.ClippedTo(_contentState.Rectangle);
                var childrenClipRectangle = childrenRenderState.ClipRectangle ?? _contentState.Rectangle;
                Render.PushRenderState(childrenRenderState);

                foreach (var childElement in _children)
                {
                    if (childElement.DrawsWithin(childrenClipRectangle))
                    {
                        childElement.Draw(gameTime);
                    }
                }

                Render.PopRenderState();
            }
            else
            {
                foreach (var childElement in _children)
                {
                    childElement.Draw(gameTime);
                }
            }

            if (OverlayFillColor is { } overlayFillColor)
            {
                spriteBatch.FillRectangle(_contentState.BackgroundRectangle, overlayFillColor);
            }

            _overlayGlow.Draw(spriteBatch, _contentState.Rectangle, gameTime.TotalGameTime);

            highlights.Clear();
            AddHighlightsOverContent(highlights);
            DrawHighlights(spriteBatch, highlights);

            if (HasLabels)
            {
                Render.PushRenderState(contentRenderState);
                DrawLabels(gameTime);
                Render.PopRenderState();
            }

            if (_scrollbars.ShowVertical || _scrollbars.ShowHorizontal)
            {
                DrawScrollbars(spriteBatch);
            }

            if (ShowsTooltipIndicator && TooltipText is not null)
            {
                DrawTooltipIndicator(spriteBatch);
            }
        }

        if (_isFocused && FocusBorderRectangle is { } focusBorderRectangle)
        {
            DrawFocusBorder(focusBorderRectangle);
        }
    }

    /// <summary>Adds the marks drawn over this element's background and under its content, in draw order; none by default.</summary>
    /// <remarks>Called at every draw: add what the element's state shows now, and hold nothing.</remarks>
    protected internal virtual void AddHighlightsUnderContent(List<ElementHighlight> highlights) { }

    /// <summary>Adds the marks drawn over this element's content and children and under its labels, in draw order; none by default.</summary>
    /// <remarks>Called at every draw, as AddHighlightsUnderContent is.</remarks>
    protected internal virtual void AddHighlightsOverContent(List<ElementHighlight> highlights) { }

    /// <summary>Whether this element draws labels (DrawLabels).</summary>
    protected internal virtual bool HasLabels => false;

    /// <summary>Draws the text that must stay readable under every highlight, in DrawContent's local coordinates and clip; called only while HasLabels.</summary>
    protected virtual void DrawLabels(GameTime gameTime) { }

    private void DrawHighlights(SpriteEffectBatch spriteBatch, List<ElementHighlight> highlights)
    {
        foreach (var highlight in highlights)
        {
            highlight.Draw(spriteBatch, _contentState.BackgroundRectangle, _geometry.Rectangle);
        }
    }

    /// <summary>Where this element's text ends on screen: the right end of its last line, at that line's top; null for an element with no text of its own.</summary>
    protected internal virtual Vector2? TextEndPosition => null;

    /// <summary>Draws the tooltip indicator's glyph centred in a square just after the text's end, at its line's top -- or in the top-right corner when the element has no text -- over everything else the element draws, twice a pixel apart so its thin strokes read in their full colour rather than blended into the panel.</summary>
    /// <remarks>After the text it is kept inside this element or its parent, whichever reaches further right: an element sized to its text (WrapContent) has no room of its own after it.</remarks>
    private void DrawTooltipIndicator(SpriteEffectBatch spriteBatch)
    {
        var area = _contentState.BackgroundRectangle;
        var side = WindowChrome.TooltipIndicatorSize;
        var right = _parent is { } parent ? System.Math.Max(area.Right, parent._contentState.BackgroundRectangle.Right) : area.Right;
        var topLeft = TextEndPosition is { } textEnd
            ? new Vector2(System.MathF.Min(textEnd.X + WindowChrome.TooltipIndicatorGap, right - side), textEnd.Y)
            : new Vector2(area.Right - side, area.Top);
        var textMeasurer = FontService.GetTextMeasurer(FontService.GetFont(FontChrome.TooltipIndicatorFontSize));
        LabelRenderer.DrawCentered(spriteBatch, textMeasurer, TooltipIndicatorGlyph, topLeft, new Vector2(side), WindowPalette.TooltipIndicatorColor);
        LabelRenderer.DrawCentered(spriteBatch, textMeasurer, TooltipIndicatorGlyph, topLeft + Vector2.UnitX, new Vector2(side), WindowPalette.TooltipIndicatorColor);
    }

    /// <summary>Whether any of this element, with an exterior glow's reach around it, lies inside clipRectangle.</summary>
    /// <remarks>A scrolling parent draws only the children this holds for, so a row scrolled out of view costs nothing. Anything a child draws further outside its own rectangle than a glow reaches is not counted.</remarks>
    internal bool DrawsWithin(Rectangle clipRectangle)
    {
        var rectangle = _geometry.Rectangle;
        return rectangle.Right + GlowRenderer.FadeRingCount > clipRectangle.Left
            && rectangle.Left - GlowRenderer.FadeRingCount < clipRectangle.Right
            && rectangle.Bottom + GlowRenderer.FadeRingCount > clipRectangle.Top
            && rectangle.Top - GlowRenderer.FadeRingCount < clipRectangle.Bottom;
    }

    private void DrawScrollbars(SpriteEffectBatch spriteBatch)
    {
        if (_scrollbars.ShowVertical)
        {
            spriteBatch.FillRectangle(_scrollbars.VerticalTrackRectangle, WindowPalette.ScrollbarTrackColor);
            spriteBatch.FillRectangle(_scrollbars.VerticalThumbRectangle, GetScrollbarThumbColor(ScrollbarPart.VerticalThumb));
        }

        if (_scrollbars.ShowHorizontal)
        {
            spriteBatch.FillRectangle(_scrollbars.HorizontalTrackRectangle, WindowPalette.ScrollbarTrackColor);
            spriteBatch.FillRectangle(_scrollbars.HorizontalThumbRectangle, GetScrollbarThumbColor(ScrollbarPart.HorizontalThumb));
        }

        if (_scrollbars.ShowVertical && _scrollbars.ShowHorizontal)
        {
            spriteBatch.FillRectangle(_scrollbars.CornerRectangle, WindowPalette.ScrollbarTrackColor);
        }
    }

    private Color GetScrollbarThumbColor(ScrollbarPart thumb) =>
        _scrollbars.PressedPart == thumb
            ? WindowPalette.ScrollbarThumbPressedColor
            : _scrollbars.HoveredPart == thumb
                ? WindowPalette.ScrollbarThumbHoverColor
                : WindowPalette.ScrollbarThumbColor;

    internal void SetScrollbarHoveredPart(ScrollbarPart part) => _scrollbars.HoveredPart = part;

    internal void SetScrollbarPressedPart(ScrollbarPart part) => _scrollbars.PressedPart = part;

    internal ScrollbarPart ScrollbarHoveredPart => _scrollbars.HoveredPart;

    internal ScrollbarPart ScrollbarPressedPart => _scrollbars.PressedPart;

    /// <summary>Which of this element's own shown scrollbars (not its children's) is under position.</summary>
    internal ScrollbarPart GetScrollbarPartAt(Point position)
    {
        if (_geometry.DisplayMode == ElementDisplayMode.Minimized)
        {
            return ScrollbarPart.None;
        }

        if (_scrollbars.ShowVertical)
        {
            if (_scrollbars.VerticalThumbRectangle.Contains(position))
            {
                return ScrollbarPart.VerticalThumb;
            }
            if (_scrollbars.VerticalTrackRectangle.Contains(position))
            {
                return ScrollbarPart.VerticalTrack;
            }
        }

        if (_scrollbars.ShowHorizontal)
        {
            if (_scrollbars.HorizontalThumbRectangle.Contains(position))
            {
                return ScrollbarPart.HorizontalThumb;
            }
            if (_scrollbars.HorizontalTrackRectangle.Contains(position))
            {
                return ScrollbarPart.HorizontalTrack;
            }
        }

        return ScrollbarPart.None;
    }

    /// <summary>Scrolls to an absolute offset, clamped the same way ScrollBy clamps.</summary>
    public void ScrollTo(Vector2 scrollOffset) => ScrollBy(scrollOffset - _scrollOffset);

    /// <summary>Scrolls so the thumb sits where it started a drag, moved by the mouse's total movement along its axis since then.</summary>
    /// <remarks>Measured from the offset at the start of the drag rather than accumulated per frame, the same anchor a right-drag pan uses, so clamping at either end never loses ground.</remarks>
    internal void DragScrollbarThumb(ScrollbarPart thumb, Vector2 dragStartScrollOffset, Vector2 totalMouseDelta)
    {
        if (thumb.IsVertical())
        {
            var thumbTravel = _scrollbars.VerticalTrackRectangle.Height - _scrollbars.VerticalThumbRectangle.Height;
            if (thumbTravel > 0)
            {
                ScrollTo(new Vector2(_scrollOffset.X, dragStartScrollOffset.Y + totalMouseDelta.Y * _maxScrollOffset.Y / thumbTravel));
            }
        }
        else
        {
            var thumbTravel = _scrollbars.HorizontalTrackRectangle.Width - _scrollbars.HorizontalThumbRectangle.Width;
            if (thumbTravel > 0)
            {
                ScrollTo(new Vector2(dragStartScrollOffset.X + totalMouseDelta.X * _maxScrollOffset.X / thumbTravel, _scrollOffset.Y));
            }
        }
    }

    /// <summary>-1 if position is before the track's thumb along its axis, 1 if after, 0 if level with it.</summary>
    internal int GetScrollbarPageDirectionToward(ScrollbarPart track, Point position)
    {
        if (track.IsVertical())
        {
            var thumb = _scrollbars.VerticalThumbRectangle;
            return position.Y < thumb.Top ? -1 : position.Y >= thumb.Bottom ? 1 : 0;
        }

        var horizontalThumb = _scrollbars.HorizontalThumbRectangle;
        return position.X < horizontalThumb.Left ? -1 : position.X >= horizontalThumb.Right ? 1 : 0;
    }

    /// <summary>Scrolls one visible length along the track's axis, backward for a negative direction and forward for a positive one.</summary>
    internal void PageScrollbar(ScrollbarPart track, int direction)
    {
        var pageDelta = track.IsVertical()
            ? new Vector2(0, _contentState.Size.Y)
            : new Vector2(_contentState.Size.X, 0);
        ScrollBy(pageDelta * System.Math.Sign(direction));
    }


    /// <summary>Draws this element's own content, in local coordinates: (0, 0) is the content area's top-left, scrolled with it -- see ContentDrawOrigin.</summary>
    /// <remarks>
    /// No-op by default; TextWindow and other self-drawn elements override this directly, Window overrides it to host
    /// IElementContent. Overrides needing the batch or Texture2D read them from Render rather than taking them as
    /// parameters. Something placed in screen coordinates -- the cursor, another element's rectangle -- is converted with
    /// ToContentLocal; LocalContentRectangle is the content area itself.
    /// </remarks>
    public virtual void DrawContent(GameTime gameTime) { }

    /// <summary>Draws a layout through this element's batch, its named colours found in this element's palette and its icons in its sprites -- see TextLayoutRenderer.Draw.</summary>
    protected void DrawTextLayout(FontStashTextMeasurer fontMeasurer, TextLayout textLayout, Vector2 position, Color color, bool outline = false, float alphaMultiplier = 1f, bool usesTextColors = true) =>
        TextLayoutRenderer.Draw(Render.Batch, fontMeasurer, Services.TextColors, Services.SpriteSheetService, textLayout, position, color, outline, alphaMultiplier, usesTextColors: usesTextColors);

    /// <summary>Where DrawContent's (0, 0) is on screen: the content area's top-left, less the scroll for a scrollable element.</summary>
    /// <remarks>Always a whole pixel, rounded as Rectangle is, so content never lands a pixel away from the backgrounds, borders and highlights drawn around it.</remarks>
    public Vector2 ContentDrawOrigin
    {
        get
        {
            var origin = new Vector2(_contentState.Rectangle.X, _contentState.Rectangle.Y);
            return RequiresContentViewport ? new Vector2(MathF.Floor(origin.X - _scrollOffset.X), MathF.Floor(origin.Y - _scrollOffset.Y)) : origin;
        }
    }

    /// <summary>The content area in DrawContent's local coordinates: at (0, 0), ContentRectangle's size.</summary>
    public Rectangle LocalContentRectangle => new(0, 0, _contentState.Rectangle.Width, _contentState.Rectangle.Height);

    /// <summary>screenPosition in DrawContent's local coordinates.</summary>
    public Vector2 ToContentLocal(Vector2 screenPosition) => screenPosition - ContentDrawOrigin;

    /// <summary>screenRectangle in DrawContent's local coordinates.</summary>
    public Rectangle ToContentLocal(Rectangle screenRectangle)
    {
        var origin = ContentDrawOrigin;
        return new Rectangle(screenRectangle.X - (int)origin.X, screenRectangle.Y - (int)origin.Y, screenRectangle.Width, screenRectangle.Height);
    }

    /// <summary>Offers a key newly pressed this frame to this element, while it or a descendant holds focus; returns whether it took it -- see UiInputController.TryFocusedElementTakesKey.</summary>
    internal bool HandleKeyPress(Keys key, KeyModifiers modifiers = KeyModifiers.None)
    {
        InputModifiers = modifiers;
        return OnKeyPressAction(key);
    }

    /// <summary>Offers a middle or side mouse button newly pressed this frame to this element, while it or a descendant holds focus and wherever the cursor is; returns whether it took it.</summary>
    internal bool HandleActionButtonPress(MouseButton button, KeyModifiers modifiers)
    {
        InputModifiers = modifiers;
        return OnActionButtonPressAction(button);
    }

    /// <summary>A middle or side mouse button newly pressed while this element or a descendant holds focus, as OnKeyPressAction is for a key; returns whether it was taken.</summary>
    /// <remarks>These buttons do only what the user binds them to: for an element with input actions of its own, or one that asks which button to bind.</remarks>
    protected virtual bool OnActionButtonPressAction(MouseButton button) => false;

    /// <summary>The modifier keys held with the click or key press this element is handling -- held at the press, for a click; read by OnContentClickAction, OnKeyPressAction and Clicked handlers.</summary>
    public KeyModifiers InputModifiers { get; private set; }

    /// <summary>A key newly pressed while this element or a descendant holds focus; returns whether it was taken. A key the focused element doesn't take is offered to each ancestor in turn, nearest first.</summary>
    /// <remarks>Runs OnKeyPressed by default; an override that takes nothing calls base, so the owner's handler still runs.</remarks>
    protected virtual bool OnKeyPressAction(Keys key) => OnKeyPressed is { } onKeyPressed && onKeyPressed(key);

    /// <summary>Whether a key this element is offered and doesn't take goes no further, rather than on to its ancestors.</summary>
    public virtual bool KeepsKeysFromAncestors => false;

    /// <summary>Whether holding key presses it again, after a delay and then at a steady rate (KeyRepeat), for as long as this element keeps focus; only for a key it took.</summary>
    protected internal virtual bool RepeatsWhileHeld(Keys key) => false;

    /// <summary>What the element's owner does with a key pressed while focus is on the element or inside it, returning whether it took the key; null for nothing.</summary>
    /// <remarks>A settable hook like OnRightClicked, cleared when the element closes.</remarks>
    public Func<Keys, bool>? OnKeyPressed { get; set; }

    /// <summary>Every tab stop (IsTabStop) in this element's tree, itself included, in tree order -- the order Tab walks -- through visible, unminimized elements only; start too, in its own place, whether or not it is one.</summary>
    public void CollectTabStops(List<Element> tabStops, Element? start = null)
    {
        if (!IsVisible)
        {
            return;
        }

        if (IsTabStop || this == start)
        {
            tabStops.Add(this);
        }

        if (DisplayMode == ElementDisplayMode.Minimized)
        {
            return;
        }

        foreach (var child in ChildElements)
        {
            child.CollectTabStops(tabStops, start);
        }
    }

    /// <summary>Tells this element which keys are down, once per frame while it holds focus -- see UiInputController.RouteHeldKeysToFocusedElement.</summary>
    internal void HandleKeysHeld(FrameKeys keys) => OnKeysHeldAction(keys);

    /// <summary>Every frame while this element holds focus, after the frame's key presses: for what depends on which keys are down together or for how long, such as walking by WASD. A key that does something when pressed belongs in OnKeyPressAction.</summary>
    protected virtual void OnKeysHeldAction(FrameKeys keys) { }


    /// <summary>
    /// Fires once when a right-mouse-button drag starts over this window -- see
    /// UiInputController's right-button state machine. No-op by default; a panning view
    /// snapshots its scroll position here as the drag's anchor, so every subsequent
    /// HandleRightDrag call (which reports the *total* delta since the drag started, not a
    /// per-frame increment) can recompute the desired scroll from a fixed reference point
    /// rather than accumulating potentially-lossy per-frame deltas.
    /// </summary>
    internal void HandleRightDragStart() => OnRightDragStartAction();

    protected virtual void OnRightDragStartAction() { }

    /// <summary>
    /// Routes the total mouse-pixel delta of an in-progress right-mouse-button drag (measured
    /// from where the drag started, not since the last frame) to whichever window the drag
    /// started over -- see UiInputController's right-button state machine and
    /// HandleRightDragStart. No-op by default (a map view pans its camera
    /// here); unlike HandleKeysHeld this doesn't depend on focus, since a drag-to-pan gesture
    /// shouldn't require clicking to focus a window first.
    /// </summary>
    internal void HandleRightDrag(Vector2 totalPixelDeltaSinceStart) => OnRightDragAction(totalPixelDeltaSinceStart);

    protected virtual void OnRightDragAction(Vector2 totalPixelDeltaSinceStart) { }

    /// <summary>
    /// Fires once when an in-progress right-mouse-button drag ends (button released) -- see
    /// UiInputController's right-button state machine. No-op by default; a panning view can
    /// settle its scroll onto a grid here once the gesture is over, rather than mid-drag.
    /// </summary>
    internal void HandleRightDragEnd() => OnRightDragEndAction();

    protected virtual void OnRightDragEndAction() { }

    /// <summary>
    /// Fires instead of HandleRightDragEnd when a right-button press/release never moved the
    /// mouse past UiInputController's small tap-vs-drag pixel threshold -- a right-click
    /// "tap," distinct from the drag-to-pan gesture the same button also drives. No-op by
    /// default; TextBox opens its Cut/Copy/Paste/Select All menu here. Returns whether this element
    /// handled it -- UiInputController offers the tap to the element under the cursor, then to each
    /// ancestor until one does.
    /// </summary>
    /// <remarks>A disabled element takes the tap and does nothing with it, as it does a click, so neither it nor an ancestor opens a menu.</remarks>
    internal bool HandleRightClickTap(Point position) => !Enabled || OnRightClickTapAction(position);

    /// <summary>
    /// Settable per-instance right-click handler -- lets any Element opt into a right-click
    /// context menu without its own OnRightClickTapAction override -- the owning controller, not
    /// this Element, usually knows what the menu should contain (DynamicHudContextMenus' menu
    /// for a window, say). The base OnRightClickTapAction below just
    /// invokes this; a subclass with genuinely custom right-click logic (TextBox)
    /// still overrides OnRightClickTapAction directly instead and never touches this field.
    /// </summary>
    /// <exception cref="InvalidOperationException">Set while this element is in the Tooltip layer.</exception>
    public Action<Point>? OnRightClicked
    {
        get => _onRightClicked;
        set
        {
            if (value is not null)
            {
                ThrowIfInTooltipLayer("a right-click action");
            }

            _onRightClicked = value;
        }
    }

    private Action<Point>? _onRightClicked;

    /// <summary>Invokes OnRightClicked; handled exactly when there is one. An override that does something returns true.</summary>
    protected virtual bool OnRightClickTapAction(Point position)
    {
        if (OnRightClicked is not { } onRightClicked)
        {
            return false;
        }

        onRightClicked(position);
        return true;
    }

    /// <summary>
    /// Fires on every root/HUD window when Escape is pressed -- see
    /// UiInputController.HandleEscape for why this is broadcast unconditionally rather than
    /// routed only to whichever window holds focus. No-op by default; a view can cancel
    /// whatever the player has armed here. Returns whether it did something, so the press isn't
    /// also offered as an unused one (IUiInputHandler.OnEscapeUnused).
    /// </summary>
    internal bool HandleEscape() => OnEscapeAction();

    /// <summary>What a fresh Escape does here, returning whether it did anything.</summary>
    protected virtual bool OnEscapeAction() => false;

    /// <summary>Offers the mouse wheel to this element before any scrollable ancestor scrolls -- notches is positive away from the user. Returns whether it was used.</summary>
    internal bool HandleMouseWheel(int notches) => OnMouseWheelAction(notches);

    /// <summary>Uses nothing by default, so the wheel scrolls; a number field steps its value.</summary>
    protected virtual bool OnMouseWheelAction(int notches) => false;

    /// <summary>Whether a press at position drags something of this element's own -- a split pane's splitter -- ahead of its children.</summary>
    protected virtual bool IsPointerDragHandleAt(Point position) => false;

    /// <summary>The cursor over and while dragging what IsPointerDragHandleAt reports.</summary>
    protected internal virtual MouseCursor PointerDragCursor => MouseCursor.Arrow;

    /// <summary>Called once at the press that starts a pointer drag, with where it was pressed (screen coordinates).</summary>
    internal void StartPointerDrag(Point pressPosition) => OnPointerDragStartedAction(pressPosition);

    protected virtual void OnPointerDragStartedAction(Point pressPosition) { }

    /// <summary>Called every frame of a pointer drag with the mouse's total movement since the press.</summary>
    internal void DragPointer(Vector2 totalMouseDelta) => OnPointerDragAction(totalMouseDelta);

    protected virtual void OnPointerDragAction(Vector2 totalMouseDelta) { }

    /// <summary>Called once when the press that started a pointer drag is released.</summary>
    internal void EndPointerDrag() => OnPointerDragEndedAction();

    protected virtual void OnPointerDragEndedAction() { }

    /// <summary>
    /// Routes the text typed in a frame (shifted case, punctuation, OS keyboard layout) to
    /// this element while it holds focus -- see UiInputController.RouteTextInputToFocusedElement.
    /// It all arrives at once and never holds half a surrogate pair, so an emoji is never seen in part.
    /// HandleKeyPress (raw Keys values) can't
    /// deliver real characters; this is fed from FNA's TextInputEXT.
    /// </summary>
    internal void HandleTextInput(string text) => OnTextInputAction(text);

    protected virtual void OnTextInputAction(string text) { }

    /// <summary>Whether typed characters go to this element while it holds focus: the operating system's text input is started for it, and printable hotkeys are held back (UiInputController.IsTakingTypedText).</summary>
    public virtual bool TakesTypedText => false;

    /// <summary>
    /// Finds the next focusable (CanUserFocus) element among this window's direct children,
    /// starting right after `after` and wrapping around (after: null means "the first one").
    /// Shared by TextBox's own Enter-to-advance and UiInputController.SetFocus's auto-redirect
    /// into a container's first focusable child -- both are "find the next focusable sibling,"
    /// the second just with after: null. Generic over CanUserFocus rather than hardcoded to
    /// TextBox specifically -- TextBox is the only focusable leaf type that exists today, but
    /// CanUserFocus is already how every current call site opts a non-focusable child out (every
    /// tile, button and non-editable window sets CanUserFocus = false), so any future focusable widget (e.g. a dropdown or
    /// list selector) is picked up automatically without this method needing to know its type.
    /// </summary>
    internal Element? NextFocusableDescendant(Element? after)
    {
        // after: null starts the scan at index 0 (IndexOf(null) is -1, so +1 lands on 0) and
        // never matches the candidate == after break check below, since _childElements never
        // contains a null entry -- the scan just runs to completion in order, i.e. "the first
        // one." after: some child starts right after it and wraps around, stopping once the
        // scan loops all the way back to after itself (a lone focusable child must not "advance"
        // to itself) rather than re-checking it as index Count.
        var startOffset = after is null
            ? 0
            : _children.IndexOf(after) + 1;

        for (var offset = 0; offset < _children.Count; offset++)
        {
            var candidate = _children[(startOffset + offset) % _children.Count];
            if (candidate == after)
            {
                break;
            }
            if (candidate.IsVisible && candidate.CanUserFocus)
            {
                return candidate.FocusTarget;
            }
        }

        return null;
    }

    /// <summary>A click at mousePosition on this element itself -- its header, or its content, with modifiers the keys held at its press (InputModifiers); returns whether this element handled it.</summary>
    /// <remarks>
    /// The header always handles its own clicks. A content click is handled when OnContentClickAction says so or anything
    /// listens to Clicked; otherwise UiInputController offers it to the parent, so a label inside a clickable row clicks
    /// the row. A click on the border counts as one just inside it, and a click outside all three is never handled. A disabled element handles every click by doing nothing, so its
    /// parent never gets it.
    /// </remarks>
    public bool HandleClick(Point mousePosition, KeyModifiers modifiers = KeyModifiers.None)
    {
        mousePosition = MovedInsideBorder(mousePosition);
        InputModifiers = modifiers;
        if (!Enabled)
        {
            return true;
        }

        // _header.Rectangle is sized/positioned from _header.Size/_header.AbsolutePosition
        // unconditionally (RecalculateRectangles doesn't know about _header.ShowHeader), so
        // without this guard a header-less element's upper region is a dead zone: clicks there
        // land in an invisible header rect and route to HandleHeaderClick (which only checks
        // header buttons, of which there are none) instead of falling through to content.
        if (_headerState.ShowHeader && _headerState.Rectangle.Contains(mousePosition))
        {
            HandleHeaderClick(mousePosition);
            return true;
        }

        // BackgroundRectangle, not Rectangle -- a click inside the padding band (visually part
        // of this element's own painted content, see BackgroundRectangle's own doc comment)
        // must still count as a content click, not fall through to a dead zone just because it
        // missed the smaller, children-only Rectangle.
        return _contentState.BackgroundRectangle.Contains(mousePosition) && HandleContentClick(mousePosition);
    }

    /// <summary>position, or the nearest point inside the border when it is on it: a click on the border is one on what it surrounds, and nothing is told of a position outside its own header or content.</summary>
    private Point MovedInsideBorder(Point position)
    {
        if (!_border.Show || !_geometry.Rectangle.Contains(position))
        {
            return position;
        }

        var inside = BorderThickness.Inset(_geometry.Rectangle, _border.Thickness);
        return inside is { Width: > 0, Height: > 0 }
            ? new Point(System.Math.Clamp(position.X, inside.Left, inside.Right - 1), System.Math.Clamp(position.Y, inside.Top, inside.Bottom - 1))
            : position;
    }

    private void HandleHeaderClick(Point mousePosition) => OnHeaderClickAction(mousePosition);

    /// <summary>No-op by default -- Window overrides this to dispatch to title buttons; Folder overrides it to toggle expand/collapse.</summary>
    protected virtual void OnHeaderClickAction(Point mousePosition) { }

    /// <summary>
    /// Hit-test only -- returns the header button at this point without invoking its click
    /// action, unlike OnHeaderClickAction. Null by default (most Elements have no header
    /// buttons at all); Window overrides this with its real title-button lookup.
    /// </summary>
    protected virtual Button? FindHeaderButtonAt(Point position) => null;

    /// <summary>
    /// Topmost (last-added first) hit-testable member of container whose Rectangle contains
    /// position, or null -- the title-button lookup shared by Window's FindHeaderButtonAt (the
    /// hit test) and OnHeaderClickAction (the click), so the two never disagree.
    /// </summary>
    private protected static Element? FindTopmostHit(IReadOnlyList<Element> container, Point position)
    {
        for (var index = container.Count - 1; index >= 0; index--)
        {
            var candidate = container[index];
            if (candidate.IsHitTestable && candidate.Rectangle.Contains(position))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>How close (in pixels) to a corner of WindowRectangle counts as grabbing that corner for a two-axis resize, rather than just one edge.</summary>
    /// <summary>
    /// How close (in pixels) to WindowRectangle's edge counts as grabbing it for resize --
    /// deliberately independent of the visual border thickness (BorderThickness.Uniform
    /// defaults to just 1px), which would make single-edge grabbing nearly impossible to hit
    /// precisely with a mouse. Matches roughly what desktop OSes use for their own resize
    /// border (e.g. Windows' classic ~8px non-DPI-scaled resize frame), bumped slightly for
    /// comfortable grabbing.
    /// </summary>
    private const int ResizeGrabSize = 10;

    /// <summary>
    /// Which border edge(s) this point is a resize-grab for, if any -- an input-only zone
    /// ResizeGrabSize wide along each edge of WindowRectangle (corners, where two edges
    /// overlap, checked first), entirely independent of the border's own visual rectangles/
    /// thickness. Pure geometry -- the caller (TryHitTestInteraction) decides whether
    /// CanUserResize even allows starting one.
    /// </summary>
    internal ResizeEdges GetResizeEdgesAt(Point position)
    {
        if (!_border.Show)
        {
            return ResizeEdges.None;
        }

        // ResizeEdges is [Flags] -- a corner is just its two edges OR'd together, so there's
        // no need to enumerate the four corner-then-edge cases by hand; whichever edges the
        // position is close to combine on their own.
        var rect = _geometry.Rectangle;
        var edges = ResizeEdges.None;

        if (position.Y - rect.Y < ResizeGrabSize)
        {
            edges |= ResizeEdges.Top;
        }
        if (rect.Bottom - position.Y < ResizeGrabSize)
        {
            edges |= ResizeEdges.Bottom;
        }
        if (position.X - rect.X < ResizeGrabSize)
        {
            edges |= ResizeEdges.Left;
        }
        if (rect.Right - position.X < ResizeGrabSize)
        {
            edges |= ResizeEdges.Right;
        }

        return edges;
    }

    /// <summary>
    /// Picks exactly one interaction target, topmost-first -- unlike OnContentClickAction
    /// (which loops every overlapping child with no break, fine for plain clicks but wrong
    /// for picking a single drag target). Checks, in priority order: header buttons (a button
    /// always wins over starting a move, even if CanUserMove) -> header minus buttons
    /// (move, if CanUserMove) -> border edges/corners (resize, if CanUserResize) -> children,
    /// topmost (last-added, see AddChildWindow) first -> this window's own content as the
    /// fallback. Returns ElementInteraction.NotHit if this point isn't even within
    /// WindowRectangle, so callers can walk sibling root windows/tiers.
    /// </summary>
    /// <summary>
    /// True unless a tiling parent (Horizontal/Vertical) owns this window's relative position --
    /// dragging it would just be overwritten by the parent's next AddChildWindow/
    /// RemoveChildWindow re-tile. Root windows (no parent) and Floating children (whose own doc
    /// comment already says "the creator sets relative position", i.e. free positioning is the
    /// point) are unaffected. Gates drag-to-move (Window Chrome Phase C) and will gate
    /// drag-to-resize (Phase D) the same way.
    /// </summary>
    private bool HasFreePosition => _parent is null || _parent.ChildElementTileMode == ChildElementTileMode.Floating;

    private static bool IsResizeCorner(ResizeEdges edges) =>
        (edges & (ResizeEdges.Top | ResizeEdges.Bottom)) != 0 && (edges & (ResizeEdges.Left | ResizeEdges.Right)) != 0;

    internal ElementInteraction TryHitTestInteraction(Point position)
    {
        // An invisible element (and, since this recurses, its whole subtree) is never a valid
        // interaction target -- matching WPF's Visibility.Hidden/Collapsed, both of which stop
        // hit-testing, unlike this codebase's previous behavior where hiding something only
        // stopped it from being drawn, not from being clicked/dragged/dropped onto.
        if (!_geometry.Rectangle.Contains(position))
        {
            return ElementInteraction.NotHit;
        }

        if (!IsHitTestable)
        {
            return _isVisible && !Enabled ? ElementInteraction.Click(this) : ElementInteraction.NotHit;
        }

        var button = FindHeaderButtonAt(position);
        if (button is not null)
        {
            return ElementInteraction.PressableClick(this, button);
        }

        if (CanUserMove && HasFreePosition && _headerState.ShowHeader && _headerState.Rectangle.Contains(position))
        {
            return ElementInteraction.Move(this);
        }

        // Fixed-only: SetSize/SetBounds's own resize math is documented as only affecting
        // Fixed windows (Fill/WrapContent compute their size from the parent/content instead),
        // so a Fill/WrapContent window offering a Resize interaction here would let the user
        // start a drag that never visibly does anything. Same no-tiling-parent restriction as
        // Move (HasFreePosition) -- a tiled child's size is also just recomputed on the next
        // AddChildWindow/RemoveChildWindow, so manual resize would just be fought the same way.
        if (CanUserResize && HasFreePosition && _geometry.DisplayMode == ElementDisplayMode.Fixed)
        {
            var edges = GetResizeEdgesAt(position);
            if (edges != ResizeEdges.None)
            {
                // A scrollbar near this element's edge (its own, or a child column's) sits inside
                // the resize grab band and would be ungrabbable if resize always won -- the bar is
                // the thing actually drawn there. Corners stay resize: two-axis resize lives there.
                if (!IsResizeCorner(edges) && HitTestInsideChrome(position) is { ScrollbarPart: not ScrollbarPart.None } scrollbarInteraction)
                {
                    return scrollbarInteraction;
                }

                return ElementInteraction.Resize(this, edges);
            }
        }

        return HitTestInsideChrome(position);
    }

    /// <summary>What is at position inside this element's header and resize band: its own scrollbars, its drag handle, its children topmost first, then its own content.</summary>
    /// <remarks>The one walk into the children: the resize band asks it too, to find a scrollbar drawn there.</remarks>
    private ElementInteraction HitTestInsideChrome(Point position)
    {
        var ownScrollbarPart = GetScrollbarPartAt(position);
        if (ownScrollbarPart != ScrollbarPart.None)
        {
            return ElementInteraction.Scrollbar(this, ownScrollbarPart);
        }

        if (IsPointerDragHandleAt(position))
        {
            return ElementInteraction.PointerDrag(this);
        }

        // Children are hit only where Draw shows them: never in a Minimized element, nor outside a scrolled one's viewport.
        var areChildrenDrawnHere = _geometry.DisplayMode != ElementDisplayMode.Minimized && (!RequiresContentViewport || _contentState.Rectangle.Contains(position));
        var childCount = areChildrenDrawnHere ? _children.Count : 0;
        for (var index = childCount - 1; index >= 0; index--)
        {
            var childInteraction = _children[index].TryHitTestInteraction(position);
            if (childInteraction.Element is not null)
            {
                return OwnedByNearestPressable(childInteraction);
            }
        }

        return this is PressableElement self
            ? ElementInteraction.PressableClick(this, self)
            : ElementInteraction.Click(this);
    }

    /// <summary>A child's interaction as this element's: when this is a pressable control and the child was simply clicked (no drag, no pressable of its own), the control is what is hovered and pressed, while the child stays what was hit.</summary>
    private ElementInteraction OwnedByNearestPressable(ElementInteraction childInteraction) =>
        this is PressableElement self && childInteraction is { Kind: ElementDragInteractionKind.None, Pressable: null, ScrollbarPart: ScrollbarPart.None, Element: { } hitElement }
            ? ElementInteraction.PressableClick(hitElement, self)
            : childInteraction;

    /// <summary>Moves an element the user can move or resize to the end of its parent's child list, so it draws on top of its siblings and wins hit tests against them; does nothing for any other.</summary>
    /// <remarks>
    /// An element that stays where it was put keeps its place in the list, which is also the order its siblings were meant
    /// to be drawn in and the order Tab walks. A tiled (Horizontal or Vertical) parent's children keep theirs even when
    /// they can be moved: the list's order is the tiling order, and tiled children never overlap. A root has no parent
    /// to be raised in: UiInputController raises it within its layer (UiLayerStack.RaiseToFront).
    /// </remarks>
    internal void RaiseToFront()
    {
        if (!CanUserMove && !CanUserResize)
        {
            return;
        }

        if (_parent is null || _parent._childrenTileMode != ChildElementTileMode.Floating)
        {
            return;
        }

        var siblings = _parent._children;
        siblings.Remove(this);
        siblings.Add(this);
    }

    /// <summary>Raises Clicked as a click on the content would, for a control activated from the keyboard.</summary>
    protected void RaiseClicked() => Clicked?.Invoke(this);

    private bool HandleContentClick(Point mousePosition)
    {
        var handled = OnContentClickAction(mousePosition);
        if (Clicked is not { } clicked)
        {
            return handled;
        }

        clicked(this);
        return true;
    }

    /// <summary>What a content click on this element itself does; returns whether it did anything. Nothing by default -- a click on a child goes to the child first, never down from here.</summary>
    protected virtual bool OnContentClickAction(Point mousePosition) => false;

    /// <summary>A left press at mousePosition on this element's content, with the keys held then; returns whether this element took it, and with it the held frames and the release that follow.</summary>
    /// <remarks>
    /// UiInputController offers a press here, from the element under the cursor up through its ancestors, as the button goes
    /// down -- never a press on a header, a scrollbar, a moved or resized window, or a content drag source, and never to a
    /// disabled element. The click still comes on release, as for any press.
    /// </remarks>
    public bool HandlePress(Point mousePosition, KeyModifiers modifiers)
    {
        mousePosition = MovedInsideBorder(mousePosition);
        return Enabled &&
            !(_headerState.ShowHeader && _headerState.Rectangle.Contains(mousePosition)) &&
            _contentState.BackgroundRectangle.Contains(mousePosition) &&
            OnContentPressAction(mousePosition, modifiers);
    }

    /// <summary>Every frame the left button stays down after this element took its press (HandlePress), wherever the cursor is.</summary>
    /// <param name="isDrag">Whether the press has become a drag (PointerGesture.IsDrag).</param>
    public void HandlePressHeld(Point mousePosition, bool isDrag) => OnContentPressHeldAction(mousePosition, isDrag);

    /// <summary>The release of a press this element took (HandlePress), wherever the cursor is; before the click it may make.</summary>
    /// <param name="isDrag">Whether the press had become a drag (PointerGesture.IsDrag).</param>
    public void HandlePressReleased(Point mousePosition, bool isDrag) => OnContentPressReleasedAction(mousePosition, isDrag);

    /// <summary>What a left press on this element's content does as the button goes down; returns whether this element takes it. Nothing by default.</summary>
    protected virtual bool OnContentPressAction(Point mousePosition, KeyModifiers modifiers) => false;

    /// <summary>What each frame of a press this element took does while the button stays down. Nothing by default.</summary>
    /// <param name="isDrag">Whether the cursor has gone a drag's distance from the press (PointerGesture), and stays so once it has.</param>
    protected virtual void OnContentPressHeldAction(Point mousePosition, bool isDrag) { }

    /// <summary>What the release of a press this element took does. Nothing by default.</summary>
    protected virtual void OnContentPressReleasedAction(Point mousePosition, bool isDrag) { }

    /// <summary>Whether a right press on this element's content now is its own, as a left press is, rather than the start of a right drag or tap. No by default.</summary>
    /// <remarks>
    /// Asked of the element under the cursor, then each ancestor, as the button goes down. The one that takes it is raised
    /// and focused, and gets the press, every held frame and the release, and no right drag or tap. A press that closed an
    /// open dropdown is never offered.
    /// </remarks>
    protected virtual bool TakesRightPress => false;

    /// <summary>TakesRightPress, for a press at mousePosition: never on the header, and never while disabled.</summary>
    internal bool TakesRightPressAt(Point mousePosition)
    {
        mousePosition = MovedInsideBorder(mousePosition);
        return Enabled &&
            TakesRightPress &&
            !(_headerState.ShowHeader && _headerState.Rectangle.Contains(mousePosition)) &&
            _contentState.BackgroundRectangle.Contains(mousePosition);
    }

    internal void HandleRightPress(Point mousePosition, KeyModifiers modifiers) => OnRightPressAction(MovedInsideBorder(mousePosition), modifiers);

    internal void HandleRightPressHeld(Point mousePosition, bool isDrag) => OnRightPressHeldAction(mousePosition, isDrag);

    internal void HandleRightPressReleased(Point mousePosition, bool isDrag) => OnRightPressReleasedAction(mousePosition, isDrag);

    /// <summary>What a right press this element takes (TakesRightPress) does as the button goes down, with the keys held then. Nothing by default.</summary>
    protected virtual void OnRightPressAction(Point mousePosition, KeyModifiers modifiers) { }

    /// <summary>What each frame of a right press this element took does while the button stays down, wherever the cursor is. Nothing by default.</summary>
    /// <param name="isDrag">Whether the cursor has gone a drag's distance from the press (PointerGesture), and stays so once it has.</param>
    protected virtual void OnRightPressHeldAction(Point mousePosition, bool isDrag) { }

    /// <summary>What the release of a right press this element took does, wherever the cursor is: no click follows it. Nothing by default.</summary>
    protected virtual void OnRightPressReleasedAction(Point mousePosition, bool isDrag) { }

    /// <summary>A double-click at mousePosition on this element's header or content; returns whether this element took it.</summary>
    /// <remarks>
    /// UiInputController offers the second click of a pair here, from the element under the cursor up to the one that
    /// handled the first click; when none takes it, the second click is an ordinary click. A header double-click goes to
    /// OnHeaderDoubleClickAction and never raises DoubleClicked.
    /// </remarks>
    public bool HandleDoubleClick(Point mousePosition)
    {
        mousePosition = MovedInsideBorder(mousePosition);
        if (_headerState.ShowHeader && _headerState.Rectangle.Contains(mousePosition))
        {
            return OnHeaderDoubleClickAction(mousePosition);
        }

        if (!_contentState.BackgroundRectangle.Contains(mousePosition))
        {
            return false;
        }

        var handled = OnContentDoubleClickAction(mousePosition);
        if (DoubleClicked is not { } doubleClicked)
        {
            return handled;
        }

        doubleClicked(this);
        return true;
    }

    /// <summary>What a double-click on this element's content does; returns whether it did anything. Nothing by default, so the second click is a click.</summary>
    protected virtual bool OnContentDoubleClickAction(Point mousePosition) => false;

    /// <summary>What a double-click on this element's header does; returns whether it did anything. Nothing by default, so the second click is a click.</summary>
    protected virtual bool OnHeaderDoubleClickAction(Point mousePosition) => false;

    /// <summary>
    /// Attaches newChild to this element and initializes it -- callers must NOT also call
    /// newChild.Initialize() themselves afterward: a second Initialize of a Window that adds its own
    /// children creates a second, orphaned set of them. Positioning is handled separately, by Arrange (see RetileChildren)
    /// rather than here, so it's correct regardless of when in this element's lifecycle newChild
    /// was added -- see RetileChildren's own doc comment for why that split matters.
    /// An element that can't contain children closes newChild instead, back to its pool, so a refused child is never
    /// left held by nobody (as Window.AddTitleButton does for a window with no title bar).
    /// </summary>
    /// <exception cref="InvalidOperationException">This element is in the Tooltip layer.</exception>
    public void AddChild(Element newChild, int? insertIndex = null)
    {
        ThrowIfInTooltipLayer("child elements");

        if (!_canContainChildren)
        {
            ElementPoolService.CloseElement(newChild);
            return;
        }

        var maximumIndex = _children.Count;
        var clampedInsertIndex = System.Math.Clamp(insertIndex ?? maximumIndex, 0, maximumIndex);

        _children.Insert(clampedInsertIndex, newChild);
        _hasAddedFillsRemainingChild |= newChild._geometry.FillsRemaining;
        MarkTreeChanged();

        // Measures newChild, which then reports itself to this element as a layout change
        // (OnChildLayoutChanged): re-fit, re-tile, scroll range.
        newChild._hasUnreportedLayoutChange = true;
        newChild.Initialize();
    }

    /// <summary>Removes the child, then retiles the remaining ones so later siblings close the gap instead of keeping the removed window's slot as dead space.</summary>
    public void RemoveChild(Guid elementId)
    {
        for (var childElementIndex = 0; childElementIndex < _children.Count; childElementIndex++)
        {
            if (_children[childElementIndex].ElementId == elementId)
            {
                RemoveChild(_children[childElementIndex]);
                return;
            }
        }
    }

    /// <summary>Removes child, then retiles the remaining ones; nothing happens when it isn't a child.</summary>
    public void RemoveChild(Element child)
    {
        if (DetachChildWithoutLayout(child))
        {
            OnChildrenDetached(relaysOut: true);
        }
    }

    /// <summary>Takes child out of the child list and lays out nothing; returns whether it was a child.</summary>
    /// <remarks>For ElementPoolService closing several children at once: OnChildrenDetached follows, once, after the last.</remarks>
    internal bool DetachChildWithoutLayout(Element child) => _children.Remove(child);

    /// <summary>Tells this element that children were detached with DetachChildWithoutLayout.</summary>
    /// <param name="relaysOut">False when this element is itself closing, so the layout would be thrown away.</param>
    /// <remarks>Later siblings close the gap, a WrapContent element shrinks around what is left, and the scroll range shrinks with it.</remarks>
    internal void OnChildrenDetached(bool relaysOut)
    {
        MarkTreeChanged();

        if (relaysOut)
        {
            OnChildLayoutChanged();
        }
    }

    /// <summary>Depth of nested BeginLayoutBatch scopes currently open on this element -- 0 means none.</summary>
    private int _layoutBatchDepth;

    /// <summary>Set when a scrollbar change was held back because a layout batch was open -- the outermost scope's Dispose performs the one MeasureAndArrange.</summary>
    private bool _layoutBatchNeedsMeasureAndArrange;

    /// <summary>Set by OnChildLayoutChanged while a layout batch is open: the outermost scope's Dispose reacts to every child changed inside it at once.</summary>
    private bool _layoutBatchHasChildLayoutChange;

    private void MeasureAndArrangeNowOrDeferToLayoutBatch()
    {
        if (_layoutBatchDepth > 0)
        {
            _layoutBatchNeedsMeasureAndArrange = true;
        }
        else
        {
            MeasureAndArrange();
        }
    }

    /// <summary>
    /// Holds back this element's reaction to its children (OnChildLayoutChanged) while several are
    /// added, removed or resized in a loop, coalescing what would otherwise be one pass over every
    /// child per call into a single pass when the returned scope is disposed -- the same
    /// problem SetBounds already solves for the narrower SetSize+SetRelativePosition case,
    /// generalized to any number of children (building or resizing one row per entry, say). Reentrant:
    /// nested batches on the same element collapse into the outermost one, so a helper method
    /// that opens its own batch still composes correctly when called from within a caller's
    /// batch. Opt-in rather than automatic -- every AddChild/RemoveChild call outside a batch
    /// behaves exactly as before, so nothing that currently reads geometry synchronously right
    /// after a mutation is affected unless it explicitly opts into batching.
    ///
    /// A child is measured at once, but a tiled child has its position, and this element its size, scroll range
    /// and scrollbars, only once the batch ends: re-tiling per child costs the square of the number of children.
    /// The one exception is the scroll range of an element left with no children, which drops at once, so
    /// clearing and refilling a scrolled element starts it from the top, as it does outside a batch.
    /// </summary>
    public IDisposable BeginLayoutBatch()
    {
        _layoutBatchDepth++;
        return new LayoutBatchScope(this);
    }

    private sealed class LayoutBatchScope(Element element) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            element._layoutBatchDepth--;

            if (element._layoutBatchDepth > 0)
            {
                return;
            }

            var needsMeasureAndArrange = element._layoutBatchNeedsMeasureAndArrange;
            var hasChildLayoutChange = element._layoutBatchHasChildLayoutChange;
            element._layoutBatchNeedsMeasureAndArrange = false;
            element._layoutBatchHasChildLayoutChange = false;

            if (needsMeasureAndArrange)
            {
                element.MeasureAndArrange();
            }
            else if (hasChildLayoutChange)
            {
                element.OnChildLayoutChanged();
            }
        }
    }

    /// <summary>Re-measures this element if its MaxScrollOffset changed which scrollbars Auto calls for, outside of its own Measure.</summary>
    /// <remarks>Inside Measure the settle loop handles it instead; inside a layout batch it's deferred to the batch's end, so clearing and refilling a grid re-measures once rather than flipping the bar on every child.</remarks>
    protected void SettleScrollbarsOutsideMeasure()
    {
        if (_measureDepth > 0 || _geometry.DisplayMode == ElementDisplayMode.Minimized || !AutoScrollbarVisibilityDiffers(out _, out _))
        {
            return;
        }

        MeasureAndArrangeNowOrDeferToLayoutBatch();
    }

    private bool AutoScrollbarVisibilityDiffers(out bool showVertical, out bool showHorizontal)
    {
        var isAuto = _scrollbars.Visibility == ScrollbarVisibility.Auto;
        showVertical = isAuto && CanUserScrollVertical && _maxScrollOffset.Y > ScrollbarOverflowThreshold;
        showHorizontal = isAuto && CanUserScrollHorizontal && _maxScrollOffset.X > ScrollbarOverflowThreshold;
        return showVertical != _scrollbars.ShowVertical || showHorizontal != _scrollbars.ShowHorizontal;
    }

    /// <summary>A scrollable element's MaxScrollOffset: how far its children's extent exceeds its content size.</summary>
    private void RecalculateScrollBoundsFromChildren()
    {
        var childrenExtent = ChildrenExtent();
        SetMaxScrollOffset(new Vector2(childrenExtent.X - _contentState.Size.X, childrenExtent.Y - _contentState.Size.Y));
    }

    /// <summary>The right and bottom edges of this element's visible children, in content coordinates: what a WrapContent element sizes itself around and a scrolling one scrolls over.</summary>
    /// <remarks>
    /// Tiled children are placed where RetileChildren will put them from their current sizes, not where the last
    /// Arrange left them: Measure runs before Arrange, so a child whose size just changed hasn't been re-tiled yet.
    /// Relative position + measured size, never the absolute Rectangle, for the same reason.
    /// </remarks>
    private Vector2 ChildrenExtent()
    {
        var extent = Vector2.Zero;
        var nextTileOffset = _childrenTileMode == ChildElementTileMode.Floating ? 0f : FirstTileOffset;
        foreach (var childElement in _children)
        {
            if (!childElement.IsVisible)
            {
                continue;
            }

            var childSize = childElement._geometry.CurrentSize;
            var childPosition = _childrenTileMode switch
            {
                ChildElementTileMode.Horizontal => new Vector2(nextTileOffset, 0),
                ChildElementTileMode.Vertical => new Vector2(0, nextTileOffset),
                _ => childElement._geometry.RelativePosition,
            };
            nextTileOffset += (_childrenTileMode == ChildElementTileMode.Horizontal ? childSize.X : childSize.Y) + childElement._geometry.SpacingAfter + _childGap;
            extent = Vector2.Max(extent, childPosition + childSize);
        }

        return _childrenTileMode switch
        {
            ChildElementTileMode.Horizontal => extent + new Vector2(TrailingTileInset, 0),
            ChildElementTileMode.Vertical => extent + new Vector2(0, TrailingTileInset),
            _ => extent,
        };
    }

    /// <summary>Re-lays out this element after one of its children was added, removed, shown, hidden, resized or moved outside this element's own Measure.</summary>
    /// <remarks>
    /// The one place a parent reacts to a child: a WrapContent element re-fits around its children (and so on up its
    /// WrapContent ancestors); any other re-tiles them, so the siblings after the child move at once, and recalculates its
    /// scroll range from where they now are. All of it waits for the end of an open layout batch (BeginLayoutBatch). A
    /// Minimized element does nothing: its children are re-laid out when it is restored.
    /// </remarks>
    private void OnChildLayoutChanged()
    {
        if (_geometry.DisplayMode == ElementDisplayMode.Minimized)
        {
            return;
        }

        if (_layoutBatchDepth > 0)
        {
            _layoutBatchHasChildLayoutChange = true;
            if (_children.Count == 0 && _geometry.DisplayMode != ElementDisplayMode.WrapContent)
            {
                RecalculateScrollBoundsFromChildren();
            }

            return;
        }

        if (_geometry.DisplayMode == ElementDisplayMode.WrapContent)
        {
            MeasureAndArrange();
            return;
        }

        if (_childrenTileMode != ChildElementTileMode.Floating)
        {
            if (FindRemainingSpaceFiller() is { } filler)
            {
                filler.Measure(ComputeChildAvailableSize(this, filler, _contentState.Size));
            }

            Arrange();
        }

        if (CanUserScrollVertical || CanUserScrollHorizontal)
        {
            RecalculateScrollBoundsFromChildren();
            SettleScrollbarsOutsideMeasure();
        }
    }

    /// <summary>
    /// Entry point for a full re-layout: measures this window's (and its subtree's) sizes
    /// bottom-up where needed, then arranges absolute positions/rectangles top-down. See
    /// Measure/Arrange below for why this is split into two passes rather than one.
    /// </summary>
    /// <remarks>
    /// Measures against exactly what the parent's own pass would offer (ContentSizeOfferedToChildren), so an element
    /// is the same size whichever side started the measure. A WrapContent parent's size depends on its children, so it
    /// is the same size whichever side started the measure. When its size changed, or it was attached or moved since,
    /// the parent hears of it (OnChildLayoutChanged). Nothing is measured under a Minimized parent: it has no content
    /// area to measure against.
    /// </remarks>
    internal void MeasureAndArrange()
    {
        if (_parent is { DisplayMode: ElementDisplayMode.Minimized })
        {
            return;
        }

        var previousSize = _geometry.CurrentSize;
        Measure(OfferedAvailableSize());
        Arrange();

        if (_parent is null || (_geometry.CurrentSize == previousSize && !_hasUnreportedLayoutChange))
        {
            return;
        }

        _hasUnreportedLayoutChange = false;
        _parent.OnChildLayoutChanged();
    }

    /// <summary>The content size this element's own Measure hands its children: when WrapContent, the most its content area can be within its cap (its own size isn't known until theirs is), else its content size.</summary>
    private Vector2 ContentSizeOfferedToChildren()
    {
        if (_geometry.DisplayMode == ElementDisplayMode.WrapContent)
        {
            var chromeSize = BorderInsetDoubled + ChildContentPaddingDoubled + new Vector2(0, WrapContentHeaderHeight) + ScrollbarGutterSize;
            return Vector2.Max(Vector2.Zero, EffectiveMaximumSize - chromeSize);
        }

        return _contentState.Size;
    }

    /// <summary>
    /// Per axis: a scrollable parent (see AddChildWindow/RecalculateScrollBoundsFromChildren)
    /// deliberately lets its children exceed its own content size on that axis -- overflow is
    /// meant to be revealed by scrolling, not clamped away -- so on that axis the child's own
    /// MaximumSize (its authored cap, else the screen) is the real constraint
    /// instead of the parent's visible content size. Otherwise a scrollable parent's
    /// children would be reclamped to its small content size on every Measure, whatever
    /// Layout.MaximumSize asked for.
    ///
    /// Shared by both MeasureAndArrange (asking "what's available to me from my parent?") and
    /// MeasureChildren (asking the same question for each of its own children while cascading a
    /// remeasure down the tree) -- so a cascading remeasure (an ancestor
    /// being resized) keeps a scrollable column's rows at their size and reveals less of them.
    /// </summary>
    private static Vector2 ComputeChildAvailableSize(Element parent, Element child, Vector2 parentContentSize)
    {
        // parentContentSize is parent.ContentSize (or, from Measure's own cascade, the equally
        // footer-shrunk _contentState.Size) -- already excludes parent.FooterHeight (see
        // RecalculateFixedSize/RecalculateFillSize). The footer host window itself (see
        // Window.SetFooterContent) is positioned at RelativePosition.Y == parent.ContentSize.Y,
        // i.e. exactly the boundary that exclusion creates -- without adding FooterHeight back
        // here, "remaining space" collapses to precisely zero for it every time, regardless of
        // its own requested height. Every other child's own DESIRED size already respects the
        // smaller, footer-excluded ContentSize on its own merits (every current consumer reads
        // ContentSize directly to decide what to ask for), so relaxing this shared cap doesn't
        // let one bleed into the footer band. Applied here,
        // not by each caller individually -- MeasureAndArrange (a child's own first measure,
        // called from Initialize/SetBounds) and Measure's own MeasureChildren cascade (an
        // already-attached child's later remeasure) are two separate call sites that both need
        // it.
        var effectiveParentContentSize = parentContentSize + new Vector2(0, parent.FooterHeight);
        var rawAvailableSize = effectiveParentContentSize - child._geometry.RelativePosition;
        if (parent._childrenTileMode == ChildElementTileMode.Horizontal)
        {
            rawAvailableSize.Y = effectiveParentContentSize.Y;
            rawAvailableSize.X = parent.TakesRemainingSpace(child)
                ? parent.RemainingMainAxisSpace(child, effectiveParentContentSize.X)
                : rawAvailableSize.X + parent.FillerSpaceBefore(child);
        }
        else if (parent._childrenTileMode == ChildElementTileMode.Vertical)
        {
            rawAvailableSize.X = effectiveParentContentSize.X;
            rawAvailableSize.Y = parent.TakesRemainingSpace(child)
                ? parent.RemainingMainAxisSpace(child, effectiveParentContentSize.Y)
                : rawAvailableSize.Y + parent.FillerSpaceBefore(child);
        }

        var childMaximumSize = child.MaximumSize;
        return new Vector2(
            parent.CanUserScrollHorizontal ? childMaximumSize.X : rawAvailableSize.X,
            parent.CanUserScrollVertical ? childMaximumSize.Y : rawAvailableSize.Y);
    }

    /// <summary>Whether child, marked FillsRemaining, is given the main-axis space its siblings leave: this element tiles its children, isn't WrapContent and doesn't scroll along its tiling axis, so it has a bounded space to leave.</summary>
    /// <remarks>Only the first visible child marked FillsRemaining takes it; any other keeps its own size.</remarks>
    private bool TakesRemainingSpace(Element child) =>
        child._geometry.FillsRemaining && FindRemainingSpaceFiller() == child;

    /// <summary>The first visible child marked FillsRemaining when this element has bounded space along its tiling axis to leave it, else null.</summary>
    private Element? FindRemainingSpaceFiller()
    {
        if (!LeavesRemainingSpace)
        {
            return null;
        }

        foreach (var childElement in _children)
        {
            if (childElement.IsVisible && childElement._geometry.FillsRemaining)
            {
                return childElement;
            }
        }

        return null;
    }

    /// <summary>Whether a child marked FillsRemaining has been added and this element has bounded space along its tiling axis to leave it.</summary>
    private bool LeavesRemainingSpace => _hasAddedFillsRemainingChild
        && _geometry.DisplayMode != ElementDisplayMode.WrapContent
        && _childrenTileMode switch
        {
            ChildElementTileMode.Horizontal => !CanUserScrollHorizontal,
            ChildElementTileMode.Vertical => !CanUserScrollVertical,
            _ => false,
        };

    /// <summary>The main-axis size of the filler tiled before child, or zero when none is: space child's position counts that is the filler's to give back, so a child after it may grow into it.</summary>
    private float FillerSpaceBefore(Element child)
    {
        if (!LeavesRemainingSpace)
        {
            return 0f;
        }

        foreach (var childElement in _children)
        {
            if (childElement == child)
            {
                return 0f;
            }

            if (childElement.IsVisible && childElement._geometry.FillsRemaining)
            {
                return _childrenTileMode == ChildElementTileMode.Horizontal ? childElement._geometry.CurrentSize.X : childElement._geometry.CurrentSize.Y;
            }
        }

        return 0f;
    }

    /// <summary>What mainAxisContentSize leaves for filler after every other visible child's size, the SpacingAfter of each child but the last, and the gaps between them; never negative.</summary>
    private float RemainingMainAxisSpace(Element filler, float mainAxisContentSize)
    {
        var isHorizontal = _childrenTileMode == ChildElementTileMode.Horizontal;
        var usedSpace = FirstTileOffset + TrailingTileInset;
        Element? previousVisibleChild = null;
        foreach (var childElement in _children)
        {
            if (!childElement.IsVisible)
            {
                continue;
            }

            if (previousVisibleChild is not null)
            {
                usedSpace += previousVisibleChild._geometry.SpacingAfter + _childGap;
            }

            if (childElement != filler)
            {
                usedSpace += isHorizontal ? childElement._geometry.CurrentSize.X : childElement._geometry.CurrentSize.Y;
            }

            previousVisibleChild = childElement;
        }

        return System.Math.Max(0f, mainAxisContentSize - usedSpace);
    }

    /// <summary>Grows a filler (TakesRemainingSpace) along its parent's tiling axis to all the space it was offered, within its minimum and maximum; anything else is left as measured.</summary>
    /// <remarks>Run right after the element's own size is computed, so a Fixed or Fill filler's children are measured against the stretched content.</remarks>
    private void StretchToRemainingSpace()
    {
        if (_parent is null || !_parent.TakesRemainingSpace(this))
        {
            return;
        }

        var isHorizontal = _parent._childrenTileMode == ChildElementTileMode.Horizontal;
        var offeredSize = isHorizontal ? EffectiveMaximumSize.X : EffectiveMaximumSize.Y;
        var minimumSize = isHorizontal ? _geometry.MinimumSize.X : _geometry.MinimumSize.Y;
        var currentSize = isHorizontal ? _geometry.CurrentSize.X : _geometry.CurrentSize.Y;
        var growth = System.Math.Max(offeredSize, minimumSize) - currentSize;
        if (growth <= 0f)
        {
            return;
        }

        var growthVector = isHorizontal ? new Vector2(growth, 0) : new Vector2(0, growth);
        _geometry.CurrentSize += growthVector;
        _contentState.Size += growthVector;
        _contentState.BackgroundSize += growthVector;
        if (isHorizontal)
        {
            _headerState.Size.X += growth;
        }
    }

    /// <summary>
    /// Bottom-up size computation. WrapContent needs its children's sizes to compute its
    /// own, so it measures children first, offering them the most its content area can be
    /// within its own cap (the same resolution Android's View.measure() uses for WRAP_CONTENT,
    /// AT_MOST: a wrap-content node's own final size isn't known yet, so it offers children an
    /// upper bound rather than a size). Fixed/Fill/Minimized's
    /// own size never depends on children, so they compute themselves first and hand children
    /// their own now-final content size as the real constraint.
    /// </summary>
    private void Measure(Vector2 availableSize)
    {
        var previousSize = _geometry.CurrentSize;
        var previousContentSize = _contentState.Size;
        _geometry.AvailableSize = availableSize;

        if (_geometry.DisplayMode == ElementDisplayMode.Minimized)
        {
            // No MeasureChildren here -- a collapsed element has no real content area to
            // measure children against (RecalculateMinimizedSize deliberately zeroes
            // ContentSize), and re-measuring them against that zero region would clamp a
            // Fixed-mode child down to nothing, permanently corrupting it and, via
            // RetileChildren's position chaining, every later Vertical/Horizontal sibling too. Children simply
            // keep whatever size/position they already had -- Element.Initialize's own matching
            // guard means a child added while its parent is Minimized never had a real
            // measurement in the first place, so it just keeps its Build-time OriginalSize until
            // this element's next real (non-Minimized) Measure/Arrange pass reaches it.
            RecalculateMinimizedSize();
        }
        else
        {
            _measureDepth++;
            try
            {
                for (var settlePass = 0; ; settlePass++)
                {
                    MeasureOwnSizeAndChildren();

                    if (!AutoScrollbarVisibilityDiffers(out var showVertical, out var showHorizontal))
                    {
                        break;
                    }

                    if (settlePass == MaximumScrollbarSettlePasses)
                    {
                        Debug.Fail("Scrollbar visibility did not settle -- content grew as the content area widened.");
                        break;
                    }

                    _scrollbars.ShowVertical = showVertical;
                    _scrollbars.ShowHorizontal = showHorizontal;
                }
            }
            finally
            {
                _measureDepth--;
            }
        }

        if (_geometry.CurrentSize != previousSize)
        {
            Resized?.Invoke(this);
        }

        if (_contentState.Size != previousContentSize)
        {
            ContentResized?.Invoke(this);
        }
    }

    /// <summary>One pass of Measure for a non-Minimized element: its own size, its children, and its scroll bounds, all under the current scrollbar visibility.</summary>
    private void MeasureOwnSizeAndChildren()
    {
        switch (_geometry.DisplayMode)
        {
            case ElementDisplayMode.WrapContent:
                MeasureChildren(ContentSizeOfferedToChildren());
                RecalculateWrapContentSize();
                StretchToRemainingSpace();
                break;
            case ElementDisplayMode.Fixed:
                RecalculateFixedSize();
                StretchToRemainingSpace();
                MeasureChildren(_contentState.Size);
                break;
            case ElementDisplayMode.Fill:
                RecalculateFillSize();
                StretchToRemainingSpace();
                MeasureChildren(_contentState.Size);
                break;
            default:
                throw new NotImplementedException("No default display mode.");
        }

        // FooterHeight relaxation lives in ComputeChildAvailableSize itself (see its own doc
        // comment), not here -- both this cascade and MeasureAndArrange's own first-measure
        // call site route through it, so it only needs applying once.

        // Every measure, since this element or any of its children may have changed size in it.
        // Gated on having actual children: a
        // childless scrollable element (TextWindow/TextBox, scrolling wrapped text rather than
        // child Elements) already computes its own correct MaxScrollOffset from text metrics in
        // its own RecalculateFixedSize/RecalculateFillSize/RecalculateWrapContentSize override
        // (see TextWindow.UpdateScrollBounds) -- recalculating "from children" here as well
        // would just zero it back out, clobbering that already-correct value with the fact that
        // there's nothing to sum over.
        if ((CanUserScrollVertical || CanUserScrollHorizontal) && _children.Count > 0)
        {
            RecalculateScrollBoundsFromChildren();
        }
    }

    /// <remarks>A child taking the space the others leave (FillsRemaining) is measured last, once the space is known.</remarks>
    private void MeasureChildren(Vector2 availableContentSize)
    {
        Element? filler = null;
        foreach (var childElement in _children)
        {
            // An invisible child is excluded from measurement entirely -- the same
            // Visibility.Collapsed/View.GONE treatment RecalculateWrapContentSize and
            // RetileChildren give it, not just skipped when sizing this element around its
            // children. Becoming visible again measures it (the IsVisible setter), so nothing is
            // permanently stale once it reappears.
            if (!childElement.IsVisible)
            {
                continue;
            }

            if (filler is null && TakesRemainingSpace(childElement))
            {
                filler = childElement;
                continue;
            }

            childElement.Measure(ComputeChildAvailableSize(this, childElement, availableContentSize));
        }

        filler?.Measure(ComputeChildAvailableSize(this, filler, availableContentSize));
    }

    /// <summary>Measures and arranges this element's children against its content as it stands, for an element its parent's layout pass never reaches (a title button, placed by Button.PositionInHeader).</summary>
    protected void LayOutChildrenInPlace()
    {
        MeasureChildren(_contentState.Size);
        RetileChildren();
        foreach (var childElement in _children)
        {
            if (childElement.IsVisible)
            {
                childElement.Arrange();
            }
        }
    }

    /// <summary>
    /// Top-down absolute-position/rectangle assignment, run only after every node in this
    /// subtree has already been measured (see Measure) -- RecalculateRectangles and
    /// RecalculateHeaderExtras both read sizes that must already be final.
    /// </summary>
    protected void Arrange()
    {
        RecalculateAbsolutePositions();
        RecalculateRectangles();
        RecalculateHeaderExtras();

        RetileChildren();

        foreach (var childElement in _children)
        {
            if (!childElement.IsVisible)
            {
                continue;
            }

            childElement.Arrange();
        }
    }

    /// <summary>
    /// Recomputes RelativePosition for every child from ChildElementTileMode, purely from each
    /// child's current CurrentSize -- Horizontal/Vertical chain each child off the previous
    /// sibling's already-Measured position+size; Floating leaves position alone entirely (the
    /// creator owns it). Run on every Arrange pass rather than only when a child is added or
    /// removed -- the same way a real layout engine's stack/linear panel (WPF's StackPanel,
    /// Android's LinearLayout) recomputes every child's offset on every layout pass instead of
    /// baking positions in once at insertion time.
    ///
    /// This replaces the old RetileChildrenFrom, which ran only from AddChild/RemoveChild and
    /// only from the mutated index onward -- baking each child's position in once, from whatever
    /// CurrentSize its siblings happened to have at that exact moment. That broke the moment a
    /// child was added to a Vertical/Horizontal-tiled parent (e.g. Folder) while the parent was
    /// Minimized: Measure's own Minimized guard leaves a not-yet-measured child at its Build-time
    /// OriginalSize, but nothing ever re-chained positions once the parent later expanded and
    /// remeasured children for real -- every sibling positioned during that degenerate window
    /// stayed corrupted forever. Recomputing fully, every Arrange pass, from whatever CurrentSize
    /// each child currently holds (always correct by the time Arrange runs, since Measure always
    /// precedes Arrange in MeasureAndArrange) makes this immune to when in an element's lifecycle
    /// a child was added -- before this element's own first Initialize, after it while collapsed,
    /// or after it while expanded all converge on the same correct layout.
    /// </summary>
    private void RetileChildren()
    {
        if (_childrenTileMode == ChildElementTileMode.Floating)
        {
            return;
        }

        // An invisible child neither occupies tiling space nor advances the layout cursor for
        // later siblings -- the same "collapsed elements are skipped by layout" semantics WPF's
        // Visibility.Collapsed and Android's View.GONE use, chained off the last VISIBLE sibling
        // instead of strictly the previous index.
        // Relative to this element's own (already ContentPadding-inset) ContentAbsolutePosition
        // -- see RecalculateAbsolutePositions -- so the padding itself is applied exactly once,
        // uniformly for every child regardless of tile mode; the first child starts at (0,0), not
        // ContentPadding, to avoid double-applying it here too.
        var isHorizontal = _childrenTileMode == ChildElementTileMode.Horizontal;
        var crossAxisContentSize = isHorizontal ? _contentState.Size.Y : _contentState.Size.X;
        var nextTileOffset = FirstTileOffset;

        foreach (var childElement in _children)
        {
            if (!childElement.IsVisible)
            {
                continue;
            }

            var childSize = childElement._geometry.CurrentSize;
            var crossAxisOffset = CrossAxisOffset(crossAxisContentSize, isHorizontal ? childSize.Y : childSize.X);
            childElement._geometry.RelativePosition = isHorizontal
                ? new Vector2(nextTileOffset, crossAxisOffset)
                : new Vector2(crossAxisOffset, nextTileOffset);

            nextTileOffset += (isHorizontal ? childSize.X : childSize.Y) + childElement._geometry.SpacingAfter + _childGap;
        }
    }

    /// <summary>Where ChildCrossAlignment places a child crossAxisChildSize across in crossAxisContentSize, to the whole pixel; at the start when it doesn't fit.</summary>
    private float CrossAxisOffset(float crossAxisContentSize, float crossAxisChildSize)
    {
        var spareSpace = crossAxisContentSize - crossAxisChildSize;
        if (spareSpace <= 0f)
        {
            return 0f;
        }

        return _childCrossAlignment switch
        {
            ChildCrossAlignment.Center => MathF.Floor(spareSpace / 2f),
            ChildCrossAlignment.End => spareSpace,
            _ => 0f,
        };
    }

    private void RecalculateAbsolutePositions()
    {
        var previousAbsolutePosition = _geometry.AbsolutePosition;

        // A child's relative position is relative to the parent's content area, not the
        // parent's outer  bounds -- matching Build's own initial computation
        // below.
        _geometry.AbsolutePosition = _parent != null
            ? _parent.ContentAbsolutePosition + _geometry.RelativePosition - _parent.ScrollOffset
            : _geometry.RelativePosition;

        _headerState.AbsolutePosition = _geometry.AbsolutePosition + BorderInset;

        _contentState.BackgroundAbsolutePosition = new Vector2(
            _geometry.AbsolutePosition.X + BorderInset.X,
            _geometry.AbsolutePosition.Y + BorderInset.Y + HeaderInsetHeight);
        _contentState.AbsolutePosition = _contentState.BackgroundAbsolutePosition + ChildContentPadding;

        if (_geometry.AbsolutePosition != previousAbsolutePosition)
        {
            Moved?.Invoke(this);
        }
    }

    /// <summary>
    /// Collapsed size when Minimized -- shrinks content to zero and clamps to whatever
    /// _header.Size currently holds (already set by the subclass's own Buil, e.g. a
    /// text-measured title height for Window or a fixed icon size for Folder). Window overrides
    /// this to actively re-measure its title text's width (see Window.RecalculateMinimizedWindowSize),
    /// since title text can change after construction (SetText); this generic default doesn't
    /// re-measure anything, just re-clamps the header's last-known size.
    /// </summary>
    protected virtual void RecalculateMinimizedSize()
    {
        _contentState.Size = Vector2.Zero;
        _contentState.BackgroundSize = Vector2.Zero;

        var windowSize = _headerState.Size + BorderInsetDoubled;

        _geometry.CurrentSize = new Vector2(
            MathHelper.Clamp(windowSize.X, _geometry.MinimumSize.X, EffectiveMaximumSize.X),
            windowSize.Y);
    }

    protected virtual void RecalculateFixedSize()
    {
        var effectiveMaximumSize = EffectiveMaximumSize;
        _geometry.CurrentSize = new Vector2(
            MathHelper.Clamp(_geometry.OriginalSize.X, _geometry.MinimumSize.X, effectiveMaximumSize.X),
            MathHelper.Clamp(_geometry.OriginalSize.Y, _geometry.MinimumSize.Y, effectiveMaximumSize.Y));

        // Resize horizontally to fit the new element's size, but keep the vertical size.
        _headerState.Size = new Vector2(
            _geometry.CurrentSize.X - BorderInsetDoubled.X,
            _headerState.OriginalSize.Y - BorderInset.Y);

        // Content sits below the header (which itself already accounts for just the top
        // border) and above the bottom border, so its own height must clear both the top and
        // bottom border -- BorderInsetDoubled.Y, not BorderInset.Y. Getting this wrong left no
        // room for a bottom border strip, so content's own background fill (drawn after the
        // border in Draw()) painted directly over it.
        _contentState.BackgroundSize = new Vector2(
            _geometry.CurrentSize.X - BorderInsetDoubled.X,
            _geometry.CurrentSize.Y - BorderInsetDoubled.Y - HeaderInsetHeight);
        _contentState.Size = _contentState.BackgroundSize - ChildContentPaddingDoubled - new Vector2(0, FooterHeight) - ScrollbarGutterSize;
    }

    protected virtual void RecalculateFillSize()
    {
        _geometry.CurrentSize = EffectiveMaximumSize;

        _headerState.Size = new Vector2(
            _geometry.CurrentSize.X - BorderInsetDoubled.X,
            _headerState.OriginalSize.Y - BorderInset.Y);

        _contentState.BackgroundSize = _geometry.CurrentSize
            - (_headerState.ShowHeader
                ? _headerState.Size
                : Vector2.Zero)
            - BorderInsetDoubled;
        _contentState.Size = _contentState.BackgroundSize - ChildContentPaddingDoubled - new Vector2(0, FooterHeight) - ScrollbarGutterSize;
    }

    protected virtual void RecalculateWrapContentSize()
    {
        _contentState.Size = _canContainChildren ? ChildrenExtent() : Vector2.Zero;

        // Children's own RelativePosition values are relative to this element's ContentAbsolutePosition,
        // which is ALREADY inset by ChildContentPadding (see RecalculateAbsolutePositions) -- so
        // ChildrenExtent measures only the children's own footprint, with no padding baked
        // in yet. The background adds ChildContentPaddingDoubled (gated on CanContainChildren alone,
        // not "and has a child right now" -- see its own doc comment) for both that leading inset and
        // a matching trailing gap, even while still childless, so a childless CanContainChildren
        // element (e.g. Folder before its first child is added) never has to size its header (see
        // MinimumHeaderWidth) from a literal (0,0) background. It also adds the scrollbars shown.
        var scrollbarGutterSize = ScrollbarGutterSize;
        var backgroundSize = _contentState.Size + ChildContentPaddingDoubled + scrollbarGutterSize;

        // A WrapContent element must be at least as wide as its header needs (e.g. Window's
        // title text + buttons -- see MinimumHeaderWidth), not just its content.
        if (_headerState.ShowHeader)
        {
            backgroundSize.X = System.Math.Max(backgroundSize.X, MinimumHeaderWidth());
        }

        // Never larger than its own cap leaves after the border and header; content past it is
        // clipped, and scrolls where the element allows scrolling.
        var wrapContentHeaderHeight = WrapContentHeaderHeight;
        backgroundSize = Vector2.Min(backgroundSize, Vector2.Max(Vector2.Zero, EffectiveMaximumSize - BorderInsetDoubled - new Vector2(0, wrapContentHeaderHeight)));

        // Size is the area children occupy -- padding and scrollbars excluded, as for Fixed and Fill.
        _contentState.BackgroundSize = backgroundSize;
        _contentState.Size = Vector2.Max(Vector2.Zero, backgroundSize - ChildContentPaddingDoubled - scrollbarGutterSize);

        _geometry.CurrentSize = backgroundSize;
        if (_headerState.ShowHeader)
        {
            _headerState.Size = new Vector2(backgroundSize.X, wrapContentHeaderHeight);
            _geometry.CurrentSize.Y += wrapContentHeaderHeight;
        }
        _geometry.CurrentSize += BorderInsetDoubled;
    }

    /// <summary>The header height RecalculateWrapContentSize gives a WrapContent element: its built height less the top border, or zero with no header.</summary>
    private float WrapContentHeaderHeight => _headerState.ShowHeader ? _headerState.OriginalSize.Y - BorderInset.Y : 0f;

    /// <summary>Recalculates draw rectangles from the current absolute positions/sizes.</summary>
    /// <summary>
    /// Derives every Rectangle (this element's own, its header's, its content's, its border
    /// edges) purely from whatever AbsolutePosition/CurrentSize/header-and-content Size are
    /// already sitting in _geometry/_headerState/_contentState -- pure geometry, agnostic to how
    /// those absolute positions were arrived at. Private protected (not private) so Button's own
    /// PositionInHeader can reuse it too: a title button's AbsolutePosition comes from an
    /// explicitly-supplied header host position rather than a parent (see PositionInHeader's own
    /// doc comment for why), but once that's set, deriving its Rectangles is identical work --
    /// no reason to duplicate this math a second time for that one case.
    /// </summary>
    private protected void RecalculateRectangles()
    {
        var previousRectangles = (_geometry.Rectangle, _headerState.Rectangle, _contentState.Rectangle);
        _geometry.Rectangle = new Rectangle((int)_geometry.AbsolutePosition.X, (int)_geometry.AbsolutePosition.Y, (int)_geometry.CurrentSize.X, (int)_geometry.CurrentSize.Y);
        _headerState.Rectangle = new Rectangle((int)_headerState.AbsolutePosition.X, (int)_headerState.AbsolutePosition.Y, (int)_headerState.Size.X, (int)_headerState.Size.Y);
        _contentState.Rectangle = new Rectangle((int)_contentState.AbsolutePosition.X, (int)_contentState.AbsolutePosition.Y, (int)_contentState.Size.X, (int)_contentState.Size.Y);
        _contentState.BackgroundRectangle = new Rectangle((int)_contentState.BackgroundAbsolutePosition.X, (int)_contentState.BackgroundAbsolutePosition.Y, (int)_contentState.BackgroundSize.X, (int)_contentState.BackgroundSize.Y);

        RecalculateBorderRectangles();
        RecalculateScrollbarRectangles();

        if (_isVisible && previousRectangles != (_geometry.Rectangle, _headerState.Rectangle, _contentState.Rectangle))
        {
            MarkTreeChanged();
        }
    }

    /// <summary>Tracks run along the right and bottom of the content background, above any footer; thumbs follow ScrollOffset, so this runs on every Arrange, including the one ScrollBy triggers.</summary>
    private void RecalculateScrollbarRectangles()
    {
        var thickness = (int)WindowChrome.ScrollbarThickness;
        var background = _contentState.BackgroundRectangle;
        var trackBottom = background.Bottom - (int)FooterHeight;

        if (_scrollbars.ShowVertical)
        {
            var trackHeight = trackBottom - background.Y - (_scrollbars.ShowHorizontal ? thickness : 0);
            var track = new Rectangle(background.Right - thickness, background.Y, thickness, System.Math.Max(0, trackHeight));
            var (thumbStart, thumbLength) = ComputeScrollbarThumbSpan(track.Y, track.Height, _contentState.Size.Y, _maxScrollOffset.Y, _scrollOffset.Y);
            _scrollbars.VerticalTrackRectangle = track;
            _scrollbars.VerticalThumbRectangle = new Rectangle(track.X, thumbStart, thickness, thumbLength);
        }
        else
        {
            _scrollbars.VerticalTrackRectangle = Rectangle.Empty;
            _scrollbars.VerticalThumbRectangle = Rectangle.Empty;
        }

        if (_scrollbars.ShowHorizontal)
        {
            var trackWidth = background.Width - (_scrollbars.ShowVertical ? thickness : 0);
            var track = new Rectangle(background.X, trackBottom - thickness, System.Math.Max(0, trackWidth), thickness);
            var (thumbStart, thumbLength) = ComputeScrollbarThumbSpan(track.X, track.Width, _contentState.Size.X, _maxScrollOffset.X, _scrollOffset.X);
            _scrollbars.HorizontalTrackRectangle = track;
            _scrollbars.HorizontalThumbRectangle = new Rectangle(thumbStart, track.Y, thumbLength, thickness);
        }
        else
        {
            _scrollbars.HorizontalTrackRectangle = Rectangle.Empty;
            _scrollbars.HorizontalThumbRectangle = Rectangle.Empty;
        }

        _scrollbars.CornerRectangle = _scrollbars.ShowVertical && _scrollbars.ShowHorizontal
            ? new Rectangle(background.Right - thickness, trackBottom - thickness, thickness, thickness)
            : Rectangle.Empty;
    }

    /// <summary>Start and length of a scrollbar thumb along its track: length proportional to how much of the content is visible (never below ScrollbarMinimumThumbLength), position proportional to how far it's scrolled.</summary>
    internal static (int Start, int Length) ComputeScrollbarThumbSpan(int trackStart, int trackLength, float visibleLength, float maxScrollOffset, float scrollOffset)
    {
        if (trackLength <= 0)
        {
            return (trackStart, 0);
        }

        if (maxScrollOffset <= 0f)
        {
            return (trackStart, trackLength);
        }

        var clampedVisibleLength = System.Math.Max(0f, visibleLength);
        var proportionalLength = trackLength * clampedVisibleLength / (clampedVisibleLength + maxScrollOffset);
        var minimumLength = System.Math.Min(WindowChrome.ScrollbarMinimumThumbLength, trackLength);
        var thumbLength = (int)MathF.Round(System.Math.Clamp(proportionalLength, minimumLength, trackLength));
        var scrolledFraction = System.Math.Clamp(scrollOffset / maxScrollOffset, 0f, 1f);
        var thumbStart = trackStart + (int)MathF.Round((trackLength - thumbLength) * scrolledFraction);

        return (thumbStart, thumbLength);
    }

    private void RecalculateBorderRectangles()
    {
        var (top, bottom, left, right) = BorderThickness.GetEdgeRectangles(_geometry.Rectangle, _border.Thickness);
        _border.TopRectangle = top;
        _border.BottomRectangle = bottom;
        _border.LeftRectangle = left;
        _border.RightRectangle = right;
    }

    internal void SetFocused(bool isFocused)
    {
        if (_isFocused == isFocused)
        {
            return;
        }

        _isFocused = isFocused;
        FocusChanged?.Invoke(this);
    }

    public void SetDisplayMode(ElementDisplayMode newDisplayMode)
    {
        if (newDisplayMode == _geometry.DisplayMode)
        {
            return;
        }

        _geometry.PreviousDisplayMode = _geometry.DisplayMode;
        _geometry.DisplayMode = newDisplayMode;
        MeasureAndArrange();
        DisplayModeChanged?.Invoke(this);
    }

    /// <summary>
    /// Repositions the element relative to its parent (or the screen, for a root element).
    /// For chrome behaviors that need to move an element --
    /// Resized/Moved fire automatically through MeasureAndArrange.
    /// </summary>
    /// <remarks>
    /// The position it already has does nothing. A move that leaves the space offered to this element as it was (a root's,
    /// a scrolling parent's child's) changes no size, so the subtree is arranged and not measured.
    /// </remarks>
    public void SetRelativePosition(Vector2 relativePosition)
    {
        if (_geometry.RelativePosition == relativePosition)
        {
            return;
        }

        SetRelativePositionField(relativePosition);

        if (_parent is { DisplayMode: ElementDisplayMode.Minimized })
        {
            return;
        }

        if (OfferedAvailableSize() != _geometry.AvailableSize)
        {
            MeasureAndArrange();
            return;
        }

        Arrange();

        if (_parent is null)
        {
            return;
        }

        _hasUnreportedLayoutChange = false;
        _parent.OnChildLayoutChanged();
    }

    /// <summary>The space this element's parent offers it now, or its MaximumSize for a root: what MeasureAndArrange measures against.</summary>
    private Vector2 OfferedAvailableSize() => _parent is null
        ? MaximumSize
        : ComputeChildAvailableSize(_parent, this, _parent.ContentSizeOfferedToChildren());

    /// <summary>Writes RelativePosition, noting a real move so the next MeasureAndArrange reports it to the parent (its scroll range and wrap-around depend on where children are).</summary>
    private void SetRelativePositionField(Vector2 relativePosition)
    {
        if (_geometry.RelativePosition != relativePosition)
        {
            _geometry.RelativePosition = relativePosition;
            _hasUnreportedLayoutChange = true;
        }
    }

    /// <summary>
    /// Sets the Fixed-mode size. Only display mode Fixed reads this size --
    /// Fill/WrapContent compute size from the parent/content instead, so this method has no
    /// visible effect on a Fill or WrapContent element, matching that an element can't be
    /// manually resized while it's set to auto-size.
    /// </summary>
    public void SetSize(Vector2 size)
    {
        _geometry.OriginalSize = size;
        MeasureAndArrange();
    }

    /// <summary>Makes this element Fixed at size, in one layout pass whatever its display mode was.</summary>
    /// <remarks>For an element built WrapContent to learn the width its content needs (a menu row, a chip), then fixed at a width and height its owner chooses.</remarks>
    public void SetFixedSize(Vector2 size)
    {
        _geometry.OriginalSize = size;
        if (_geometry.DisplayMode == ElementDisplayMode.Fixed)
        {
            MeasureAndArrange();
            return;
        }

        SetDisplayMode(ElementDisplayMode.Fixed);
    }

    /// <summary>
    /// Sets MinimumSize after construction -- Build only ever sets it once, from
    /// ElementOptions.Layout.MinimumSize (see its own doc comment), which doesn't work for a
    /// Fixed-mode window computing its own natural (content-driven) size at runtime rather than
    /// knowing it upfront at CreateElement time. Does not itself trigger a re-measure -- call
    /// SetSize afterward if the current size also needs to move up to the new floor.
    /// </summary>
    public void SetMinimumSize(Vector2 minimumSize) => _geometry.MinimumSize = minimumSize;

    /// <summary>Sets the authored cap after construction, replacing Layout.MaximumSize.</summary>
    /// <remarks>Measure never changes it. Does not itself re-measure -- call SetSize afterward if the current size also needs to follow the new cap.</remarks>
    public void SetMaximumSize(Vector2 maximumSize) => _geometry.AuthoredMaximumSize = maximumSize;

    /// <summary>
    /// Sets relative position and Fixed-mode size together in one MeasureAndArrange pass --
    /// needed for left/top-edge resize, which must move position and
    /// size together to keep the opposite edge visually fixed. A separate SetSize then
    /// SetRelativePosition would relayout twice and fire Resized then Moved from two calls
    /// instead of one.
    /// </summary>
    public void SetBounds(Vector2 relativePosition, Vector2 size)
    {
        SetRelativePositionField(relativePosition);
        _geometry.OriginalSize = size;
        MeasureAndArrange();
    }

    /// <summary>The temporary placement this element holds, if any (PlaceTemporarily).</summary>
    private TemporaryPlacement? _temporaryPlacement;

    /// <summary>Whether this element holds a temporary placement: something else decides its size until it ends, so it shouldn't resize itself meanwhile.</summary>
    public bool IsTemporarilyPlaced => _temporaryPlacement is not null;

    /// <summary>Records where this element sits, how big it is, whether the user may change that, and whether it scrolls vertically (ElementPlacement).</summary>
    public ElementPlacement CapturePlacement() => new(
        _geometry.RelativePosition,
        _geometry.DisplayMode,
        _geometry.PreviousDisplayMode,
        _geometry.OriginalSize,
        _geometry.MinimumSize,
        _geometry.AuthoredMaximumSize,
        CanUserMove,
        CanUserResize,
        CanUserScrollVertical,
        ScrollbarVisibility);

    /// <summary>Puts all of placement back in one layout pass, so Moved and Resized fire at most once and the parent is told once.</summary>
    /// <remarks>A root is kept on screen: a placement recorded on a larger screen is moved inside the one there is now. An element that no longer scrolls vertically is scrolled back to its top.</remarks>
    public void RestorePlacement(in ElementPlacement placement)
    {
        var displayModeChanged = placement.DisplayMode != _geometry.DisplayMode;
        CanUserMove = placement.CanUserMove;
        CanUserResize = placement.CanUserResize;
        CanUserScrollVertical = placement.CanUserScrollVertical;
        ScrollbarVisibility = placement.ScrollbarVisibility;
        _geometry.MinimumSize = placement.MinimumSize;
        _geometry.AuthoredMaximumSize = placement.AuthoredMaximumSize;
        _geometry.OriginalSize = placement.FixedSize;
        _geometry.DisplayMode = placement.DisplayMode;
        _geometry.PreviousDisplayMode = placement.PreviousDisplayMode;
        SetRelativePositionField(_parent is null ? RectangleClamp.ClampInside(placement.RelativePosition, RestoredSizeEstimate(placement), Render.ScreenSize) : placement.RelativePosition);
        MeasureAndArrange();
        TryApplyScrollOffset(_scrollOffset);

        if (displayModeChanged)
        {
            DisplayModeChanged?.Invoke(this);
        }
    }

    /// <summary>The size placement will give this element, for keeping a root on screen before it is measured: its Fixed size, else the size it has now.</summary>
    private Vector2 RestoredSizeEstimate(in ElementPlacement placement) =>
        placement.DisplayMode == ElementDisplayMode.Fixed ? placement.FixedSize : _geometry.CurrentSize;

    /// <summary>Makes this element Fixed at size, at position, until the returned handle is disposed, which restores the placement it had.</summary>
    /// <remarks>
    /// The minimum size is lowered only as far as size needs, and the authored maximum raised as far; with
    /// locksUserPlacement the user can't move or resize it meanwhile, and with scrollsVertically content that no longer
    /// fits scrolls, its scrollbar shown while it overflows. The handle can place it again (MoveTo). An element that
    /// closes while placed lets go of the handle without restoring.
    /// </remarks>
    /// <exception cref="InvalidOperationException">This element already holds a temporary placement: two features stacking placements on one element is a design error.</exception>
    public TemporaryPlacement PlaceTemporarily(Vector2 position, Vector2 size, bool locksUserPlacement, bool scrollsVertically = false)
    {
        if (_temporaryPlacement is not null)
        {
            throw new InvalidOperationException("This element already holds a temporary placement; dispose it before placing the element again.");
        }

        var handle = new TemporaryPlacement(this, CapturePlacement());
        _temporaryPlacement = handle;
        if (locksUserPlacement)
        {
            CanUserMove = false;
            CanUserResize = false;
        }

        if (scrollsVertically)
        {
            CanUserScrollVertical = true;
            ScrollbarVisibility = ScrollbarVisibility.Auto;
        }

        ApplyTemporaryBounds(position, size);
        return handle;
    }

    /// <summary>Fixed at size, at position, in one layout pass, the minimum and the authored maximum moved only as far as size needs.</summary>
    internal void ApplyTemporaryBounds(Vector2 position, Vector2 size)
    {
        var displayModeChanged = _geometry.DisplayMode != ElementDisplayMode.Fixed;
        _geometry.MinimumSize = Vector2.Min(_geometry.MinimumSize, size);
        if (_geometry.AuthoredMaximumSize is { } authoredMaximum)
        {
            _geometry.AuthoredMaximumSize = Vector2.Max(authoredMaximum, size);
        }

        if (displayModeChanged)
        {
            _geometry.PreviousDisplayMode = _geometry.DisplayMode;
            _geometry.DisplayMode = ElementDisplayMode.Fixed;
        }

        SetRelativePositionField(position);
        _geometry.OriginalSize = size;
        MeasureAndArrange();

        if (displayModeChanged)
        {
            DisplayModeChanged?.Invoke(this);
        }
    }

    /// <summary>handle was disposed: the placement it recorded goes back.</summary>
    internal void EndTemporaryPlacement(TemporaryPlacement handle)
    {
        if (!ReferenceEquals(_temporaryPlacement, handle))
        {
            return;
        }

        _temporaryPlacement = null;
        RestorePlacement(handle.Original);
    }

    /// <summary>
    /// Extension point for a subclass's own pluggable/swappable state that neither Build (which
    /// only resets what ElementOptions itself covers) nor ClearEventSubscriptions (events only)
    /// touches -- e.g. Window's own pluggable IElementContent, set via SetContent rather than
    /// through ElementOptions. Called by ElementPoolService.CloseElement for every element in a
    /// close cascade (this element and, via CloseAllChildren, every descendant), always before
    /// the element is actually returned to its pool -- not the same moment as the public Closed
    /// event above, which fires once, only for the element Close() was actually called on, before
    /// CloseElement even runs. No-op by default; override only if a subclass introduces its own
    /// side-channel pluggable reference.
    ///
    /// Deliberately a single targeted hook, not a blanket "reset every field" sweep: Build already
    /// re-initializes ordinary per-use state (position, size, colors, chrome flags) from
    /// ElementOptions on every rent, and a reflective full-field reset would have no way to tell
    /// permanent constructor-captured wiring (fontService, elementPoolService, ...) from genuine
    /// per-use state without per-field annotation -- the same "easy to forget" problem this exists
    /// to solve, just automated. A Window whose _content isn't cleared on pool-return would keep
    /// driving its previous use's content -- see Window's own override.
    ///
    /// Base Element implementation clears OnRightClicked itself -- it's a plain settable
    /// property, not a C# event, so ClearEventSubscriptions' reflection sweep (which only finds
    /// real `event` backing fields) never touches it; left uncleared, a pooled Element reused for
    /// an unrelated purpose would keep invoking whatever handler the *previous* owner wired.
    /// A subclass override must call base.OnClosed() to keep this, the same convention any
    /// override of a hook with real base behavior follows.
    /// </summary>
    protected internal virtual void OnClosed()
    {
        OnRightClicked = null;
        OnKeyPressed = null;
        _temporaryPlacement?.Abandon();
        _temporaryPlacement = null;
    }

    /// <summary>Called as the element closes, however it is closed, while its events still have their subscribers; does nothing by default.</summary>
    /// <remarks>For raising a last event about something left unfinished (a Slider's drag). Its children have closed by now, and what holds it is closing or about to lose it.</remarks>
    protected internal virtual void OnClosing() { }

    /// <summary>True from the moment Close starts until the element is back in its pool.</summary>
    private bool _isClosing;

    /// <summary>Raises Closed, then returns the element to its pool.</summary>
    /// <remarks>
    /// A Close reached again from inside the Closed handlers is a no-op: closing it there would pool the element while its
    /// handlers still run, a handler could rent it again as a new window, and the outer Close would then pool that live
    /// window, leaving it in its layer with no handler left to remove it.
    /// </remarks>
    public void Close()
    {
        if (_isClosing)
        {
            return;
        }

        _isClosing = true;
        try
        {
            Closed?.Invoke(this);
            ElementPoolService.CloseElement(this);
        }
        finally
        {
            _isClosing = false;
        }
    }
}
