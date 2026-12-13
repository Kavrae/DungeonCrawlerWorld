using Game.Modules.Lootboxes;

namespace Game.Content;

/// <summary>The sprites game definitions and systems name, by their Guids in the Sprites table: blueprints' appearances and loot boxes.</summary>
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
    public static readonly Guid LootBag = new("a794b4d9-9a01-8944-8795-b99812399e41");

    public static readonly Guid ShopStand = new("f131b4cb-6bf4-854a-98ea-82d2cdd8797a");

    /// <summary>The treasure chest.</summary>
    public static readonly Guid Chest = new("14f16aff-7b07-8b74-91b0-9c11e4c1de45");

    public static readonly Guid BronzeLootbox = new("4661d8b7-8e55-818a-868a-580e03723b9e");

    public static readonly Guid SilverLootbox = new("122a1799-befb-8ec1-8499-5dc6e25d5abc");

    public static readonly Guid GoldLootbox = new("66206bd2-2422-8648-9982-4e37134fd20e");

    public static readonly Guid PlatinumLootbox = new("b0b644e5-653b-8657-a9f2-cfe552ffccc0");

    public static readonly Guid LegendaryLootbox = new("8d0b2480-9554-889d-9796-94bb24c64100");

    public static readonly Guid CelestialLootbox = new("54eebe3c-9343-8d9e-ad46-e56037814a07");

    /// <summary>The default loot box type's sprite for each rarity, each a tinted sprite of its own.</summary>
    public static IReadOnlyDictionary<LootboxRarity, Guid> Lootboxes { get; } = new Dictionary<LootboxRarity, Guid>
    {
        [LootboxRarity.Bronze] = BronzeLootbox,
        [LootboxRarity.Silver] = SilverLootbox,
        [LootboxRarity.Gold] = GoldLootbox,
        [LootboxRarity.Platinum] = PlatinumLootbox,
        [LootboxRarity.Legendary] = LegendaryLootbox,
        [LootboxRarity.Celestial] = CelestialLootbox,
    };

    /// <summary>The sprites blueprints draw: the code users the Workshop lists for each, until blueprints are content.</summary>
    public static readonly IReadOnlyList<Guid> UsedByBlueprints = [Player, Goblin, Shrine, AntiLiteracyShrine, AntiMagicShrine, LootBag, ShopStand, Chest];

    /// <summary>The sprites the default loot box type draws, one per rarity: the code users the Workshop lists for each.</summary>
    public static readonly IReadOnlyList<Guid> UsedByLootboxes = [BronzeLootbox, SilverLootbox, GoldLootbox, PlatinumLootbox, LegendaryLootbox, CelestialLootbox];
}
