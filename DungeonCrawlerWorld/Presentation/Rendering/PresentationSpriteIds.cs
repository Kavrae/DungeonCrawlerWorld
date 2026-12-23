using Game.Content;
using Game.Modules.Rarity;

namespace Presentation.Rendering;

/// <summary>The sprites the game's own interface draws, by their Guids in the Sprites table: menu commands, currencies, notification and map badges.</summary>
/// <remarks>Interface code names a sprite through one of these, never a Guid literal; what game content draws is named by the content (or BuiltInSpriteIds).</remarks>
public static class PresentationSpriteIds
{
    public static readonly Guid Inventory = new("14f16aff-7b07-8b74-91b0-9c11e4c1de45");

    public static readonly Guid AbilityScore = new("95230ed2-e8d0-8809-8d41-e8af7afa9fb1");

    /// <summary>The Actions window's menu command.</summary>
    public static readonly Guid Actions = new("8c254734-44ff-8f56-9501-f241f4a79957");

    public static readonly Guid AchievementCenter = new("92f0a46c-873e-8962-992c-806cacf8b3b9");

    public static readonly Guid Gold = new("addb6ce1-9b21-8632-b824-b1119a0f8c91");

    public static readonly Guid Credit = new("78cad99b-d174-8656-ab85-f42bd022f342");

    /// <summary>The badge on something that holds loot.</summary>
    public static readonly Guid LootBag = new("a794b4d9-9a01-8944-8795-b99812399e41");

    /// <summary>The wall torch as it hangs on a wall running along x (WallMounts); one along y takes the fixture's own sprite.</summary>
    public static readonly Guid WallTorchMirrored = new("1b2e9b56-5b5d-85ee-91a1-cf49d4ffe172");

    /// <summary>The frame around an icon for each rarity.</summary>
    public static readonly IReadOnlyDictionary<ItemRarity, Guid> RarityFrames = new Dictionary<ItemRarity, Guid>
    {
        [ItemRarity.Bronze] = new("0ece326e-1af0-84bd-bea2-f5fdf60c2c55"),
        [ItemRarity.Silver] = new("86215bd2-43cd-8f12-8650-4d298bd06d07"),
        [ItemRarity.Gold] = new("2e7c1fd0-d845-8454-9c31-aea7715d4cba"),
        [ItemRarity.Platinum] = new("ded7caae-436a-824d-8e1a-fe7df8458112"),
        [ItemRarity.Legendary] = new("476ac508-5305-8478-9080-3d402963d028"),
        [ItemRarity.Celestial] = new("e3443dfe-92cf-8b9e-b129-8449a4657e54"),
    };

    /// <summary>Every sprite the interface draws: the code users the Workshop lists for each.</summary>
    public static readonly IReadOnlyList<Guid> UsedByTheInterface = [Inventory, AbilityScore, Actions, AchievementCenter, Gold, Credit, LootBag, WallTorchMirrored, BuiltInSpriteIds.WallTorch, .. RarityFrames.Values];
}
