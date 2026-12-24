using Engine.ECS.Components;
using Engine.ECS.Properties;
using Game.World;

namespace Game.Modules.Immunity.Components;

/// <summary>One immunity an entity holds (ImmunityDefinition, by session-local id): a hard gate on the damage types and status effects it names, never a scale.</summary>
/// <remarks>
/// <para>
/// A Multi pool: outside a toggle an entity holds one instance per immunity and definition granting it (GrantorId), plus
/// one per toggle holding one.
/// Every grant goes through Immunities, so a definition granting an immunity it has already granted extends its own instance
/// to the later deadline, while another definition adds an instance beside it (Instance), so each shows with its own time
/// left; a toggle's is an instance of its own under its key (Immunities.GrantHeld), taken back alone.
/// </para>
/// <para>
/// An expiring timer-wheel timer (IKeyedScheduledTimer), keyed by the immunity's id and instance: ImmunityExpirySystem removes it on
/// ExpiresAtFrame, and a permanent one (FrameDeadline.Never) is never scheduled. StatusEffectBits is the definition's,
/// copied at the grant so a status check reads no catalog; a definition is fixed for the session.
/// </para>
/// </remarks>
/// <param name="immunityId">The immunity's session-local id (ImmunityCatalog).</param>
/// <param name="statusEffectBits">The definition's ImmunityDefinition.StatusEffectBits.</param>
/// <param name="expiresAtFrame">The simulation frame it ends on, or FrameDeadline.Never.</param>
/// <param name="source">Who or what granted it.</param>
/// <param name="heldGrantKey">The key of the toggle holding it (EffectContext.HeldGrantKey), or NoHeldGrantKey. A held immunity never expires and is ended only by its toggle.</param>
/// <param name="instance">Which of the entity's unheld instances of this immunity it is (one per grantor), so each is a timer of its own; 0 for a held one.</param>
/// <param name="grantorId">The definition whose effect granted it, or the blueprint whose immunity it is.</param>
[DescribedComponent]
public partial struct ImmunityComponent(byte immunityId, uint statusEffectBits, uint expiresAtFrame, ActionSource source, uint heldGrantKey = ImmunityComponent.NoHeldGrantKey, byte instance = 0, Guid grantorId = default) : IKeyedScheduledTimer
{
    /// <summary>HeldGrantKey of an immunity no toggle holds.</summary>
    public const uint NoHeldGrantKey = 0;

    private uint _timerWheelMark;

    [ReadOnlyProperty]
    [PropertyMeaning(GamePropertyMeanings.ImmunityId)]
    public byte ImmunityId { get; init; } = immunityId;

    /// <summary>A bit per status effect the immunity stops (ImmunityDefinition.BitOf).</summary>
    [ReadOnlyProperty]
    public uint StatusEffectBits { get; init; } = statusEffectBits;

    /// <summary>The key of the toggle holding this immunity, or NoHeldGrantKey.</summary>
    [PropertyMeaning(GamePropertyMeanings.HeldGrantKey)]
    [ReadOnlyProperty]
    public uint HeldGrantKey { get; init; } = heldGrantKey;

    /// <summary>Which of the entity's unheld instances of this immunity it is: each definition granting it holds one of its own.</summary>
    [ReadOnlyProperty]
    public byte Instance { get; init; } = instance;

    /// <summary>FrameDeadline.Never means it never expires.</summary>
    [PropertyMeaning(ComponentPropertyMeaningNames.Frame)]
    public uint ExpiresAtFrame { get; set; } = expiresAtFrame;

    /// <summary>Who or what granted it; a later grant by the same grantor extends this instance and is credited here.</summary>
    public ActionSource Source { get; set; } = source;

    /// <summary>The definition that granted it -- an action, item, aura, terrain or blueprint -- which a second grant is matched by; Guid.Empty for one a toggle holds, which is known by its HeldGrantKey.</summary>
    [ReadOnlyProperty]
    public Guid GrantorId { get; init; } = grantorId;

    uint IScheduledTimer.NextTickFrame { readonly get => ExpiresAtFrame; set => ExpiresAtFrame = value; }

    /// <summary>The immunity's id and instance number for an unheld instance; a distinct negative key for each held one, which is never scheduled (it never expires) but must never be mistaken for an unheld one.</summary>
    readonly int IKeyedScheduledTimer.TimerKey => HeldGrantKey == NoHeldGrantKey
        ? (Instance << 8) | ImmunityId
        : -1 - (int)((HeldGrantKey << 8) | ImmunityId);

    uint IScheduledTimer.TimerWheelMark { readonly get => _timerWheelMark; set => _timerWheelMark = value; }
}
