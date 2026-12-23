using Engine.Math;
using Engine.Tiles;
using Game.Floors;
using Game.Modules.Actions;
using Game.Modules.Core.Components;
using Game.Modules.ItemPiles;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;

namespace Presentation.UI;

/// <summary>
/// Which map node/layer the player is currently looking at -- pure UI/inspection state with
/// no simulation meaning, shared between MapWindow (the sole writer, via click-to-select and
/// Page Up/Down) and SelectionWindowContent (which reads both to scope the inspector to
/// what's actually on screen). Previously lived on World; moved here because nothing in
/// Engine or Game ever read or wrote it. Follows the same *State plain-field convention as
/// ElementGeometryState/ElementHeaderState/ElementBorderState/ElementContentState -- see
/// ElementGeometryState for why.
/// </summary>
public sealed class MapViewState
{
    /// <summary>2D coordinates of the currently selected map node, if any -- paired with CurrentMapLayer for the Z.</summary>
    public Point? SelectedMapNodePosition;

    /// <summary>
    /// The single MapLayer currently displayed/inspected -- shared state between MapWindow
    /// (the only writer, via Page Up/Down) and SelectionWindowContent (which scopes the
    /// inspector to this layer, matching what's actually visible on screen), the same way
    /// SelectedMapNodePosition already coordinates those two windows.
    /// </summary>
    public int CurrentMapLayer = (int)MapLayer.Ground;

    /// <summary>The action currently armed (a hotkey pressed once, awaiting a target), if any -- paired with ArmedSlot so the Hotbar UI (a later phase) can highlight which slot it came from. Cleared on disarm (pressing the same slot again) or, once built, on cancel/activation. Mutually exclusive with ArmedItemStackInstanceId -- only one of {action, item} is ever armed at once.</summary>
    public Guid? ArmedActionId;

    /// <summary>The consumable item stack currently armed, if any -- see ArmedActionId, which this mirrors exactly for the item-hotkey path (Game.Modules.Inventory.Components.ItemHotkeyBindingComponent) instead of the action one. By StackInstanceId, not ItemDefinitionId -- see that component's own doc comment for why.</summary>
    public uint? ArmedItemStackInstanceId;

    /// <summary>The drop currently armed, if any: what it puts down, awaiting the tile (ItemDrops.Targeting). Mutually exclusive with ArmedActionId and ArmedItemStackInstanceId.</summary>
    public ItemDrop? ArmedDrop;

    /// <summary>Whether an action, an item or a drop is armed.</summary>
    public bool IsAnythingArmed => ArmedActionId is not null || ArmedItemStackInstanceId is not null || ArmedDrop is not null;

    /// <summary>See ArmedActionId/ArmedItemStackInstanceId/ArmedDrop -- shared regardless of which is armed.</summary>
    public HotkeySlot? ArmedSlot;

    /// <summary>The player's targeting mode for every activation that offers one: Ground (default) aims at the tile, Target marks the entity on the confirmed tile. Switched with T (TargetingModeSwitch), kept for the session and not saved yet.</summary>
    public TargetingMode TargetingMode = TargetingMode.Ground;

    /// <summary>How far, as a rounded circle (GridDistance.IsWithinRoundedRadius), Target mode looks for a target when none is under the cursor: around the cursor, or around the player with the cursor off the map.</summary>
    /// <remarks>Session only; the player will set it later.</remarks>
    public int TargetSearchDistanceTiles = 2;

    /// <summary>The hotbar slot currently under the cursor, once HotbarController's hover tracking
    /// has held on the same bound slot for at least PopupChrome.HoverTooltipDelayFrames -- null the
    /// instant the cursor moves off that slot (no delay on hiding, only on showing). Takes priority
    /// over ArmedSlot, since a live hover is the most immediate signal of intent.</summary>
    public HotkeySlot? HoverSlot;

    /// <summary>Every tile the currently-armed action could hit from the caster's current position -- Adjacent's fixed footprint, or every tile within the action's Range it can be aimed at, plus whatever a Projectile passes on its way there. Computed at arm time and recomputed whenever what it depends on changes while still armed (see ActionTargetingController.RefreshTargetableTiles). Null when nothing is armed.</summary>
    public TileSet? TargetableTiles;

    /// <summary>The map tile the mouse is currently over, on the player's own Z layer -- null when nothing is armed or the mouse isn't over the map. Updated every frame while an action is armed (see MapWindow.UpdateHoveredTile).</summary>
    public Vector3Int? HoveredTile;

    /// <summary>What InspectionWindow is currently showing, if anything -- see InspectionWindow's own doc comment.</summary>
    public InspectionMode InspectionMode;

    /// <summary>The mode an entity is inspected in: Admin while Admin Mode is on, Detail otherwise.</summary>
    public static InspectionMode EntityInspectionMode => Input.AdminMode.IsOn ? InspectionMode.Admin : InspectionMode.Detail;

    /// <summary>Detail mode's followed target -- -1 when none (Basic mode uses SelectedMapNodePosition instead, since it targets a tile, not a single followed entity).</summary>
    public int InspectedEntityId = -1;

    /// <summary>Whether the inspector's Edit mode is on: Admin inspection's component values shown as editable fields, with the simulation held (MapWindow.IsPaused) so nothing changes under them.</summary>
    /// <remarks>Turned on and off by the inspector's Edit title button; it ends with the Admin inspection it belongs to (InspectionWindowContent).</remarks>
    public bool IsEditingComponents;

    /// <summary>The player's own pause, toggled by Space while the map holds focus (MapWindow.OnHotkeysAction).</summary>
    public bool IsPausedByPlayer;

    /// <summary>Whether the simulation is held: the player's own pause or the inspector's Edit mode. Gameplay a hotbar slot holds (an action, an item) waits for it to end; a menu command doesn't.</summary>
    public bool IsGamePaused => IsPausedByPlayer || IsEditingComponents;

    /// <summary>The inventory item stack currently shown in the Item Details window, if any -- drives the selection glow on both InventoryGridContent's matching cell and HotbarContent's matching bound slot (see GlowRenderer.Draw, the same primitive ArmedSlot's own glow already uses). By StackInstanceId, not ItemDefinitionId -- same reasoning as ArmedItemStackInstanceId above. Set/cleared by ItemDetailsWindowController.Open/Close.</summary>
    public uint? SelectedItemStackInstanceId;

    /// <summary>The action a click in the Actions window selected -- its Actions cell and every hotbar slot bound to it glow, as an item's do, until another is selected or the Actions window closes (ActionGridContent, ActionsWindowController).</summary>
    public Guid? SelectedActionId;

    /// <summary>The menu command a click in the Actions window selected, as SelectedActionId is for an action.</summary>
    public Guid? SelectedMenuCommandId;

    /// <summary>Non-null while Item Details Comparison is armed (see ItemComparisonController.Arm/Disarm/ClearComparison) -- the anchor item's own Activator concrete type, the eligibility gate every other item must match to be added. InventoryGridContent reads this every frame to grey out ineligible cells and highlight eligible ones (see InventoryItemStackCell.CompareState).</summary>
    public Type? CompareRequiredActivatorType;

    /// <summary>Non-null while action compare mode lasts (ActionComparisonController): the anchor action's activator type, which every other action must share to be compared -- the Actions window greys the rest. Its own field, so an action comparison never greys inventory items.</summary>
    public Type? CompareRequiredActionActivatorType;

    /// <summary>The currently-open shop's own entity id, if any -- set/cleared by ShopWindowController.OpenShop/its own Closed handler, the same shared cross-window flag CompareRequiredActivatorType above already is. Not yet read by anything (a future pass switches both the shop's own grid and the player's own inventory grid to the wider, price-showing ShopItemStackCell layout while this is set).</summary>
    public int? OpenShopEntityId;

    /// <summary>The container or corpse on the map a held item is over, and whether it would take the drop -- drawn green when it would, red when it wouldn't (MapGameOverlay). Null when no drag is over one.</summary>
    public (int EntityId, bool Accepts)? ContainerDropHighlight;

    /// <summary>
    /// Every entity id FloorBuilder reserves up front for a session (currently just the two
    /// trade-offer placeholders -- see FloorBuilder.ReserveTradeOfferEntities) -- set once by
    /// ShellBootstrapper right after this MapViewState is constructed and never changed again for
    /// the rest of the session (unlike OpenShopEntityId, these aren't "currently open" state, just
    /// fixed ids). A single reference to the one record WorldSessionContext already carries,
    /// rather than each reserved id copied onto its own MapViewState field, so a future reserved
    /// id shows up here for free instead of needing a matching new field plus a new
    /// ShellBootstrapper wiring line every time one's added. Read by UiInputController.
    /// ResolveContentDrag to recognize a drag touching either trade column so it can apply
    /// the trade window's own eligibility rules instead of the ordinary shop-pool check, which
    /// would otherwise misfire on a trade-offer entity (it's never itself shop-registered). Null in
    /// test setups that don't wire a trade window at all, in which case no drag ever reads as
    /// touching one.
    /// </summary>
    public ReservedEntityIds? ReservedEntityIds;

    /// <summary>What the player can see: every map reader that names an entity or what a tile holds asks it, and Target mode marks only what it sees (PLAN-field-of-view-and-darkness.md, Decision 10).</summary>
    /// <remarks>The game sets the player's (PlayerMapSight, which sees everything while Admin Mode is on); left as it is, everything is seen.</remarks>
    public IMapSight Sight { get; init; } = FullMapSight.Instance;

    /// <summary>Where each entity is drawn while it steps, which everything drawn on or picked by an entity follows (MapEntityMotion).</summary>
    /// <remarks>MapWindow updates it once a frame; left as it is, nothing slides.</remarks>
    public MapEntityMotion EntityMotion { get; init; } = MapEntityMotion.None;

    /// <summary>Finds the entity drawn under the pointer, for everything that reads the pointer on the map.</summary>
    /// <remarks>MapWindow sets its renderer's, which knows what it draws; until then only tiles are picked.</remarks>
    public IMapEntityPicker EntityPicker { get; set; } = NoMapEntityPicker.Instance;
}

/// <summary>
/// InspectionWindow's current tier -- Basic (click a tile, see SelectedMapNodePosition), Detail
/// (context-menu Inspect while AdminMode.IsOn is off, follows InspectedEntityId), or
/// Admin (the same context-menu Inspect while AdminMode.IsOn is on -- see
/// MapWindow.InspectEntity). Detail and Admin are (temporarily) rendered identically by
/// InspectionWindowContent -- Admin's full raw-component dump is appended beneath both today,
/// same as before this split existed -- but they're now distinct enum values so a future pass can
/// gate the dump behind Admin alone instead.
/// </summary>
public enum InspectionMode : byte
{
    None,
    Basic,
    Detail,
    Admin,
}