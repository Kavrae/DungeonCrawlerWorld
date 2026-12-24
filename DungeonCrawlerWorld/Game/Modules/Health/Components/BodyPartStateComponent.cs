using System.Runtime.CompilerServices;
using Engine.ECS.Properties;
using Engine.ECS.Systems;
using Game.Blueprints;

namespace Game.Modules.Health.Components;

/// <summary>What has happened to one entity's body parts: their current health, which are disabled, and how long each is locked out of regen.</summary>
/// <remarks>
/// The per-entity half of a body plan. The parts themselves -- name, type, vertical position,
/// maximum health, whether they are vital -- are BodyPartTemplates on the race definition, shared by
/// every creature of that race (see EntityBodyParts). Only what a fight changes lives here, and only
/// once something has: an untouched creature holds no component at all and reads as every part at
/// full health. That is what turned 167,937 per-part components (26 MB, 3,439 distinct values) into
/// one component for each creature that has actually been hurt.
///
/// Indexed by part id, which is the part's index in its entity's own template list, so the arrays
/// line up with EntityBodyParts' enumeration order. MaximumParts is two races at their own limit
/// (RaceFacet.MaximumBodyParts), so any two races' merged body fits.
/// </remarks>
[DescribedByHand(typeof(Game.ComponentProperties.BodyPartStateComponentPropertyAccess))]
public struct BodyPartStateComponent
{
    /// <summary>The most body parts one entity can have.</summary>
    public const int MaximumParts = 2 * RaceFacet.MaximumBodyParts;

    [InlineArray(MaximumParts)]
    private struct HealthValues
    {
        private float _element0;
    }

    [InlineArray(MaximumParts)]
    private struct FrameValues
    {
        private uint _element0;
    }

    private HealthValues _currentHealth;
    private FrameValues _regenLockedUntilFrame;
    private uint _disabled;

    /// <summary>What this entity's own maximums are multiplied by, on top of its body plan's: 1, unless it had simple health of its own when it gained its body (MaximumHealthShift.GrantRace).</summary>
    public float MaximumHealthScale { readonly get; set; }

    public readonly float CurrentHealthOf(int partId) => _currentHealth[partId];

    public void SetCurrentHealth(int partId, float value) => _currentHealth[partId] = value;

    public readonly bool IsDisabled(int partId) => (_disabled & Mask(partId)) != 0;

    /// <summary>Every disabled part as a bit per part id -- what selection reads instead of a view per part.</summary>
    public readonly uint DisabledMask => _disabled;

    public void SetDisabled(int partId, bool disabled)
    {
        if (disabled)
        {
            _disabled |= Mask(partId);
        }
        else
        {
            _disabled = _disabled & ~Mask(partId);
        }
    }

    public readonly uint RegenLockedUntilFrameOf(int partId) => _regenLockedUntilFrame[partId];

    public void SetRegenLockedUntilFrame(int partId, uint frame) => _regenLockedUntilFrame[partId] = frame;

    /// <summary>True while the part is still inside its regen lockout as of now.</summary>
    public readonly bool IsRegenLockedOut(int partId, long now) => !FrameDeadline.IsReached(_regenLockedUntilFrame[partId], now);

    private static uint Mask(int partId) => 1u << partId;
}
