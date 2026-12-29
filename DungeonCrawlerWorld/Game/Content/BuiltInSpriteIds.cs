namespace Game.Content;

/// <summary>The sprites game definitions and systems name, by their Guids in the Sprites table: blueprints' appearances, loot boxes and tomes.</summary>
/// <remarks>
/// Code names a sprite through one of these, never a Guid literal, until blueprints are content with sprite references of their own.
/// The Guids were derived from each sprite's name when the table was made (SpriteManifestEntry.IdFor) and are fixed since: renaming a
/// sprite changes nothing here.
/// </remarks>
public static class BuiltInSpriteIds
{
    public static readonly Guid Player = new("0c558fce-a767-86cb-bb23-96612f307a66");

    public static readonly Guid Goblin = new("a3047b38-0ab8-8ebb-9054-9ef4379cb190");

    public static readonly Guid Shrine = new("b4bd9941-f7dc-8df4-9d8a-4b909a78e597");

    public static readonly Guid AntiLiteracyShrine = new("7132a64c-ec44-87c6-8256-5f0dd68d1ea3");

    public static readonly Guid AntiMagicShrine = new("a4d4b595-6ec4-8d7b-9eaf-76995f306218");

    /// <summary>An item pile on the ground.</summary>
    public static readonly Guid LootBag = new("e84527ad-6ed5-452f-a311-23a12423c4e9");

    public static readonly Guid ShopStand = new("f131b4cb-6bf4-854a-98ea-82d2cdd8797a");

    /// <summary>The treasure chest, not opened yet.</summary>
    public static readonly Guid Chest = new("a59457fd-e517-86ea-8c06-9c24458b5028");

    /// <summary>The treasure chest once it has been opened.</summary>
    public static readonly Guid ChestOpen = new("499e9c82-1e56-8ed3-9034-3f7d91262675");

    /// <summary>A torch on a wall.</summary>
    public static readonly Guid WallTorch = new("c4ab53f4-c5db-86c5-bcce-b60015166102");

    /// <summary>A loot box of any type that names no sprite of its own; its rarity is the frame drawn around it, never another sprite or a tint.</summary>
    public static readonly Guid Lootbox = new("122a1799-befb-8ec1-8499-5dc6e25d5abc");

    /// <summary>Every tome, whatever spell it teaches.</summary>
    public static readonly Guid Tome = new("dd563e50-1c53-4346-bbf0-8b6632584992");

    /// <summary>Every tome lying on the ground.</summary>
    public static readonly Guid TomeOnTheGround = new("e8d6fdaf-a738-8c33-aaa7-a4413606453f");

    /// <summary>The sprites blueprints draw: the code users the Workshop lists for each, until blueprints are content.</summary>
    public static readonly IReadOnlyList<Guid> UsedByBlueprints = [Player, Goblin, Shrine, AntiLiteracyShrine, AntiMagicShrine, LootBag, ShopStand, Chest, ChestOpen, WallTorch];

    /// <summary>The sprites loot box types draw: the code users the Workshop lists for each.</summary>
    public static readonly IReadOnlyList<Guid> UsedByLootboxes = [Lootbox];

    /// <summary>The sprites tomes draw: the code users the Workshop lists for each.</summary>
    public static readonly IReadOnlyList<Guid> UsedByTomes = [Tome, TomeOnTheGround];
}
