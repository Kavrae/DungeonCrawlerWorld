using Engine.ECS.Components;
using Engine.ECS.Systems;
using Engine.Events;
using Game.Modules.Immunity;
using Game.Modules.Burning.Components;
using Game.Modules.StatusEffects;
using Game.World;

namespace Game.Modules.Burning;

/// <summary>Burning's own rules: how many stacks it can hold, how often it ticks, and how a stack gets applied.</summary>
public static class BurningEffects
{
    public const byte MaxStacks = 20;

    /// <summary>Once per second -- literally GameFrameRate.FramesPerSecond, not a converted duration.</summary>
    public const ushort TickIntervalFrames = GameFrameRate.FramesPerSecond;

    /// <summary>Applies one stack -- see ApplyStacks.</summary>
    public static void ApplyStack(ComponentManager componentManager, int entityId, ActionSource source, long now, EventBus eventBus, IPlayerQuery playerQuery) =>
        ApplyStacks(componentManager, entityId, count: 1, source, now, eventBus, playerQuery);

    /// <summary>Adds up to count stacks, stopping at MaxStacks, and returns how many landed. None land on an entity currently immune to Burning (Immunities), reported as refused.</summary>
    /// <param name="now">The simulation frame the stacks land on. A new burn's first tick is TickIntervalFrames after it; a top-off leaves the running tick alone.</param>
    /// <param name="announcesRefusal">False to leave an immunity's blocked event unpublished.</param>
    /// <param name="immunityAlreadyChecked">True when the caller has just found the entity not immune: no second check.</param>
    public static StatusEffectStacksApplied ApplyStacks(ComponentManager componentManager, int entityId, int count, ActionSource source, long now, EventBus eventBus, IPlayerQuery playerQuery, bool announcesRefusal = true, bool immunityAlreadyChecked = false)
    {
        if (count <= 0)
        {
            return StatusEffectStacksApplied.Landed(0);
        }

        if (!immunityAlreadyChecked && Immunities.IsImmuneToStatus(componentManager, entityId, StatusEffectType.Burning, source, eventBus, playerQuery, announcesRefusal))
        {
            return StatusEffectStacksApplied.Refused;
        }

        var timers = componentManager.GetPackedPool<BurningTimerComponent>();
        var hasTimer = timers.TryGetReadonly(entityId, out var existingTimer);
        var stacksLanded = StacksThatLand(count, hasTimer ? existingTimer.StackCount : 0);
        if (stacksLanded <= 0)
        {
            return StatusEffectStacksApplied.Landed(0);
        }

        if (hasTimer)
        {
            timers.TryUpdate(entityId, new AddStacksUpdate((byte)stacksLanded));
        }
        else
        {
            timers.Add(entityId, new BurningTimerComponent(FrameDeadline.AfterStaggered(now, TickIntervalFrames, entityId), stackCount: (byte)stacksLanded, source));
        }

        return StatusEffectStacksApplied.Landed(stacksLanded);
    }

    /// <summary>How many of count stacks a burn already holding heldStacks takes before MaxStacks; 0 or less when it is full.</summary>
    internal static int StacksThatLand(int count, int heldStacks) => Math.Min(count, MaxStacks - heldStacks);

    private readonly struct AddStacksUpdate(byte addedStacks) : IComponentUpdater<BurningTimerComponent>
    {
        public void Update(ref BurningTimerComponent timer) => timer.StackCount += addedStacks;
    }
}
