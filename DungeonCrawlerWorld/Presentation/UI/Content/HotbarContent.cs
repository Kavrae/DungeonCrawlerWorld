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
/// BorderStyle.FlatContrast border; the armed slot additionally gets GlowRenderer's gold inner+
/// outer fade (see NotificationCenter's own unread-glow for the same primitive, and
/// GridSquareRenderer.DrawStateOverlay's Selected case for the same treatment on a selected
/// inventory cell). A slot that's disabled for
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

    public static readonly Vector2 SlotSize = new(HudChrome.EntrySize.Y * 2.25f, HudChrome.EntrySize.Y * 2.25f);

    /// <summary>Fallback only -- every real entity that can open a hotbar gets one from PlayerKit. Matches Expansion's old fixed slot count, so a missing component still shows a sensible bar rather than an empty/degenerate one.</summary>
    private const short DefaultUnlockedExpansionSlots = 10;

    private Vector2 OverlayPadding = new(4f, 2f);
    private const float CountdownTextGap = 2f;
    private const float DisabledSlotAlpha = 0.5f;
    private static readonly BorderThickness SlotBorderThickness = BorderThickness.Uniform(new Vector2(2, 2));

    /// <summary>Width for the Armed Hotkey Summary popup: 3 slots plus the 2 inter-slot gaps
    /// between them (see HotbarController.UpdateSummary, which centers this over whichever single
    /// slot it's currently showing).</summary>
    internal const int SummarySlotSpan = 3;
    internal static readonly float SummaryWidth = SummarySlotSpan * SlotSize.X + (SummarySlotSpan - 1) * HotbarChrome.SlotGap;

    /// <summary>
    /// Set by HotbarBindingDropHandler while a content drag that could bind here (an inventory item
    /// cell, or an already-bound hotbar slot) is in progress, so every slot glows to invite the drop -- any slot can accept any item, so
    /// there's no single "hovered" target the way a more typical drop zone would highlight.
    /// Cleared the moment the drag ends, drop accepted or not. Reuses GlowRenderer.Draw verbatim,
    /// the same primitive NotificationCenter's folder already uses for its own unread-glow --
    /// this is the pattern the later Equipment menu's own drop targets should follow too.
    /// </summary>
    public bool IsAcceptingDrag { get; private set; }

    /// <summary>Whether the DefaultAttack slot, the one slot that refuses what others hold, could take the drag IsAcceptingDrag is about.</summary>
    private bool _isDefaultAttackAcceptingDrag;

    /// <summary>Starts inviting drag's drop on every slot that could hold it.</summary>
    internal void BeginAcceptingDrag(DragPayload drag)
    {
        IsAcceptingDrag = true;
        _isDefaultAttackAcceptingDrag = CanSlotHold(HotkeySlot.DefaultAttack, drag);
    }

    internal void EndAcceptingDrag() => IsAcceptingDrag = false;

    /// <summary>Whether slot is inviting the drag under way to drop on it.</summary>
    internal bool IsSlotAcceptingDrag(HotkeySlot slot) => IsAcceptingDrag && (slot != HotkeySlot.DefaultAttack || _isDefaultAttackAcceptingDrag);

    /// <summary>Whether slot can hold the kind of thing drag carries, and for an action, that action (HotkeyBindingCommands).</summary>
    internal bool CanSlotHold(HotkeySlot slot, DragPayload drag) => CanSlotHold(slot, drag.ActionId);

    private bool CanSlotHold(HotkeySlot slot, Guid? actionId) => actionId is { } action
        ? hotkeyBindingCommands.CanBindAction(world.PlayerEntityId, slot, action)
        : !HotkeyBindingCommands.HoldsOnlyActions(slot);

    private readonly RadialFillRenderer _radialFill = new(spriteSheetService);

    private Window _hostWindow = null!;
    private FontStashTextMeasurer _glyphFontMeasurer = null!;
    private SpriteFontBase _overlayFont = null!;
    private SpriteFontBase _countdownFont = null!;

    /// <summary>What a slot holds and whether it can be used: at most one of Action, Item (with its Stack) and Command is set.</summary>
    /// <param name="IsActive">Usable: neither locked nor blocked. How that reads is Draw's to decide (AlphaFor).</param>
    private readonly record struct SlotState(bool IsActive, ActionDefinition? Action = null, Guid ActionId = default, ItemDefinition? Item = null, InventoryItemStackComponent Stack = default, MenuCommand? Command = null)
    {
        public bool IsBound => Action is not null || Item is not null || Command is not null;
    }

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
    private short _unlockedExpansionSlots = GetUnlockedExpansionSlots(hotkeyBindingView, world.PlayerEntityId);

    private int _lastLayoutRowsVisible = GetExpansionRowsVisible(GetUnlockedExpansionSlots(hotkeyBindingView, world.PlayerEntityId));
    private int _lastLayoutPagesVisible = GetExpansionPagesVisible(GetUnlockedExpansionSlots(hotkeyBindingView, world.PlayerEntityId));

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

    /// <summary>playerEntityId can still be World's unset sentinel (-1) here -- ShellBootstrapper constructs this class (and reads its Size) before GameLoop's first Update actually spawns the player (see FloorBuilder.CreatePlayer), so a negative id must fall back the same as "no component" rather than indexing the pool with it.</summary>
    private static short GetUnlockedExpansionSlots(HotkeyBindingView hotkeyBindingView, int playerEntityId) =>
        playerEntityId >= 0 && hotkeyBindingView.TryGetUnlockedExpansionSlots(playerEntityId, out var unlockedSlotCount) ? unlockedSlotCount : DefaultUnlockedExpansionSlots;

    public void Initialize(Window hostWindow)
    {
        _hostWindow = hostWindow;
        _glyphFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont((int)(SlotSize.Y * GameFontChrome.HotbarSlotGlyphFontFraction)));
        _overlayFont = fontService.GetFont((int)(SlotSize.Y * GameFontChrome.HotbarOverlayFontFraction));
        _countdownFont = fontService.GetFont((int)(SlotSize.Y * GameFontChrome.HotbarCountdownFontFraction));

        // The bar is exactly Size: its slots start at the window's own corner, not inset by padding.
        hostWindow.ContentPadding = Vector2.Zero;
        hostWindow.SetBounds(hostWindow.RelativePosition, hostWindow.OriginalSize);
        RebuildSlots();
    }

    public void Update(GameTime gameTime)
    {
        _unlockedExpansionSlots = GetUnlockedExpansionSlots(hotkeyBindingView, world.PlayerEntityId);
        RefreshLayoutIfChanged();
        RefreshSlotStates();
    }

    /// <summary>
    /// What each slot holds, and whether it is disabled -- locked (see IsSlotLocked), or an action or item the player
    /// can't use right now (its ActivationBlocker) -- is entirely decided here, once per frame, not inside Draw.
    /// playerEntityId can still be -1 on the very first Update (see GetUnlockedExpansionSlots'
    /// own doc comment on why) -- skip entirely rather than indexing the component pools with it;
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
        var isUnlocked = !IsSlotLocked(slot);
        if (hotkeyBindingView.TryGetBoundAction(playerEntityId, slot, out var actionId) && actionStateView.TryGetEffectiveAction(playerEntityId, actionId, out var action))
        {
            return new SlotState(isUnlocked && actionStateView.GetActionBlocker(playerEntityId, actionId) == ActivationBlocker.None, Action: action, ActionId: actionId);
        }

        if (hotkeyBindingView.TryGetBoundItem(playerEntityId, slot, out var stackInstanceId) && TryResolveBoundItem(playerEntityId, stackInstanceId, out var item, out var stack))
        {
            return new SlotState(isUnlocked && actionStateView.GetItemBlocker(playerEntityId, stackInstanceId) == ActivationBlocker.None, Item: item, Stack: stack);
        }

        return TryGetBoundMenuCommand(playerEntityId, slot, out var command)
            ? new SlotState(isUnlocked && command.CanRun(), Command: command)
            : new SlotState(isUnlocked);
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
    internal bool IsSlotBound(HotkeySlot slot) => SlotStateOf(slot).IsBound;

    /// <summary>Why the player can't use what slot holds right now (None if they can, and always for a menu command) -- false if the slot holds nothing. The blocker TryGetSlotSummary reports, without building its text.</summary>
    internal bool TryGetSlotBlocker(HotkeySlot slot, out ActivationBlocker blocker) => TryGetSlotBlocker(world.PlayerEntityId, slot, out blocker);

    private bool TryGetSlotBlocker(int playerEntityId, HotkeySlot slot, out ActivationBlocker blocker)
    {
        if (hotkeyBindingView.TryGetBoundAction(playerEntityId, slot, out var actionId) && actionStateView.TryGetEffectiveAction(playerEntityId, actionId, out _))
        {
            blocker = actionStateView.GetActionBlocker(playerEntityId, actionId);
            return true;
        }

        if (hotkeyBindingView.TryGetBoundItem(playerEntityId, slot, out var stackInstanceId) && TryResolveBoundItem(playerEntityId, stackInstanceId, out _, out _))
        {
            blocker = actionStateView.GetItemBlocker(playerEntityId, stackInstanceId);
            return true;
        }

        blocker = ActivationBlocker.None;
        return TryGetBoundMenuCommand(playerEntityId, slot, out _);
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

    /// <summary>Nothing of its own -- every slot is a child element that draws itself through DrawSlot.</summary>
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
            Chrome = new ElementChromeOptions { ShowBorder = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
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

    /// <summary>Whether slot holds a toggle, and whether it is on -- false for anything else, or nothing.</summary>
    /// <summary>The tags of what slot holds -- the player's effective action or the bound stack's effective item -- empty for an empty slot.</summary>
    internal GameplayTagSet GetSlotTags(HotkeySlot slot)
    {
        var playerEntityId = world.PlayerEntityId;
        if (hotkeyBindingView.TryGetBoundAction(playerEntityId, slot, out var actionId) && actionStateView.TryGetEffectiveAction(playerEntityId, actionId, out var action))
        {
            return action.Tags;
        }

        return hotkeyBindingView.TryGetBoundItem(playerEntityId, slot, out var stackInstanceId) && TryResolveBoundItem(playerEntityId, stackInstanceId, out var item, out _)
            ? item.Tags
            : GameplayTagSet.Empty;
    }

    /// <param name="placesOnTile">Whether turning it on in Ground mode puts something on a tile (ToggleArming.PlacesOnTile); always for an item.</param>
    internal bool TryGetSlotToggle(HotkeySlot slot, out bool isOn, out bool placesOnTile)
    {
        placesOnTile = true;
        var playerEntityId = world.PlayerEntityId;
        if (hotkeyBindingView.TryGetBoundAction(playerEntityId, slot, out var actionId) && actionStateView.TryGetEffectiveAction(playerEntityId, actionId, out var action))
        {
            isOn = actionStateView.IsActionToggledOn(playerEntityId, actionId);
            placesOnTile = ToggleArming.PlacesOnTile(action);
            return action.Toggle is not null;
        }

        if (hotkeyBindingView.TryGetBoundItem(playerEntityId, slot, out var stackInstanceId) && TryResolveBoundItem(playerEntityId, stackInstanceId, out var item, out _))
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

        if (hotkeyBindingView.TryGetBoundAction(playerEntityId, slot, out var actionId) &&
            actionStateView.TryGetEffectiveAction(playerEntityId, actionId, out var action))
        {
            title = action.Name;
            summary = SummaryWithStateAndCostLines(action, actionStateView.IsActionToggledOn(playerEntityId, actionId));
            blocker = actionStateView.GetActionBlocker(playerEntityId, actionId);
            return true;
        }

        if (hotkeyBindingView.TryGetBoundItem(playerEntityId, slot, out var stackInstanceId) &&
            TryResolveBoundItem(playerEntityId, stackInstanceId, out var item, out _))
        {
            title = item.Name;
            summary = SummaryWithStateAndCostLines(item, ToggleText.IsLit(item));
            blocker = actionStateView.GetItemBlocker(playerEntityId, stackInstanceId);
            return true;
        }

        if (TryGetBoundMenuCommand(playerEntityId, slot, out var command))
        {
            title = command.Name;
            summary = command.Description;
            blocker = ActivationBlocker.None;
            return true;
        }

        title = string.Empty;
        summary = FormattedText.Empty;
        blocker = ActivationBlocker.None;
        return false;
    }

    /// <summary>definition's summary, with "Active" ahead of it while a toggle is on, and what using it takes after it (CostText).</summary>
    private FormattedText SummaryWithStateAndCostLines(ActivatableDefinition definition, bool isOn)
    {
        var lines = new List<FormattedText>();
        if (definition.Toggle is not null && isOn)
        {
            lines.Add(ToggleText.Active);
        }

        lines.Add(FormattedText.Parse(definition.Summary));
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
    internal void ClearSlot(HotkeySlot slot) => hotkeyBindingCommands.ClearSlot(world.PlayerEntityId, slot);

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
        if (destinationSlot is { } refusing && !CanSlotHold(refusing, actionId))
        {
            return;
        }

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

    /// <summary>
    /// The action/item-agnostic shape DrawSlot actually renders -- BuildActionVisual/
    /// BuildItemVisual are the only two places that know how to turn a binding into one of these;
    /// everything downstream (radial fill, badge, countdown) is drawn identically regardless of
    /// which kind produced it. Costs (bottom-left) are what using it takes now, one number per
    /// resource in that resource's colour; QuantityText (bottom-center) is an item's stack count or
    /// a wand's charges.
    /// </summary>
    private readonly record struct SlotVisual(
        Guid? SpriteId,
        string Glyph,
        Color GlyphColor,
        float FillPercentage,
        ActivationCostTotals Costs,
        string? QuantityText,
        int? CountdownSecondsAboveSlot);

    /// <summary>A slot's drawn numbers -- its cost badges, its quantity or charges and its countdown -- each rebuilt and measured only when its number changes, not every frame the bar is drawn.</summary>
    private sealed class SlotTextCaches
    {
        public KeyedCache<float, string> ManaCost { get; } = new();
        public TextSizeCache ManaCostSize { get; } = new();
        public KeyedCache<float, string> HealthCost { get; } = new();
        public TextSizeCache HealthCostSize { get; } = new();
        public KeyedCache<(bool IsWand, int Count, int MaximumCharges), string> Quantity { get; } = new();
        public TextSizeCache QuantitySize { get; } = new();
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

    /// <summary>Draws slot within bounds, in its element's local coordinates -- the binding's icon and numbers, the border, the armed and selected glows, the key label, the highlight while its context menu is open, and the invitation to drop while a bindable drag is held.</summary>
    internal void DrawSlot(SpriteEffectBatch spriteBatch, HotbarSlotElement slotElement, Rectangle bounds)
    {
        DrawSlot(spriteBatch, world.PlayerEntityId, slotElement.Slot, bounds);

        if (IsContextMenuAbout(slotElement))
        {
            GridSquareRenderer.DrawStateOverlay(spriteBatch, bounds, GridSquareState.ContextMenuTarget);
        }

        if (IsSlotAcceptingDrag(slotElement.Slot))
        {
            GlowRenderer.Draw(spriteBatch, bounds, WindowPalette.AttentionGlow);
        }
    }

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

        var playerEntityId = world.PlayerEntityId;
        var slot = slotElement.Slot;
        if (hotkeyBindingView.TryGetBoundAction(playerEntityId, slot, out var actionId))
        {
            return ContextMenuActions.IsAboutAction(_contextMenus, actionId);
        }

        if (hotkeyBindingView.TryGetBoundMenuCommand(playerEntityId, slot, out var menuCommandId))
        {
            return ContextMenuActions.IsAboutMenuCommand(_contextMenus, menuCommandId);
        }

        return hotkeyBindingView.TryGetBoundItem(playerEntityId, slot, out var stackInstanceId)
            && ContextMenuItemStacks.IsAbout(_contextMenus, playerEntityId, stackInstanceId);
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

    /// <summary>The glow of a slot bound to what Item Details or Action Details shows selected.</summary>
    private static void DrawSelectionGlow(SpriteEffectBatch spriteBatch, Rectangle bounds)
    {
        GlowRenderer.Draw(spriteBatch, bounds, WindowPalette.AttentionGlow, GlowMode.ExteriorFade);
        GlowRenderer.Draw(spriteBatch, bounds, WindowPalette.AttentionGlow, GlowMode.InteriorFade);
    }

    private void DrawSlot(SpriteEffectBatch spriteBatch, int playerEntityId, HotkeySlot slot, Rectangle bounds)
    {
        var contentBounds = BorderThickness.Inset(bounds, SlotBorderThickness);
        var state = SlotStateOf(slot);
        var isActive = state.IsActive;
        var alpha = AlphaFor(isActive);

        if (state.Action is { } action)
        {
            DrawSlotVisual(spriteBatch, slot, bounds, contentBounds, BuildActionVisual(playerEntityId, action, isActive), alpha);

            if (actionStateView.IsActionToggledOn(playerEntityId, state.ActionId))
            {
                ToggleActiveMarker.Draw(spriteBatch, contentBounds, alpha);
            }

            if (state.ActionId == mapViewState.SelectedActionId)
            {
                DrawSelectionGlow(spriteBatch, bounds);
            }
        }
        else if (state.Item is { } item)
        {
            DrawSlotVisual(spriteBatch, slot, bounds, contentBounds, BuildItemVisual(playerEntityId, slot, item, state.Stack, isActive), alpha);

            if (ToggleText.IsLit(item))
            {
                ToggleActiveMarker.Draw(spriteBatch, contentBounds, alpha);
            }

            if (state.Stack.StackInstanceId == mapViewState.SelectedItemStackInstanceId)
            {
                DrawSelectionGlow(spriteBatch, bounds);
            }
        }
        else if (state.Command is { } command)
        {
            DrawSlotVisual(spriteBatch, slot, bounds, contentBounds, new SlotVisual(command.SpriteId, command.Glyph, command.GlyphColor, FillPercentage: 0f, Costs: default, QuantityText: null, CountdownSecondsAboveSlot: null), alpha);

            if (command.Id == mapViewState.SelectedMenuCommandId)
            {
                DrawSelectionGlow(spriteBatch, bounds);
            }
        }
        else
        {
            // Genuinely unbound (or a not-yet-unlocked Expansion slot) -- DrawSlotVisual/
            // RadialFillRenderer never runs for this branch, so this is the only place that needs
            // to fill the slot's own background (DrawSlotVisual's own RadialFillRenderer.Draw call
            // already fills contentBounds with this same color for the two branches above).
            spriteBatch.FillRectangle(contentBounds, WindowPalette.ControlBackground * alpha);
        }

        // Every slot -- bound or not -- gets this same inward-fading white vignette layered on top
        // of its own background/icon, framing the slot. Drawn after DrawSlotVisual (not before) so
        // a bound slot's opaque icon background doesn't immediately paint over it.
        GlowRenderer.Draw(spriteBatch, contentBounds, WindowPalette.Hover, GlowMode.InteriorFade, alpha);

        var (top, bottom, left, right) = BorderThickness.GetEdgeRectangles(bounds, SlotBorderThickness);
        BorderRenderer.Draw(spriteBatch, BorderStyle.FlatContrast, Color.White, top, bottom, left, right, alpha);

        if (mapViewState.ArmedSlot == slot)
        {
            GlowRenderer.Draw(spriteBatch, bounds, WindowPalette.AttentionGlow, GlowMode.ExteriorFade);
            GlowRenderer.Draw(spriteBatch, bounds, WindowPalette.AttentionGlow, GlowMode.InteriorFade);
        }

        DrawKeyLabel(spriteBatch, bounds, slot, alpha);
    }

    /// <summary>The one place isActive turns into an opacity -- every draw call in DrawSlot (border, icon, every text overlay) goes through this same mapping, rather than each piece deciding its own alpha.</summary>
    private static float AlphaFor(bool isActive) => isActive ? 1f : DisabledSlotAlpha;

    /// <summary>isActive (see RefreshSlotStates -- an Update-time decision) drives both the icon's opacity and whether the cooldown/lock wedge shows at all: an inactive (blocked) action suppresses the radial fill entirely (0f) rather than showing a mask that would read as "almost ready" when it's actually unusable.</summary>
    private SlotVisual BuildActionVisual(int playerEntityId, ActionDefinition action, bool isActive)
    {
        return new SlotVisual(
            SpriteId: action.SpriteId,
            Glyph: action.Glyph,
            GlyphColor: action.GlyphColor,
            FillPercentage: isActive ? ActionSlotFill.Of(actionStateView, _actions, playerEntityId, action, simulationClock.CurrentFrame) : 0f,
            Costs: actionStateView.ActionCostsOf(playerEntityId, action.Id),
            QuantityText: null,
            CountdownSecondsAboveSlot: null);
    }

    /// <summary>
    /// Resolves the stack bound to a hotkey slot (by StackInstanceId, see ItemHotkeyBindingComponent's
    /// own doc comment) to both its effective ItemDefinition (its own Override if it has one, else the
    /// plain catalog lookup) and the underlying stack itself -- callers need the stack directly
    /// (e.g. BuildItemVisual's quantity/charges) rather than re-resolving it a second time by item
    /// id, which could find the *wrong* stack once more than one stack of the same
    /// ItemDefinitionId can exist side by side.
    /// </summary>
    private bool TryResolveBoundItem(int playerEntityId, uint stackInstanceId, out ItemDefinition item, out InventoryItemStackComponent stack)
    {
        if (!inventoryView.TryGetStack(playerEntityId, stackInstanceId, out stack))
        {
            item = null!;
            return false;
        }

        return InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out item);
    }

    /// <summary>
    /// isActive (see RefreshSlotStates -- an Update-time decision) drives both the icon's
    /// opacity and whether the cooldown/lock wedge shows at all, the same as BuildActionVisual.
    /// The potion-cooldown countdown is independent of isActive/stock -- the cooldown is the
    /// consumer's own status, still meaningful even once this slot's item is out of stock (e.g.
    /// right after using the last one while abusing the cooldown) -- see DrawSlotVisual, which
    /// always draws it at full alpha regardless of the slot's own disabled state
    /// (PotionCooldownEffects' own doc comment: the cooldown never blocks a second potion in the
    /// first place). Takes the already-resolved stack directly (see TryResolveBoundItem) rather
    /// than re-looking it up by item id, so a slot bound to one specific stack (e.g. a
    /// wand) always shows *that* stack's own Quantity/charges, not whichever stack of the same
    /// item id a fresh lookup happened to find first.
    /// </summary>
    private SlotVisual BuildItemVisual(int playerEntityId, HotkeySlot slot, ItemDefinition item, InventoryItemStackComponent stack, bool isActive)
    {
        var quantity = stack.Quantity;

        var cooldownFramesRemaining = item.Activator is PotionActivator && actionStateView.TryGetPotionCooldown(playerEntityId, out var cooldown)
            ? PotionCooldownEffects.FramesRemaining(cooldown, simulationClock.CurrentFrame)
            : 0;
        var countdownSeconds = cooldownFramesRemaining > 0
            ? PotionCooldownEffects.RemainingSeconds(cooldownFramesRemaining)
            : (int?)null;

        return new SlotVisual(
            SpriteId: item.SpriteId,
            Glyph: item.Glyph,
            GlyphColor: GameWindowPalette.SlotGlyphColor,
            FillPercentage: isActive ? ComputeItemFillPercentage(playerEntityId, item, in stack) : 0f,
            Costs: actionStateView.ItemCostsOf(playerEntityId, stack.StackInstanceId),
            QuantityText: item.Activator is WandActivator wandActivator
                ? SlotTextCachesFor(slot).Quantity.Get((true, wandActivator.Charges, wandActivator.MaxCharges), static key => $"{key.Count}/{key.MaximumCharges}")
                : quantity > 1
                    ? SlotTextCachesFor(slot).Quantity.Get((false, quantity, 0), static key => $"x{key.Count}")
                    : null,
            CountdownSecondsAboveSlot: countdownSeconds);
    }

    /// <summary>The one place a SlotVisual actually gets drawn -- radial fill/icon, then its costs (bottom-left), its quantity (bottom-center) and countdown, if any. Shared by both BuildActionVisual and BuildItemVisual outputs, regardless of which kind produced them.</summary>
    private void DrawSlotVisual(SpriteEffectBatch spriteBatch, HotkeySlot slot, Rectangle bounds, Rectangle contentBounds, SlotVisual visual, float alpha)
    {
        _radialFill.Sprite = spriteSheetService.Sprites.FirstOrNull(visual.SpriteId);
        _radialFill.SpriteTint = Color.White;
        _radialFill.Glyph = visual.Glyph;
        _radialFill.GlyphColor = visual.GlyphColor;
        _radialFill.BackgroundColor = WindowPalette.ControlBackground;
        _radialFill.FillPercentage = visual.FillPercentage;
        _radialFill.Draw(spriteBatch, _glyphFontMeasurer, contentBounds, alpha);

        if (!visual.Costs.IsFree)
        {
            DrawCosts(spriteBatch, SlotTextCachesFor(slot), bounds, visual.Costs, alpha);
        }

        if (visual.QuantityText is not null)
        {
            DrawBottomCenterText(spriteBatch, SlotTextCachesFor(slot).QuantitySize, bounds, visual.QuantityText, alpha);
        }

        if (visual.CountdownSecondsAboveSlot is { } seconds)
        {
            DrawCountdownAboveSlot(spriteBatch, SlotTextCachesFor(slot), bounds, seconds);
        }
    }

    /// <summary>No symbol here (contrast PlayerStatusEffectsContent's status-bar icon) -- just the number, centered above the slot it belongs to.</summary>
    private void DrawCountdownAboveSlot(SpriteEffectBatch spriteBatch, SlotTextCaches textCaches, Rectangle slotBounds, int remainingSeconds)
    {
        var text = textCaches.Countdown.Get(remainingSeconds, static seconds => seconds.ToString());
        var textSize = textCaches.CountdownSize.SizeOf(_countdownFont, text);
        var textPosition = new Vector2(slotBounds.Center.X - textSize.X / 2f, slotBounds.Y - textSize.Y - CountdownTextGap);

        ContrastTextRenderer.Draw(spriteBatch, _countdownFont, text, textPosition);
    }

    /// <summary>Top-left of every slot -- the bind key from HotkeySlotLayout (e.g. "Q", "1", "⬆1" for a Shift-page Expansion slot). Drawn even on a locked slot (dimmed like everything else there), a preview of what the key will do once unlocked.</summary>
    private void DrawKeyLabel(SpriteEffectBatch spriteBatch, Rectangle bounds, HotkeySlot slot, float alpha) =>
        HotkeyKeyLabel.Draw(spriteBatch, _overlayFont, HotkeySlotLayout.GetKeyLabel(slot), bounds, alpha);

    /// <summary>Bottom-left -- what using the slot takes, only ever called when it takes anything: each resource's amount in its own colour (CostBadgePalette), mana then health, to one decimal place since a modifier can leave a fraction.</summary>
    private void DrawCosts(SpriteEffectBatch spriteBatch, SlotTextCaches textCaches, Rectangle bounds, ActivationCostTotals costs, float alpha)
    {
        var x = bounds.X + OverlayPadding.X;
        x = DrawCost(spriteBatch, textCaches.ManaCost, textCaches.ManaCostSize, bounds, x, costs.Mana, CostBadgePalette.Mana, alpha);
        DrawCost(spriteBatch, textCaches.HealthCost, textCaches.HealthCostSize, bounds, x, costs.Health, CostBadgePalette.Health, alpha);
    }

    /// <summary>One resource's amount at x along the bottom edge, or nothing when it is 0. Returns where the next one starts.</summary>
    private float DrawCost(SpriteEffectBatch spriteBatch, KeyedCache<float, string> costText, TextSizeCache costTextSize, Rectangle bounds, float x, float amount, Color color, float alpha)
    {
        if (amount <= 0)
        {
            return x;
        }

        var text = costText.Get(amount, static cost => cost.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture));
        var textSize = costTextSize.SizeOf(_overlayFont, text);
        ContrastTextRenderer.Draw(spriteBatch, _overlayFont, text, new Vector2(x, bounds.Bottom - textSize.Y - OverlayPadding.Y), alpha, color);
        return x + textSize.X + OverlayPadding.X;
    }

    /// <summary>Bottom-center -- an item stack's quantity as "x{n}", only ever called when quantity > 1. Replaces the old ItemIconRenderer.DrawQuantityBadge call this element used to make (that method has since moved to the bottom-left corner instead, for consistency with Shop/TradeItemStackCell's own quantity placement -- InventoryItemStackCell is its one remaining consumer, unaffected by this element's own bottom-center choice).</summary>
    private void DrawBottomCenterText(SpriteEffectBatch spriteBatch, TextSizeCache textSize, Rectangle bounds, string text, float alpha)
    {
        var measuredSize = textSize.SizeOf(_overlayFont, text);
        var position = new Vector2(bounds.Center.X - measuredSize.X / 2f, bounds.Bottom - measuredSize.Y - OverlayPadding.Y);
        ContrastTextRenderer.Draw(spriteBatch, _overlayFont, text, position, alpha);
    }

    /// <summary>The slot's fill for an item, by the actions' rule (ActionSlotFill): the bound unit's own cooldown while it is cooling, else the shared ActionLock unless the item is FreeCast.</summary>
    /// <remarks>
    /// Deliberately not PotionCooldownComponent: that cooldown never blocks a second potion (see PotionCooldownEffects'
    /// own doc comment), so masking the slot as if it were on cooldown would be actively misleading -- it gets its own
    /// separate, informational display instead (see BuildItemVisual's countdown text).
    /// </remarks>
    private float ComputeItemFillPercentage(int playerEntityId, ItemDefinition item, in InventoryItemStackComponent stack)
    {
        if (item.Activator is { Timing.UsesMovementCooldown: true })
        {
            return actionStateView.DodgeCooldownFraction(playerEntityId, simulationClock.CurrentFrame);
        }

        var cooldownFramesRemaining = stack.CooldownFramesRemaining(simulationClock.CurrentFrame);
        if (cooldownFramesRemaining > 0 && item.Activator?.Timing.CooldownFrames is { } cooldownFrames && cooldownFrames > 0)
        {
            return System.Math.Min(1f, (float)cooldownFramesRemaining / cooldownFrames);
        }

        if (item.Activator?.Timing.Category != ActionTimingCategory.FreeCast &&
            actionStateView.TryGetActionLock(playerEntityId, out var actionLock) && actionLock.CurrentLockTotalFrames > 0)
        {
            return (float)ActionLockGate.FramesRemaining(actionLock, simulationClock.CurrentFrame) / actionLock.CurrentLockTotalFrames;
        }

        return 0f;
    }

    /// <summary>Picks up the item, action or menu command bound to slot, at SlotSize; dragging it anywhere unbinds that slot (see HotbarBindingDropHandler).</summary>
    /// <remarks>A bound item is one of the player's own stacks, so its drag names the player as its origin: dropped on another inventory -- a container on the map, a corpse's window -- it moves there as if dragged from the inventory.</remarks>
    internal bool TryBeginSlotDrag(HotkeySlot slot, out ContentDragStart start)
    {
        if (TryGetBoundItemStackInstanceId(slot, out var boundStackInstanceId))
        {
            start = new ContentDragStart(new DragPayload(DragPayloadOrigin.HotbarSlot, ItemStackInstanceId: boundStackInstanceId, OriginEntityId: world.PlayerEntityId, OriginSlot: slot), SlotSize);
            return true;
        }

        if (TryGetBoundActionId(slot, out var boundActionId))
        {
            start = new ContentDragStart(new DragPayload(DragPayloadOrigin.HotbarSlot, ActionId: boundActionId, OriginSlot: slot), SlotSize);
            return true;
        }

        if (hotkeyBindingView.TryGetBoundMenuCommand(world.PlayerEntityId, slot, out var boundMenuCommandId))
        {
            start = new ContentDragStart(new DragPayload(DragPayloadOrigin.HotbarSlot, MenuCommandId: boundMenuCommandId, OriginSlot: slot), SlotSize);
            return true;
        }

        start = default;
        return false;
    }
}
