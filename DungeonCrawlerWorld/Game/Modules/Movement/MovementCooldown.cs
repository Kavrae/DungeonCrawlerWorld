using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Math;
using Game.Modules.AbilityScores;
using Game.Modules.AbilityScores.Components;
using Game.Modules.Core.Components;
using Game.Modules.Movement.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;

namespace Game.Modules.Movement;

/// <summary>The one place the movement cooldown is read and written: how long until an entity may step again, whatever its action lock is doing.</summary>
/// <remarks>
/// A deadline on MovementComponent, compared with the current frame; nothing ticks it. A step sets it, a windup holds it
/// until it resolves, and a dodge adds a step's length to whatever is left, so dodging is never faster than walking. An
/// entity with no MovementComponent has no cooldown to wait for, and nothing to pay for a dodge with (FramesUntilDodge).
/// A length is worked out as the cooldown starts and is never changed by a later change of speed.
/// </remarks>
public static class MovementCooldown
{
    /// <summary>0.5s @ GameFrameRate.FramesPerSecond -- a straight step at Dexterity total 1, and the base for an entity with no Dexterity score.</summary>
    public const ushort MaximumStepFrames = 30;

    /// <summary>0.25s @ GameFrameRate.FramesPerSecond -- a straight step at Dexterity total 300 (AbilityScoreMath's own clamp range).</summary>
    public const ushort MinimumStepFrames = 15;

    /// <summary>√2 -- a diagonal step covers that much more distance than a straight one.</summary>
    private const float DiagonalMultiplier = 1.41421356f;

    /// <summary>Linear ramp from MaximumStepFrames at Dexterity total 1 down to MinimumStepFrames at total 300, unrounded.</summary>
    public static float ComputeFromDexterity(ushort dexterityTotal) =>
        AbilityScoreMath.Lerp(dexterityTotal, MaximumStepFrames, MinimumStepFrames);

    /// <summary>How long a step by entityId takes now: its Dexterity's length, its MovementCooldownFrames modifiers, then the diagonal, rounded once, at least 1 frame.</summary>
    public static ushort ResolveStepFrames(PackedComponentPool<AbilityScoresComponent> abilityScores, MultiComponentPool<StatModifierComponent> statModifiers, int entityId, bool isDiagonal = false)
    {
        var dexterityFrames = AbilityScoreQueries.TryGetComponent(abilityScores, entityId, AbilityScoreType.Dexterity, out var dexterity)
            ? ComputeFromDexterity(dexterity.Total)
            : MaximumStepFrames;
        var stepFrames = StatModifierMath.GetEffectiveValue(statModifiers, entityId, StatModifierTarget.MovementCooldownFrames, dexterityFrames);
        return MathUtility.ClampUShort(MathF.Round(isDiagonal ? stepFrames * DiagonalMultiplier : stepFrames), 1, ushort.MaxValue);
    }

    /// <summary>Frames until entityId's movement cooldown ends; 0 when it has.</summary>
    public static int FramesRemaining(PackedComponentPool<MovementComponent> movements, int entityId, long now) =>
        movements.TryGetReadonly(entityId, out var movement) ? FrameDeadline.Remaining(movement.CooldownEndsAtFrame, now) : 0;

    /// <summary>Frames until the step or dodge entityId is taking ends; 0 when it is taking none, a windup's hold included.</summary>
    public static int FramesUntilStepEnds(PackedComponentPool<MovementComponent> movements, int entityId, long now) =>
        movements.TryGetReadonly(entityId, out var movement) && movement.CooldownCause != MovementCooldownCause.Windup
            ? FrameDeadline.Remaining(movement.CooldownEndsAtFrame, now)
            : 0;

    /// <summary>Frames until entityId may dodge: only another dodge's cooldown makes it wait. int.MaxValue for an entity with no MovementComponent, which could never pay for one.</summary>
    public static int FramesUntilDodge(PackedComponentPool<MovementComponent> movements, int entityId, long now)
    {
        if (!movements.TryGetReadonly(entityId, out var movement))
        {
            return int.MaxValue;
        }

        return movement.CooldownCause == MovementCooldownCause.Dodge ? FrameDeadline.Remaining(movement.CooldownEndsAtFrame, now) : 0;
    }

    /// <summary>Whether entityId may take a step now: nothing holds its step back (HoldsStep) and it isn't held in place (Paralysis). The action lock is never asked.</summary>
    public static bool MayStep(PackedComponentPool<MovementComponent> movements, PackedComponentPool<ActionLockComponent> actionLocks, int entityId, long now) =>
        !(movements.TryGetReadonly(entityId, out var movement) && HoldsStep(in movement, now)) && !ActionLockGate.IsHeldInPlace(actionLocks, entityId, now);

    /// <summary>Whether movement's cooldown holds a step back now. A windup's holds it through the frame it resolves on too: steps are taken before windups resolve, so one taken then would have the windup land from the wrong tile. A use needn't wait for that frame, since it goes after.</summary>
    public static bool HoldsStep(in MovementComponent movement, long now) =>
        !FrameDeadline.IsReached(movement.CooldownEndsAtFrame, now) ||
        (movement.CooldownCause == MovementCooldownCause.Windup && movement.CooldownEndsAtFrame == now);

    /// <summary>Starts the cooldown of a step taken now.</summary>
    public static void StartStep(PackedComponentPool<MovementComponent> movements, int entityId, long now, ushort stepFrames) =>
        movements.TryUpdate(entityId, new SetCooldownUpdate(MovementCooldownCause.Step, stepFrames, FrameDeadline.After(now, stepFrames)));

    /// <summary>Holds entityId still until its windup ends at endsAtFrame.</summary>
    public static void StartWindup(PackedComponentPool<MovementComponent> movements, int entityId, ushort windupFrames, uint endsAtFrame) =>
        movements.TryUpdate(entityId, new SetCooldownUpdate(MovementCooldownCause.Windup, windupFrames, endsAtFrame));

    /// <summary>Adds a dodge's stepFrames to whatever is left of entityId's cooldown, which is the dodge's from now on.</summary>
    public static void AddDodge(PackedComponentPool<MovementComponent> movements, int entityId, long now, ushort stepFrames) =>
        movements.TryUpdate(entityId, new AddDodgeUpdate(now, stepFrames));

    /// <summary>Adds what a diagonal step costs over the straight one a dodge has already paid for, as that step is taken.</summary>
    public static void AddDiagonalExtra(PackedComponentPool<MovementComponent> movements, int entityId, long now, int extraFrames)
    {
        if (extraFrames > 0)
        {
            movements.TryUpdate(entityId, new AddDodgeUpdate(now, extraFrames, keepsTotal: true));
        }
    }

    /// <summary>Lets entityId step again from now.</summary>
    public static void Release(PackedComponentPool<MovementComponent> movements, int entityId, long now) =>
        movements.TryUpdate(entityId, new SetCooldownUpdate(MovementCooldownCause.Step, totalFrames: 0, FrameDeadline.After(now, 0)));

    private readonly struct SetCooldownUpdate(MovementCooldownCause cause, ushort totalFrames, uint endsAtFrame) : IComponentUpdater<MovementComponent>
    {
        public void Update(ref MovementComponent movement)
        {
            movement.CooldownCause = cause;
            movement.CooldownTotalFrames = totalFrames;
            movement.CooldownEndsAtFrame = endsAtFrame;
        }
    }

    /// <param name="keepsTotal">Lengthens the cooldown running (its total too) rather than starting a new one from what is left.</param>
    private readonly struct AddDodgeUpdate(long now, int frames, bool keepsTotal = false) : IComponentUpdater<MovementComponent>
    {
        public void Update(ref MovementComponent movement)
        {
            var remaining = FrameDeadline.Remaining(movement.CooldownEndsAtFrame, now) + frames;
            movement.CooldownTotalFrames = MathUtility.ClampUShort(keepsTotal ? movement.CooldownTotalFrames + frames : remaining, 0, ushort.MaxValue);
            movement.CooldownEndsAtFrame = FrameDeadline.After(now, MathUtility.ClampUShort(remaining, 0, ushort.MaxValue));
            movement.CooldownCause = MovementCooldownCause.Dodge;
        }
    }
}
