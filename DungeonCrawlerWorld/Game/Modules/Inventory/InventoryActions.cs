using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Game.Modules.Actions.Activators;
using Game.Modules.Inventory.Components;
using Game.World;

namespace Game.Modules.Inventory;

/// <summary>Write-side counterpart to InventoryQueries -- mutates an entity's inventory storage.</summary>
public static class InventoryActions
{
    /// <summary>The per-item-stack cap every entity starts with -- see MaxStackSizeComponent's own doc comment for the per-entity override that replaces this for whichever entity has one.</summary>
    public const ushort DefaultMaxStackSize = 999;

    /// <summary>Grants quantity plain units of itemDefinitionId: no Override.</summary>
    /// <remarks>
    /// A stack with an Override is a different item that shares the id, so only plain stacks are joined. Returns the
    /// StackInstanceId the last unit landed in, so a caller can bind a hotkey to exactly what it granted (see
    /// ItemHotkeyBindingComponent for why binding is by stack). See AddUnits for how units are placed.
    /// </remarks>
    public static uint AddItem(ComponentManager componentManager, int entityId, Guid itemDefinitionId, ushort quantity) =>
        AddUnits(componentManager, entityId, new StackTemplate(itemDefinitionId, overrideDefinition: null).ArrivingAt(componentManager.GetMultiPool<InventoryItemStackComponent>(), entityId), quantity);

    /// <summary>Adds quantity units shaped by template to entityId, filling every interchangeable stack with room before starting new ones.</summary>
    /// <remarks>
    /// Every item grant ends here, so it is also where InventoryGrant.EnsureInventoryComponentExists runs: whoever is
    /// given an item gains an inventory. No stack grows past entityId's effective cap (GetEffectiveMaxStackSize); what
    /// doesn't fit starts new stacks. A joined stack keeps its StackInstanceId and AcquiredSequence. Returns the
    /// StackInstanceId the last unit landed in, or 0 when quantity is 0.
    /// </remarks>
    /// <param name="newStackAcquiredSequence">The AcquiredSequence of a stack this starts, for units entityId already held; null when they are newly acquired.</param>
    private static uint AddUnits(ComponentManager componentManager, int entityId, StackTemplate template, ushort quantity, uint? newStackAcquiredSequence = null)
    {
        InventoryGrant.EnsureInventoryComponentExists(componentManager, entityId);

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        var effectiveCap = GetEffectiveMaxStackSize(componentManager, entityId);
        var remaining = quantity;
        var lastStackInstanceId = 0u;

        while (remaining > 0)
        {
            var joinedDenseIndex = FindMatchingDenseIndex(stacks, entityId, (Template: template, Cap: effectiveCap),
                static (stack, state) => stack.Quantity < state.Cap && state.Template.Matches(in stack));
            if (joinedDenseIndex != -1)
            {
                var addNow = (ushort)System.Math.Min(remaining, effectiveCap - stacks.GetReadonlyByDenseIndex(joinedDenseIndex).Quantity);
                stacks.UpdateByDenseIndex(joinedDenseIndex, new AddQuantityUpdate(addNow));
                lastStackInstanceId = stacks.GetReadonlyByDenseIndex(joinedDenseIndex).StackInstanceId;
                remaining -= addNow;
                continue;
            }

            var chunk = (ushort)System.Math.Min(remaining, effectiveCap);
            var newStack = template.CreateStack(chunk);
            newStack.AcquiredSequence = newStackAcquiredSequence ?? newStack.AcquiredSequence;
            stacks.Add(entityId, newStack);
            lastStackInstanceId = newStack.StackInstanceId;
            remaining -= chunk;
        }

        return lastStackInstanceId;
    }

    /// <summary>entityId's own MaxStackSizeComponent if it has one (today only ever the player, post-ObsessiveCollectorAchievement), else DefaultMaxStackSize -- every stack-growing method below reads this instead of any per-item cap, so the same entity's cap applies uniformly to every item it holds.</summary>
    public static ushort GetEffectiveMaxStackSize(ComponentManager componentManager, int entityId) =>
        componentManager.GetPackedPool<MaxStackSizeComponent>().TryGetReadonly(entityId, out var overrideComponent) ? overrideComponent.Value : DefaultMaxStackSize;

    /// <summary>
    /// Structural equality for two Overrides -- ItemDefinition's auto-generated record
    /// equality isn't reliable here, since its Effects and ActivationEffects list-typed fields compare
    /// by reference, not content, and two independently-`with`-derived definitions won't reliably share
    /// the same list reference. Used to decide whether a new unit can merge into an existing stack rather
    /// than needing its own.
    /// </summary>
    internal static bool AreEquivalentOverrides(ItemDefinition a, ItemDefinition b) =>
        a.Id == b.Id &&
        a.Name == b.Name &&
        a.Rarity == b.Rarity &&
        a.SpriteId == b.SpriteId &&
        a.MapSpriteId == b.MapSpriteId &&
        a.Glyph == b.Glyph &&
        a.GlyphColor == b.GlyphColor &&
        a.Description == b.Description &&
        a.Summary == b.Summary &&
        Equals(a.Activator, b.Activator) &&
        Equals(a.Contents, b.Contents) &&
        Equals(a.Toggle, b.Toggle) &&
        a.CanTrade == b.CanTrade &&
        a.GoldValue == b.GoldValue &&
        a.MaximumShopStock == b.MaximumShopStock &&
        a.Tags == b.Tags &&
        a.Effects.SequenceEqual(b.Effects) &&
        a.ActivationEffects.SequenceEqual(b.ActivationEffects);

    /// <summary>What a unit is, apart from which stack holds it: the stacks it can join, and the stack it starts when none has room.</summary>
    /// <remarks>
    /// Units join only a stack with their own junk mark, so what the player already holds never becomes junk, or stops being it, by
    /// moving between their stacks. Units new to an inventory take the mark ArrivingAt gives them. Only the player combining stacks
    /// by hand crosses it (IsInterchangeableWith).
    /// </remarks>
    private readonly struct StackTemplate(Guid itemDefinitionId, ItemDefinition? overrideDefinition, uint cooldownReadyAtFrame = FrameDeadline.Never, bool isJunk = false)
    {
        private readonly ushort _itemId = ItemIds.IdFor(itemDefinitionId);

        public Guid ItemDefinitionId { get; } = itemDefinitionId;

        public ItemDefinition? OverrideDefinition { get; } = overrideDefinition;

        public uint CooldownReadyAtFrame { get; } = cooldownReadyAtFrame;

        public bool IsJunk { get; } = isJunk;

        public static StackTemplate Of(in InventoryItemStackComponent stack) =>
            new(stack.ItemDefinitionId, stack.Override, stack.CooldownReadyAtFrame, stack.IsJunk);

        /// <summary>These units as they join entityId's inventory from outside it: junk when entityId holds the same item as junk and none of it unmarked, whatever is cooling down or lit.</summary>
        public StackTemplate ArrivingAt(MultiComponentPool<InventoryItemStackComponent> stacks, int entityId)
        {
            var arrivesAsJunk =
                FindMatchingDenseIndex(stacks, entityId, this, static (stack, template) => stack.IsJunk && template.IsSameItemAs(in stack)) != -1 &&
                FindMatchingDenseIndex(stacks, entityId, this, static (stack, template) => !stack.IsJunk && template.IsSameItemLitOrUnlit(in stack)) == -1;
            return new StackTemplate(ItemDefinitionId, OverrideDefinition, CooldownReadyAtFrame, arrivesAsJunk);
        }

        /// <summary>Whether this template's units may join stack by themselves: interchangeable units, with the same junk mark.</summary>
        public bool Matches(in InventoryItemStackComponent stack) =>
            stack.IsJunk == IsJunk && IsInterchangeableWith(in stack);

        /// <summary>Whether stack holds units interchangeable with this template's: the same item, the same Override (or neither has one), and the same cooldown.</summary>
        public bool IsInterchangeableWith(in InventoryItemStackComponent stack) =>
            stack.CooldownReadyAtFrame == CooldownReadyAtFrame && IsSameItemAs(in stack);

        private bool IsSameItemAs(in InventoryItemStackComponent stack) =>
            stack.ItemId == _itemId &&
            (stack.Override, OverrideDefinition) switch
            {
                (null, null) => true,
                ({ } stackOverride, { } templateOverride) => AreEquivalentOverrides(stackOverride, templateOverride),
                _ => false,
            };

        /// <summary>IsSameItemAs, with a lit unit of a toggle item counted as the unlit one it turns back into.</summary>
        private bool IsSameItemLitOrUnlit(in InventoryItemStackComponent stack) =>
            stack.ItemId == _itemId &&
            (stack.Override, OverrideDefinition) switch
            {
                (null, null) => true,
                ({ } stackOverride, { } templateOverride) => AreEquivalentOverrides(Unlit(stackOverride), Unlit(templateOverride)),
                ({ } stackOverride, null) => IsLit(stackOverride),
                (null, { } templateOverride) => IsLit(templateOverride),
            };

        private static bool IsLit(ItemDefinition definition) => definition.Activator is ToggleItemActivator { IsToggledOn: true };

        private static ItemDefinition Unlit(ItemDefinition definition) =>
            definition.Activator is ToggleItemActivator { IsToggledOn: true } lit ? definition with { Activator = lit with { IsToggledOn = false } } : definition;

        public InventoryItemStackComponent CreateStack(ushort quantity) =>
            new(ItemDefinitionId, quantity, OverrideDefinition, CooldownReadyAtFrame) { IsJunk = IsJunk };
    }

    /// <summary>Marks or unmarks as junk each of entityId's stacks that can be: the player's own, of an item that can be traded (ItemRestrictions.CanLeaveOwner).</summary>
    /// <returns>How many stacks changed.</returns>
    public static int SetJunk(ComponentManager componentManager, ItemCatalog itemCatalog, int entityId, IReadOnlyList<uint> stackInstanceIds, bool isJunk, IPlayerQuery playerQuery)
    {
        if (entityId != playerQuery.PlayerEntityId)
        {
            return 0;
        }

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        var changedStackCount = 0;
        for (var index = 0; index < stackInstanceIds.Count; index++)
        {
            var denseIndex = FindMatchingDenseIndex(stacks, entityId, stackInstanceIds[index], static (stack, id) => stack.StackInstanceId == id);
            if (denseIndex == -1)
            {
                continue;
            }

            var held = stacks.GetReadonlyByDenseIndex(denseIndex);
            if (held.IsJunk == isJunk || !CanTrade(itemCatalog, in held))
            {
                continue;
            }

            using var write = stacks.WriteByDenseIndex(denseIndex);
            write.Value.IsJunk = isJunk;
            changedStackCount++;
        }

        return changedStackCount;
    }

    /// <summary>Moves stack stackInstanceId's units into another stack entityId already holds with interchangeable units, as many as that stack's cap allows, removing stackInstanceId once it's empty.</summary>
    /// <remarks>
    /// The stack merged into keeps its identity -- StackInstanceId and AcquiredSequence -- so a hotkey bound to it stays
    /// bound. Whatever doesn't fit stays in stackInstanceId's own stack. A no-op when entityId doesn't hold
    /// stackInstanceId or holds nothing interchangeable with room. Returns the StackInstanceId now holding the last of
    /// the moved units: the stack merged into, or stackInstanceId itself when anything was left behind.
    /// </remarks>
    public static uint MergeIntoEquivalentStack(ComponentManager componentManager, int entityId, uint stackInstanceId)
    {
        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        var sourceDenseIndex = FindMatchingDenseIndex(stacks, entityId, stackInstanceId, static (stack, id) => stack.StackInstanceId == id);
        if (sourceDenseIndex == -1)
        {
            return stackInstanceId;
        }

        var source = stacks.GetReadonlyByDenseIndex(sourceDenseIndex);
        var effectiveCap = GetEffectiveMaxStackSize(componentManager, entityId);
        var targetDenseIndex = FindMatchingDenseIndex(stacks, entityId, (SourceStackInstanceId: source.StackInstanceId, Template: StackTemplate.Of(in source), Cap: effectiveCap),
            static (stack, state) => stack.StackInstanceId != state.SourceStackInstanceId && stack.Quantity < state.Cap && state.Template.Matches(in stack));
        if (targetDenseIndex == -1)
        {
            return stackInstanceId;
        }

        var target = stacks.GetReadonlyByDenseIndex(targetDenseIndex);
        var moved = (ushort)System.Math.Min(source.Quantity, effectiveCap - target.Quantity);
        stacks.UpdateByDenseIndex(targetDenseIndex, new AddQuantityUpdate(moved));

        if (moved == source.Quantity)
        {
            stacks.RemoveByDenseIndex(sourceDenseIndex);
            return target.StackInstanceId;
        }

        stacks.UpdateByDenseIndex(sourceDenseIndex, new RemoveQuantityUpdate(moved));
        return stackInstanceId;
    }

    /// <summary>The dense index of entityId's first stack matching predicate, or -1.</summary>
    /// <remarks>For a caller that needs the index itself, to update or remove the match. The predicate's state is passed in rather than captured, so a call allocates no closure.</remarks>
    private static int FindMatchingDenseIndex<TState>(MultiComponentPool<InventoryItemStackComponent> stacks, int entityId, TState state, Func<InventoryItemStackComponent, TState, bool> predicate)
    {
        for (var denseIndex = stacks.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = stacks.GetNextDenseIndex(denseIndex))
        {
            if (predicate(stacks.GetReadonlyByDenseIndex(denseIndex), state))
            {
                return denseIndex;
            }
        }

        return -1;
    }

    /// <summary>Grants quantity units sharing effectiveDefinition as their Override.</summary>
    /// <remarks>
    /// For units that differ from their catalog item (wands with their Intelligence-derived MaxCharges). Returns the
    /// StackInstanceId the last unit landed in.
    /// </remarks>
    public static uint AddItemWithOverride(ComponentManager componentManager, int entityId, ItemDefinition effectiveDefinition, ushort quantity) =>
        AddUnits(componentManager, entityId, new StackTemplate(effectiveDefinition.Id, effectiveDefinition).ArrivingAt(componentManager.GetMultiPool<InventoryItemStackComponent>(), entityId), quantity);

    /// <summary>Changes one unit of entityId's stack stackInstanceId into newOverrideDefinition, moving it to the stack it now belongs in.</summary>
    /// <remarks>
    /// A null newOverrideDefinition returns the unit to a plain stack of its item; any other becomes its Override. The unit
    /// keeps its stack's cooldown, junk mark and, in a stack of its own, AcquiredSequence. It joins an interchangeable stack with room when there is one -- which may be the stack it left, if nothing about it changed -- and starts its own otherwise.
    /// Returns the StackInstanceId the unit landed in, or 0, changing nothing, when entityId doesn't hold the stack.
    /// </remarks>
    public static uint MoveOneUnit(ComponentManager componentManager, int entityId, uint stackInstanceId, ItemDefinition? newOverrideDefinition)
    {
        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        var sourceDenseIndex = FindMatchingDenseIndex(stacks, entityId, stackInstanceId, static (stack, id) => stack.StackInstanceId == id);
        if (sourceDenseIndex == -1)
        {
            return 0;
        }

        var source = stacks.GetReadonlyByDenseIndex(sourceDenseIndex);
        var template = newOverrideDefinition is null
            ? new StackTemplate(source.ItemDefinitionId, overrideDefinition: null, source.CooldownReadyAtFrame, source.IsJunk)
            : new StackTemplate(newOverrideDefinition.Id, newOverrideDefinition, source.CooldownReadyAtFrame, source.IsJunk);

        RemoveOneUnit(componentManager, entityId, stackInstanceId);
        return AddUnits(componentManager, entityId, template, quantity: 1, source.AcquiredSequence);
    }

    /// <summary>Moves one unit of entityId's stack stackInstanceId to a stack cooling down until cooldownReadyAtFrame, everything else about it unchanged.</summary>
    /// <remarks>It joins a stack whose units are the same and end their cooldown on the same frame, when one has room. Returns the StackInstanceId the unit landed in, or 0, changing nothing, when entityId doesn't hold the stack.</remarks>
    public static uint MoveOneUnitIntoCooldown(ComponentManager componentManager, int entityId, uint stackInstanceId, uint cooldownReadyAtFrame)
    {
        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        var sourceDenseIndex = FindMatchingDenseIndex(stacks, entityId, stackInstanceId, static (stack, id) => stack.StackInstanceId == id);
        if (sourceDenseIndex == -1)
        {
            return 0;
        }

        var source = stacks.GetReadonlyByDenseIndex(sourceDenseIndex);
        var template = new StackTemplate(source.ItemDefinitionId, source.Override, cooldownReadyAtFrame, source.IsJunk);

        RemoveOneUnit(componentManager, entityId, stackInstanceId);
        return AddUnits(componentManager, entityId, template, quantity: 1, source.AcquiredSequence);
    }

    /// <summary>Ends stack stackInstanceId's cooldown and moves its units into an interchangeable ready stack entityId holds, as many as that stack's cap allows.</summary>
    /// <remarks>Returns the StackInstanceId now holding the last of its units: the stack merged into, or stackInstanceId itself when anything was left behind (or nothing was ready to merge into). 0, changing nothing, when entityId doesn't hold the stack.</remarks>
    public static uint EndCooldown(ComponentManager componentManager, int entityId, uint stackInstanceId)
    {
        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        var denseIndex = FindMatchingDenseIndex(stacks, entityId, stackInstanceId, static (stack, id) => stack.StackInstanceId == id);
        if (denseIndex == -1)
        {
            return 0;
        }

        using (var cooling = stacks.WriteByDenseIndex(denseIndex))
        {
            cooling.Value.CooldownReadyAtFrame = FrameDeadline.Never;
        }

        return MergeIntoEquivalentStack(componentManager, entityId, stackInstanceId);
    }

    /// <summary>Takes one unit out of entityId's stack stackInstanceId, removing the stack once it is empty.</summary>
    /// <remarks>A no-op when the entity doesn't hold the stack.</remarks>
    public static void RemoveOneUnit(ComponentManager componentManager, int entityId, uint stackInstanceId)
    {
        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();

        var denseIndex = FindMatchingDenseIndex(stacks, entityId, stackInstanceId, static (stack, id) => stack.StackInstanceId == id);
        if (denseIndex == -1)
        {
            return;
        }

        if (stacks.GetReadonlyByDenseIndex(denseIndex).Quantity <= 1)
        {
            stacks.RemoveByDenseIndex(denseIndex);
            return;
        }

        stacks.UpdateByDenseIndex(denseIndex, new RemoveQuantityUpdate(1));
    }

    /// <summary>Disables/enables an entity's whole inventory -- items still exist and can still be granted while disabled, but the management window can't be opened (see InventoryWindowController).</summary>
    public static void SetInventoryDisabled(ComponentManager componentManager, int entityId, bool disabled) =>
        componentManager.Merge(entityId, new InventoryDisabledComponent(disabled));

    /// <summary>Moves amount of sourceEntityId's stack stackInstanceId to destinationEntityId: tops up the interchangeable stacks there first, then starts a new one with whatever is left.</summary>
    /// <remarks>
    /// Stacks topped up keep their identity, so a hotkey bound to one stays bound, and so does the stack units are taken
    /// from. A new stack needs a free slot (InventoryCapacity); without one, what didn't fit stays on the source. It keeps
    /// the moved stack's StackInstanceId when the whole stack was asked for, and is a stack of its own otherwise. Either way
    /// its units keep their item, Override and cooldown, and on the player it reads as freshly acquired (AcquiredSequence).
    /// Their junk mark stays behind: they take the one units arriving there get (StackTemplate.ArrivingAt).
    /// Moves nothing between an entity and itself, of an item that can't be traded (ItemRestrictions.CanLeaveOwner), or of a stack in use (InventoryQueries.IsStackInUse).
    /// </remarks>
    /// <returns>How many units moved.</returns>
    public static int MoveUnits(ComponentManager componentManager, ItemCatalog itemCatalog, int sourceEntityId, int destinationEntityId, uint stackInstanceId, TransferAmount amount, IPlayerQuery playerQuery) =>
        MoveUnits(componentManager, itemCatalog, sourceEntityId, destinationEntityId, stackInstanceId, amount, playerQuery, keepsJunkMark: false, out _, out _);

    /// <inheritdoc cref="MoveUnits(ComponentManager, ItemCatalog, int, int, uint, TransferAmount, IPlayerQuery)"/>
    /// <param name="landedStackInstanceId">The stack at the destination the last unit landed in; null when nothing moved.</param>
    public static int MoveUnits(ComponentManager componentManager, ItemCatalog itemCatalog, int sourceEntityId, int destinationEntityId, uint stackInstanceId, TransferAmount amount, IPlayerQuery playerQuery, out uint? landedStackInstanceId) =>
        MoveUnits(componentManager, itemCatalog, sourceEntityId, destinationEntityId, stackInstanceId, amount, playerQuery, keepsJunkMark: false, out landedStackInstanceId, out _);

    /// <summary>MoveUnits between an owner and their trade column, the units keeping their junk mark and the player's hotkeys following the units they can still use.</summary>
    /// <remarks>A staged stack is still its owner's, so a slot bound to it must still work once the trade is cancelled, whichever stacks it joined on the way out and back: it follows a stack used up by joining another. It also follows a part taken back
    /// to the player, whose units stay with them when the trade completes and the rest goes to the shop.</remarks>
    /// <returns>How many units moved.</returns>
    public static int MoveTradeOfferUnits(ComponentManager componentManager, ItemCatalog itemCatalog, int sourceEntityId, int destinationEntityId, uint stackInstanceId, TransferAmount amount, IPlayerQuery playerQuery)
    {
        var movedQuantity = MoveUnits(componentManager, itemCatalog, sourceEntityId, destinationEntityId, stackInstanceId, amount, playerQuery, keepsJunkMark: true, out var landedStackInstanceId, out var isSourceStackGone);
        if (landedStackInstanceId is { } newStackInstanceId && (isSourceStackGone || destinationEntityId == playerQuery.PlayerEntityId))
        {
            ItemHotkeyBindingActions.RepointAfterUnitMoved(
                componentManager.GetMultiPool<ItemHotkeyBindingComponent>(),
                playerQuery.PlayerEntityId,
                stackInstanceId,
                newStackInstanceId,
                activatedFromSlot: null,
                oldStackStillHeld: false);
        }

        return movedQuantity;
    }

    /// <summary>Moves amount of each of sourceEntityId's stacks to destinationEntityId, in the order given, each as MoveUnits moves it.</summary>
    /// <remarks>Not all or nothing: a stack that is gone, in use or can't be traded is passed over, and what finds no room stays on the source.</remarks>
    /// <returns>How many of the stacks gave up any units.</returns>
    public static int MoveStacks(ComponentManager componentManager, ItemCatalog itemCatalog, int sourceEntityId, int destinationEntityId, IReadOnlyList<uint> stackInstanceIds, TransferAmount amount, IPlayerQuery playerQuery)
    {
        var movedStackCount = 0;
        for (var index = 0; index < stackInstanceIds.Count; index++)
        {
            if (MoveUnits(componentManager, itemCatalog, sourceEntityId, destinationEntityId, stackInstanceIds[index], amount, playerQuery) > 0)
            {
                movedStackCount++;
            }
        }

        return movedStackCount;
    }

    /// <summary>MoveStacks between an owner and their trade column, each stack as MoveTradeOfferUnits moves it.</summary>
    /// <returns>How many of the stacks gave up any units.</returns>
    public static int MoveTradeOfferStacks(ComponentManager componentManager, ItemCatalog itemCatalog, int sourceEntityId, int destinationEntityId, IReadOnlyList<uint> stackInstanceIds, TransferAmount amount, IPlayerQuery playerQuery)
    {
        var movedStackCount = 0;
        for (var index = 0; index < stackInstanceIds.Count; index++)
        {
            if (MoveTradeOfferUnits(componentManager, itemCatalog, sourceEntityId, destinationEntityId, stackInstanceIds[index], amount, playerQuery) > 0)
            {
                movedStackCount++;
            }
        }

        return movedStackCount;
    }

    /// <param name="landedStackInstanceId">The stack the last unit landed in, which is the moved stack itself when it moved whole into a slot of its own; null when nothing moved.</param>
    /// <param name="isSourceStackGone">Whether the source holds nothing of the moved stack any more.</param>
    private static int MoveUnits(ComponentManager componentManager, ItemCatalog itemCatalog, int sourceEntityId, int destinationEntityId, uint stackInstanceId, TransferAmount amount, IPlayerQuery playerQuery, bool keepsJunkMark, out uint? landedStackInstanceId, out bool isSourceStackGone)
    {
        landedStackInstanceId = null;
        isSourceStackGone = false;
        if (sourceEntityId == destinationEntityId)
        {
            return 0;
        }

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        var sourceDenseIndex = FindMatchingDenseIndex(stacks, sourceEntityId, stackInstanceId, static (stack, id) => stack.StackInstanceId == id);
        if (sourceDenseIndex == -1)
        {
            return 0;
        }

        var source = stacks.GetReadonlyByDenseIndex(sourceDenseIndex);
        if (!CanTrade(itemCatalog, in source) || InventoryQueries.IsStackInUse(componentManager, sourceEntityId, stackInstanceId))
        {
            return 0;
        }

        var template = keepsJunkMark ? StackTemplate.Of(in source) : StackTemplate.Of(in source).ArrivingAt(stacks, destinationEntityId);
        var requestedQuantity = amount.UnitsOf(source.Quantity);
        var remainingQuantity = TopUpInterchangeableStacks(componentManager, stacks, destinationEntityId, in template, requestedQuantity, out var lastJoinedStackInstanceId);
        var startsNewStack = remainingQuantity > 0 && InventoryCapacity.HasRoomForNewStack(componentManager, destinationEntityId, playerQuery);
        var movedQuantity = (ushort)(startsNewStack ? requestedQuantity : requestedQuantity - remainingQuantity);
        if (movedQuantity == 0)
        {
            return 0;
        }

        landedStackInstanceId = lastJoinedStackInstanceId;
        isSourceStackGone = movedQuantity == source.Quantity;
        if (isSourceStackGone)
        {
            stacks.RemoveByDenseIndex(sourceDenseIndex);
        }
        else
        {
            stacks.UpdateByDenseIndex(sourceDenseIndex, new RemoveQuantityUpdate(movedQuantity));
        }

        if (startsNewStack)
        {
            var newStack = requestedQuantity == source.Quantity ? source with { Quantity = remainingQuantity, IsJunk = template.IsJunk } : template.CreateStack(remainingQuantity);
            if (destinationEntityId == playerQuery.PlayerEntityId)
            {
                newStack.AcquiredSequence = InventoryItemStackComponent.NextAcquiredSequence();
            }

            InventoryGrant.EnsureInventoryComponentExists(componentManager, destinationEntityId);
            stacks.Add(destinationEntityId, newStack);
            landedStackInstanceId = newStack.StackInstanceId;
        }

        return movedQuantity;
    }

    /// <summary>How many units of sourceEntityId's stack stackInstanceId MoveUnits would move to destinationEntityId if asked for the whole stack.</summary>
    /// <remarks>Reads only. All of it with a free slot there, otherwise what the interchangeable stacks there have room for; 0 for a move MoveUnits refuses.</remarks>
    /// <param name="keepsJunkMark">Whether the move is one between an owner and their trade column (MoveTradeOfferUnits), whose units join only stacks with their own junk mark.</param>
    public static int QuantityThatFits(ComponentManager componentManager, ItemCatalog itemCatalog, int sourceEntityId, int destinationEntityId, uint stackInstanceId, IPlayerQuery playerQuery, bool keepsJunkMark = false)
    {
        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        if (sourceEntityId == destinationEntityId ||
            !InventoryQueries.TryFindByStackInstanceId(stacks, sourceEntityId, stackInstanceId, out var source) ||
            !CanTrade(itemCatalog, in source) ||
            InventoryQueries.IsStackInUse(componentManager, sourceEntityId, stackInstanceId))
        {
            return 0;
        }

        if (InventoryCapacity.HasRoomForNewStack(componentManager, destinationEntityId, playerQuery))
        {
            return source.Quantity;
        }

        var template = keepsJunkMark ? StackTemplate.Of(in source) : StackTemplate.Of(in source).ArrivingAt(stacks, destinationEntityId);
        return RoomInInterchangeableStacks(stacks, destinationEntityId, in template, GetEffectiveMaxStackSize(componentManager, destinationEntityId), source.Quantity);
    }

    /// <summary>Splits amount of entityId's stack stackInstanceId off into a stack of its own.</summary>
    /// <remarks>
    /// The stack split keeps its identity, so a hotkey bound to it stays bound. The new one's units keep their item, Override,
    /// cooldown and junk mark, and it sorts as acquired when they were. Nothing protects the split: whatever adds units later may top up either
    /// stack. Refused as QuantityThatSplits says, and for an amount that would leave nothing behind.
    /// </remarks>
    /// <returns>The new stack's StackInstanceId, or 0 with nothing changed.</returns>
    public static uint SplitStack(ComponentManager componentManager, int entityId, uint stackInstanceId, TransferAmount amount, IPlayerQuery playerQuery)
    {
        if (QuantityThatSplits(componentManager, entityId, stackInstanceId, playerQuery) == 0)
        {
            return 0;
        }

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        var sourceDenseIndex = FindMatchingDenseIndex(stacks, entityId, stackInstanceId, static (stack, id) => stack.StackInstanceId == id);
        var source = stacks.GetReadonlyByDenseIndex(sourceDenseIndex);
        var splitQuantity = amount.UnitsOf(source.Quantity);
        if (splitQuantity >= source.Quantity)
        {
            return 0;
        }

        var newStack = StackTemplate.Of(in source).CreateStack(splitQuantity);
        newStack.AcquiredSequence = source.AcquiredSequence;
        stacks.UpdateByDenseIndex(sourceDenseIndex, new RemoveQuantityUpdate(splitQuantity));
        stacks.Add(entityId, newStack);
        return newStack.StackInstanceId;
    }

    /// <summary>The most units SplitStack could split off entityId's stack stackInstanceId: all but one.</summary>
    /// <remarks>Reads only. 0 for a stack of one, one in use (InventoryQueries.IsStackInUse), or an inventory with no free slot.</remarks>
    public static int QuantityThatSplits(ComponentManager componentManager, int entityId, uint stackInstanceId, IPlayerQuery playerQuery) =>
        InventoryQueries.TryFindByStackInstanceId(componentManager.GetMultiPool<InventoryItemStackComponent>(), entityId, stackInstanceId, out var stack) &&
        !InventoryQueries.IsStackInUse(componentManager, entityId, stackInstanceId) &&
        InventoryCapacity.HasRoomForNewStack(componentManager, entityId, playerQuery)
            ? stack.Quantity - 1
            : 0;

    /// <summary>Moves amount of entityId's stack sourceStackInstanceId into its stack targetStackInstanceId, as many as that one's cap allows.</summary>
    /// <remarks>The target keeps its identity and its junk mark, whatever the source's, and so does the source while anything is left of it. A source used up takes entityId's hotkeys on it to the target. Refused as QuantityThatCombines says.</remarks>
    /// <returns>How many units moved.</returns>
    public static int CombineStacks(ComponentManager componentManager, int entityId, uint sourceStackInstanceId, uint targetStackInstanceId, TransferAmount amount)
    {
        var mostQuantity = QuantityThatCombines(componentManager, entityId, sourceStackInstanceId, targetStackInstanceId);
        if (mostQuantity == 0)
        {
            return 0;
        }

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        var sourceDenseIndex = FindMatchingDenseIndex(stacks, entityId, sourceStackInstanceId, static (stack, id) => stack.StackInstanceId == id);
        var targetDenseIndex = FindMatchingDenseIndex(stacks, entityId, targetStackInstanceId, static (stack, id) => stack.StackInstanceId == id);
        var heldQuantity = stacks.GetReadonlyByDenseIndex(sourceDenseIndex).Quantity;
        var movedQuantity = (ushort)System.Math.Min(amount.UnitsOf(heldQuantity), mostQuantity);

        stacks.UpdateByDenseIndex(targetDenseIndex, new AddQuantityUpdate(movedQuantity));
        if (movedQuantity < heldQuantity)
        {
            stacks.UpdateByDenseIndex(sourceDenseIndex, new RemoveQuantityUpdate(movedQuantity));
            return movedQuantity;
        }

        stacks.RemoveByDenseIndex(sourceDenseIndex);
        ItemHotkeyBindingActions.RepointAfterUnitMoved(
            componentManager.GetMultiPool<ItemHotkeyBindingComponent>(),
            entityId,
            sourceStackInstanceId,
            targetStackInstanceId,
            activatedFromSlot: null,
            oldStackStillHeld: false);
        return movedQuantity;
    }

    /// <summary>Gathers every stack entityId holds with units interchangeable with targetStackInstanceId's into it, each as CombineStacks does.</summary>
    /// <returns>How many units moved.</returns>
    public static int CombineEveryEqualStack(ComponentManager componentManager, int entityId, uint targetStackInstanceId)
    {
        var heldStacks = new List<InventoryItemStackComponent>();
        InventoryQueries.CopyStacksForEntity(componentManager.GetMultiPool<InventoryItemStackComponent>(), entityId, heldStacks);

        var movedQuantity = 0;
        foreach (var stack in heldStacks)
        {
            movedQuantity += CombineStacks(componentManager, entityId, stack.StackInstanceId, targetStackInstanceId, TransferAmount.Whole);
        }

        return movedQuantity;
    }

    /// <summary>How many units CombineStacks would move if asked for the whole of entityId's stack sourceStackInstanceId.</summary>
    /// <remarks>Reads only. 0 when the two aren't different stacks of interchangeable units (AreInterchangeable), the source is in use (InventoryQueries.IsStackInUse), or the target is full.</remarks>
    public static int QuantityThatCombines(ComponentManager componentManager, int entityId, uint sourceStackInstanceId, uint targetStackInstanceId)
    {
        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        return AreInterchangeable(stacks, entityId, sourceStackInstanceId, targetStackInstanceId, out var source, out var target) &&
            !InventoryQueries.IsStackInUse(componentManager, entityId, sourceStackInstanceId)
                ? System.Math.Clamp(GetEffectiveMaxStackSize(componentManager, entityId) - target.Quantity, 0, source.Quantity)
                : 0;
    }

    /// <summary>Whether entityId holds both stacks, they aren't the same one, and their units are interchangeable: the same item, Override and cooldown.</summary>
    public static bool AreInterchangeable(MultiComponentPool<InventoryItemStackComponent> stacks, int entityId, uint stackInstanceId, uint otherStackInstanceId) =>
        AreInterchangeable(stacks, entityId, stackInstanceId, otherStackInstanceId, out _, out _);

    private static bool AreInterchangeable(MultiComponentPool<InventoryItemStackComponent> stacks, int entityId, uint stackInstanceId, uint otherStackInstanceId, out InventoryItemStackComponent stack, out InventoryItemStackComponent other)
    {
        other = default;
        return InventoryQueries.TryFindByStackInstanceId(stacks, entityId, stackInstanceId, out stack) &&
            stackInstanceId != otherStackInstanceId &&
            InventoryQueries.TryFindByStackInstanceId(stacks, entityId, otherStackInstanceId, out other) &&
            StackTemplate.Of(in stack).IsInterchangeableWith(in other);
    }

    /// <summary>Whether entityId holds another stack of units interchangeable with stackInstanceId's.</summary>
    /// <param name="canCombine">Whether CombineEveryEqualStack into stackInstanceId would move any.</param>
    public static bool HoldsEqualStack(ComponentManager componentManager, int entityId, uint stackInstanceId, out bool canCombine)
    {
        canCombine = false;
        var holdsEqualStack = false;
        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        for (var denseIndex = stacks.GetFirstDenseIndex(entityId); denseIndex != -1 && !canCombine; denseIndex = stacks.GetNextDenseIndex(denseIndex))
        {
            var otherStackInstanceId = stacks.GetReadonlyByDenseIndex(denseIndex).StackInstanceId;
            holdsEqualStack |= AreInterchangeable(stacks, entityId, otherStackInstanceId, stackInstanceId);
            canCombine = QuantityThatCombines(componentManager, entityId, otherStackInstanceId, stackInstanceId) > 0;
        }

        return holdsEqualStack;
    }

    /// <summary>Loots every stack sourceEntityId holds into destinationEntityId, each whole as MoveStacks moves it, and returns how many stacks gave up any quantity.</summary>
    public static int LootEveryStack(ComponentManager componentManager, ItemCatalog itemCatalog, int sourceEntityId, int destinationEntityId, IPlayerQuery playerQuery)
    {
        if (sourceEntityId == destinationEntityId)
        {
            return 0;
        }

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        var stackInstanceIds = new List<uint>(stacks.CountForEntity(sourceEntityId));
        for (var denseIndex = stacks.GetFirstDenseIndex(sourceEntityId); denseIndex != -1; denseIndex = stacks.GetNextDenseIndex(denseIndex))
        {
            stackInstanceIds.Add(stacks.GetReadonlyByDenseIndex(denseIndex).StackInstanceId);
        }

        return MoveStacks(componentManager, itemCatalog, sourceEntityId, destinationEntityId, stackInstanceIds, TransferAmount.Whole, playerQuery);
    }

    /// <summary>Whether LootEveryStack from sourceEntityId into destinationEntityId would move anything: some stack sourceEntityId holds can be traded, isn't in use and has room to go -- topping up an interchangeable stack under its cap, or a new stack.</summary>
    /// <remarks>Reads only, so a decision can ask it before choosing to loot. Currency isn't asked: it always fits.</remarks>
    public static bool CanLootAny(ComponentManager componentManager, ItemCatalog itemCatalog, int sourceEntityId, int destinationEntityId, IPlayerQuery playerQuery)
    {
        if (sourceEntityId == destinationEntityId)
        {
            return false;
        }

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        var stacksInUse = InventoryQueries.StacksInUseBy(componentManager, sourceEntityId);
        var hasRoomForNewStack = InventoryCapacity.HasRoomForNewStack(componentManager, destinationEntityId, playerQuery);
        var effectiveCap = GetEffectiveMaxStackSize(componentManager, destinationEntityId);
        for (var sourceIndex = stacks.GetFirstDenseIndex(sourceEntityId); sourceIndex != -1; sourceIndex = stacks.GetNextDenseIndex(sourceIndex))
        {
            ref readonly var looted = ref stacks.GetReadonlyByDenseIndex(sourceIndex);
            if (!CanTrade(itemCatalog, in looted) || stacksInUse.Contains(looted.StackInstanceId))
            {
                continue;
            }

            if (hasRoomForNewStack || RoomInInterchangeableStacks(stacks, destinationEntityId, StackTemplate.Of(in looted).ArrivingAt(stacks, destinationEntityId), effectiveCap, neededQuantity: 1) > 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>How many of neededQuantity units shaped by template the stacks entityId already holds could take, each up to effectiveCap.</summary>
    private static int RoomInInterchangeableStacks(MultiComponentPool<InventoryItemStackComponent> stacks, int entityId, in StackTemplate template, ushort effectiveCap, int neededQuantity)
    {
        var room = 0;
        for (var denseIndex = stacks.GetFirstDenseIndex(entityId); denseIndex != -1 && room < neededQuantity; denseIndex = stacks.GetNextDenseIndex(denseIndex))
        {
            ref readonly var held = ref stacks.GetReadonlyByDenseIndex(denseIndex);
            if (held.Quantity < effectiveCap && template.Matches(in held))
            {
                room += effectiveCap - held.Quantity;
            }
        }

        return System.Math.Min(room, neededQuantity);
    }

    /// <summary>Adds quantity units shaped by template to the stacks entityId already holds that are interchangeable with them, each up to entityId's stack size cap.</summary>
    /// <param name="lastJoinedStackInstanceId">The stack the last unit joined; null when none joined any.</param>
    /// <returns>The quantity that didn't fit.</returns>
    private static ushort TopUpInterchangeableStacks(ComponentManager componentManager, MultiComponentPool<InventoryItemStackComponent> stacks, int entityId, in StackTemplate template, ushort quantity, out uint? lastJoinedStackInstanceId)
    {
        var effectiveCap = GetEffectiveMaxStackSize(componentManager, entityId);
        var remaining = quantity;
        lastJoinedStackInstanceId = null;

        for (var denseIndex = stacks.GetFirstDenseIndex(entityId); denseIndex != -1 && remaining > 0; denseIndex = stacks.GetNextDenseIndex(denseIndex))
        {
            ref readonly var existing = ref stacks.GetReadonlyByDenseIndex(denseIndex);
            if (existing.Quantity >= effectiveCap || !template.Matches(in existing))
            {
                continue;
            }

            var added = (ushort)System.Math.Min(remaining, effectiveCap - existing.Quantity);
            lastJoinedStackInstanceId = existing.StackInstanceId;
            stacks.UpdateByDenseIndex(denseIndex, new AddQuantityUpdate(added));
            remaining -= added;
        }

        return remaining;
    }

    /// <summary>Whether stack's item may leave its owner's inventory; an item the catalog doesn't know carries no restriction.</summary>
    private static bool CanTrade(ItemCatalog itemCatalog, in InventoryItemStackComponent stack) =>
        !InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out var definition) || ItemRestrictions.CanLeaveOwner(definition);

    private readonly struct AddQuantityUpdate(ushort added) : IComponentUpdater<InventoryItemStackComponent>
    {
        public void Update(ref InventoryItemStackComponent stack) => stack.Quantity += added;
    }

    private readonly struct RemoveQuantityUpdate(ushort removed) : IComponentUpdater<InventoryItemStackComponent>
    {
        public void Update(ref InventoryItemStackComponent stack) => stack.Quantity -= removed;
    }
}
