using Engine.Utilities;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using UIEngine.Geometry;
using UIEngine.UI;
using UIEngine.UI.Chrome;

namespace UIEngine.Input;

/// <summary>
/// Translates raw keyboard/mouse state into the app's UI-level interactions. Elements live in
/// UiLayer tiers (see its own doc comment for what each one holds); a higher tier always wins
/// hit-testing over a lower one, regardless of screen position -- except Tooltip, the topmost,
/// which is never hit, so the pointer reaches whatever a tooltip covers. User (drag feedback)
/// holds nothing interactive today, so its priority doesn't matter in practice.
/// </summary>
public sealed class UiInputController
{
    /// <summary>MouseState.ScrollWheelValue's units per standard wheel detent -- the FNA/XNA convention, not configurable per-device.</summary>
    private const float WheelNotchValue = 120f;

    /// <summary>How far the cursor moves from where a button went down before the press is a drag (PointerGesture): the one tap-versus-drag distance, for a hook that tells the two apart itself.</summary>
    public const float TapThresholdPixels = PointerGesture.TapThresholdPixels;

    /// <summary>Content pixels scrolled per wheel detent -- roughly three lines of the 8pt font most window content uses, matching typical OS scroll-speed defaults.</summary>
    private const float ScrollPixelsPerNotch = 24f;

    /// <summary>How long Escape must be held (not just tapped) before it closes every closeable DynamicHUD window at once instead of just the topmost -- see CloseEverythingOnHeldEscape. Longer than short tap thresholds elsewhere (0.3s), so an ordinary tap can never accidentally read as a hold.</summary>
    private static readonly int EscapeHoldCloseAllFrames = GameTiming.FramesForSeconds(0.5f);

    /// <summary>How soon a second click must follow the first to count as a double-click.</summary>
    /// <remarks>
    /// The user's own double-click speed from the operating system (<see cref="OperatingSystemDoubleClickTime"/>), read
    /// once, with no buffer added; 0.3s where it can't be read. DispatchClick is the one place it is measured.
    /// </remarks>
    public static readonly int DoubleClickWindowFrames = GameTiming.FramesForSeconds(OperatingSystemDoubleClickTime.ReadSecondsOr(0.3f));

    /// <summary>Consecutive frames Escape has been held down, 0 while it's up -- see CloseEverythingOnHeldEscape.</summary>
    private int _escapeHeldFrames;

    /// <summary>Guards UiLayerStack.CloseAllClosableWindows to firing once per hold, not every frame past EscapeHoldCloseAllFrames, and to never firing in a hold whose press cancelled a content drag or found nothing to do -- reset the moment Escape is released.</summary>
    private bool _escapeHoldCloseAllFired;

    /// <summary>Advances once per Update -- the frame clock the double-click window is measured on.</summary>
    private int _frameCounter;

    /// <summary>The element that handled the last click, while a second click may still pair with it -- see DispatchClick.</summary>
    private HeldElement _lastClickHandler;

    /// <summary>The frame _lastClickHandler handled its click on.</summary>
    private int _lastClickFrame;

    /// <summary>The element that took the left press now held (Element.HandlePress), or none once it has closed -- it gets every held frame and the release.</summary>
    private HeldElement _pressHolder;

    private readonly UiLayerStack _layers;
    private Vector2 _screenSize;

    private KeyboardState _previousKeyboardState;

    /// <summary>This frame's key presses and which are used -- see RouteKeysAheadOfFocus.</summary>
    private readonly FrameKeys _frameKeys;

    /// <param name="Element">The element that took the press.</param>
    /// <param name="HeldFrames">Frames the key has been held since its press.</param>
    private readonly record struct RepeatingKey(Keys Key, HeldElement Element, int HeldFrames);

    /// <summary>The keys held down whose press repeats -- see RepeatHeldKeys.</summary>
    private readonly List<RepeatingKey> _repeatingKeys = [];

    private MouseState _previousMouseState;

    private ElementInteraction _activeInteraction = ElementInteraction.NotHit;
    private Vector2 _dragStartRelativePosition;
    private Vector2 _dragStartSize;

    /// <summary>Element.ScrollOffset captured at the start of a scrollbar thumb drag -- see Element.DragScrollbarThumb.</summary>
    private Vector2 _dragStartScrollOffset;

    /// <summary>Frames the mouse has been held on a scrollbar track since the press that paged it once.</summary>
    private int _scrollTrackHeldFrames;

    /// <summary>Which way the current scrollbar track press pages: -1 backward, 1 forward, 0 not at all (it landed level with the thumb).</summary>
    private int _scrollTrackPageDirection;

    /// <summary>Held this long on a scrollbar track, paging starts repeating -- the same timing as TextBox's key repeat.</summary>
    private static readonly int ScrollTrackRepeatInitialDelayFrames = GameTiming.FramesForSeconds(0.4f);

    private static readonly int ScrollTrackRepeatIntervalFrames = GameTiming.FramesForSeconds(0.05f);

    /// <summary>The element whose scrollbar is currently under the cursor, if any -- see SetHoveredScrollbar.</summary>
    private Element? _hoveredScrollbarElement;

    /// <summary>The left button's current press -- whether it is still a tap or has become a drag, for every left-button gesture.</summary>
    private readonly PointerGesture _leftGesture = new();

    /// <summary>The right button's current press -- a tap or a pan.</summary>
    private readonly PointerGesture _rightGesture = new();

    /// <summary>The element a right-mouse-button drag started over (hit-tested on press), or none while no right-drag is in progress or once it has closed -- see HandleRightDragStart/HandleRightDrag.</summary>
    private HeldElement _rightDragElement;

    /// <summary>The element that took the right press now held (Element.TakesRightPress), or none; while there is one, _rightDragElement is none.</summary>
    private HeldElement _rightPressHolder;

    /// <summary>
    /// The TextBox a left-button press landed on with Kind None, if any -- drives click-drag text
    /// selection (HandleTextSelectionDrag). Mirrors the right-drag pattern above
    /// (_rightDragElement/HandleRightDragStart/HandleRightDrag) rather than Move/Resize's
    /// ElementDragInteractionKind or the content-drag mechanism: neither of those
    /// fits a text-selection gesture, and a click-drag on a TextBox always resolves to Kind None
    /// (it's a plain content click, not a window-chrome drag).
    /// </summary>
    private HeldElement _textSelectionDragBox;

    /// <summary>Whether the current left press on a TextBox has become a selection drag -- its release then skips the ordinary content click, which would collapse the selection back down.</summary>
    private bool IsTextSelectionDrag => _textSelectionDragBox.Current is not null && _leftGesture.IsDrag;

    /// <summary>
    /// The content drag in progress, if any: what the pressed IContentDragSource picked up (see TryStartContentDrag),
    /// resolved against whatever's under the cursor on release by the IContentDropHandlers (see ResolveContentDrag).
    /// Independent of ActiveInteraction.Kind (which stays None for a plain content click on a drag source) -- tracked
    /// entirely by its own fields instead.
    /// </summary>
    private ContentDragStart? _contentDrag;

    /// <summary>The last drag's own on-screen size at the moment it started -- the ghost is drawn at this size rather than one fixed size for every drag, so it doesn't visibly jump in scale relative to wherever it was picked up from.</summary>
    private Vector2 _contentDragSourceSize;

    /// <summary>Frames since the current content-drag payload was captured (see TryStartContentDrag) -- reset there, incremented once per Update while a payload is held. Gates ContentDragGhostVisible below.</summary>
    private int _contentDragHeldFrames;

    /// <summary>Whether the current content drag's OnDragStarted has been announced -- reset with the payload.</summary>
    private bool _contentDragStartAnnounced;

    /// <summary>What the held press would have dragged had a handler not refused it, until the press moves far enough to be told so (OnDragStartRefused) or ends.</summary>
    private object? _refusedContentDragPayload;

    private static readonly int ContentDragGhostDelayFrames = GameTiming.FramesForSeconds(0.15f);

    /// <summary>The application's own raw-input rules, called in this order at fixed points of every Update -- see IUiInputHandler. An array, so the per-frame loops over it allocate no enumerator.</summary>
    /// <remarks>Replaced whole by AddInputHandler and RemoveInputHandler, never written in place, so a handler that adds or removes one mid-loop doesn't disturb the loop it runs in.</remarks>
    private IUiInputHandler[] _inputHandlers;

    /// <summary>What a content drop means, tried in this order on release until one claims it -- see IContentDropHandler.</summary>
    /// <remarks>Replaced whole by AddContentDropHandler and RemoveContentDropHandler, as _inputHandlers is.</remarks>
    private IContentDropHandler[] _contentDropHandlers;

    /// <summary>Owns the single shared Dropdown popup -- null in test setups that don't build one, in which case no context menu or dropdown ever opens and an already-open one (there can't be, without this) never needs dismissing.</summary>
    private readonly DropdownController? _dropdownController;

    /// <summary>Rewritten at the end of every Update -- see PointerState.</summary>
    private readonly PointerState _pointerState;

    /// <summary>The modifier keys held when the left button was last pressed, which the click at its release carries (Element.InputModifiers).</summary>
    private KeyModifiers _pressModifiers;

    /// <summary>UiLayerStack.IsMenuWindow and IsMenuModeExempt as the predicates TryHitTestWhere takes -- made once, since converting a method group allocates a delegate each time.</summary>
    private readonly Func<Element, bool> _isMenuWindow;

    private readonly Func<Element, bool> _isMenuModeExempt;

    private Element? _focusedElement;

    /// <summary>_focusedElement's PoolReturnCount when it gained focus -- a different count means it went back to its pool since, and may now be another widget.</summary>
    private int _focusedElementPoolReturnCount;

    /// <summary>What had focus as this update began, before any key was routed.</summary>
    private HeldElement _focusedElementBeforeKeys;

    /// <summary>
    /// The container (a parent's ChildElements, or the DynamicHUD tier) the currently focused
    /// element belonged to at the moment it gained focus -- see GetSiblingContainer and
    /// RedirectFocusAwayFrom. Snapshotted in SetFocus rather than recomputed at close/minimize
    /// time because a closing element may already have removed itself from that same list by
    /// then, depending on event subscription order.
    /// </summary>
    private IReadOnlyList<Element>? _focusedElementSiblings;

    /// <summary>The fallback focus target whenever a close/minimize redirect (see RedirectFocusAwayFrom) finds no sibling to move to -- e.g. dismissing the last open popup. Set once via SetDefaultFocusElement, the same composition-root role FocusElement already plays for initial focus.</summary>
    private Element? _defaultFocusElement;

    /// <summary>
    /// The focused element itself plus every ParentElement above it, up to its root -- e.g. a
    /// focused TextBox's chain is [textBox, popup]. Closing a window only ever fires Closed on
    /// that exact element, never on its still-open descendants (RemoveChildWindow doesn't raise
    /// anything on the child being removed) -- so closing a popup while its
    /// TextBox holds focus would otherwise never reach OnFocusedElementClosed at all, since
    /// _focusedElement (the TextBox) never itself closes. Subscribing Closed across the whole
    /// chain, not just the focused element, is what makes an ancestor closing still redirect
    /// focus away from whatever descendant currently holds it.
    /// </summary>
    private readonly List<Element> _focusedElementAncestorChain = [];

    /// <summary>
    /// Characters typed this frame, buffered from FNA's static TextInputEXT.TextInput event
    /// (subscribed once, in the constructor) and drained by RouteTextInputToFocusedElement.
    /// Per-instance, not static, so each UiInputController -- including the many short-lived
    /// ones tests construct -- only ever sees characters typed while it itself is subscribed.
    /// </summary>
    private readonly List<char> _pendingTextInput = [];

    /// <summary>Whether _pendingTextInput starts with a surrogate pair's first half kept from the last update; see TakeTypedText.</summary>
    private bool _isFirstHalfWaiting;

    /// <summary>
    /// Wraps TextInputEXT.StartTextInput/StopTextInput (see SyncTextInput) -- swappable in tests,
    /// since SDL_IsTextInputActive's real state isn't reliably observable in a headless test
    /// environment with no actual SDL window backing it (it reads false even right after a real
    /// StartTextInput() call). Tests substitute a
    /// call-recording fake and assert on that instead.
    /// </summary>
    internal Action StartTextInput = TextInputEXT.StartTextInput;

    /// <summary>See StartTextInput.</summary>
    internal Action StopTextInput = TextInputEXT.StopTextInput;

    /// <summary>Shows a hovered element's own TooltipText -- null in setups that build none, where no element tooltip ever shows.</summary>
    private readonly TooltipController? _tooltipController;

    /// <summary>The element the pointer is resting on for its tooltip, and for how many frames -- see UpdateElementTooltip.</summary>
    private Element? _tooltipHoveredElement;

    private int _tooltipHoveredFrames;

    /// <param name="inputHandlers">The application's raw-input rules, called in this order -- see IUiInputHandler.</param>
    /// <param name="contentDropHandlers">What a content drop means, tried in this order until one claims it -- see IContentDropHandler.</param>
    /// <param name="inputActions">The actions a handler or element can ask FrameKeys for; null for an application with none.</param>
    public UiInputController(UiLayerStack layers, Vector2 screenSize, PointerState pointerState, IReadOnlyList<IUiInputHandler> inputHandlers, IReadOnlyList<IContentDropHandler> contentDropHandlers, DropdownController? dropdownController = null, TooltipController? tooltipController = null, InputActionMap? inputActions = null)
    {
        _frameKeys = new FrameKeys(inputActions ?? InputActionMap.Empty);
        _layers = layers;
        _screenSize = screenSize;
        _pointerState = pointerState;
        _inputHandlers = [.. inputHandlers];
        _contentDropHandlers = [.. contentDropHandlers];
        _dropdownController = dropdownController;
        _tooltipController = tooltipController;
        _isMenuWindow = layers.IsMenuWindow;
        _isMenuModeExempt = layers.IsMenuModeExempt;

        // Subscribing is safe to do unconditionally and permanently -- SDL simply never raises
        // SDL_TEXTINPUT while text input is stopped (see SyncTextInput's Start/StopTextInput calls
        // below), so this never fires until something takes typed text.
        TextInputEXT.TextInput += OnTextInput;
    }

    /// <summary>Adds handler after every handler already registered, from its next call on -- for one that comes and goes, such as a tab's hotkeys while the tab is open.</summary>
    public void AddInputHandler(IUiInputHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);

        _inputHandlers = [.. _inputHandlers, handler];
    }

    /// <summary>Removes handler; nothing happens when it isn't registered.</summary>
    public bool RemoveInputHandler(IUiInputHandler handler)
    {
        if (Array.IndexOf(_inputHandlers, handler) is not (var index and >= 0))
        {
            return false;
        }

        _inputHandlers = [.. _inputHandlers[..index], .. _inputHandlers[(index + 1)..]];
        return true;
    }

    /// <summary>Adds handler after every drop handler already registered -- for one that comes and goes, such as an open tab's list.</summary>
    public void AddContentDropHandler(IContentDropHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);

        _contentDropHandlers = [.. _contentDropHandlers, handler];
    }

    /// <summary>Removes handler; nothing happens when it isn't registered. A drag in progress is no longer told to it, its end included.</summary>
    public bool RemoveContentDropHandler(IContentDropHandler handler)
    {
        if (Array.IndexOf(_contentDropHandlers, handler) is not (var index and >= 0))
        {
            return false;
        }

        _contentDropHandlers = [.. _contentDropHandlers[..index], .. _contentDropHandlers[(index + 1)..]];
        return true;
    }

    /// <summary>Internal, not private, so tests can simulate a typed character without a real OS text-input event -- the subscribed TextInputEXT.TextInput handler in real use otherwise.</summary>
    internal void OnTextInput(char character) => _pendingTextInput.Add(character);

    /// <summary>
    /// The pressable control (a title button, a content-area button or toggle) the mouse went down on and still holds,
    /// if any -- null the rest of the time, including once the matching release fires wherever the mouse ends up. Set on
    /// the nearest pressable above what was hit, so pressing a label inside a button presses the button. Drives the
    /// control's pressed look through SetPressed.
    /// </summary>
    internal PressableElement? PressedPressable
    {
        get => _pressedPressable.Current as PressableElement;
        private set => _pressedPressable = new HeldElement(value);
    }

    private HeldElement _pressedPressable;

    /// <summary>
    /// The pressable control under the cursor, if any -- the nearest pressable above what the per-frame hover hit-test
    /// UpdateCursor already performs found, so this costs no second tree walk. Drives the control's IsHovered; every
    /// control gets it rather than each owner polling the mouse itself.
    /// </summary>
    private HeldElement _hoveredPressable;

    private void SetHoveredPressable(PressableElement? pressable)
    {
        var previouslyHovered = _hoveredPressable.Current as PressableElement;
        if (ReferenceEquals(pressable, previouslyHovered))
        {
            return;
        }

        if (previouslyHovered is not null)
        {
            previouslyHovered.IsHovered = false;
        }

        _hoveredPressable = new HeldElement(pressable);

        if (pressable is not null)
        {
            pressable.IsHovered = true;
        }
    }

    /// <summary>Moves the scrollbar hover highlight to part of element, clearing it from whichever element had it -- see _hoveredPressable for the same per-frame hover source.</summary>
    private void SetHoveredScrollbar(Element? element, ScrollbarPart part)
    {
        if (!ReferenceEquals(element, _hoveredScrollbarElement))
        {
            _hoveredScrollbarElement?.SetScrollbarHoveredPart(ScrollbarPart.None);
            _hoveredScrollbarElement = element;
        }

        _hoveredScrollbarElement?.SetScrollbarHoveredPart(part);
    }

    /// <summary>The drag/resize interaction currently in progress (or ElementInteraction.NotHit if none). Move is wired to SetRelativePosition and Resize to SetBounds, both each held frame -- see ComputeResize for the resize math.</summary>
    /// <remarks>It ends when its element closes, so a drag held over a window torn down under it never reaches what the pool makes of that window next.</remarks>
    internal ElementInteraction ActiveInteraction
    {
        get => _activeInteractionElement.WasGiven && _activeInteractionElement.Current is null ? ElementInteraction.NotHit : _activeInteraction;
        private set
        {
            _activeInteraction = value;
            _activeInteractionElement = new HeldElement(value.Element);
        }
    }

    private HeldElement _activeInteractionElement;

    /// <summary>The element currently holding keyboard focus, if any -- see SetFocus/TryFocusedElementTakesKey/CycleFocus.</summary>
    internal Element? FocusedElement => _focusedElement;

    /// <summary>Whether typed characters are going somewhere -- the focused element takes them (Element.TakesTypedText) or an open list searches by them (DropdownController.TakesTypedText) -- so a printable key is typing, not a hotkey.</summary>
    public bool IsTakingTypedText => _focusedElement is { TakesTypedText: true } || _dropdownController is { TakesTypedText: true };

    /// <summary>Whether the operating system's text input is started -- see SyncTextInput.</summary>
    private bool _isTextInputStarted;

    /// <summary>Focuses an element from outside -- a host calls this at startup to focus its main view, since an element's own hotkeys (see TryFocusedElementTakesKey) only fire while it holds focus.</summary>
    public void FocusElement(Element element) => SetFocus(element);

    /// <summary>What a press on element focuses: element itself, unless it can't take focus and sits inside a control (a tab stop) -- content the control shows, such as a dropdown's label -- which is then focused instead.</summary>
    private static Element ControlHoldingContent(Element element)
    {
        if (element.CanUserFocus)
        {
            return element;
        }

        for (var ancestor = element.ParentElement; ancestor is not null; ancestor = ancestor.ParentElement)
        {
            if (ancestor.IsTabStop)
            {
                return ancestor;
            }
        }

        return element;
    }

    /// <summary>See _defaultFocusElement.</summary>
    public void SetDefaultFocusElement(Element element) => _defaultFocusElement = element;

    /// <summary>Sets the area a top-level window may be moved or resized within, for a host whose client area changed size.</summary>
    public void SetScreenSize(Vector2 screenSize) => _screenSize = screenSize;

    /// <summary>Element.RelativePosition captured at the start of the current drag -- meaningless when ActiveInteraction.Kind is None. Move's per-frame SetRelativePosition is this plus DragDelta; ComputeResize uses it as the Left/Top-edge resize baseline.</summary>
    internal Vector2 DragStartRelativePosition => _dragStartRelativePosition;

    /// <summary>Element.CurrentSize captured at the start of the current drag -- meaningless when ActiveInteraction.Kind is None. ComputeResize's resize baseline.</summary>
    internal Vector2 DragStartSize => _dragStartSize;

    /// <summary>Mouse movement since the drag started, recomputed every held frame -- zero on the press frame itself and once released.</summary>
    internal Vector2 DragDelta { get; private set; }

    /// <summary>The last cursor UpdateCursor set (or the initial Arrow default, if it's never had reason to change) -- lets tests assert on cursor selection without depending on real OS cursor state.</summary>
    internal MouseCursor CurrentCursor { get; private set; } = MouseCursor.Arrow;

    /// <summary>What the mouse was over at _hoveredInteractionPosition -- see RefreshHoveredInteraction. Read by UpdateCursor and handed to the handlers, so nothing else hit-tests the cursor's position each frame.</summary>
    private ElementInteraction _hoveredInteraction = ElementInteraction.NotHit;

    /// <summary>The position _hoveredInteraction was hit-tested at; null before the first, and after anything that may have changed what's under the cursor (see InvalidateHoveredInteraction).</summary>
    private Point? _hoveredInteractionPosition;

    /// <summary>UiLayerStack.Version when _hoveredInteraction was hit-tested -- a window opened, closed or raised under a still mouse changes it.</summary>
    private int _hoveredInteractionLayersVersion;

    /// <summary>Element.TreeVersion when _hoveredInteraction was hit-tested -- a child added, removed, shown, hidden, moved or resized under a still mouse changes it.</summary>
    private int _hoveredInteractionTreeVersion;

    /// <summary>The elements whose IsPointerOver this controller last set: the hovered element and its ancestors.</summary>
    private readonly List<Element> _pointerOverChain = [];

    /// <summary>Whether the drag ghost should draw right now -- true once a content-drag payload has been held for ContentDragGhostDelayFrames, so a plain press-then-release on a drag source never flashes one.</summary>
    private bool ContentDragGhostVisible => _contentDrag is not null && _contentDragHeldFrames >= ContentDragGhostDelayFrames;

    /// <summary>See _contentDragSourceSize's own doc comment.</summary>
    internal Vector2 ContentDragSourceSize => _contentDragSourceSize;

    /// <summary>Current mouse screen position, refreshed at the top of every Update call and published through PointerState at its end.</summary>
    private Point CurrentMousePosition { get; set; }

    public void Update() => Update(Keyboard.GetState(), Mouse.GetState());

    /// <summary>
    /// Takes explicit states rather than reading Keyboard.GetState()/Mouse.GetState() itself,
    /// so tests can drive synthetic press/release/move sequences -- the public
    /// Update(GameTime) overload above is the only real caller otherwise.
    /// </summary>
    internal void Update(KeyboardState keyboardState, MouseState mouseState)
    {
        CurrentMousePosition = new Point(mouseState.X, mouseState.Y);

        _frameCounter++;
        ReleaseFocusIfPooled();
        ReleaseFocusIfHidden();
        _focusedElementBeforeKeys = new HeldElement(_focusedElement);

        _frameKeys.Begin(keyboardState, _previousKeyboardState, mouseState, _previousMouseState);
        TrackEscapeHold(keyboardState);
        RouteKeysAheadOfFocus();
        RepeatHeldKeys();
        RouteKeysFromFocus();
        CloseEverythingOnHeldEscape();
        RouteHeldKeysToFocusedElement();
        RouteKeysToInputHandlers();
        RouteTextInputToFocusedElement();

        if (keyboardState != _previousKeyboardState)
        {
            InvalidateHoveredInteraction();
        }

        var leftButtonBecameDrag = mouseState.LeftButton == ButtonState.Pressed &&
            _previousMouseState.LeftButton == ButtonState.Pressed &&
            _leftGesture.Track(CurrentMousePosition);

        if (mouseState.LeftButton == ButtonState.Pressed && _previousMouseState.LeftButton == ButtonState.Released)
        {
            _pressModifiers = keyboardState.HeldModifiers();
            HandleMousePress();
        }
        else if (mouseState.LeftButton == ButtonState.Released && _previousMouseState.LeftButton == ButtonState.Pressed)
        {
            HandleMouseRelease();
        }
        else if (mouseState.LeftButton == ButtonState.Pressed && ActiveInteraction.Kind != ElementDragInteractionKind.None)
        {
            HandleMouseDrag();
        }
        else if (mouseState.LeftButton == ButtonState.Pressed && _textSelectionDragBox.Current is not null)
        {
            HandleTextSelectionDrag(leftButtonBecameDrag);
        }

        if (mouseState.LeftButton == ButtonState.Pressed && _previousMouseState.LeftButton == ButtonState.Pressed && _pressHolder.Current is { } pressHolder)
        {
            pressHolder.HandlePressHeld(CurrentMousePosition, _leftGesture.IsDrag);
        }

        if (mouseState.RightButton == ButtonState.Pressed && _previousMouseState.RightButton == ButtonState.Released)
        {
            HandleRightDragStart(keyboardState.HeldModifiers());
        }
        else if (mouseState.RightButton == ButtonState.Released && _previousMouseState.RightButton == ButtonState.Pressed)
        {
            HandleRightDragEnd();
        }
        else if (mouseState.RightButton == ButtonState.Pressed && _rightPressHolder.Current is { } rightPressHolder)
        {
            _rightGesture.Track(CurrentMousePosition);
            rightPressHolder.HandleRightPressHeld(CurrentMousePosition, _rightGesture.IsDrag);
        }
        else if (mouseState.RightButton == ButtonState.Pressed && _rightDragElement.Current is not null)
        {
            HandleRightDrag();
        }

        UpdateMouseWheelScroll(keyboardState, mouseState);
        if (mouseState != _previousMouseState)
        {
            _dropdownController?.HandlePointerUsed();
            _keyboardFocusedElement = null;
        }

        AnnounceRefusedContentDragIfPastTapThreshold(mouseState);
        UpdateCursor();
        UpdateElementTooltip(mouseState);
        NotifyInputHandlersOfPointer();
        _tooltipController?.UpdateVisibility();

        if (_contentDrag is { } contentDrag)
        {
            AnnounceContentDragStartIfPastTapThreshold(contentDrag);
            _contentDragHeldFrames++;

            // Announced with the ghost, not on press: a plain press-then-release on a slot isn't a drag, and
            // announcing on press would flash every drop target for the frames before the release.
            if (_contentDragHeldFrames == ContentDragGhostDelayFrames)
            {
                foreach (var handler in _contentDropHandlers)
                {
                    handler.OnDragGhostShown(contentDrag.Payload);
                }
            }
        }

        _previousKeyboardState = keyboardState;
        _previousMouseState = mouseState;

        _pointerState.CursorPosition = CurrentMousePosition;
        _pointerState.ContentDrag = new ContentDragState(ContentDragGhostVisible, _contentDrag?.Payload, _contentDragSourceSize, CurrentMousePosition);
        _pointerState.HoveredElement = _hoveredInteraction.Element;
        _pointerState.HeldModifiers = keyboardState.HeldModifiers();
        _pointerState.IsButtonHeld = mouseState.LeftButton == ButtonState.Pressed || mouseState.RightButton == ButtonState.Pressed;
        SyncTextInput();
    }

    /// <summary>
    /// Offers each key pressed this frame to what has the keyboard whatever is focused: a content drag, the open list, then
    /// the topmost menu window while focus is outside every menu window.
    /// </summary>
    /// <remarks>
    /// The steps here and in RouteKeysFromFocus are one route: the first that uses a key takes it, and none after it sees the
    /// key. A key an open list leaves while it takes typed text is Typing: part of what is typed into the list, so neither a
    /// menu window nor the focused element is offered it. A mouse button is none of these's.
    /// </remarks>
    private void RouteKeysAheadOfFocus()
    {
        for (var pressIndex = 0; pressIndex < _frameKeys.PressCount; pressIndex++)
        {
            if (_frameKeys.PressAt(pressIndex).Key is not { } key)
            {
                continue;
            }

            var isTypedIntoList = _dropdownController is { TakesTypedText: true };
            if (key == Keys.Escape && TryCancelContentDrag())
            {
                _frameKeys.MarkUsed(pressIndex, KeyPressState.Taken);
                _escapeHoldCloseAllFired = true;
            }
            else if (TryOpenListTakesKey(key)
                || (!isTypedIntoList && TryUnfocusedMenuWindowTakesKey(key)))
            {
                _frameKeys.MarkUsed(pressIndex, KeyPressState.Taken);
            }
            else if (isTypedIntoList)
            {
                _frameKeys.MarkUsed(pressIndex, KeyPressState.Typing);
            }
        }
    }

    /// <summary>Offers each key nothing ahead of focus used, and each mouse button an action can have, to the focused element and its ancestors, then a key to what Tab and Escape do. A key left over is Typing while the focused element takes typed text.</summary>
    private void RouteKeysFromFocus()
    {
        for (var pressIndex = 0; pressIndex < _frameKeys.PressCount; pressIndex++)
        {
            var press = _frameKeys.PressAt(pressIndex);
            var state = _frameKeys.StateAt(pressIndex);
            if (state == KeyPressState.Taken)
            {
                continue;
            }

            if (press.Key is not { } key)
            {
                if (press.Button is { } button && OfferToFocused(button, static (element, offeredButton, modifiers) => element.HandleActionButtonPress(offeredButton, modifiers)) is not null)
                {
                    _frameKeys.MarkUsed(pressIndex, KeyPressState.Taken);
                }

                continue;
            }

            if (state == KeyPressState.Free && TryFocusedElementTakesKey(key))
            {
                _frameKeys.MarkUsed(pressIndex, KeyPressState.Taken);
            }
            else if (key == Keys.Tab)
            {
                HandleFocusCycling();
                _frameKeys.MarkUsed(pressIndex, KeyPressState.Taken);
            }
            else if (key == Keys.Escape)
            {
                HandleEscape();
                _frameKeys.MarkUsed(pressIndex, KeyPressState.Taken);
            }
            else if (state == KeyPressState.Free && _focusedElement is { TakesTypedText: true })
            {
                _frameKeys.MarkUsed(pressIndex, KeyPressState.Typing);
            }
        }
    }

    /// <summary>Whether the open list used key: one of its navigation keys, or Escape, which closes its deepest menu and nothing else.</summary>
    /// <remarks>A TextBox under a DropdownField's list must not also move its caret, and Escape must dismiss a context menu before the menu window it was opened in.</remarks>
    private bool TryOpenListTakesKey(Keys key)
    {
        if (_dropdownController is not { IsOpen: true } dropdownController)
        {
            return false;
        }

        if (key == Keys.Escape)
        {
            dropdownController.CloseDeepest();
            return true;
        }

        return Array.IndexOf(DropdownNavigationKeys, key) >= 0 && dropdownController.HandleNavigationKey(key, _frameKeys.Modifiers);
    }

    /// <summary>Offers key to the topmost menu window while focus is outside every menu window -- a dialog's Enter presses its default button though nothing in it has focus yet.</summary>
    private bool TryUnfocusedMenuWindowTakesKey(Keys key) =>
        key != Keys.Tab
        && _layers.TopmostMenuWindow is { } menuWindow
        && (_focusedElement is null || !_layers.IsMenuWindow(_focusedElement.RootElement))
        && menuWindow.HandleKeyPress(key, _frameKeys.Modifiers);

    /// <summary>Whether the focused element or one of its ancestors took key (OfferToFocused); one the focused element took repeats while held, if it says so.</summary>
    private bool TryFocusedElementTakesKey(Keys key)
    {
        if (OfferToFocused(key, static (element, offeredKey, modifiers) => element.HandleKeyPress(offeredKey, modifiers)) is not { } taker)
        {
            return false;
        }

        if (ReferenceEquals(taker, _focusedElementBeforeKeys.Current) && taker.RepeatsWhileHeld(key))
        {
            _repeatingKeys.Add(new RepeatingKey(key, new HeldElement(taker), HeldFrames: 0));
        }

        return true;
    }

    /// <summary>Offers a press to whichever element holds focus, then, while it isn't taken, to each of its ancestors, nearest first; returns the one that took it, null when none did.</summary>
    /// <remarks>
    /// Nothing goes past an element that keeps its keys (Element.KeepsKeysFromAncestors), or past the focused one while a list
    /// is open: the list has the keyboard. An element that got focus during this update is offered nothing: the key that moved
    /// focus to it (Enter in a text box) was already used.
    /// </remarks>
    private Element? OfferToFocused<TPress>(TPress press, Func<Element, TPress, KeyModifiers, bool> offer)
    {
        if (!TryGetKeyboardElement(out var focused) || !ReferenceEquals(focused, _focusedElementBeforeKeys.Current))
        {
            return null;
        }

        var bubbles = _dropdownController is not { IsOpen: true };
        for (var element = focused; element is not null; element = bubbles && !element.KeepsKeysFromAncestors ? element.ParentElement : null)
        {
            if (offer(element, press, _frameKeys.Modifiers))
            {
                return element;
            }
        }

        return null;
    }

    /// <summary>Presses each held key again, once it is due (KeyRepeat), for the element that took its press.</summary>
    /// <remarks>
    /// The repeat ends for good when the key is released, the element loses focus or the keyboard no longer reaches it, or a
    /// list opens that takes the typing -- so a key held while focus moves never starts acting on what it moved to.
    /// </remarks>
    private void RepeatHeldKeys()
    {
        for (var index = _repeatingKeys.Count - 1; index >= 0; index--)
        {
            var repeating = _repeatingKeys[index];
            if (_frameKeys.State.IsKeyUp(repeating.Key)
                || _dropdownController is { TakesTypedText: true }
                || !TryGetKeyboardElement(out var focused)
                || !ReferenceEquals(focused, repeating.Element.Current))
            {
                _repeatingKeys.RemoveAt(index);
                continue;
            }

            var heldFrames = repeating.HeldFrames + 1;
            _repeatingKeys[index] = repeating with { HeldFrames = heldFrames };
            if (KeyRepeat.IsDueAt(heldFrames))
            {
                focused.HandleKeyPress(repeating.Key, _frameKeys.Modifiers);
            }
        }
    }

    /// <summary>The focused element, when the keyboard reaches it: a view still focused from before a menu window opened must not act behind it.</summary>
    private bool TryGetKeyboardElement([NotNullWhen(true)] out Element? focused)
    {
        focused = _focusedElement;
        return focused is not null && (!_layers.IsMenuModeActive || IsReachableDuringMenuMode(focused));
    }

    private static readonly Keys[] DropdownNavigationKeys = [Keys.Up, Keys.Down, Keys.Home, Keys.End, Keys.Enter, Keys.Left, Keys.Right, Keys.Space, Keys.A];

    /// <summary>
    /// Tells the focused element which keys are down, once per frame (see Element.OnKeysHeldAction) -- a map view
    /// walking by the keys held. Ahead of the input handlers: the map reads the movement keys before a hotbar key can
    /// start a dodge along them.
    /// </summary>
    private void RouteHeldKeysToFocusedElement()
    {
        if (TryGetKeyboardElement(out var focused) && ReferenceEquals(focused, _focusedElementBeforeKeys.Current))
        {
            focused.HandleKeysHeld(_frameKeys);
        }
    }

    /// <summary>Whether element -- via its root ancestor, the granularity UiLayerStack's own menu-window/exempt registries track -- is part of what's currently interactive while menu mode is active: an open menu window, a menu-mode-exempt element, or already in the always-reachable User tier. Shared by TryHitTestInteraction (mouse) and TryGetKeyboardElement (keyboard) so the two can't drift out of sync about what "reachable during menu mode" means.</summary>
    private bool IsReachableDuringMenuMode(Element element)
    {
        var root = element.RootElement;
        return _layers.IsMenuWindow(root) || _layers.IsMenuModeExempt(root) || _layers.LayerOf(root) == UiLayer.User;
    }

    /// <summary>Tab itself must stay unconditional -- it's how focus moves in the first place, so it can never be gated behind already holding focus.</summary>
    /// <remarks>A list the focused control opened (a dropdown, a multi-choice) closes first, choosing nothing: what was already chosen in it stays.</remarks>
    private void HandleFocusCycling()
    {
        var direction = (_frameKeys.Modifiers & KeyModifiers.Shift) != 0
            ? -1
            : 1;
        if (_dropdownController is { IsOpen: true } dropdowns && dropdowns.Owner is { } owner && ReferenceEquals(owner, _focusedElement))
        {
            dropdowns.Close();
        }

        CycleFocus(direction);
        _keyboardFocusedElement = _focusedElement;
    }

    /// <summary>Every input handler's own keys, each frame, with no menu-mode gating: the last step of the route, so a handler finds only the presses nothing before it used.</summary>
    private void RouteKeysToInputHandlers()
    {
        foreach (var handler in _inputHandlers)
        {
            handler.HandleKeys(_frameKeys);
        }
    }

    /// <summary>
    /// Per-UiLayer Escape-key behavior (see HandleEscape below and GetEscapeBehavior) -- kept as
    /// an explicit switch over every named UiLayer member, with a throwing default arm (same
    /// convention as Element.Measure's DisplayMode switch) rather than an implicit "unlisted
    /// layer does nothing," specifically so adding a new UiLayer member without updating this one
    /// fails loudly instead of silently opting that layer out of Escape entirely. [Flags] since
    /// nothing rules out a future layer wanting more than one behavior, even though today's five
    /// each use at most one.
    /// </summary>
    [Flags]
    private enum EscapeBehavior
    {
        /// <summary>Does nothing on Escape -- Tooltip (auto-hides on its own hover-tracking, was never "opened" the way a window is) and User (drag feedback, not a dismissible window at all) both use this.</summary>
        None = 0,

        /// <summary>Element.HandleEscape() (see Element.OnEscapeAction) is called on every element in this layer, unconditionally -- for layers whose own elements need to react to Escape themselves regardless of focus (a view cancelling whatever is armed).</summary>
        BroadcastToElements = 1 << 0,

        /// <summary>A tap closes the topmost (drawn-on-top) CanUserClose window in this layer; a held Escape closes every CanUserClose window in this layer at once -- for layers of dismissible popup windows.</summary>
        CloseableWindows = 1 << 1,
    }

    private static EscapeBehavior GetEscapeBehavior(UiLayer layer) => layer switch
    {
        UiLayer.Base => EscapeBehavior.BroadcastToElements,
        UiLayer.StaticHud => EscapeBehavior.BroadcastToElements,
        UiLayer.DynamicHud => EscapeBehavior.CloseableWindows,
        UiLayer.Tooltip => EscapeBehavior.None,
        UiLayer.User => EscapeBehavior.None,
        // Dismissed ahead of HandleEscape instead (TryOpenListTakesKey), not by this
        // generic per-layer mechanism -- it must take priority over an already-open menu window's
        // own TopmostMenuWindow short-circuit (see HandleEscape), which CloseableWindows here
        // would never actually reach past.
        UiLayer.ContextMenu => EscapeBehavior.None,
        _ => throw new NotImplementedException($"No Escape behavior defined for UiLayer.{layer}."),
    };

    /// <summary>
    /// A fresh Escape that no drag, open list or focused element used. Broadcast to every
    /// BroadcastToElements-layer element (not just whichever holds focus) rather than routed only
    /// to the focused one, since a view with something armed shouldn't have to hold
    /// keyboard focus for Escape to cancel it. No-op by default (Element.OnEscapeAction).
    ///
    /// It also closes the frontmost closeable window across
    /// every CloseableWindows-layer -- one at a time, same as
    /// clicking its own close button would (see CloseTopmostClosableWindow).
    ///
    /// One that cancelled and closed nothing is offered to the input handlers
    /// (IUiInputHandler.OnEscapeUnused), and holding it on then closes nothing either, or it would
    /// close what they opened.
    /// </summary>
    private void HandleEscape()
    {
        foreach (var handler in _inputHandlers)
        {
            if (handler.TryConsumeEscape())
            {
                return;
            }
        }

        // While menu mode is active, Escape must not reach through it to Base/StaticHud
        // elements behind it (a view cancelling whatever is armed) -- that's exactly
        // the input TryHitTestInteraction already refuses to route to those elements while
        // menu mode is active, and broadcasting Escape to them here would be the same leak
        // through a different door.
        var wasUsed = false;
        if (!_layers.IsMenuModeActive)
        {
            foreach (var layer in UiLayerStack.LayersAscending())
            {
                if ((GetEscapeBehavior(layer) & EscapeBehavior.BroadcastToElements) == 0)
                {
                    continue;
                }

                foreach (var element in _layers[layer])
                {
                    wasUsed |= element.HandleEscape();
                }
            }
        }

        wasUsed |= CloseTopmostClosableWindow();
        if (wasUsed)
        {
            return;
        }

        _escapeHoldCloseAllFired = true;
        foreach (var handler in _inputHandlers)
        {
            handler.OnEscapeUnused();
        }
    }

    private void TrackEscapeHold(KeyboardState keyboardState)
    {
        if (keyboardState.IsKeyDown(Keys.Escape))
        {
            _escapeHeldFrames++;
            return;
        }

        _escapeHeldFrames = 0;
        _escapeHoldCloseAllFired = false;
    }

    /// <summary>
    /// Holding Escape past EscapeHoldCloseAllFrames sweeps every closeable window closed at once,
    /// unconditionally across every layer, via UiLayerStack.CloseAllClosableWindows -- the same
    /// sweep a host uses for any other "clear everything" trigger -- so a player buried under several popups can clear them all without repeated
    /// presses. Not when the press cancelled a drag or found nothing to do.
    /// </summary>
    private void CloseEverythingOnHeldEscape()
    {
        if (_escapeHoldCloseAllFired || _escapeHeldFrames < EscapeHoldCloseAllFrames)
        {
            return;
        }

        _escapeHoldCloseAllFired = true;
        _layers.CloseAllClosableWindows(ClosableWindowSweep.Everything);
    }

    /// <summary>
    /// Closes just the frontmost (highest CloseableWindows layer, then last-raised/drawn-on-top
    /// within it) closeable window -- a Window with CanUserClose true. Deliberately excludes
    /// non-Window elements (folder icons, plain Element subclasses)
    /// and Windows with CanUserClose false (a pinned summary popup) -- neither is something a
    /// player "closes," they're persistent HUD chrome. A no-op if nothing closeable is currently
    /// open anywhere.
    /// </summary>
    /// <returns>Whether Escape was taken: a window closed, or an open menu window that can't be closed kept it.</returns>
    private bool CloseTopmostClosableWindow()
    {
        // While menu mode is active, Escape can only ever dismiss the frontmost menu window --
        // never reach past it to some other, unrelated closeable window sitting behind it in the
        // same tier.
        if (_layers.TopmostMenuWindow is { } menuWindow)
        {
            if (menuWindow is Window { CanUserClose: true } closeableMenuWindow)
            {
                closeableMenuWindow.Close();
            }

            return true;
        }

        foreach (var layer in UiLayerStack.LayersDescending())
        {
            if ((GetEscapeBehavior(layer) & EscapeBehavior.CloseableWindows) == 0)
            {
                continue;
            }

            var elements = _layers[layer];
            for (var index = elements.Count - 1; index >= 0; index--)
            {
                if (elements[index] is Window { CanUserClose: true } window)
                {
                    window.Close();
                    return true;
                }
            }
        }

        return false;
    }

    private void HandleMousePress()
    {
        var clickPosition = CurrentMousePosition;
        _leftGesture.Press(clickPosition);

        if (TryLightDismissAt(HitTestAt(clickPosition).Element))
        {
            ActiveInteraction = ElementInteraction.NotHit;
            return;
        }

        // Same "one input consumed by the cancel" spirit as the light dismiss above -- an input
        // handler that consumes the press (closing a window the click landed outside of, say) keeps
        // it from also reaching whatever's underneath.
        foreach (var handler in _inputHandlers)
        {
            if (handler.TryConsumePress(clickPosition))
            {
                ActiveInteraction = ElementInteraction.NotHit;
                return;
            }
        }

        ActiveInteraction = HitTestAt(clickPosition);
        if (ActiveInteraction is { Kind: ElementDragInteractionKind.PointerDrag, Element: { } pointerDragged })
        {
            pointerDragged.StartPointerDrag(clickPosition);
        }

        PressedPressable = ActiveInteraction.Pressable;
        PressedPressable?.SetPressed(true);
        DragDelta = Vector2.Zero;

        _textSelectionDragBox = ActiveInteraction.Kind == ElementDragInteractionKind.None && ActiveInteraction.Element is TextBox { Enabled: true } pressedTextBox ? new HeldElement(pressedTextBox) : default;

        if (ActiveInteraction.Element is not null)
        {
            RaiseToFront(ActiveInteraction.Element);

            if (ActiveInteraction.Kind == ElementDragInteractionKind.None)
            {
                // A button click is a momentary trigger, never a focus target (see Button's own
                // CanUserFocus -- always false) -- skip SetFocus entirely rather than falling
                // through to ActiveInteraction.Element, which for a header button is the owning
                // window (so RaiseToFront above still raises it), not the button. SetFocus on
                // that window would otherwise redirect via NextFocusableDescendant into whatever
                // unrelated child happens to be focusable -- clicking a window's
                // Close button would focus its search box. Any other pressable (a toggle) is
                // focused itself, whichever of its children was hit, and so is a control that holds
                // content (a dropdown's label: ControlHoldingContent).
                if (ActiveInteraction.Pressable is not Button)
                {
                    var focusCandidate = ActiveInteraction.Pressable ?? ControlHoldingContent(ActiveInteraction.Element);
                    SetFocus(focusCandidate is { CanUserFocus: true, Enabled: true } focusable ? focusable : null);
                }
            }
            else
            {
                _dragStartRelativePosition = ActiveInteraction.Element.RelativePosition;
                _dragStartSize = ActiveInteraction.Element.CurrentSize;
                _dragStartScrollOffset = ActiveInteraction.Element.ScrollOffset;

                if (ActiveInteraction.ScrollbarPart != ScrollbarPart.None)
                {
                    ActiveInteraction.Element.SetScrollbarPressedPart(ActiveInteraction.ScrollbarPart);
                }

                if (ActiveInteraction.Kind == ElementDragInteractionKind.ScrollTrack)
                {
                    _scrollTrackHeldFrames = 0;
                    _scrollTrackPageDirection = ActiveInteraction.Element.GetScrollbarPageDirectionToward(ActiveInteraction.ScrollbarPart, clickPosition);
                    ActiveInteraction.Element.PageScrollbar(ActiveInteraction.ScrollbarPart, _scrollTrackPageDirection);
                }

                if (ActiveInteraction is { Kind: ElementDragInteractionKind.PointerDrag, Element: { IsTabStop: true, CanUserFocus: true } draggedControl })
                {
                    SetFocus(draggedControl);
                }
            }
        }
        else
        {
            SetFocus(null);
        }

        TryStartContentDrag(clickPosition);
        OfferPress(clickPosition);

        foreach (var handler in _inputHandlers)
        {
            handler.OnPress(ActiveInteraction.Element, clickPosition);
        }
    }

    /// <summary>
    /// Captures a content-drag payload if the press landed on a drag source (TryPickUpContent) -- unless a drop handler refuses it. Independent of
    /// ActiveInteraction.Kind: a plain content click on a source resolves to Kind None, so this runs on every press rather
    /// than being folded into the Kind-gated branch above.
    /// </summary>
    private void TryStartContentDrag(Point clickPosition)
    {
        _contentDrag = null;
        _contentDragHeldFrames = 0;
        _contentDragStartAnnounced = false;
        _refusedContentDragPayload = null;

        if (ActiveInteraction.Element is { Enabled: false })
        {
            return;
        }

        if (!TryPickUpContent(clickPosition, out var start))
        {
            return;
        }

        foreach (var handler in _contentDropHandlers)
        {
            if (!handler.AllowsDragStart(start.Payload))
            {
                _refusedContentDragPayload = start.Payload;
                return;
            }
        }

        _contentDrag = start;
        _contentDragSourceSize = start.SourceSize;
    }

    /// <summary>What the press picks up: what the pressed element, or the nearest ancestor with something to pick up, names -- itself, its window's content, or its DragSource.</summary>
    /// <remarks>The search stops at a control (a button, a text box) that isn't a source, so a button on a draggable row is only ever pressed; and a press on a scrollbar or a window's frame asks the pressed element alone.</remarks>
    private bool TryPickUpContent(Point clickPosition, out ContentDragStart start)
    {
        var isContentPress = ActiveInteraction.Kind == ElementDragInteractionKind.None && ActiveInteraction.ScrollbarPart == ScrollbarPart.None;
        for (var candidate = ActiveInteraction.Element; candidate is not null; candidate = candidate.ParentElement)
        {
            var source = candidate as IContentDragSource ?? (candidate as Window)?.Content as IContentDragSource ?? candidate.DragSource;
            if (source is not null && source.TryBeginContentDrag(clickPosition, _pressModifiers, out start))
            {
                return true;
            }

            if (!isContentPress || candidate is PressableElement || candidate.IsTabStop)
            {
                break;
            }
        }

        start = default;
        return false;
    }

    /// <summary>
    /// Shows the TooltipText of the button or element under a resting pointer once it has stayed there for
    /// HoverActionDelay.Immediate, below and right of the cursor where it was then (flipped where it wouldn't fit);
    /// any press, drag or window interaction hides it and starts the wait again. The element a key
    /// moved focus to shows its own after the same wait, under the element, until the pointer is used.
    /// </summary>
    private void UpdateElementTooltip(MouseState mouseState)
    {
        if (_tooltipController is null)
        {
            return;
        }

        var isPointerResting = mouseState.LeftButton == ButtonState.Released
            && mouseState.RightButton == ButtonState.Released
            && ActiveInteraction.Kind == ElementDragInteractionKind.None;
        var hoveredElement = isPointerResting ? TooltipOwnerOf(_hoveredInteraction) : null;
        var keyboardFocusedElement = hoveredElement?.TooltipText is null
            && _keyboardFocusedElement is { TooltipText: not null, IsVisible: true } focused
            && ReferenceEquals(focused, _focusedElement)
                ? focused
                : null;
        var tooltipElement = keyboardFocusedElement ?? hoveredElement;

        if (!ReferenceEquals(tooltipElement, _tooltipHoveredElement))
        {
            _tooltipHoveredElement = tooltipElement;
            _tooltipHoveredFrames = 0;
        }

        if (_tooltipHoveredElement?.TooltipText is not { } tooltipText || ++_tooltipHoveredFrames < HoverDelays.FramesFor(HoverActionDelay.Immediate))
        {
            _tooltipController.Hide(this);
            return;
        }

        if (keyboardFocusedElement is not null)
        {
            _tooltipController.Show(this, keyboardFocusedElement.Rectangle, PopupAnchor.South, PopupChrome.ElementTooltipGap, PopupChrome.HoverPopupMaximumSize, tooltipText, keyboardFocusedElement.TooltipTitle);
            return;
        }

        if (_tooltipHoveredFrames == HoverDelays.FramesFor(HoverActionDelay.Immediate))
        {
            _tooltipCursorPosition = CurrentMousePosition;
        }

        var cursor = new Rectangle(_tooltipCursorPosition.X, _tooltipCursorPosition.Y, 0, (int)PopupChrome.CursorHeight);
        var isInMenu = _layers.LayerOf(_tooltipHoveredElement.RootElement) == UiLayer.ContextMenu;
        _tooltipController.Show(this, cursor, PopupAnchor.SouthEast, PopupChrome.ElementTooltipGap, PopupChrome.HoverPopupMaximumSize, tooltipText, _tooltipHoveredElement.TooltipTitle, isForOpenMenu: isInMenu);
    }

    /// <summary>Whose tooltip the pointer over interaction shows: inside a pressable control, the deepest element from what was hit up to the control that has one, else the control; a title button itself; otherwise what was hit.</summary>
    private static Element? TooltipOwnerOf(ElementInteraction interaction)
    {
        if (interaction.Pressable is not { } pressable)
        {
            return interaction.Element;
        }

        if (!IsSelfOrAncestor(pressable, interaction.Element))
        {
            return pressable;
        }

        for (var candidate = interaction.Element; candidate is not null && !ReferenceEquals(candidate, pressable); candidate = candidate.ParentElement)
        {
            if (candidate.TooltipText is not null)
            {
                return candidate;
            }
        }

        return pressable;
    }

    /// <summary>The element a key last moved focus to (Tab, or an arrow in a radio group), whose tooltip shows while it keeps focus and the pointer rests on nothing with a tooltip of its own; null once the pointer moves, presses or scrolls.</summary>
    private Element? _keyboardFocusedElement;

    /// <summary>Where the pointer was when the element tooltip showing now appeared -- it stays there, below and right of the cursor, while the pointer moves within the element.</summary>
    private Point _tooltipCursorPosition;

    /// <summary>Tells every input handler what the pointer is over and where, once per frame after the cursor is chosen, and whether a window move, resize or scrollbar drag is under way (the hovered element isn't refreshed during one).</summary>
    private void NotifyInputHandlersOfPointer()
    {
        var isInteractionInProgress = ActiveInteraction.Kind != ElementDragInteractionKind.None;
        foreach (var handler in _inputHandlers)
        {
            handler.OnPointerUpdate(_hoveredInteraction.Element, CurrentMousePosition, isInteractionInProgress);
        }
    }

    /// <summary>
    /// Fires on release, not press -- standard button convention (press only starts the pressed
    /// visual; release commits, re-hit-testing the same element at the release position so a
    /// button/title/content click that's been dragged off its target quietly does nothing rather
    /// than firing against whatever else the mouse happens to be over). This is also the only way
    /// the pressed visual is ever actually observable: firing on press meant a destructive action
    /// (Close) usually destroyed the button before a held frame could even render.
    /// </summary>
    private void HandleMouseRelease()
    {
        var releasePosition = CurrentMousePosition;

        // Before the click, which may close the control: once closed it is no longer held to be told.
        PressedPressable?.SetPressed(false);
        PressedPressable = null;

        if (_leftGesture.Track(releasePosition) && _textSelectionDragBox.Current is not null)
        {
            HandleTextSelectionDrag(becameDrag: true);
        }

        if (_pressHolder.Current is { } pressHolder)
        {
            _pressHolder = default;
            pressHolder.HandlePressReleased(releasePosition, _leftGesture.IsDrag);
        }

        // A text-selection drag or a content drag skips the ordinary content click -- otherwise a
        // cell dragged and dropped elsewhere would ALSO fire its own origin Clicked handler on
        // release, purely because ActiveInteraction.Element still refers to the pressed cell.
        // Both read the one latched gesture, so a drag that comes back to where it started is
        // still a drag and clicks nothing.
        // A scrollbar press is chrome, not content -- releasing it never clicks the scrolled element.
        var isScrollbarInteraction = ActiveInteraction.ScrollbarPart != ScrollbarPart.None;
        var isPointerDrag = ActiveInteraction.Kind == ElementDragInteractionKind.PointerDrag;
        if (isPointerDrag)
        {
            var dragDelta = new Vector2(releasePosition.X, releasePosition.Y) - _leftGesture.PressPosition;
            if (dragDelta != DragDelta)
            {
                ActiveInteraction.Element?.DragPointer(dragDelta);
            }

            ActiveInteraction.Element?.EndPointerDrag();
        }

        AnnouncePlacementByUser();

        var wasReleasedOffPressable = ActiveInteraction.Pressable is { } pressable && !pressable.Rectangle.Contains(releasePosition);
        if (wasReleasedOffPressable)
        {
            _lastClickHandler = default;
        }
        else if (!isScrollbarInteraction && !isPointerDrag && !IsTextSelectionDrag && !IsContentDragPastTapThreshold)
        {
            var opensDoubleClickPair = ActiveInteraction.Pressable is not Button &&
                !(_leftGesture.IsDrag && ActiveInteraction.Kind is ElementDragInteractionKind.Move or ElementDragInteractionKind.Resize);
            DispatchClick(ActiveInteraction.Element, releasePosition, opensDoubleClickPair);
        }

        if (isScrollbarInteraction)
        {
            ActiveInteraction.Element?.SetScrollbarPressedPart(ScrollbarPart.None);
        }

        // Hit-tested once, after the click (which may have opened or closed something under the cursor), and shared by
        // the drop and every handler -- and by this frame's cursor, through the hover cache.
        var releasedElement = HitTestAt(releasePosition).Element;

        var wasDropped = ResolveContentDrag(releasedElement, releasePosition);

        var isTap = !_leftGesture.IsDrag;
        foreach (var handler in _inputHandlers)
        {
            handler.OnRelease(releasedElement, releasePosition, isTap);
        }

        // A drop moves items between windows, so what's under the cursor may have changed again.
        if (wasDropped)
        {
            InvalidateHoveredInteraction();
        }

        ActiveInteraction = ElementInteraction.NotHit;
        DragDelta = Vector2.Zero;
        _textSelectionDragBox = default;
    }

    /// <summary>Tells an element whose move or resize drag just ended what the drag changed; a click, or a drag back to where it began, changed nothing.</summary>
    private void AnnouncePlacementByUser()
    {
        if (ActiveInteraction is not { Kind: ElementDragInteractionKind.Move or ElementDragInteractionKind.Resize, Element: { } placedElement })
        {
            return;
        }

        var change = placedElement.RelativePosition == _dragStartRelativePosition ? PlacementChange.None : PlacementChange.Position;
        if (ActiveInteraction.Kind == ElementDragInteractionKind.Resize && placedElement.CurrentSize != _dragStartSize)
        {
            change |= PlacementChange.Size;
        }

        if (change != PlacementChange.None)
        {
            placedElement.NotifyPlacedByUser(change);
        }
    }

    /// <summary>Offers a press to the pressed element, then each ancestor, until one takes it (Element.HandlePress) -- only a plain press on content: no window move or resize, no scrollbar, no content drag source.</summary>
    private void OfferPress(Point clickPosition)
    {
        _pressHolder = default;
        if (ActiveInteraction.Kind != ElementDragInteractionKind.None || ActiveInteraction.ScrollbarPart != ScrollbarPart.None || _contentDrag is not null)
        {
            return;
        }

        if (ActiveInteraction.Element?.FirstSelfOrAncestor((clickPosition, _pressModifiers), static (candidate, press) => candidate.HandlePress(press.clickPosition, press._pressModifiers)) is { } holder)
        {
            _pressHolder = new HeldElement(holder);
        }
    }

    /// <summary>
    /// The one dispatch point for every click: offered to the pressed element, then to each ancestor
    /// until one handles it (Element.HandleClick), so a label inside a clickable row clicks the row.
    /// A second click pairing with the first is offered as a double-click first (TryDispatchDoubleClick).
    /// </summary>
    /// <remarks>
    /// The first click is never held back, so an element that takes double-clicks makes its single click harmless as the
    /// first half of one (the inventory's selects). A double-click ends the pair, so a third click starts a new one. A
    /// click that doesn't open a pair (a header button's, the release of a window moved or resized) can still be the
    /// second half of one, and is never the first. A click with Ctrl or Shift held is neither half: it adds to a selection,
    /// so two quick ones are two clicks.
    /// </remarks>
    private void DispatchClick(Element? element, Point mousePosition, bool opensDoubleClickPair)
    {
        if ((_pressModifiers & (KeyModifiers.Control | KeyModifiers.Shift)) != 0)
        {
            TryDispatchClick(element, mousePosition);
            _lastClickHandler = default;
            return;
        }

        if (TryDispatchDoubleClick(element, mousePosition) || !TryDispatchClick(element, mousePosition) || !opensDoubleClickPair)
        {
            _lastClickHandler = default;
        }
    }

    /// <summary>Offers this click to element, then each ancestor, until one handles it, and remembers that one so a second click can pair with it; returns whether one did.</summary>
    private bool TryDispatchClick(Element? element, Point mousePosition)
    {
        if (element?.FirstSelfOrAncestor((mousePosition, _pressModifiers), static (candidate, press) => candidate.HandleClick(press.mousePosition, press._pressModifiers)) is not { } handler)
        {
            return false;
        }

        _lastClickHandler = new HeldElement(handler);
        _lastClickFrame = _frameCounter;
        return true;
    }

    /// <summary>Offers this click as a double-click, from element up to the one that handled the last click, when it pairs with that click; returns whether one took it.</summary>
    /// <remarks>
    /// It pairs within DoubleClickWindowFrames, when the handler of the last click is element or an ancestor of it and has
    /// not been closed since (a grid recreating its cells, the pool reusing the instance: Element.PoolReturnCount).
    /// </remarks>
    private bool TryDispatchDoubleClick(Element? element, Point mousePosition)
    {
        if (_lastClickHandler.Current is not { } firstHandler ||
            _frameCounter - _lastClickFrame > DoubleClickWindowFrames ||
            !IsSelfOrAncestor(firstHandler, element))
        {
            return false;
        }

        for (var candidate = element; candidate is not null; candidate = candidate.ParentElement)
        {
            if (candidate.HandleDoubleClick(mousePosition))
            {
                return true;
            }

            if (ReferenceEquals(candidate, firstHandler))
            {
                return false;
            }
        }

        return false;
    }

    private static bool IsSelfOrAncestor(Element ancestor, Element? element) =>
        element?.FirstSelfOrAncestor(ancestor, static (candidate, sought) => ReferenceEquals(candidate, sought)) is not null;

    /// <summary>Whether a content-drag payload is captured (see TryStartContentDrag) and the left press has become a drag -- a release then drops it rather than clicking the source.</summary>
    private bool IsContentDragPastTapThreshold => _contentDrag is not null && _leftGesture.IsDrag;

    /// <summary>What a drop of payload at position on element lands on: the answer of element or the nearest ancestor that is, or names, an IContentDropTarget and answers -- null when none does.</summary>
    private static object? FindDropTarget(Element? element, object payload, Point position)
    {
        for (var candidate = element; candidate is not null; candidate = candidate.ParentElement)
        {
            if ((candidate as IContentDropTarget ?? candidate.DropTarget)?.DropTargetFor(payload, position) is { } dropTarget)
            {
                return dropTarget;
            }
        }

        return null;
    }

    /// <summary>
    /// Resolves an in-progress content drag against the release position -- a no-op if the press never became a drag
    /// (a plain click on a source must not drop it where it already is). This method's job is
    /// gesture recognition and hit-testing the drop target; what the drop means is the drop handlers', tried in order until
    /// one claims it. Always ends the drag, dropped or not, so a missed drag never leaves a drop target glowing or a stale
    /// payload for the next press to inherit. True if a drag was resolved against what releasedElement names, whether or
    /// not a handler claimed it.
    /// </summary>
    private bool ResolveContentDrag(Element? releasedElement, Point releasePosition)
    {
        if (_contentDrag is not { } contentDrag)
        {
            return false;
        }

        try
        {
            if (!IsContentDragPastTapThreshold)
            {
                return false;
            }

            AnnounceContentDragStartIfPastTapThreshold(contentDrag);
            var dropTarget = FindDropTarget(DropElementAt(releasedElement, releasePosition), contentDrag.Payload, releasePosition);
            if (IsDropRefused(contentDrag.Payload, dropTarget, releasePosition))
            {
                return true;
            }

            foreach (var handler in _contentDropHandlers)
            {
                if (handler.TryDrop(contentDrag.Payload, dropTarget, releasePosition))
                {
                    break;
                }
            }

            return true;
        }
        finally
        {
            EndContentDrag(contentDrag);
        }
    }

    private void EndContentDrag(ContentDragStart contentDrag)
    {
        _contentDrag = null;
        _contentDragHeldFrames = 0;
        _contentDragStartAnnounced = false;

        foreach (var handler in _contentDropHandlers)
        {
            handler.OnDragEnded(contentDrag.Payload);
        }
    }

    /// <summary>Escape or a right press while something is dragged: ends the drag with nothing dropped, and the button's release then does nothing. False when nothing is being dragged, a press that is still a click included.</summary>
    private bool TryCancelContentDrag()
    {
        if (_contentDrag is not { } contentDrag || !(IsContentDragPastTapThreshold || ContentDragGhostVisible))
        {
            return false;
        }

        EndContentDrag(contentDrag);
        PressedPressable?.SetPressed(false);
        PressedPressable = null;
        ActiveInteraction = ElementInteraction.NotHit;
        InvalidateHoveredInteraction();
        return true;
    }

    /// <summary>Tells the drop handlers, once per drag, that the press holding contentDrag has become a drag -- checked every update and again on release, so one that crosses the threshold and is released in the same update is still announced before it drops.</summary>
    private void AnnounceContentDragStartIfPastTapThreshold(ContentDragStart contentDrag)
    {
        if (_contentDragStartAnnounced || !IsContentDragPastTapThreshold)
        {
            return;
        }

        _contentDragStartAnnounced = true;
        foreach (var handler in _contentDropHandlers)
        {
            handler.OnDragStarted(contentDrag.Payload);
        }
    }

    /// <summary>Tells the drop handlers, once per press, that the user is trying to drag what one of them refused to let start.</summary>
    private void AnnounceRefusedContentDragIfPastTapThreshold(MouseState mouseState)
    {
        if (_refusedContentDragPayload is not { } payload)
        {
            return;
        }

        if (mouseState.LeftButton == ButtonState.Released)
        {
            _refusedContentDragPayload = null;
            return;
        }

        if (!_leftGesture.IsDrag)
        {
            return;
        }

        _refusedContentDragPayload = null;
        foreach (var handler in _contentDropHandlers)
        {
            handler.OnDragStartRefused(payload);
        }
    }

    /// <remarks>A move or a resize lays the whole window out, so one held still does neither.</remarks>
    private void HandleMouseDrag()
    {
        var dragDelta = new Vector2(CurrentMousePosition.X, CurrentMousePosition.Y) - _leftGesture.PressPosition;
        var hasMoved = dragDelta != DragDelta;
        DragDelta = dragDelta;

        if (ActiveInteraction.Element is not { } element)
        {
            return;
        }

        switch (ActiveInteraction.Kind)
        {
            case ElementDragInteractionKind.Move when hasMoved:
                var desiredPosition = _dragStartRelativePosition + DragDelta;
                element.SetRelativePosition(ClampMoveToBounds(desiredPosition, element.CurrentSize, GetPositionBounds(element)));
                break;

            case ElementDragInteractionKind.Resize when hasMoved:
                var (relativePosition, size) = ComputeResize(element, ActiveInteraction.Edges, _dragStartRelativePosition, _dragStartSize, DragDelta);
                (relativePosition, size) = ClampResizeToBounds(relativePosition, size, GetPositionBounds(element), element.MinimumSize);
                element.SetBounds(relativePosition, size);
                break;

            case ElementDragInteractionKind.PointerDrag:
                element.DragPointer(DragDelta);
                break;

            case ElementDragInteractionKind.ScrollThumb:
                element.DragScrollbarThumb(ActiveInteraction.ScrollbarPart, _dragStartScrollOffset, DragDelta);
                break;

            case ElementDragInteractionKind.ScrollTrack:
                // Only ever in the press's own direction: a page that rounds the thumb a pixel past the
                // cursor must stop there, not page back the other way.
                _scrollTrackHeldFrames++;
                var part = ActiveInteraction.ScrollbarPart;
                if (IsScrollTrackRepeatFrame(_scrollTrackHeldFrames) &&
                    _scrollTrackPageDirection != 0 &&
                    element.GetScrollbarPageDirectionToward(part, CurrentMousePosition) == _scrollTrackPageDirection)
                {
                    element.PageScrollbar(part, _scrollTrackPageDirection);
                }
                break;
        }
    }

    private static bool IsScrollTrackRepeatFrame(int heldFrames) =>
        heldFrames >= ScrollTrackRepeatInitialDelayFrames &&
        (heldFrames - ScrollTrackRepeatInitialDelayFrames) % ScrollTrackRepeatIntervalFrames == 0;

    /// <summary>
    /// Extends a TextBox's selection while a left-button press on it is held and dragged. A plain
    /// click (never a drag) never touches selection state through this path at all, only via the
    /// ordinary OnContentClickAction at release. BeginSelectionDrag fires exactly once, the frame
    /// the press becomes a drag, anchoring the selection at the press position rather than
    /// wherever the drag happened to cross the threshold.
    /// </summary>
    private void HandleTextSelectionDrag(bool becameDrag)
    {
        if (!_leftGesture.IsDrag || _textSelectionDragBox.Current is not TextBox textBox)
        {
            return;
        }

        if (becameDrag)
        {
            textBox.BeginSelectionDrag(_leftGesture.PressPoint);
        }

        textBox.ExtendSelectionDrag(CurrentMousePosition);
    }

    /// <summary>
    /// Captures which element a right-mouse-button drag started over, hit-testing the same way
    /// a left-click does (TryHitTestInteraction) -- but with no raise-to-front/focus side
    /// effects, since a drag-to-pan gesture shouldn't steal focus or reorder elements the way
    /// clicking one does. Null (nothing hit, e.g. empty space between windows) means the drag
    /// simply forwards to nothing until released. Also snapshots the press position as the
    /// anchor HandleRightDrag measures every subsequent frame's total delta from.
    /// </summary>
    /// <remarks>
    /// An open dropdown closes on every right press and the press goes on, so a right tap elsewhere opens a fresh menu.
    /// With no dropdown open, a press outside the topmost light-dismissable dismisses it and goes no further, as a left
    /// press does. An element that takes the press as its own (Element.TakesRightPress) is raised and focused, as by a left
    /// press, and gets it instead of a drag or a tap.
    /// </remarks>
    private void HandleRightDragStart(KeyModifiers modifiers)
    {
        var position = CurrentMousePosition;
        _rightGesture.Press(position);
        _rightDragElement = default;
        _rightPressHolder = default;
        if (TryCancelContentDrag())
        {
            return;
        }

        var closedDropdown = _dropdownController is { IsOpen: true };
        _dropdownController?.Close();

        var pressedElement = HitTestAt(position).Element;
        if (!closedDropdown && TryLightDismissAt(pressedElement))
        {
            return;
        }

        foreach (var handler in _inputHandlers)
        {
            handler.OnRightPress(pressedElement, position);
        }

        if (!closedDropdown && pressedElement?.FirstSelfOrAncestor(position, static (candidate, pressPosition) => candidate.TakesRightPressAt(pressPosition)) is { } taker)
        {
            RaiseToFront(taker);
            SetFocus(taker is { CanUserFocus: true, Enabled: true } ? taker : null);
            _rightPressHolder = new HeldElement(taker);
            taker.HandleRightPress(position, modifiers);
            return;
        }

        _rightDragElement = new HeldElement(pressedElement);
        pressedElement?.HandleRightDragStart();
    }

    /// <summary>Forwards the total mouse-pixel delta since the press (not this frame's increment) to whichever element the drag started over -- see Window.HandleRightDrag -- so the receiving element never accumulates drift from many small deltas.</summary>
    private void HandleRightDrag()
    {
        _rightGesture.Track(CurrentMousePosition);
        _rightDragElement.Current?.HandleRightDrag(new Vector2(CurrentMousePosition.X, CurrentMousePosition.Y) - _rightGesture.PressPosition);
    }

    /// <summary>A press that never became a drag reads as a right-click tap (a cancel, say) instead of a drag-end -- offered to the element it started over, then each ancestor, until one handles it. A real drag's own end-of-gesture handling (e.g. MapWindow settling its smooth scroll onto the tile grid) has nothing to do for a tap anyway, since it never moved.</summary>
    private void HandleRightDragEnd()
    {
        var releasePosition = CurrentMousePosition;
        _rightGesture.Track(releasePosition);
        if (_rightPressHolder.Current is { } rightPressHolder)
        {
            _rightPressHolder = default;
            rightPressHolder.HandleRightPressReleased(releasePosition, _rightGesture.IsDrag);
        }
        else if (_rightGesture.IsDrag)
        {
            _rightDragElement.Current?.HandleRightDragEnd();
        }
        else
        {
            // Focused before its menu opens, so what the menu does to its text is committed when focus leaves, as typing is.
            if (_rightDragElement.Current is TextBox { CanUserFocus: true, Enabled: true } tappedTextBox)
            {
                SetFocus(tappedTextBox);
            }

            _rightDragElement.Current?.FirstSelfOrAncestor(releasePosition, static (candidate, position) => candidate.HandleRightClickTap(position));
        }

        _rightDragElement = default;
        InvalidateHoveredInteraction();
    }

    /// <summary>
    /// Scrolls whichever element under the cursor opts into
    /// CanUserScrollVertical/Horizontal (see Window.ScrollBy) -- if the element directly under
    /// the cursor can't scroll itself, walks up ParentElement to the nearest ancestor that can
    /// (e.g. hovering a non-scrollable inspector component box inside a scrollable inspection
    /// container scrolls the container), the same walk up the parents Element.RootElement makes,
    /// just stopping early at the first scrollable ancestor instead of going all the way to
    /// root. A chain with no scrollable element anywhere (the pre-existing behavior for a lone
    /// non-scrollable window) is still a no-op. Independent of ActiveInteraction, so scrolling
    /// one element mid-drag of another is harmless rather than something that needs guarding
    /// against. ScrollWheelValue is cumulative, not per-frame, so this reads like every other
    /// per-frame delta here (see the mouse-button handling above): diffed against last frame's
    /// value.
    /// </summary>
    /// <remarks>
    /// Scrolls horizontally instead when the element can only scroll horizontally, when Shift is
    /// held, or when the cursor is on its horizontal scrollbar -- each only if the element allows
    /// horizontal scrolling at all; otherwise the wheel stays vertical.
    /// </remarks>
    private void UpdateMouseWheelScroll(KeyboardState keyboardState, MouseState mouseState)
    {
        var wheelDelta = mouseState.ScrollWheelValue - _previousMouseState.ScrollWheelValue;
        if (wheelDelta == 0)
        {
            return;
        }

        var position = new Point(mouseState.X, mouseState.Y);
        var hoveredInteraction = HoveredInteractionAt(position);
        if (hoveredInteraction.Element is not { } element)
        {
            return;
        }

        if (OfferMouseWheel(element, WholeNotches(wheelDelta)))
        {
            InvalidateHoveredInteraction();
            return;
        }

        if (FindScrollableAncestor(element) is not { } scrollableElement)
        {
            return;
        }

        // The content moves under the cursor.
        InvalidateHoveredInteraction();

        var scrollDelta = -wheelDelta / WheelNotchValue * ScrollPixelsPerNotch;
        var isShiftDown = keyboardState.IsKeyDown(Keys.LeftShift) || keyboardState.IsKeyDown(Keys.RightShift);
        var isOverHorizontalScrollbar = ReferenceEquals(hoveredInteraction.Element, scrollableElement) &&
            hoveredInteraction.ScrollbarPart is ScrollbarPart.HorizontalTrack or ScrollbarPart.HorizontalThumb;
        var scrollsHorizontally = scrollableElement.CanUserScrollHorizontal &&
            (!scrollableElement.CanUserScrollVertical || isShiftDown || isOverHorizontalScrollbar);
        scrollableElement.ScrollBy(scrollsHorizontally ? new Vector2(scrollDelta, 0) : new Vector2(0, scrollDelta));
    }

    /// <summary>A wheel movement as whole notches -- at least one for any movement, so a fine-grained wheel that reports a fraction of a notch still steps a value.</summary>
    private static int WholeNotches(int wheelDelta) => (int)(wheelDelta / WheelNotchValue) is var notches and not 0 ? notches : System.Math.Sign(wheelDelta);

    /// <summary>Offers the wheel to element and each ancestor in turn up to the first scrollable one, which scrolls if none of them uses it -- so a number field inside a scrolling list steps its value, and the list scrolls everywhere else.</summary>
    private static bool OfferMouseWheel(Element element, int notches)
    {
        if (notches == 0)
        {
            return false;
        }

        for (var candidate = (Element?)element; candidate is not null; candidate = candidate.ParentElement)
        {
            if (candidate.HandleMouseWheel(notches))
            {
                return true;
            }

            if (candidate.CanUserScrollVertical || candidate.CanUserScrollHorizontal)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>Starts at element itself (so an already-scrollable hit is unchanged) and walks ParentElement upward, returning the first element that opts into CanUserScrollVertical/Horizontal, or null if nothing in the chain does.</summary>
    private static Element? FindScrollableAncestor(Element element) =>
        element.FirstSelfOrAncestor(false, static (candidate, _) => candidate.CanUserScrollVertical || candidate.CanUserScrollHorizontal);

    /// <summary>ContextMenu tier first, then User, then DynamicHUD, then StaticHUD, then Base -- a higher tier can never lose to a lower one. Each tier topmost (last-raised) first. Nothing in User is ever actually hit today, since a drag ghost has no clickable content.</summary>
    private ElementInteraction TryHitTestInteraction(Point position)
    {
        if (_layers.IsMenuModeActive)
        {
            // Dropdown is checked before even IsMenuWindow -- it's always the topmost tier
            // that can be hit (see UiLayer.ContextMenu's own doc comment), but a menu opened from something
            // inside a menu window (a search box) commonly renders
            // overlapping that same menu window's own bounds. TryHitTestWhere(IsMenuWindow) below
            // would otherwise resolve a click there to the menu window's own content underneath,
            // never reaching the context menu actually drawn on top of it.
            var contextMenuInteraction = TryHitTestInList(_layers[UiLayer.ContextMenu], position);
            if (contextMenuInteraction.Element is not null)
            {
                return contextMenuInteraction;
            }

            var menuInteraction = TryHitTestWhere(position, _isMenuWindow);
            if (menuInteraction.Element is not null)
            {
                return menuInteraction;
            }

            var userInteraction = TryHitTestInList(_layers[UiLayer.User], position);
            if (userInteraction.Element is not null)
            {
                return userInteraction;
            }

            return TryHitTestWhere(position, _isMenuModeExempt);
        }

        return TryHitTestEveryLayer(position);
    }

    /// <summary>The topmost element at position in any layer that can be hit, whatever menu mode allows.</summary>
    private ElementInteraction TryHitTestEveryLayer(Point position) => TryHitTestWhere(position, predicate: null);

    /// <summary>What a content drag at position would land on: the hovered element, or -- where menu mode leaves nothing hovered -- whatever is drawn there.</summary>
    /// <remarks>Menu mode keeps clicks off everything behind the open menus, but carrying an item out of one onto the world (a chest on the map) is what dragging is for.</remarks>
    private Element? DropElementAt(Element? hoveredElement, Point position) =>
        hoveredElement ?? (_layers.IsMenuModeActive ? TryHitTestEveryLayer(position).Element : null);

    /// <summary>Hit-tests every layer but Tooltip descending, topmost-drawn-first within each, but only elements matching predicate -- a non-matching sibling sharing the same layer (a folder icon beside the popup it opened, both DynamicHud) is skipped entirely, never even hit-tested into its own children. Shared by TryHitTestInteraction's two menu-mode cases: UiLayerStack.IsMenuWindow (the open menu-window set) and UiLayerStack.IsMenuModeExempt (everything opted out of menu mode's blocking without itself being a menu window).</summary>
    private ElementInteraction TryHitTestWhere(Point position, Func<Element, bool>? predicate)
    {
        foreach (var layer in UiLayerStack.HitTestLayersDescending())
        {
            var interaction = TryHitTestInList(_layers[layer], position, predicate);
            if (interaction.Element is not null)
            {
                return interaction;
            }
        }

        return ElementInteraction.NotHit;
    }

    /// <summary>The topmost hit among elements, last first; with a predicate, only among those it holds for.</summary>
    private static ElementInteraction TryHitTestInList(IReadOnlyList<Element> elements, Point position, Func<Element, bool>? predicate = null)
    {
        for (var index = elements.Count - 1; index >= 0; index--)
        {
            if (predicate is not null && !predicate(elements[index]))
            {
                continue;
            }

            var interaction = elements[index].TryHitTestInteraction(position);
            if (interaction.Element is not null)
            {
                return interaction;
            }
        }

        return ElementInteraction.NotHit;
    }

    /// <summary>Raises each element from element up that the user can move or resize (Element.RaiseToFront) within its parent's children, and element's root within its layer; marks that root the active window.</summary>
    /// <remarks>Runs on every click that hits anything at all, whether or not SetFocus goes on to change keyboard focus.</remarks>
    private void RaiseToFront(Element element)
    {
        for (Element? candidate = element; candidate is not null; candidate = candidate.ParentElement)
        {
            candidate.RaiseToFront();
        }

        var rootAncestor = element.RootElement;
        _layers.RaiseToFront(rootAncestor);
        SetActiveWindow(rootAncestor);
    }

    /// <summary>
    /// The root-ancestor element most recently raised to front -- see Element.IsActiveWindow.
    /// Tracked independently of _focusedElement/SetFocus: a click on a non-focusable row/cell/
    /// column (most menu-window content) still raises its window to front here even though
    /// SetFocus clears keyboard focus to null for that same click.
    /// </summary>
    private Element? _activeWindow;

    private void SetActiveWindow(Element window)
    {
        if (_activeWindow == window)
        {
            return;
        }

        if (_activeWindow is not null)
        {
            _activeWindow.SetIsActiveWindow(false);
            _activeWindow.Closed -= OnActiveWindowClosed;
        }

        _activeWindow = window;
        _activeWindow.SetIsActiveWindow(true);
        _activeWindow.Closed += OnActiveWindowClosed;
    }

    /// <summary>Clears _activeWindow when it closes -- otherwise a stale reference to a since-pooled-and-reused Element could compare equal to a later SetActiveWindow(sameInstance) call and wrongly skip re-marking it active (see SetActiveWindow's reference-equality check).</summary>
    private void OnActiveWindowClosed(Element closedElement)
    {
        closedElement.Closed -= OnActiveWindowClosed;

        if (_activeWindow == closedElement)
        {
            _activeWindow = null;
        }
    }

    /// <summary>
    /// Subscribes to the new element's FocusRequested/DisplayModeChanged and its whole
    /// ancestor chain's Closed events (see _focusedElementAncestorChain) so a focused element (or
    /// an ancestor of it) closing or minimizing -- and potentially being pooled and reused for
    /// something else entirely (see WindowService) -- can't leave this holding a stale
    /// reference that treats the reused instance as focused, and so an element that can't move
    /// focus itself (e.g. a TextBox submitting via Enter) can ask to be defocused in favor of
    /// another element.
    /// </summary>
    /// <remarks>
    /// Redirects into newElement.NextFocusableDescendant(null) first, if it has any focusable
    /// (CanUserFocus) children -- a container with a focusable child is never itself the
    /// terminal focus target, its first focusable child is. A control (a tab stop) is not a
    /// container, whatever it is composed of: focusing one focuses the control itself. For every element without a
    /// focusable child (every plain window/tile, which all explicitly opt out via
    /// CanUserFocus = false) this resolves to newElement itself, unchanged. Falls back to
    /// _defaultFocusElement when that still leaves no target at all (newElement itself null, e.g.
    /// RedirectFocusAwayFrom finding no sibling to move to).
    /// </remarks>
    /// <remarks>
    /// Losing focus runs the old element's handlers, which can rebuild a form and close the element focus was going to, or give
    /// focus to another. One closed is never focused: focus stays where a handler put it, else goes to the default. One still
    /// open takes focus from whatever a handler gave it to.
    /// </remarks>
    private void SetFocus(Element? newElement)
    {
        var target = newElement is { IsTabStop: true }
            ? newElement
            : FocusTargetOf(newElement) ?? _defaultFocusElement;

        if (_focusedElement == target && !IsFocusedElementPooledSince())
        {
            return;
        }

        var heldTarget = new HeldElement(target);
        var previouslyFocused = IsFocusedElementPooledSince() ? null : _focusedElement;
        UnsubscribeFocusTracking();
        previouslyFocused?.SetFocused(false);

        if (previouslyFocused is not null && _focusedElement != previouslyFocused)
        {
            if (heldTarget.WasGiven && heldTarget.Current is null)
            {
                return;
            }

            UnsubscribeFocusTracking();
            _focusedElement?.SetFocused(false);
        }

        target = heldTarget.WasGiven ? heldTarget.Current ?? _defaultFocusElement : null;
        _focusedElement = target;
        _focusedElementPoolReturnCount = target?.PoolReturnCount ?? 0;
        _focusedElementSiblings = target is not null
            ? GetSiblingContainer(target)
            : null;

        if (_focusedElement is not null)
        {
            _focusedElement.SetFocused(true);
            _focusedElement.FocusRequested += OnFocusedElementRequestedFocus;

            for (var ancestor = _focusedElement; ancestor is not null; ancestor = ancestor.ParentElement)
            {
                _focusedElementAncestorChain.Add(ancestor);
                ancestor.Closed += OnFocusedElementClosed;
                ancestor.DisplayModeChanged += OnFocusedElementDisplayModeChanged;
            }
        }

        SyncTextInput();
    }

    /// <summary>What a container passes focus to: its own FocusTarget, else its first focusable child, else itself.</summary>
    private static Element? FocusTargetOf(Element? container)
    {
        if (container is null || container.FocusTarget != container)
        {
            return container?.FocusTarget;
        }

        return container.NextFocusableDescendant(null) ?? container;
    }

    /// <summary>Starts the operating system's text input when something takes typed text (IsTakingTypedText) and stops it when nothing does.</summary>
    /// <remarks>
    /// SDL's text input is meant to bracket the lifetime of whatever is receiving typed characters, not run for the whole
    /// session: left on, every keystroke -- movement hotkeys included -- goes through any active IME, popping up its
    /// composition window during ordinary play, and on touch backends it raises the on-screen keyboard. Called when focus
    /// changes and at the end of every update, since a list opening or closing changes it too; it calls SDL only when the
    /// answer changes.
    /// </remarks>
    private void SyncTextInput()
    {
        var isWanted = IsTakingTypedText;
        if (isWanted == _isTextInputStarted)
        {
            return;
        }

        _isTextInputStarted = isWanted;
        if (isWanted)
        {
            StartTextInput();
        }
        else
        {
            StopTextInput();
        }
    }

    private void UnsubscribeFocusTracking()
    {
        if (_focusedElement is not null)
        {
            _focusedElement.FocusRequested -= OnFocusedElementRequestedFocus;
        }

        foreach (var ancestor in _focusedElementAncestorChain)
        {
            ancestor.Closed -= OnFocusedElementClosed;
            ancestor.DisplayModeChanged -= OnFocusedElementDisplayModeChanged;
        }
        _focusedElementAncestorChain.Clear();
    }

    /// <remarks>Only a key press asks for this (Enter in a text box, an arrow in a radio group), so the newly focused element shows its tooltip as one Tab reached does.</remarks>
    private void OnFocusedElementRequestedFocus(Element requestedElement)
    {
        SetFocus(requestedElement);
        _keyboardFocusedElement = _focusedElement;
    }

    /// <summary>Whether the focused element has gone back to its pool since it gained focus.</summary>
    private bool IsFocusedElementPooledSince() => _focusedElement is { } focused && focused.PoolReturnCount != _focusedElementPoolReturnCount;

    /// <summary>Lets go of a focused element that went back to its pool -- a grid's search box torn down with its tab -- and falls back to the default focus.</summary>
    /// <remarks>
    /// Returning to the pool closes an element without raising Closed and clears every subscription on it, this
    /// controller's included, so nothing else would tell focus it had gone: it would stay on an instance the pool may
    /// already have handed out as another widget, which then reads as focused here but not to itself. Its siblings went
    /// with it, so focus goes to the default rather than to one of them.
    /// </remarks>
    private void ReleaseFocusIfPooled()
    {
        if (!IsFocusedElementPooledSince())
        {
            return;
        }

        UnsubscribeFocusTracking();
        _focusedElement = null;
        _focusedElementSiblings = null;
        SetFocus(null);
        SyncTextInput();
    }

    /// <summary>Moves focus off an element that was hidden, or whose ancestor was: nothing is raised when IsVisible changes, so it is looked at once per update.</summary>
    /// <remarks>The default focus is left alone, since focus would only come back to it.</remarks>
    private void ReleaseFocusIfHidden()
    {
        if (_focusedElement is { } focused && focused != _defaultFocusElement && !IsShown(focused))
        {
            SetFocus(LastFocusableSiblingOf(focused));
        }
    }

    /// <summary>Whether element and every ancestor are visible, with no ancestor minimized.</summary>
    private static bool IsShown(Element element)
    {
        if (!element.IsVisible)
        {
            return false;
        }

        for (var ancestor = element.ParentElement; ancestor is not null; ancestor = ancestor.ParentElement)
        {
            if (!ancestor.IsVisible || ancestor.DisplayMode == ElementDisplayMode.Minimized)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Fires for the focused element itself closing, or any of its ancestors (see
    /// _focusedElementAncestorChain) -- e.g. closing a popup while its TextBox
    /// child holds focus: the popup is what actually calls Close(), the TextBox never does, so
    /// without the whole-chain subscription this would never fire at all and focus would be
    /// left dangling on a TextBox whose window is now hidden/pooled.
    /// </summary>
    /// <remarks>A handler of the same Closed may have moved focus out first (a popup giving it back to its field); then it stays there.</remarks>
    private void OnFocusedElementClosed(Element closedElement)
    {
        if (_focusedElement is { } focused && IsSelfOrAncestor(closedElement, focused))
        {
            RedirectFocusAwayFrom();
        }
    }

    /// <summary>
    /// A minimized element reads as "no longer the active thing", the same as a closed one --
    /// redirect focus the same way. Fires on every DisplayModeChanged, not just transitions
    /// into Minimized (restoring back out of it, or an unrelated Fixed/Fill change, also raise
    /// this event), so only the Minimized case is treated as a redirect trigger here. A behavior that
    /// "minimizes" by closing is covered by OnFocusedElementClosed instead.
    /// </summary>
    /// <remarks>Raised by the focused element or any ancestor of it. Unlike a closed element, a minimized one is told it lost focus, so what was typed in it is committed.</remarks>
    private void OnFocusedElementDisplayModeChanged(Element element)
    {
        if (element.DisplayMode == ElementDisplayMode.Minimized && _focusedElement is { } focused && IsSelfOrAncestor(element, focused))
        {
            SetFocus(LastFocusableSiblingOf(focused));
        }
    }

    /// <summary>
    /// Moves focus to a sibling of the currently focused element, rather than leaving focus on
    /// nothing, once it (or an ancestor of it) has closed. "Sibling" is scoped to
    /// groups of genuinely interchangeable elements -- other children under the same parent
    /// (a form of several TextBoxes), or other DynamicHUD popups (the next one once the topmost
    /// is dismissed) -- not the Base tier, whose windows are fixed, distinct panels rather than a
    /// stack of equivalent ones; a closing Base window falls through to _defaultFocusElement
    /// instead of grabbing some unrelated Base panel. Uses _focusedElementSiblings (snapshotted when this element gained focus, see
    /// SetFocus) rather than re-deriving its sibling group now, since a closing element may
    /// already have removed itself from that same list by the time this runs.
    /// </summary>
    private void RedirectFocusAwayFrom()
    {
        var closingElement = _focusedElement;
        if (closingElement is null)
        {
            return;
        }

        UnsubscribeFocusTracking();

        var nextSibling = LastFocusableSiblingOf(closingElement);
        _focusedElement = null;
        _focusedElementSiblings = null;
        SetFocus(nextSibling);
    }

    /// <summary>The last of the focused element's siblings that is shown and can take focus; null when none can.</summary>
    private Element? LastFocusableSiblingOf(Element focusedElement)
    {
        Element? lastSibling = null;
        if (_focusedElementSiblings is not null)
        {
            foreach (var candidate in _focusedElementSiblings)
            {
                if (candidate != focusedElement && candidate.CanUserFocus && IsShown(candidate))
                {
                    lastSibling = candidate;
                }
            }
        }

        return lastSibling;
    }

    /// <summary>See RedirectFocusAwayFrom for why this deliberately excludes the Base tier.</summary>
    private IReadOnlyList<Element>? GetSiblingContainer(Element element) =>
        element.ParentElement?.ChildElements
        ?? (_layers.LayerOf(element) == UiLayer.DynamicHud ? _layers[UiLayer.DynamicHud] : null);

    /// <summary>
    /// Advances focus to the next (direction 1) or previous (direction -1) focusable Base/
    /// StaticHUD element (Element.CanUserFocus), wrapping past either end. Base and StaticHud only --
    /// fixed, distinct panels -- not DynamicHud, whose popups are dismissed by their own buttons
    /// rather than tabbed to, nor User, which holds nothing focusable.
    /// </summary>
    private void CycleFocus(int direction)
    {
        if (TryCycleTabStops(direction))
        {
            return;
        }

        var focusableElements = new List<Element>();
        foreach (var element in _layers[UiLayer.Base])
        {
            if (element.IsVisible && element.CanUserFocus)
            {
                focusableElements.Add(element);
            }
        }

        foreach (var element in _layers[UiLayer.StaticHud])
        {
            if (element.IsVisible && element.CanUserFocus)
            {
                focusableElements.Add(element);
            }
        }

        if (focusableElements.Count == 0)
        {
            return;
        }

        var currentRoot = _focusedElement is not null
            ? _focusedElement.RootElement
            : null;
        var currentIndex = currentRoot is not null
            ? focusableElements.IndexOf(currentRoot)
            : -1;

        // Nothing focused yet: forward starts at the first element, backward at the last --
        // matching standard Tab/Shift+Tab behavior from "nothing focused" -- rather than both
        // directions landing on the same element, which naive modulo wrapping from -1 would do.
        var unfocusedStartIndex = direction > 0
            ? 0
            : focusableElements.Count - 1;
        var nextIndex = currentIndex < 0
            ? unfocusedStartIndex
            : ((currentIndex + direction) % focusableElements.Count + focusableElements.Count) % focusableElements.Count;

        SetFocus(focusableElements[nextIndex]);
    }

    /// <summary>From a focused control Tab can start from (Element.IsTabStart), moves focus to the next (direction 1) or previous (-1) tab stop in the same root window, in tree order, wrapping, and brings it into view; false when focus isn't on such a control or its window has no other tab stop.</summary>
    /// <remarks>Only from a control, so Tab from the map or a plain window still cycles windows, and never lands in a form the player wasn't in.</remarks>
    private bool TryCycleTabStops(int direction)
    {
        if (_focusedElement is not { IsTabStart: true } focused)
        {
            return false;
        }

        var tabStops = new List<Element>();
        focused.RootElement.CollectTabStops(tabStops, start: focused);
        tabStops.RemoveAll(focused.SharesTabStopWith);
        var index = tabStops.IndexOf(focused);
        if (tabStops.Count < 2 || index < 0)
        {
            return false;
        }

        var next = tabStops[((index + direction) % tabStops.Count + tabStops.Count) % tabStops.Count];
        SetFocus(next);
        next.BringIntoView();
        return true;
    }

    /// <summary>
    /// Drains characters buffered by OnTextInput (see the constructor's TextInputEXT
    /// subscription) to an open list searching by them (DropdownController.TakesTypedText), else
    /// to whichever element holds focus. A separate buffer-then-drain step,
    /// unlike the key route's direct poll of KeyboardState, because
    /// TextInputEXT.TextInput is an event, not a per-frame state snapshot -- characters can
    /// arrive between Update calls and need to be collected rather than read live. They go on
    /// as one text: the event raises each half of an emoji's surrogate pair on its own, and a
    /// font can't measure half of one.
    /// </summary>
    private void RouteTextInputToFocusedElement()
    {
        if (_pendingTextInput.Count == 0)
        {
            return;
        }

        var typedText = TakeTypedText();
        if (typedText.Length == 0)
        {
            return;
        }

        if (_dropdownController is { TakesTypedText: true } dropdownController)
        {
            dropdownController.HandleTypedText(typedText, Environment.TickCount64);
            return;
        }

        if (TryGetKeyboardElement(out var focused))
        {
            focused.HandleTextInput(typedText);
        }
    }

    /// <summary>Takes the pending text. A surrogate pair's first half at its end waits for one more update, in case its second arrives by then; any other half is dropped.</summary>
    private string TakeTypedText()
    {
        var typedText = new StringBuilder(_pendingTextInput.Count);
        for (var index = 0; index < _pendingTextInput.Count; index++)
        {
            var character = _pendingTextInput[index];
            if (!char.IsSurrogate(character))
            {
                typedText.Append(character);
            }
            else if (index + 1 < _pendingTextInput.Count && char.IsSurrogatePair(character, _pendingTextInput[index + 1]))
            {
                typedText.Append(character).Append(_pendingTextInput[index + 1]);
                index++;
            }
        }

        var lastCharacter = _pendingTextInput[^1];
        var hasLastCharacterWaited = _isFirstHalfWaiting && _pendingTextInput.Count == 1;
        _pendingTextInput.Clear();
        _isFirstHalfWaiting = char.IsHighSurrogate(lastCharacter) && !hasLastCharacterWaited;
        if (_isFirstHalfWaiting)
        {
            _pendingTextInput.Add(lastCharacter);
        }

        return typedText.ToString();
    }

    /// <summary>
    /// Computes the relative position and size a resize drag should produce this frame. Right/
    /// Bottom grow the size directly (dragStartSize plus delta) with no position change.
    /// Left/Top must derive the position shift from the *actual clamped* size, not the raw
    /// drag delta -- otherwise the pinned (opposite) edge drifts once the drag exceeds
    /// MinimumSize/MaximumSize, since the position shift and the size shrink have
    /// to match exactly to keep that edge visually fixed. All four edges can combine (a corner
    /// drag sets two of them at once).
    /// </summary>
    private static (Vector2 RelativePosition, Vector2 Size) ComputeResize(Element element, ResizeEdges edges, Vector2 dragStartRelativePosition, Vector2 dragStartSize, Vector2 dragDelta)
    {
        var relativePosition = dragStartRelativePosition;
        var size = dragStartSize;

        if (edges.HasFlag(ResizeEdges.Right))
        {
            size.X = MathHelper.Clamp(dragStartSize.X + dragDelta.X, element.MinimumSize.X, element.EffectiveMaximumSize.X);
        }
        if (edges.HasFlag(ResizeEdges.Bottom))
        {
            size.Y = MathHelper.Clamp(dragStartSize.Y + dragDelta.Y, element.MinimumSize.Y, element.EffectiveMaximumSize.Y);
        }
        if (edges.HasFlag(ResizeEdges.Left))
        {
            var clampedWidth = MathHelper.Clamp(dragStartSize.X - dragDelta.X, element.MinimumSize.X, element.EffectiveMaximumSize.X);
            relativePosition.X = dragStartRelativePosition.X + (dragStartSize.X - clampedWidth);
            size.X = clampedWidth;
        }
        if (edges.HasFlag(ResizeEdges.Top))
        {
            var clampedHeight = MathHelper.Clamp(dragStartSize.Y - dragDelta.Y, element.MinimumSize.Y, element.EffectiveMaximumSize.Y);
            relativePosition.Y = dragStartRelativePosition.Y + (dragStartSize.Y - clampedHeight);
            size.Y = clampedHeight;
        }

        return (relativePosition, size);
    }

    /// <summary>
    /// The space an element's RelativePosition/Size are measured against: a root element's is the
    /// screen itself (RelativePosition doubles as its absolute screen position, see
    /// Window.BuildWindow), a child element's is its parent's own content area (RelativePosition
    /// is relative to ContentAbsolutePosition).
    /// </summary>
    private Vector2 GetPositionBounds(Element element) => element.ParentElement?.ContentSize ?? _screenSize;

    /// <summary>
    /// Pulls a drag-to-move's destination position back inside GetPositionBounds -- called with
    /// size unchanged, so an element dragged toward/past an edge simply stops there instead of
    /// continuing to follow the mouse off-screen (or out of its parent's content area). Forwards to
    /// RectangleClamp, shared with WindowCascadePlacement/PopupPositioning's own off-screen guards.
    /// </summary>
    private static Vector2 ClampMoveToBounds(Vector2 position, Vector2 size, Vector2 bounds) => RectangleClamp.ClampInside(position, size, bounds);

    /// <summary>
    /// Pulls a drag-to-resize's destination position+size back inside bounds. Unlike a move
    /// clamp (which only ever adjusts position), overflowing the left/top edge here must shrink
    /// the size by the overflow amount (not just clamp position) -- the element is being resized,
    /// not relocated, so running out of room at the edge being dragged should stop that edge
    /// growing further rather than sliding the whole element back on-screen. The right/bottom
    /// edges never move on their own (see ComputeResize), so overflow there is always a pure
    /// size reduction with no position change.
    ///
    /// minimumSize is re-applied as a floor after the overflow reductions above, not folded into
    /// them -- ComputeResize already clamps size to [MinimumSize, MaximumSize] against the drag
    /// delta alone, but the overflow correction runs afterward and, dragging a left/top edge far
    /// past the screen's edge, could otherwise shrink the size to zero or below. Clamping size up to
    /// minimumSize here can leave the right/bottom edge slightly past bounds in the same drag --
    /// an acceptable tradeoff, since a window that must be at least minimumSize can't always also
    /// fit entirely on screen while pinned at a corner.
    /// </summary>
    private static (Vector2 RelativePosition, Vector2 Size) ClampResizeToBounds(Vector2 relativePosition, Vector2 size, Vector2 bounds, Vector2 minimumSize)
    {
        if (relativePosition.X < 0)
        {
            size.X += relativePosition.X;
            relativePosition.X = 0;
        }
        if (relativePosition.Y < 0)
        {
            size.Y += relativePosition.Y;
            relativePosition.Y = 0;
        }

        var rightOverflow = relativePosition.X + size.X - bounds.X;
        if (rightOverflow > 0)
        {
            size.X -= rightOverflow;
        }

        var bottomOverflow = relativePosition.Y + size.Y - bounds.Y;
        if (bottomOverflow > 0)
        {
            size.Y -= bottomOverflow;
        }

        size.X = MathHelper.Max(size.X, minimumSize.X);
        size.Y = MathHelper.Max(size.Y, minimumSize.Y);

        return (relativePosition, size);
    }

    /// <summary>
    /// Sets the OS cursor for whatever's under the mouse right now: the active drag's own
    /// cursor while one is in progress (regardless of where the mouse has since wandered --
    /// e.g. a resize drag dragged inward past the border still shows the resize cursor, not
    /// whatever the mouse happens to be over), otherwise what the hovered element (see
    /// RefreshHoveredInteraction) and the handlers' refusals say. Only calls MouseCursorEXT.SetCursor
    /// when the cursor actually changes, to avoid a native call every single frame regardless of
    /// whether anything changed.
    /// </summary>
    private void UpdateCursor()
    {
        var position = CurrentMousePosition;

        MouseCursor cursor;
        if (ActiveInteraction is { Kind: ElementDragInteractionKind.Resize or ElementDragInteractionKind.Move } or { Kind: ElementDragInteractionKind.PointerDrag, Element: not null })
        {
            cursor = GetHoverCursor(ActiveInteraction, position);
            SetHoveredPressable(null); // No hover feedback while a drag is actually in progress.
            SetHoveredScrollbar(null, ScrollbarPart.None);
        }
        else if (ActiveInteraction.Kind is ElementDragInteractionKind.ScrollThumb or ElementDragInteractionKind.ScrollTrack)
        {
            cursor = MouseCursor.Arrow;
            SetHoveredPressable(null);
        }
        else
        {
            RefreshHoveredInteraction(position);

            if (IsContentDropRefusedAt(position) || IsInputRefusedAt(position))
            {
                cursor = MouseCursor.No;
                SetHoveredPressable(null);
            }
            else
            {
                cursor = GetHoverCursor(_hoveredInteraction, position);
                SetHoveredPressable(_hoveredInteraction.Pressable);
                SetHoveredScrollbar(_hoveredInteraction.ScrollbarPart != ScrollbarPart.None ? _hoveredInteraction.Element : null, _hoveredInteraction.ScrollbarPart);
            }
        }

        if (cursor != CurrentCursor)
        {
            MouseCursorEXT.SetCursor(cursor);
            CurrentCursor = cursor;
        }
    }

    /// <summary>
    /// Hit-tests position into _hoveredInteraction, only when the mouse has moved, the layers have changed, or an input
    /// since the last hit-test may have changed what's under the cursor -- a full recursive walk over every element
    /// across every tier and their descendants, which otherwise ran every frame whether or not anything moved. Not
    /// refreshed during a window move, resize or scrollbar drag, which hover nothing; the first frame after one re-tests
    /// wherever the mouse ended up.
    /// </summary>
    /// <remarks>
    /// Re-tested after every press, release, wheel scroll and keyboard change, and whenever UiLayerStack.Version or
    /// Element.TreeVersion changes, so a window opened by a click, a hotkey or the game, content scrolled under the
    /// cursor, or a list rebuilt or re-laid out by the game is seen without the mouse moving. Each re-test moves Element.IsPointerOver.
    /// </remarks>
    private void RefreshHoveredInteraction(Point position)
    {
        var treeVersion = Element.TreeVersion;
        if (_hoveredInteractionPosition == position && _hoveredInteractionLayersVersion == _layers.Version && _hoveredInteractionTreeVersion == treeVersion)
        {
            return;
        }

        _hoveredInteraction = TryHitTestInteraction(position);
        _hoveredInteractionPosition = position;
        _hoveredInteractionLayersVersion = _layers.Version;
        _hoveredInteractionTreeVersion = treeVersion;
        SetPointerOverChain(_hoveredInteraction.Element, position);
    }

    /// <summary>Moves Element.IsPointerOver from the previously hovered element and its ancestors to hovered and its ancestors, with the position it was found at.</summary>
    private void SetPointerOverChain(Element? hovered, Point position)
    {
        foreach (var element in _pointerOverChain)
        {
            element.IsPointerOver = false;
        }

        _pointerOverChain.Clear();
        for (var element = hovered; element is not null; element = element.ParentElement)
        {
            element.IsPointerOver = true;
            element.PointerOverPosition = position;
            _pointerOverChain.Add(element);
        }
    }

    /// <summary>Makes the next RefreshHoveredInteraction hit-test again whatever the position -- for an input that may have changed what's under the cursor.</summary>
    private void InvalidateHoveredInteraction() => _hoveredInteractionPosition = null;

    /// <summary>The element under position as of now: _hoveredInteraction, refreshed if it's out of date.</summary>
    private ElementInteraction HoveredInteractionAt(Point position)
    {
        RefreshHoveredInteraction(position);
        return _hoveredInteraction;
    }

    /// <summary>What is under position, hit-tested again whatever the cache holds -- for a press or release, which may follow a change the versions don't see.</summary>
    private ElementInteraction HitTestAt(Point position)
    {
        InvalidateHoveredInteraction();
        return HoveredInteractionAt(position);
    }

    /// <summary>Dismisses the topmost open light-dismissable when pressedElement is outside it; returns whether it did.</summary>
    private bool TryLightDismissAt(Element? pressedElement)
    {
        if (_layers.TopmostLightDismiss is not { } lightDismissable || IsInsideLightDismiss(lightDismissable, pressedElement))
        {
            return false;
        }

        lightDismissable.Dismiss();
        _layers.CloseLightDismiss(lightDismissable);
        return true;
    }

    /// <summary>Whether element or any of its ancestors counts as inside lightDismissable -- nothing hit counts as outside.</summary>
    private static bool IsInsideLightDismiss(ILightDismissable lightDismissable, Element? element) =>
        element?.FirstSelfOrAncestor(lightDismissable, static (candidate, dismissable) => dismissable.CountsAsInside(candidate)) is not null;

    /// <summary>
    /// True while the hovered element is something an input handler says refuses to be used right now (see
    /// IUiInputHandler.IsInputRefusedAt). Asked every frame, since a refusal can change under a still mouse.
    /// </summary>
    private bool IsInputRefusedAt(Point position)
    {
        foreach (var handler in _inputHandlers)
        {
            if (handler.IsInputRefusedAt(_hoveredInteraction.Element, position))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True while a content drag is held and a drop handler says its payload can't be dropped on what the hovered element names (see IContentDropHandler.IsDropRefusedAt). Asked every frame, so the cursor reads correctly for every frame of a still hover, not just the one it first arrived on.</summary>
    /// <remarks>Once the drag shows its ghost, also tells every handler what it is held over (IContentDropHandler.OnDragOver), so a target can show whether it would take the drop.</remarks>
    private bool IsContentDropRefusedAt(Point position)
    {
        if (_contentDrag is not { } contentDrag)
        {
            return false;
        }

        var dropTarget = FindDropTarget(DropElementAt(_hoveredInteraction.Element, position), contentDrag.Payload, position);
        if (ContentDragGhostVisible)
        {
            foreach (var handler in _contentDropHandlers)
            {
                handler.OnDragOver(contentDrag.Payload, dropTarget, position);
            }
        }

        return IsDropRefused(contentDrag.Payload, dropTarget, position);
    }

    /// <summary>Whether any drop handler refuses payload on dropTarget at position -- the refusal cursor while held, and on release a drop nothing acts on.</summary>
    private bool IsDropRefused(object payload, object? dropTarget, Point position)
    {
        foreach (var handler in _contentDropHandlers)
        {
            if (handler.IsDropRefusedAt(payload, dropTarget, position))
            {
                return true;
            }
        }

        return false;
    }

    private static MouseCursor GetHoverCursor(ElementInteraction interaction, Point position) => interaction.Kind switch
    {
        ElementDragInteractionKind.Resize => GetResizeCursor(interaction.Edges),
        ElementDragInteractionKind.Move => MouseCursor.SizeAll,
        ElementDragInteractionKind.PointerDrag when interaction.Element is { } element => element.PointerDragCursor,
        ElementDragInteractionKind.None when interaction.Element is TextBox textBox && textBox.ShowsTextCursorAt(position) => MouseCursor.IBeam,
        _ => MouseCursor.Arrow,
    };

    /// <summary>Diagonal corners get the diagonal resize cursor matching that corner's axis (Top+Left/Bottom+Right = NW-SE, Top+Right/Bottom+Left = NE-SW); a single edge gets the matching straight cursor.</summary>
    private static MouseCursor GetResizeCursor(ResizeEdges edges)
    {
        if (edges == (ResizeEdges.Top | ResizeEdges.Left) || edges == (ResizeEdges.Bottom | ResizeEdges.Right))
        {
            return MouseCursor.SizeNWSE;
        }
        if (edges == (ResizeEdges.Top | ResizeEdges.Right) || edges == (ResizeEdges.Bottom | ResizeEdges.Left))
        {
            return MouseCursor.SizeNESW;
        }
        if (edges.HasFlag(ResizeEdges.Top) || edges.HasFlag(ResizeEdges.Bottom))
        {
            return MouseCursor.SizeNS;
        }
        if (edges.HasFlag(ResizeEdges.Left) || edges.HasFlag(ResizeEdges.Right))
        {
            return MouseCursor.SizeWE;
        }

        return MouseCursor.Arrow;
    }
}
