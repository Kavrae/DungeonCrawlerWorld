namespace Game.Modules.Immunity;

/// <summary>The Guids of the immunities in the master manifest's Immunities table: the ones built-in blueprints, actions and items grant.</summary>
public static class BuiltInImmunityIds
{
    /// <summary>Every physical damage type: Slashing, Piercing and Blunt.</summary>
    public static readonly Guid Physical = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000401");

    /// <summary>Fire damage and Burning.</summary>
    public static readonly Guid Fire = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000402");

    /// <summary>Poison damage and Poison.</summary>
    public static readonly Guid Poison = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000403");

    /// <summary>Lightning damage and Paralysis.</summary>
    public static readonly Guid Electrical = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000404");

    /// <summary>Energy damage.</summary>
    public static readonly Guid Energy = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000405");
}
