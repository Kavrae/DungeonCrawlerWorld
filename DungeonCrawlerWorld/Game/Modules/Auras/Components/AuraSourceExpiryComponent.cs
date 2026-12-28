using Engine.ECS.Components;
using Engine.ECS.Properties;

namespace Game.Modules.Auras.Components;

/// <summary>When an entity's timed source of one aura ends (AuraSourceGrant with a duration), removed by AuraSourceExpirySystem on that frame.</summary>
/// <remarks>
/// A scheduled timer whose one firing is the expiry. Multi pool: an entity can hold timed sources of several auras, each ending
/// in its own time, and never two expiries for one aura (AuraSourceEffects.ExpireAt).
/// </remarks>
/// <param name="auraId">The session-local id (AuraCatalog) of the aura whose source expires.</param>
/// <param name="expiresAtFrame">The simulation frame the aura source is revoked on.</param>
[DescribedComponent]
public partial struct AuraSourceExpiryComponent(byte auraId, uint expiresAtFrame) : IKeyedScheduledTimer
{
    private uint _timerWheelMark;

    [ReadOnlyProperty]
    [PropertyMeaning(GamePropertyMeanings.AuraId)]
    public byte AuraId { get; init; } = auraId;

    /// <summary>The simulation frame the aura source is revoked on.</summary>
    [PropertyMeaning(ComponentPropertyMeaningNames.Frame)]
    public uint ExpiresAtFrame { get; set; } = expiresAtFrame;

    readonly int IKeyedScheduledTimer.TimerKey => AuraId;

    uint IScheduledTimer.NextTickFrame { readonly get => ExpiresAtFrame; set => ExpiresAtFrame = value; }

    uint IScheduledTimer.TimerWheelMark { readonly get => _timerWheelMark; set => _timerWheelMark = value; }
}
