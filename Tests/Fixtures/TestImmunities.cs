using Engine.ECS.Components;
using Engine.ECS.Systems;
using Game.Modules.Immunity;
using Game.Modules.Immunity.Components;
using Game.World;

namespace Tests.Fixtures;

/// <summary>Granting a built-in immunity (BuiltInImmunityIds) on a bare ComponentManager, through the built-in catalog (TestContent.Immunities).</summary>
internal static class TestImmunities
{
    public static ImmunityCatalog Catalog => TestContent.Immunities;

    /// <summary>The definition every grant here is made by, so granting an immunity again renews it.</summary>
    public static readonly Guid GrantorId = new("00000000-0000-0000-0000-0000000000a7");

    /// <summary>immunityGuid for good, credited to Admin.</summary>
    public static void GrantPermanent(ComponentManager componentManager, int entityId, Guid immunityGuid) =>
        Immunities.GrantPermanent(componentManager.GetMultiPool<ImmunityComponent>(), Catalog, entityId, Catalog.GetId(immunityGuid), ActionSource.Admin, GrantorId);

    /// <summary>immunityGuid until expiresAtFrame, credited to Admin.</summary>
    public static void Grant(ComponentManager componentManager, int entityId, Guid immunityGuid, uint expiresAtFrame) =>
        Immunities.Grant(componentManager.GetMultiPool<ImmunityComponent>(), Catalog, entityId, Catalog.GetId(immunityGuid), expiresAtFrame, ActionSource.Admin, GrantorId);

    /// <summary>The ImmunityComponent a permanent grant of immunityGuid adds.</summary>
    public static ImmunityComponent Permanent(Guid immunityGuid) => Component(immunityGuid, FrameDeadline.Never);

    /// <summary>The ImmunityComponent a grant of immunityGuid until expiresAtFrame adds.</summary>
    public static ImmunityComponent Component(Guid immunityGuid, uint expiresAtFrame)
    {
        var immunityId = Catalog.GetId(immunityGuid);
        return new ImmunityComponent(immunityId, Catalog.Get(immunityId).StatusEffectBits, expiresAtFrame, ActionSource.Admin, grantorId: GrantorId);
    }

    /// <summary>The damage immunities over componentManager's pool and the built-in catalog.</summary>
    public static DamageImmunities DamageImmunitiesOf(ComponentManager componentManager) => new(componentManager.GetMultiPool<ImmunityComponent>(), Catalog);
}
