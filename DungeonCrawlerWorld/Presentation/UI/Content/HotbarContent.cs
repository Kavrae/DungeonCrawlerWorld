using System.Diagnostics.CodeAnalysis;
using Engine.ECS.Systems;
using Engine.Tags;
using Engine.Text;
using FontStashSharp;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.Input;
using Presentation.Input.DragDrop;
using Presentation.Rendering;
using Presentation.UI.Chrome;
using Presentation.UI.ColorPalettes;
using Presentation.UI.Menus;
using UIEngine;
using UIEngine.Fonts;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI.Content;

/// <summary>
/// Three fixed HotkeyCategory groups laid out left to right (see
/// HotkeySlotLayout) -- Base (3 slots, always present), Utility (the default attack over F, always present),
/// and Expansion (up to 20 slots as two 2x5 pages placed side by side -- page 2 to the right of
/// page 1, not stacked below -- growing as HotkeyExpansionUnlockComponent.UnlockedSlotCount
/// increases; see GetExpansionRowsVisible/GetExpansionPagesVisible). The bar is always two rows tall; Base, and
/// Expansion while it has one row, are vertically centered in it, and its width
/// changes as pages are revealed, so this window resizes/repositions itself at runtime (see
/// RefreshLayoutIfChanged) rather than having a fixed Size the way most HUD windows do. Every
/// slot always renders (bound, unbound, or not-yet-unlocked alike) with a permanent
/// BorderStyle.FlatContrast border; the armed slot additionally gets the gold inner+outer glow of a
/// selected inventory cell (GridCellHighlights.Selected). A slot that's disabled for
/// any reason -- an action or item the player can't use right now (ActionStateView.GetActionBlocker/GetItemBlocker), or a not-yet-unlocked
/// Expansion slot in an already-revealed row/page -- draws its border, icon, and text overlays
/// all at DisabledSlotAlpha; the radial cooldown/lock wedge (RadialFillRenderer) stays scoped to
/// the icon itself regardless. Implements TODO.md's "Inventory and spell hotbar" and "Player
/// attack button or key" items.
/// </summary>
/// <param name="simulationClock">"CurrentFrame" for reading an action's cooldown deadline (see ActionInstanceQueries.CooldownFramesRemaining).</param>
public sealed class HotbarContent(
    World world,
    MapViewState mapViewState,
    HotkeyBindingView hotkeyBindingView,
    InventoryView inventoryView,
    ActionStateView actionStateView,
    HotkeyBindingCommands hotkeyBindingCommands,
    ItemCatalog itemCatalog,
    FontService fontService,
    SpriteSheetService spriteSheetService,
    Vector2 screenSize,
    SimulationClock simulationClock,
    MenuCommandCatalog menuCommands,
    InputActionMap inputActions,
    EntityActions? actions = null,
    EffectTextNames? effectTextNames = null,
    ContextMenuController? contextMenus = null) : IElementContent
{
    /// <summary>The menu a slot's right-click opens, read to highlight the slot it is open for; none for a test that opens no menu.</summary>
    private readonly ContextMenuController? _contextMenus = contextMenus;

    /// <summary>What a cost line names; raw names for a test that gives none.</summary>
    private readonly EffectTextNames _effectTextNames = effectTextNames ?? EffectTextNames.None;

    /// <summary>Optional for the same reason as the clock: a test that never shows an action cooldown needs no action lookups at all.</summary>
    private readonly EntityActions? _actions = actions;

    /// <summary>The square a slot's icon fills: one of the sizes icons are made at, so it is drawn pixel for pixel.</summary>
    public const int IconPixels = 44;

    private const int SlotBorderPixels = 2;
    private static readonly Vector2 SlotBorderSize = new(SlotBorderPixels, SlotBorderPixels);

    /// <summary>A slot's icon alone, which a drag from a slot is drawn at.</summary>
    public static readonly Vector2 IconSize = new(IconPixels, IconPixels);

    /// <summary>A slot's icon and the border around it.</summary>
    public static readonly Vector2 SlotSize = new(IconPixels + SlotBorderPixels * 2, IconPixels + SlotBorderPixels * 2);

    private Vector2 OverlayPadding = new(4f, 2f);
    private const float CountdownTextGap = 2f;
    private const float DisabledSlotAlpha = 0.5f;

    /// <summary>Width for the Armed Hotkey Summary popup: 3 slots plus the 2 inter-slot gaps
    /// between them (see HotbarController.UpdateSummary, which centers this over whichever single
    /// slot it's currently showing).</summary>
    internal const int SummarySlotSpan = 3;
    internal static readonly float SummaryWidth = SummarySlotSpan * SlotSize.X + (SummarySlotSpan - 1) * HotbarChrome.SlotGap;

    /// <summary>
    /// Set by HotbarBindingDropHandler while a content drag that could bind here (an inventory item
    /// cell, or an already-bound hotbar slot) is in progress, so every slot that could hold it glows to invite the drop (IsSlotAcceptingDrag) --
    /// there's no single "hovered" target the way a more typical drop zone would highlight.
    /// Cleared the moment the drag ends, drop accepted or not. Drawn as a highlight of
    /// the slot (AddSlotHighlights).
    /// </summary>
    public bool IsAcceptingDrag { get; private set; }

    /// <summary>The slots that could hold what the drag IsAcceptingDrag is about carries, worked out once as it starts.</summary>
    private readonly HashSet<HotkeySlot> _slotsAcceptingDrag = [];

    /// <summary>Starts inviting drag's drop on every slot that could hold it.</summary>
    internal void BeginAcceptingDrag(DragPayload drag)
    {
        IsAcceptingDrag = true;
        _slotsAcceptingDrag.Clear();
        foreach (var entry in HotkeySlotLayout.Entries)
        {
            if (WhySlotCannotHold(entry.Slot, drag) is null)
            {
                _slotsAcceptingDrag.Add(entry.Slot);
            }
        }
    }

    internal void EndAcceptingDrag() => IsAcceptingDrag = false;

    /// <summary>Whether slot is inviting the drag under way to drop on it.</summary>
    internal bool IsSlotAcceptingDrag(HotkeySlot slot) => IsAcceptingDrag && _slotsAcceptingDrag.Contains(slot);

    /// <summary>Why a drop of drag on slot wouldn't bind there -- slot is locked, or can't hold that action, item or menu command (HotkeyBindingCommands); null when it would.</summary>
    /// <remarks>An item in another inventory is judged there, before it is taken onto the slot (HotbarBindingDropHandler).</remarks>
    internal string? WhySlotCannotHold(HotkeySlot slot, DragPayload drag) => WhySlotCannotHold(slot, drag.OriginEntityId ?? world.PlayerEntityId, drag.ActionId, drag.ItemStackInstanceId, drag.MenuCommandId);

    private string? WhySlotCannotHold(HotkeySlot slot, int holderEntityId, Guid? actionId, uint? stackInstanceId, Guid? menuCommandId)
    {
        if (IsSlotLocked(slot))
        {
            return DropRefusalText.SlotLocked;
        }

        if (CanBind(slot, holderEntityId, actionId, stackInstanceId, menuCommandId))
        {
            return null;
        }

        return HotkeyBindingCommands.HoldsOnlyActions(slot) ? DropRefusalText.AttacksOnly : DropRefusalText.CantBeBound;
    }

    private bool CanBind(HotkeySlot slot, int holderEntityId, Guid? actionId, uint? stackInstanceId, Guid? menuCommandId)
    {
        if (actionId is { } action)
        {
            return hotkeyBindingCommands.CanBindAction(world.PlayerEntityId, slot, action);
        }

        if (stackInstanceId is { } stack)
        {
            return hotkeyBindingCommands.CanBindItem(holderEntityId, slot, stack);
        }

        return menuCommandId is not null && HotkeyBindingCommands.CanBindMenuCommand(slot);
    }

    private readonly RadialFillRenderer _radialFill = new(spriteSheetService);
    private readonly HotkeyKeyLabel _keyLabel = new(fontService);

    private Window _hostWindow = null!;
    private FontStashTextMeasurer _glyphFontMeasurer = null!;
    private SpriteFontBase _overlayFont = null!;
    private SpriteFontBase _quantityFont = null!;
    private SpriteFontBase _countdownFont = null!;

    /// <summary>What a slot is bound to, resolved: at most one of Action, Item (with its Stack) and Command is set, and none when it is bound to nothing or to something that is gone.</summary>
    private readonly record struct SlotContents(ActionDefinition? Action = null, Guid ActionId = default, ItemDefinition? Item = null, InventoryItemStackComponent Stack = default, MenuCommand? Command = null)
    {
        public bool IsBound => Action is not null || Item is not null || Command is not null;
    }

    /// <summary>What a slot holds and whether it can be used.</summary>
    /// <param name="IsActive">Usable: neither locked nor blocked. How that reads is the drawing's to decide (SlotOpacity).</param>
    private readonly record struct SlotState(bool IsActive, SlotContents Contents = default);

    /// <summary>Each slot's state, resolved once per Update (RefreshSlotStates) and only read by Draw.</summary>
    private readonly Dictionary<HotkeySlot, SlotState> _slotStates = [];

    /// <summary>Every laid-out slot, as a child element of the host window -- rebuilt only when the revealed rows or pages change (see RebuildSlots).</summary>
    private readonly List<HotbarSlotElement> _slotElements = [];

    /// <summary>The menu sidebar's slot elements, children of its own window (AddMenuSidebar), laid out once.</summary>
    private readonly List<HotbarSlotElement> _menuSidebarSlotElements = [];

    /// <summary>A slot was clicked -- a tap the input controller has already told from a drag.</summary>
    public event Action<HotkeySlot>? SlotClicked;

    /// <summary>A bound slot was right-tapped, at the screen position given -- what opens its context menu.</summary>
    public event Action<HotkeySlot, Point>? SlotRightClicked;

    /// <summary>Read at construction (not deferred to Initialize/Update) specifically so ShellBootstrapper can read a correct Size immediately after `new HotbarContent(...)`, before the host Window -- which needs that Size to construct itself -- exists at all. Field initializers can't reference another instance field (only the primary constructor's own parameters), hence re-resolving the pool from componentManager here rather than reusing _hotkeyExpansionUnlocks.</summary>
    private short _unlockedExpansionSlots = HotkeySlotLayout.UnlockedExpansionSlotsOf(hotkeyBindingView, world.PlayerEntityId);

    private int _lastLayoutRowsVisible = GetExpansionRowsVisible(HotkeySlotLayout.UnlockedExpansionSlotsOf(hotkeyBindingView, world.PlayerEntityId));
    private int _lastLayoutPagesVisible = GetExpansionPagesVisible(HotkeySlotLayout.UnlockedExpansionSlotsOf(hotkeyBindingView, world.PlayerEntityId));

    /// <summary>The bar's current total bounding size -- depends on how many Expansion pages are currently revealed, so unlike most HUD content's Size this is an instance property, not a static constant.</summary>
    public Vector2 Size => ComputeSize(GetExpansionPagesVisible(_unlockedExpansionSlots));

    /// <summary>The largest the bar can ever grow to (both Expansion pages): the host Window's Layout.MaximumSize, and the space HudChrome keeps clear above the bar for other HUD windows.</summary>
    public static readonly Vector2 MaximumSize = ComputeSize(HotbarChrome.MaxExpansionPages);

    private static Vector2 ComputeSize(int pagesVisible)
    {
        var baseWidth = HotbarChrome.BaseSlotCount * SlotSize.X + (HotbarChrome.BaseSlotCount - 1) * HotbarChrome.SlotGap;
        var utilityWidth = SlotSize.X;
        var pageWidth = HotbarChrome.ExpansionColumnsPerRow * SlotSize.X + (HotbarChrome.ExpansionColumnsPerRow - 1) * HotbarChrome.SlotGap;
        var expansionWidth = pagesVisible * pageWidth + (pagesVisible - 1) * HotbarChrome.ExpansionPageGap;
        var totalWidth = baseWidth + HotbarChrome.GroupGap + utilityWidth + HotbarChrome.GroupGap + expansionWidth;

        return new Vector2(totalWidth, HeightOfRows(HotbarChrome.RowCount));
    }

    private static float HeightOfRows(int rowCount) => rowCount * SlotSize.Y + (rowCount - 1) * HotbarChrome.SlotGap;

    /// <summary>Page 1 (Slot1-10) fills top-to-bottom first -- 1 row until more than a row's worth is unlocked, then 2 (the max -- see this class's own doc comment on pages sitting side by side instead of stacking further).</summary>
    private static int GetExpansionRowsVisible(short unlockedSlots) =>
        unlockedSlots > HotbarChrome.ExpansionColumnsPerRow ? HotbarChrome.MaxExpansionRows : 1;

    /// <summary>Page 2 (Slot11-20) only appears once page 1 is entirely unlocked.</summary>
    private static int GetExpansionPagesVisible(short unlockedSlots) =>
        unlockedSlots > HotbarChrome.SlotsPerExpansionPage ? HotbarChrome.MaxExpansionPages : 1;

    public void Initialize(Window hostWindow)
    {
        _hostWindow = hostWindow;
        _glyphFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont((int)(SlotSize.Y * GameFontChrome.HotbarSlotGlyphFontFraction)));
        _overlayFont = HotkeyKeyLabel.FontFrom(fontService);
        _quantityFont = ItemIconRenderer.QuantityFontFor(fontService, InventoryGridContent.CellSize);
        _countdownFont = fontService.GetFont((int)(SlotSize.Y * GameFontChrome.HotbarCountdownFontFraction));

        // The bar is exactly Size: its slots start at the window's own corner, not inset by padding.
        hostWindow.ContentPadding = Vector2.Zero;
        hostWindow.SetBounds(hostWindow.RelativePosition, hostWindow.OriginalSize);
        RebuildSlots();
    }

    public void Update(GameTime gameTime)
    {
        _unlockedExpansionSlots = HotkeySlotLayout.UnlockedExpansionSlotsOf(hotkeyBindingView, world.PlayerEntityId);
        RefreshLayoutIfChanged();
        RefreshSlotStates();
    }

    /// <summary>
    /// What each slot holds, and whether it is disabled -- locked (see IsSlotLocked), or an action or item the player
    /// can't use right now (its ActivationBlocker) -- is entirely decided here, once per frame, not inside Draw.
    /// playerEntityId can still be -1 on the very first Update (see HotkeySlotLayout.UnlockedExpansionSlotsOf) -- skip entirely rather than indexing the component pools with it;
    /// SlotStateOf keeps every slot looking empty and active for
    /// that one frame, which is harmless since nothing meaningful is bound before the player
    /// exists anyway.
    /// </summary>
    private void RefreshSlotStates()
    {
        var playerEntityId = world.PlayerEntityId;
        if (playerEntityId < 0)
        {
            return;
        }

        foreach (var entry in HotkeySlotLayout.Entries)
        {
            _slotStates[entry.Slot] = ResolveSlotState(playerEntityId, entry.Slot);
        }
    }

    /// <summary>slot's state now. An empty slot that isn't locked is active: nothing to fade.</summary>
    private SlotState ResolveSlotState(int playerEntityId, HotkeySlot slot)
    {
        var contents = ContentsOf(playerEntityId, slot);
        return new SlotState(!IsSlotLocked(slot) && BlockerOf(playerEntityId, contents) == ActivationBlocker.None && contents.Command?.CanRun() != false, contents);
    }

    /// <summary>What slot is bound to now.</summary>
    private SlotContents ContentsOf(int playerEntityId, HotkeySlot slot)
    {
        if (hotkeyBindingView.TryGetBoundAction(playerEntityId, slot, out var actionId) && actionStateView.TryGetEffectiveAction(playerEntityId, actionId, out var action))
        {
            return new SlotContents(Action: action, ActionId: actionId);
        }

        if (hotkeyBindingView.TryGetBoundItem(playerEntityId, slot, out var stackInstanceId) && TryResolveBoundItem(playerEntityId, stackInstanceId, out var item, out var stack))
        {
            return new SlotContents(Item: item, Stack: stack);
        }

        return TryGetBoundMenuCommand(playerEntityId, slot, out var command) ? new SlotContents(Command: command) : default;
    }

    /// <summary>Why the player can't use contents right now; None if they can, and always for a menu command or nothing.</summary>
    private ActivationBlocker BlockerOf(int playerEntityId, in SlotContents contents)
    {
        if (contents.Action is not null)
        {
            return actionStateView.GetActionBlocker(playerEntityId, contents.ActionId);
        }

        return contents.Item is not null ? actionStateView.GetItemBlocker(playerEntityId, contents.Stack.StackInstanceId) : ActivationBlocker.None;
    }

    private SlotState SlotStateOf(HotkeySlot slot) => _slotStates.GetValueOrDefault(slot, new SlotState(IsActive: true));

    /// <summary>The menu command slot is bound to, if it is bound to one the catalog holds.</summary>
    private bool TryGetBoundMenuCommand(int playerEntityId, HotkeySlot slot, out MenuCommand command)
    {
        if (hotkeyBindingView.TryGetBoundMenuCommand(playerEntityId, slot, out var menuCommandId))
        {
            return menuCommands.TryGet(menuCommandId, out command);
        }

        command = null!;
        return false;
    }

    /// <summary>The menu command slot holds, if any -- what its context menu offers to run.</summary>
    internal bool TryGetSlotMenuCommand(HotkeySlot slot, out MenuCommand command) => TryGetBoundMenuCommand(world.PlayerEntityId, slot, out command);

    /// <summary>Whether slot holds an action, item stack or menu command that resolves, as of the last Update -- exactly when TryGetSlotSummary has something to describe, without building its text.</summary>
    /// <remarks>Read every frame the cursor rests on the hotbar, so it's the answer RefreshSlotStates already resolved rather than a fresh binding lookup.</remarks>
    internal bool IsSlotBound(HotkeySlot slot) => SlotStateOf(slot).Contents.IsBound;

    /// <summary>Why the player can't use what slot holds right now (None if they can, and always for a menu command) -- false if the slot holds nothing. The blocker TryGetSlotSummary reports, without building its text.</summary>
    internal bool TryGetSlotBlocker(HotkeySlot slot, out ActivationBlocker blocker)
    {
        var contents = ContentsOf(world.PlayerEntityId, slot);
        blocker = BlockerOf(world.PlayerEntityId, contents);
        return contents.IsBound;
    }

    /// <summary>Unlocking more Expansion slots is rare and permanent (see HotkeyExpansion.Apply), so this only actually resizes/repositions the host window on the frame the row/page count changes, not every frame -- centered horizontally and anchored to the same bottom margin as before, recomputed against the new Size so the bar grows wider as page 2 appears (see ShellBootstrapper, which sizes/positions the window identically at construction).</summary>
    private void RefreshLayoutIfChanged()
    {
        var rowsVisible = GetExpansionRowsVisible(_unlockedExpansionSlots);
        var pagesVisible = GetExpansionPagesVisible(_unlockedExpansionSlots);
        if (rowsVisible == _lastLayoutRowsVisible && pagesVisible == _lastLayoutPagesVisible)
        {
            return;
        }

        _lastLayoutRowsVisible = rowsVisible;
        _lastLayoutPagesVisible = pagesVisible;
        var newSize = ComputeSize(pagesVisible);
        var newPosition = ComputeBottomCenteredPosition(newSize, screenSize);
        _hostWindow.SetBounds(newPosition, newSize);
        RebuildSlots();
    }

    /// <summary>Shared by ShellBootstrapper (initial placement) and RefreshLayoutIfChanged (every subsequent resize) so the two can never drift into disagreeing formulas.</summary>
    public static Vector2 ComputeBottomCenteredPosition(Vector2 size, Vector2 screenSize) =>
        new((screenSize.X - size.X) / 2f, screenSize.Y - size.Y - HudChrome.Margin.Y * 1.5f);

    /// <summary>Nothing of its own -- every slot is a child element that draws itself through DrawSlotIcon, AddSlotHighlights and DrawSlotLabels.</summary>
    public void DrawContent(GameTime gameTime)
    {
    }

    /// <summary>
    /// Replaces every slot element with one per currently laid-out slot, at its place in the bar. Left to right: Base
    /// (horizontal row) -> gap -> Utility (the default attack over F) -> gap -> Expansion, itself up to two 2x5 pages side by
    /// side (page 2 to the right of page 1, with its own ExpansionPageGap) -- only entry.Row &lt; rowsVisible and
    /// entry.Page &lt; pagesVisible slots exist at all; a not-yet-revealed row/page doesn't just render dim, it isn't laid
    /// out or hit-testable yet. Base is vertically centered in the bar, and so is Expansion while it has one row; its two
    /// rows line up with Utility's.
    /// </summary>
    /// <remarks>Run at Initialize and whenever the revealed rows or pages change -- never per frame.</remarks>
    private void RebuildSlots()
    {
        var elementPoolService = _hostWindow.ElementPoolService;
        foreach (var slotElement in _slotElements)
        {
            elementPoolService.CloseElement(slotElement);
        }

        _slotElements.Clear();

        var rowsVisible = GetExpansionRowsVisible(_unlockedExpansionSlots);
        var pagesVisible = GetExpansionPagesVisible(_unlockedExpansionSlots);
        var barHeight = HeightOfRows(HotbarChrome.RowCount);
        var baseWidth = HotbarChrome.BaseSlotCount * SlotSize.X + (HotbarChrome.BaseSlotCount - 1) * HotbarChrome.SlotGap;
        var centeredRowY = (barHeight - SlotSize.Y) / 2f;
        var expansionOriginY = (barHeight - HeightOfRows(rowsVisible)) / 2f;

        var x = 0f;
        for (var i = 0; i < HotbarChrome.BaseSlotCount; i++)
        {
            AddSlot((HotkeySlot)((int)HotkeySlot.Base1 + i), new Vector2(x, centeredRowY));
            x += SlotSize.X + HotbarChrome.SlotGap;
        }

        x = baseWidth + HotbarChrome.GroupGap;
        foreach (var entry in HotkeySlotLayout.Entries)
        {
            if (entry.Category == HotkeyCategory.Utility)
            {
                AddSlot(entry.Slot, new Vector2(x, entry.Row * (SlotSize.Y + HotbarChrome.SlotGap)));
            }
        }

        var expansionOriginX = x + SlotSize.X + HotbarChrome.GroupGap;
        var pageWidth = HotbarChrome.ExpansionColumnsPerRow * SlotSize.X + (HotbarChrome.ExpansionColumnsPerRow - 1) * HotbarChrome.SlotGap;

        foreach (var entry in HotkeySlotLayout.Entries)
        {
            if (entry.Category != HotkeyCategory.Expansion || entry.Row >= rowsVisible || entry.Page >= pagesVisible)
            {
                continue;
            }

            var pageOriginX = expansionOriginX + entry.Page * (pageWidth + HotbarChrome.ExpansionPageGap);
            var slotX = pageOriginX + entry.Column * (SlotSize.X + HotbarChrome.SlotGap);
            var slotY = expansionOriginY + entry.Row * (SlotSize.Y + HotbarChrome.SlotGap);
            AddSlot(entry.Slot, new Vector2(slotX, slotY));
        }
    }

    private void AddSlot(HotkeySlot slot, Vector2 relativePosition) => _slotElements.Add(CreateSlotElement(_hostWindow, slot, relativePosition));

    private HotbarSlotElement CreateSlotElement(Window hostWindow, HotkeySlot slot, Vector2 relativePosition)
    {
        var slotElement = hostWindow.ElementPoolService.CreateElement<HotbarSlotElement>(hostWindow, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2((int)relativePosition.X, (int)relativePosition.Y), Size = SlotSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, BorderSize = SlotBorderSize, BorderStyle = BorderStyle.FlatContrast, CanUserFocus = false },
        });
        slotElement.Configure(this, slot);
        hostWindow.AddChild(slotElement);
        return slotElement;
    }

    /// <summary>The menu sidebar's size: its slots in one column, a slot gap apart.</summary>
    public static Vector2 MenuSidebarSize
    {
        get
        {
            var slotCount = HotkeySlotLayout.Entries.Count(static entry => entry.Category == HotkeyCategory.Menu);
            return new Vector2(SlotSize.X, slotCount * SlotSize.Y + (slotCount - 1) * HotbarChrome.SlotGap);
        }
    }

    /// <summary>Lays the menu sidebar's slots out in sidebarWindow, top to bottom: slots of this hotbar like any other, which never move once laid out.</summary>
    /// <remarks>Call once, after sidebarWindow is initialized; the bar's own rebuilds never touch these.</remarks>
    public void AddMenuSidebar(Window sidebarWindow)
    {
        sidebarWindow.ContentPadding = Vector2.Zero;
        sidebarWindow.SetFixedSize(MenuSidebarSize);
        foreach (var entry in HotkeySlotLayout.Entries)
        {
            if (entry.Category == HotkeyCategory.Menu)
            {
                _menuSidebarSlotElements.Add(CreateSlotElement(sidebarWindow, entry.Slot, new Vector2(0, entry.Row * (SlotSize.Y + HotbarChrome.SlotGap))));
            }
        }
    }

    /// <summary>Whether slot is usable as of the last Update (see RefreshSlotStates) -- true until the first one has run.</summary>
    internal bool IsSlotActive(HotkeySlot slot) => SlotStateOf(slot).IsActive;

    /// <summary>The element of slot, if it is laid out.</summary>
    internal HotbarSlotElement? FindSlotElement(HotkeySlot slot)
    {
        foreach (var slotElement in _slotElements)
        {
            if (slotElement.Slot == slot)
            {
                return slotElement;
            }
        }

        foreach (var slotElement in _menuSidebarSlotElements)
        {
            if (slotElement.Slot == slot)
            {
                return slotElement;
            }
        }

        return null;
    }

    /// <summary>A click on slot's element -- raises SlotClicked.</summary>
    internal void ClickSlot(HotkeySlot slot) => SlotClicked?.Invoke(slot);

    /// <summary>A right tap on slot's element, at position -- raises SlotRightClicked.</summary>
    internal void RightClickSlot(HotkeySlot slot, Point position) => SlotRightClicked?.Invoke(slot, position);

    /// <summary>The tags of what slot holds -- the player's effective action or the bound stack's effective item -- empty for an empty slot.</summary>
    internal GameplayTagSet GetSlotTags(HotkeySlot slot)
    {
        var contents = ContentsOf(world.PlayerEntityId, slot);
        return contents.Action?.Tags ?? contents.Item?.Tags ?? GameplayTagSet.Empty;
    }

    /// <summary>Whether slot holds a toggle, and whether it is on -- false for anything else, or nothing.</summary>
    /// <param name="placesOnTile">Whether turning it on in Ground mode puts something on a tile (ToggleArming.PlacesOnTile); always for an item.</param>
    internal bool TryGetSlotToggle(HotkeySlot slot, out bool isOn, out bool placesOnTile)
    {
        placesOnTile = true;
        var contents = ContentsOf(world.PlayerEntityId, slot);
        if (contents.Action is { } action)
        {
            isOn = actionStateView.IsActionToggledOn(world.PlayerEntityId, contents.ActionId);
            placesOnTile = ToggleArming.PlacesOnTile(action);
            return action.Toggle is not null;
        }

        if (contents.Item is { } item)
        {
            isOn = ToggleText.IsLit(item);
            return item.Toggle is not null;
        }

        isOn = false;
        return false;
    }

    /// <summary>The item stack (if any) currently bound to slot -- UiInputController's content-drag path reads this at press time to capture the payload of a drag starting on an already-bound hotbar slot.</summary>
    internal bool TryGetBoundItemStackInstanceId(HotkeySlot slot, out uint stackInstanceId) =>
        hotkeyBindingView.TryGetBoundItem(world.PlayerEntityId, slot, out stackInstanceId);

    /// <summary>The action (if any) currently bound to slot -- same drag-payload-capture role as TryGetBoundItemId, for a drag starting on an already-bound action slot.</summary>
    internal bool TryGetBoundActionId(HotkeySlot slot, out Guid actionId) =>
        hotkeyBindingView.TryGetBoundAction(world.PlayerEntityId, slot, out actionId);

    /// <summary>slot's bound action/item resolved to a title+summary pair, for the Armed Hotkey
    /// Summary window -- false if the slot has no binding. Summary, not Description: a short,
    /// concrete statement of exact effect meant to be read at a glance in this small window (see
    /// ActionDefinition/ItemDefinition's own doc comments on the Summary vs Description split) --
    /// Description is reserved for future, larger text boxes elsewhere. blocker is why the player
    /// can't use it right now, or None.</summary>
    internal bool TryGetSlotSummary(HotkeySlot slot, out string title, out FormattedText summary, out ActivationBlocker blocker)
    {
        var playerEntityId = world.PlayerEntityId;
        var contents = ContentsOf(playerEntityId, slot);
        blocker = BlockerOf(playerEntityId, contents);
        (title, summary) = contents switch
        {
            { Action: { } action } => (action.Name, SummaryWithStateAndCostLines(action, actionStateView.IsActionToggledOn(playerEntityId, contents.ActionId))),
            { Item: { } item } => (item.Name, SummaryWithStateAndCostLines(item, ToggleText.IsLit(item))),
            { Command: { } command } => (command.Name, command.Description),
            _ => (string.Empty, FormattedText.Empty),
        };
        return contents.IsBound;
    }

    /// <summary>definition's summary, with "Active" ahead of it while a toggle is on, and what using it takes after it (CostText).</summary>
    private FormattedText SummaryWithStateAndCostLines(ActivatableDefinition definition, bool isOn)
    {
        var lines = new List<FormattedText>();
        if (definition.Toggle is not null && isOn)
        {
            lines.Add(ToggleText.Active);
        }

        lines.Add(AuthoredText.Parse(definition.Summary));
        foreach (var line in CostText.Lines(definition, _effectTextNames))
        {
            lines.Add(line);
        }

        return FormattedText.Join("\n", lines);
    }

    /// <summary>slot's on-screen bounds -- its element's, or empty when it isn't laid out.</summary>
    internal Rectangle GetSlotBounds(HotkeySlot slot) => FindSlotElement(slot)?.Rectangle ?? Rectangle.Empty;

    /// <summary>Binds slot to the player's stack stackInstanceId -- the drag-and-drop assignment path UiInputController's drop resolution drives.</summary>
    /// <remarks>A not-yet-unlocked Expansion slot is refused here, since it isn't a valid drop target (see the disabled-alpha treatment above); every other binding rule -- clearing the slot, refusing an unbindable item, publishing ItemHotkeyBoundEvent -- is HotkeyBindingCommands.TryBindItem's.</remarks>
    internal void BindItem(HotkeySlot slot, uint stackInstanceId)
    {
        if (IsSlotLocked(slot))
        {
            return;
        }

        hotkeyBindingCommands.TryBindItem(world.PlayerEntityId, slot, stackInstanceId);
    }

    /// <summary>Removes slot's item binding, if any -- dragging a bound item off the hotbar entirely (see UiInputController's content-drag path).</summary>
    internal void UnbindItemSlot(HotkeySlot slot) => hotkeyBindingCommands.UnbindItem(world.PlayerEntityId, slot);

    /// <summary>Writes (or overwrites) slot's action binding -- mirrors BindItem exactly (refuses a locked slot here, the rest is HotkeyBindingCommands.TryBindAction's), for the same click-and-drag path now covering actions too.</summary>
    internal void BindAction(HotkeySlot slot, Guid actionId)
    {
        if (IsSlotLocked(slot))
        {
            return;
        }

        hotkeyBindingCommands.TryBindAction(world.PlayerEntityId, slot, actionId);
    }

    /// <summary>Removes slot's action binding, if any -- mirrors UnbindItemSlot for a bound action dragged off the hotbar entirely.</summary>
    internal void UnbindActionSlot(HotkeySlot slot) => hotkeyBindingCommands.UnbindAction(world.PlayerEntityId, slot);

    /// <summary>Binds slot to menu command menuCommandId -- refusing a locked slot, as BindAction does.</summary>
    internal void BindMenuCommand(HotkeySlot slot, Guid menuCommandId)
    {
        if (IsSlotLocked(slot))
        {
            return;
        }

        hotkeyBindingCommands.TryBindMenuCommand(world.PlayerEntityId, slot, menuCommandId);
    }

    /// <summary>Removes slot's menu command binding, if any.</summary>
    internal void UnbindMenuCommandSlot(HotkeySlot slot) => hotkeyBindingCommands.UnbindMenuCommand(world.PlayerEntityId, slot);

    /// <summary>Removes slot's binding of any kind -- its context menu's Unbind.</summary>
    internal void ClearSlot(HotkeySlot slot) => ChangeBindings(() => hotkeyBindingCommands.ClearSlot(world.PlayerEntityId, slot));

    /// <summary>Runs change, then lets go of the armed slot if it no longer holds what was armed from it: that stays armed, confirmed by a map click, and the slot's next press is for what it holds now.</summary>
    private void ChangeBindings(Action change)
    {
        if (mapViewState.ArmedSlot is not { } armedSlot)
        {
            change();
            return;
        }

        var armedBinding = BindingOf(armedSlot);
        change();
        if (BindingOf(armedSlot) != armedBinding)
        {
            mapViewState.ArmedSlot = null;
        }
    }

    private (Guid? ActionId, uint? StackInstanceId, Guid? MenuCommandId) BindingOf(HotkeySlot slot) => (
        TryGetBoundActionId(slot, out var actionId) ? actionId : null,
        TryGetBoundItemStackInstanceId(slot, out var stackInstanceId) ? stackInstanceId : null,
        hotkeyBindingView.TryGetBoundMenuCommand(world.PlayerEntityId, slot, out var menuCommandId) ? menuCommandId : null);

    /// <summary>
    /// Resolves a completed content-drag drop in one call -- unbinds originSlot first (if the
    /// drag started on an already-bound hotbar slot), then binds destinationSlot (if the release
    /// landed on a valid one) to payloadId. Dropping back onto the same slot it came from is
    /// therefore a harmless unbind-then-immediately-rebind, not a special case. A destination that can't hold it
    /// changes nothing, so originSlot keeps its binding. Either
    /// originSlot or destinationSlot may be absent on their own (never both -- the caller has
    /// nothing to do at all in that case and doesn't call this): a drag that started on an
    /// inventory cell, not a hotbar slot, has no origin to unbind; a drop that missed every
    /// hotbar slot has no destination to bind.
    ///
    /// This is the one place the unbind-then-bind sequencing rule lives, next to the rest of
    /// this class's own binding rules (locked slots, mutual exclusivity -- see BindItem/BindAction),
    /// rather than in HotbarBindingDropHandler. UiInputController owns
    /// gesture recognition (tap-vs-drag threshold, hit-testing the release position) -- only it
    /// has visibility across the whole press-to-release gesture, which can start on a different
    /// source Element entirely (e.g. InventoryItemStackCell); this method only knows the
    /// hotbar-slot half of that, handed to it already resolved.
    /// </summary>
    /// <remarks>An action and a menu command are identified by a Guid and an item stack by a session counter, so the payload arrives as whichever one the drag carried rather than as one shared id type.</remarks>
    internal void ResolveDroppedBinding(HotkeySlot? originSlot, HotkeySlot? destinationSlot, Guid? actionId, uint? stackInstanceId, Guid? menuCommandId)
    {
        if (destinationSlot is { } refusing && WhySlotCannotHold(refusing, world.PlayerEntityId, actionId, stackInstanceId, menuCommandId) is not null)
        {
            return;
        }

        ChangeBindings(() => MoveBinding(originSlot, destinationSlot, actionId, stackInstanceId, menuCommandId));
    }

    private void MoveBinding(HotkeySlot? originSlot, HotkeySlot? destinationSlot, Guid? actionId, uint? stackInstanceId, Guid? menuCommandId)
    {
        if (originSlot is { } slot)
        {
            if (actionId is not null)
            {
                UnbindActionSlot(slot);
            }
            else if (menuCommandId is not null)
            {
                UnbindMenuCommandSlot(slot);
            }
            else
            {
                UnbindItemSlot(slot);
            }
        }

        if (destinationSlot is { } destination)
        {
            if (actionId is { } boundAction)
            {
                BindAction(destination, boundAction);
            }
            else if (menuCommandId is { } boundCommand)
            {
                BindMenuCommand(destination, boundCommand);
            }
            else if (stackInstanceId is { } boundStack)
            {
                BindItem(destination, boundStack);
            }
        }
    }

    /// <summary>Delegates to HotkeySlotLayout.IsLocked -- shared with ActionTargetingController's own activation gate, so rendering and activation can't disagree about which slots are actually usable.</summary>
    private bool IsSlotLocked(HotkeySlot slot) => HotkeySlotLayout.IsLocked(slot, _unlockedExpansionSlots);

    /// <summary>A slot's drawn numbers -- its cost badges, its quantity or charges and its countdown -- each rebuilt and measured only when its number changes, not every frame the bar is drawn.</summary>
    private sealed class SlotTextCaches
    {
        public CostBadges Costs { get; } = new();
        public KeyedCache<(bool IsWand, int Count, int MaximumCharges), string> Quantity { get; } = new();
        public TextSizeCache QuantitySize { get; } = new();
        public TextSizeCache SmallQuantitySize { get; } = new();
        public KeyedCache<int, string> Countdown { get; } = new();
        public TextSizeCache CountdownSize { get; } = new();
    }

    private readonly Dictionary<HotkeySlot, SlotTextCaches> _slotTextCaches = [];

    private SlotTextCaches SlotTextCachesFor(HotkeySlot slot)
    {
        if (!_slotTextCaches.TryGetValue(slot, out var textCaches))
        {
            textCaches = new SlotTextCaches();
            _slotTextCaches[slot] = textCaches;
        }

        return textCaches;
    }

    /// <summary>Draws the icon of what slot holds within contentBounds, its element's area inside the border in local coordinates: the sprite or glyph under its cooldown wedge, and the marker of a toggle that is on. An empty slot draws none.</summary>
    internal void DrawSlotIcon(SpriteEffectBatch spriteBatch, HotkeySlot slot, Rectangle contentBounds)
    {
        var playerEntityId = world.PlayerEntityId;
        var state = SlotStateOf(slot);
        var alpha = AlphaFor(state.IsActive);

        if (state.Contents.Action is { } action)
        {
            var fillPercentage = state.IsActive ? ActionSlotFill.Of(actionStateView, _actions, playerEntityId, action, simulationClock.CurrentFrame) : 0f;
            DrawIcon(spriteBatch, action.SpriteId, action.Glyph, action.GlyphColor, fillPercentage, contentBounds, alpha);

            if (actionStateView.IsActionToggledOn(playerEntityId, state.Contents.ActionId))
            {
                ToggleActiveMarker.Draw(spriteBatch, contentBounds, alpha);
            }
        }
        else if (state.Contents.Item is { } item)
        {
            var fillPercentage = state.IsActive ? ActionSlotFill.Of(actionStateView, playerEntityId, item, state.Contents.Stack, simulationClock.CurrentFrame) : 0f;
            DrawIcon(spriteBatch, item.SpriteId, item.Glyph, item.GlyphColor, fillPercentage, contentBounds, alpha);

            if (ToggleText.IsLit(item))
            {
                ToggleActiveMarker.Draw(spriteBatch, contentBounds, alpha);
            }
        }
        else if (state.Contents.Command is { } command)
        {
            DrawIcon(spriteBatch, command.SpriteId, command.Glyph, command.GlyphColor, fillPercentage: 0f, contentBounds, alpha);
        }
    }

    /// <param name="fillPercentage">How much of the icon the cooldown or lock wedge covers; 0 for a slot that can't be used, which a wedge would show as almost ready.</param>
    private void DrawIcon(SpriteEffectBatch spriteBatch, Guid? spriteId, string glyph, Color glyphColor, float fillPercentage, Rectangle contentBounds, float alpha)
    {
        _radialFill.Sprite = spriteSheetService.Sprites.FirstOrNull(spriteId);
        _radialFill.SpriteTint = Color.White;
        _radialFill.Glyph = glyph;
        _radialFill.GlyphColor = glyphColor;
        _radialFill.BackgroundColor = Color.Transparent;
        _radialFill.FillPercentage = fillPercentage;
        _radialFill.Draw(spriteBatch, _glyphFontMeasurer, contentBounds, alpha);
    }

    /// <summary>Adds the glows over slotElement's icon, in draw order: the glow of a binding selected in Item Details or Action Details, the white vignette every slot has, then the armed slot's, the open menu's, and the invitation to drop.</summary>
    internal void AddSlotHighlights(HotbarSlotElement slotElement, List<ElementHighlight> highlights)
    {
        var slot = slotElement.Slot;
        if (IsBindingSelected(slot))
        {
            highlights.Add(GridCellHighlights.Selected);
        }

        highlights.Add(ElementHighlight.Glow(WindowPalette.Hover, GlowMode.InteriorFade, SlotOpacity(slot)));

        if (mapViewState.ArmedSlot == slot)
        {
            highlights.Add(GridCellHighlights.Selected);
        }

        if (IsContextMenuAbout(slotElement))
        {
            highlights.Add(GridCellHighlights.ContextMenuTarget);
        }

        if (IsSlotAcceptingDrag(slot))
        {
            highlights.Add(AcceptingDrag);
        }
    }

    /// <summary>The glow around a slot that could hold what is being dragged.</summary>
    internal static ElementHighlight AcceptingDrag => ElementHighlight.Glow(WindowPalette.AttentionGlow, GlowMode.ExteriorFade);

    /// <summary>Whether what slot holds is the item, action or menu command selected in the inventory or the Actions window.</summary>
    private bool IsBindingSelected(HotkeySlot slot)
    {
        var contents = SlotStateOf(slot).Contents;
        return contents switch
        {
            { Action: not null } => contents.ActionId == mapViewState.SelectedActionId,
            { Item: not null } => mapViewState.ItemSelection.IsSelected(world.PlayerEntityId, contents.Stack.StackInstanceId),
            { Command: { } command } => command.Id == mapViewState.SelectedMenuCommandId,
            _ => false,
        };
    }

    /// <summary>Draws slot's text over its glows, placed from slotBounds, the whole slot with its border in local coordinates: what using it takes now, an item's count or a wand's charges, the potion cooldown above the slot, and the key.</summary>
    /// <remarks>The potion countdown is drawn in full whatever the slot's state: the cooldown is the player's own, still running once this slot's item is used up, and never blocks a second potion (PotionCooldownEffects).</remarks>
    internal void DrawSlotLabels(SpriteEffectBatch spriteBatch, HotkeySlot slot, Rectangle slotBounds)
    {
        var playerEntityId = world.PlayerEntityId;
        var state = SlotStateOf(slot);
        var alpha = AlphaFor(state.IsActive);
        var contentBounds = BorderThickness.Inset(slotBounds, BorderThickness.Uniform(SlotBorderSize));

        if (state.Contents.Action is { } action)
        {
            DrawCosts(spriteBatch, slot, slotBounds, actionStateView.ActionCostsOf(playerEntityId, action.Id), alignRight: false, alpha);
        }
        else if (state.Contents.Item is { } item)
        {
            DrawCosts(spriteBatch, slot, slotBounds, actionStateView.ItemCostsOf(playerEntityId, state.Contents.Stack.StackInstanceId), alignRight: true, alpha);

            if (QuantityTextOf(slot, item, state.Contents.Stack.Quantity) is { } quantityText)
            {
                DrawQuantity(spriteBatch, SlotTextCachesFor(slot), contentBounds, quantityText, alpha);
            }

            var cooldownFramesRemaining = item.Activator is PotionActivator && actionStateView.TryGetPotionCooldown(playerEntityId, out var cooldown)
                ? PotionCooldownEffects.FramesRemaining(cooldown, simulationClock.CurrentFrame)
                : 0;
            if (cooldownFramesRemaining > 0)
            {
                DrawCountdownAboveSlot(spriteBatch, SlotTextCachesFor(slot), slotBounds, PotionCooldownEffects.RemainingSeconds(cooldownFramesRemaining));
            }
        }

        DrawKeyLabel(spriteBatch, contentBounds, slot, alpha);
    }

    /// <summary>A wand's charges, else how many the stack holds when that is more than one.</summary>
    private string? QuantityTextOf(HotkeySlot slot, ItemDefinition item, int quantity) =>
        item.Activator is WandActivator wandActivator
            ? SlotTextCachesFor(slot).Quantity.Get((true, wandActivator.Charges, wandActivator.MaxCharges), static key => $"{key.Count}/{key.MaximumCharges}")
            : quantity > 1
                ? SlotTextCachesFor(slot).Quantity.Get((false, quantity, 0), static key => key.Count.ToString())
                : null;

    /// <summary>Whether the open context menu was opened for slotElement, or for anything showing what its slot is bound to: an inventory cell of its stack, an Actions window cell of its action or command, another slot bound to it.</summary>
    internal bool IsContextMenuAbout(HotbarSlotElement slotElement)
    {
        if (_contextMenus is not { IsOpen: true })
        {
            return false;
        }

        if (_contextMenus.IsOpenFor(slotElement))
        {
            return true;
        }

        return BindingOf(slotElement.Slot) switch
        {
            { ActionId: { } actionId } => ContextMenuActions.IsAboutAction(_contextMenus, actionId),
            { MenuCommandId: { } menuCommandId } => ContextMenuActions.IsAboutMenuCommand(_contextMenus, menuCommandId),
            { StackInstanceId: { } stackInstanceId } => ContextMenuItemStacks.IsAbout(_contextMenus, world.PlayerEntityId, stackInstanceId),
            _ => false,
        };
    }

    /// <summary>Whether slot is bound to the player's action actionId.</summary>
    internal bool SlotShowsAction(HotkeySlot slot, Guid actionId) =>
        hotkeyBindingView.TryGetBoundAction(world.PlayerEntityId, slot, out var boundActionId) && boundActionId == actionId;

    /// <summary>Whether slot is bound to menu command menuCommandId.</summary>
    internal bool SlotShowsMenuCommand(HotkeySlot slot, Guid menuCommandId) =>
        hotkeyBindingView.TryGetBoundMenuCommand(world.PlayerEntityId, slot, out var boundCommandId) && boundCommandId == menuCommandId;

    /// <summary>Whether slot is bound to entityId's stack stackInstanceId: only ever the player's.</summary>
    internal bool SlotShowsStack(HotkeySlot slot, int entityId, uint stackInstanceId) =>
        entityId == world.PlayerEntityId
        && hotkeyBindingView.TryGetBoundItem(entityId, slot, out var boundStackInstanceId)
        && boundStackInstanceId == stackInstanceId;

    /// <summary>How opaque slot is drawn -- its border, fill, icon, vignette and text alike: half when what it holds can't be used, or it is locked.</summary>
    internal float SlotOpacity(HotkeySlot slot) => AlphaFor(IsSlotActive(slot));

    private static float AlphaFor(bool isActive) => isActive ? 1f : DisabledSlotAlpha;

    /// <summary>
    /// Resolves the stack bound to a hotkey slot (by StackInstanceId, see ItemHotkeyBindingComponent's
    /// own doc comment) to both its effective ItemDefinition (its own Override if it has one, else the
    /// plain catalog lookup) and the underlying stack itself -- callers need the stack directly
    /// (e.g. DrawSlotLabels' quantity) rather than re-resolving it a second time by item
    /// id, which could find the *wrong* stack once more than one stack of the same
    /// ItemDefinitionId can exist side by side.
    /// </summary>
    private bool TryResolveBoundItem(int playerEntityId, uint stackInstanceId, [MaybeNullWhen(false)] out ItemDefinition item, out InventoryItemStackComponent stack)
    {
        if (!inventoryView.TryGetStack(playerEntityId, stackInstanceId, out stack))
        {
            item = null;
            return false;
        }

        return InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out item);
    }

    /// <summary>No symbol here (contrast PlayerStatusEffectsContent's status-bar icon) -- just the number, centered above the slot it belongs to.</summary>
    private void DrawCountdownAboveSlot(SpriteEffectBatch spriteBatch, SlotTextCaches textCaches, Rectangle slotBounds, int remainingSeconds)
    {
        var text = textCaches.Countdown.Get(remainingSeconds, static seconds => seconds.ToString());
        var textSize = textCaches.CountdownSize.SizeOf(_countdownFont, text);
        var textPosition = new Vector2(slotBounds.Center.X - textSize.X / 2f, slotBounds.Y - textSize.Y - CountdownTextGap);

        ContrastTextRenderer.Draw(spriteBatch, _countdownFont, text, textPosition);
    }

    /// <summary>What the corner of slot says it is used with (HotkeySlotLayout.GetKeyLabel); null for a slot without a key.</summary>
    internal string? KeyLabelOf(HotkeySlot slot) => HotkeySlotLayout.GetKeyLabel(slot, inputActions);

    /// <summary>Top-left of every slot with a key -- e.g. "Q", "1", "⬆1". Drawn even on a locked slot (dimmed like everything else there), a preview of what the key will do once unlocked.</summary>
    private void DrawKeyLabel(SpriteEffectBatch spriteBatch, Rectangle bounds, HotkeySlot slot, float alpha)
    {
        if (KeyLabelOf(slot) is { } keyLabel)
        {
            _keyLabel.Draw(spriteBatch, keyLabel, bounds, alpha);
        }
    }

    /// <summary>Along the bottom -- what using the slot takes, from the left for an action and against the right for an item, whose count is on the left; nothing when it is free.</summary>
    private void DrawCosts(SpriteEffectBatch spriteBatch, HotkeySlot slot, Rectangle bounds, ActivationCostTotals costs, bool alignRight, float alpha)
    {
        if (costs.IsFree)
        {
            return;
        }

        var costBadges = SlotTextCachesFor(slot).Costs;
        var left = alignRight ? bounds.Right - costBadges.WidthOf(_overlayFont, costs, OverlayPadding.X) : bounds.X + OverlayPadding.X;
        costBadges.Draw(spriteBatch, _overlayFont, costs, left, bounds.Bottom - OverlayPadding.Y, OverlayPadding.X, alpha);
    }

    /// <summary>An item's count or a wand's charges, bottom left of contentBounds as an inventory cell draws it, in a smaller font only when it is wider than the slot.</summary>
    private void DrawQuantity(SpriteEffectBatch spriteBatch, SlotTextCaches textCaches, Rectangle contentBounds, string text, float alpha)
    {
        var contentPosition = new Vector2(contentBounds.X, contentBounds.Y);
        var contentSize = new Vector2(contentBounds.Width, contentBounds.Height);
        var font = _quantityFont;
        var measuredSize = textCaches.QuantitySize.SizeOf(font, text);
        if (measuredSize.X > contentSize.X)
        {
            font = _overlayFont;
            measuredSize = textCaches.SmallQuantitySize.SizeOf(font, text);
        }

        ItemIconRenderer.DrawQuantityBadge(spriteBatch, font, text, measuredSize, contentPosition, contentSize, alpha);
    }

    /// <summary>Picks up the item, action or menu command bound to slot, at IconSize; dragging it anywhere unbinds that slot (see HotbarBindingDropHandler).</summary>
    /// <remarks>The drag names no inventory as its origin and carries no amount, whichever keys are held: the item itself never moves, wherever it is dropped.</remarks>
    internal bool TryBeginSlotDrag(HotkeySlot slot, out ContentDragStart start)
    {
        var (actionId, stackInstanceId, menuCommandId) = BindingOf(slot);
        if (actionId is null && stackInstanceId is null && menuCommandId is null)
        {
            start = default;
            return false;
        }

        start = new ContentDragStart(new DragPayload(DragPayloadOrigin.HotbarSlot, ActionId: actionId, ItemStackInstanceId: stackInstanceId, MenuCommandId: menuCommandId, OriginSlot: slot), IconSize);
        return true;
    }
}
