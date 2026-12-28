using Engine.ECS.Components;
using Engine.ECS.Properties;
using Engine.ECS.Systems;

namespace Game.Modules.Inventory.Components;

/// <summary>
/// One stack of identical items in an entity's inventory -- entities own zero or more of these
/// via a MultiComponentPool (see InventoryModule). Quantity is the "identical items grouped with a
/// count" requirement. Whether its units can be used now is the user's blocker (ActivationQueries.GetBlocker,
/// the Disabled status among them), never a flag on the stack.
///
/// StackInstanceId is a stable per-stack identity assigned once, at construction, from a session
/// counter -- an addressing key only (like an entity id), not simulation state, so it carries no
/// determinism requirement. 0 means no stack. It's what a hotkey binding or an in-flight activation
/// references, so it survives this stack's own Quantity/Override changing underneath it later
/// (see InventoryQueries.TryFindByStackInstanceId).
///
/// Override, when set, IS this stack's effective ItemDefinition -- built via an ordinary `with`
/// off the catalog original (see InventoryQueries.TryResolveEffectiveItem) -- instead of always
/// resolving through ItemCatalog by ItemDefinitionId. Units with structurally equal Overrides are
/// interchangeable and share a stack; a unit whose own state changes (a wand's charge spent, a
/// toggle lit) moves to the stack its new Override belongs in (see InventoryActions.MoveOneUnit).
///
/// AcquiredSequence is stamped once, at construction, the same "assigned inline, not a ctor
/// param" shape as StackInstanceId above -- every call site that builds a genuinely new stack
/// (InventoryActions.AddItem/AddItemWithOverride) gets a fresh timestamp for
/// free, with no explicit code at any of them. Merging into an existing stack
/// only ever mutates that stack's Quantity in place, so its original timestamp is
/// never touched -- and InventoryActions.MoveUnits moves a whole stack by copying this whole
/// struct verbatim, so a transferred stack normally keeps the timestamp it already had. It has a
/// setter (unlike the otherwise-identical-shaped StackInstanceId, which never changes) for two
/// exceptions. A stack made of units its entity already held -- split off, or changed one at a time
/// (SplitStack, MoveOneUnit, MoveOneUnitIntoCooldown) -- takes the one they came from's, since using
/// an item acquires nothing. And MoveUnits re-stamps it to "now" when the destination is the player --
/// looting an item into the player's own inventory reads as a fresh acquisition for sort purposes,
/// regardless of how long it sat in a corpse or another entity's inventory first. Powers the
/// "recently acquired" sort (see InventorySortOrder.RecentlyAcquiredDescending).
/// </summary>
/// <remarks>
/// CooldownReadyAtFrame is the units' own cooldown (ActionTiming.CooldownFrames): an item's rate limit belongs to
/// the unit, not its user, so a unit just used moves to a stack cooling until then, and units cool together only
/// when they end on the same frame. It is a scheduled timer: ItemCooldownSystem returns the stack's units to an
/// interchangeable ready stack when it ends. FrameDeadline.Never when the units aren't cooling down.
///
/// IsJunk is the player's mark on a stack of their own (InventoryActions.SetJunk): the stack then has the tag Item.Junk
/// (InventoryTagQueries), which its item's definition never does. It ends when the stack leaves them, a trade column aside.
/// </remarks>
[DescribedComponent]
public partial struct InventoryItemStackComponent(Guid itemDefinitionId, ushort quantity, ItemDefinition? overrideDefinition = null, uint cooldownReadyAtFrame = FrameDeadline.Never) : IKeyedScheduledTimer
{
    /// <summary>Which item this is, as an interned 2-byte handle (see ItemIds).</summary>
    [PropertyMeaning(GamePropertyMeanings.ItemId)]
    [ReadOnlyProperty]
    public ushort ItemId { get; init; } = ItemIds.IdFor(itemDefinitionId);

    /// <summary>The item definition id ItemId stands for -- what every caller still reads and compares.</summary>
    public readonly Guid ItemDefinitionId => ItemIds.DefinitionIdOf(ItemId);

    /// <summary>Hands out the next stack instance id. A session counter rather than a Guid: this is an addressing key with no determinism requirement (see this component's own doc comment), and 16 bytes per stack bought nothing over 4.</summary>
    /// <remarks>Public for a snapshot restore, which issues a restored stack a fresh id (decision 17).</remarks>
    public static uint NextStackInstanceId() => (uint)System.Threading.Interlocked.Increment(ref _lastStackInstanceId);

    /// <summary>Hands out the next acquisition sequence number. Its own counter, because MoveUnits re-stamps a looted stack without changing its identity.</summary>
    public static uint NextAcquiredSequence() => (uint)System.Threading.Interlocked.Increment(ref _lastAcquiredSequence);

    private static int _lastAcquiredSequence;

    /// <summary>0 is "no stack", so the first id handed out is 1.</summary>
    private static int _lastStackInstanceId;

    [PropertyMeaning(GamePropertyMeanings.StackInstanceId)]
    [ReadOnlyProperty]
    public uint StackInstanceId { get; init; } = NextStackInstanceId();

    /// <summary>When this stack was acquired, as a session counter rather than a timestamp: the "recently acquired" sort only needs the order, and a counter is 4 bytes to a timestamp's 8 with no clock read per stack.</summary>
    public uint AcquiredSequence { get; set; } = NextAcquiredSequence();

    public ushort Quantity { get; set; } = quantity;

    public ItemDefinition? Override { get; set; } = overrideDefinition;

    /// <summary>The frame the units' cooldown ends, or FrameDeadline.Never when they aren't cooling down.</summary>
    [PropertyMeaning(ComponentPropertyMeaningNames.Frame)]
    public uint CooldownReadyAtFrame { get; set; } = cooldownReadyAtFrame;

    /// <summary>Whether the player marked the stack as junk.</summary>
    public bool IsJunk { get; set; }

    private uint _timerWheelMark;

    /// <summary>Whether the units are cooling down at frame now.</summary>
    public readonly bool IsCoolingDown(long now) => CooldownReadyAtFrame != FrameDeadline.Never && !FrameDeadline.IsReached(CooldownReadyAtFrame, now);

    /// <summary>Frames until the units' cooldown ends; 0 when they aren't cooling down.</summary>
    public readonly int CooldownFramesRemaining(long now) => CooldownReadyAtFrame == FrameDeadline.Never ? 0 : FrameDeadline.Remaining(CooldownReadyAtFrame, now);

    readonly int IKeyedScheduledTimer.TimerKey => (int)StackInstanceId;

    uint IScheduledTimer.NextTickFrame { readonly get => CooldownReadyAtFrame; set => CooldownReadyAtFrame = value; }

    uint IScheduledTimer.TimerWheelMark { readonly get => _timerWheelMark; set => _timerWheelMark = value; }
}
