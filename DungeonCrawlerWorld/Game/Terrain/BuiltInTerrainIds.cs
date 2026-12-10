namespace Game.Terrain;

/// <summary>The Guids of the terrain in the master manifest's Terrain table: the ones world generation, the admin commands and the Workshop's previews lay.</summary>
/// <remarks>In ContentGuid.FileOrder they come in the order below, which is the order the registry gives them ids in.</remarks>
public static class BuiltInTerrainIds
{
    public static readonly Guid StoneFloor = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000501");

    public static readonly Guid Dirt = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000502");

    public static readonly Guid Grass = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000503");

    /// <summary>Burns and scorches the feet of whatever stands on it, and radiates Lava's aura.</summary>
    public static readonly Guid Lava = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000504");

    /// <summary>A structure: it stands on a MapLayer over stone floor, so it keeps the floor's background.</summary>
    public static readonly Guid StoneWall = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000505");

    /// <summary>Blesses whatever stands on it against damage, and radiates Holy Ground's healing aura.</summary>
    public static readonly Guid HolyGround = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000506");
}
