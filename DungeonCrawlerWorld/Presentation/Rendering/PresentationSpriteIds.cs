namespace Presentation.Rendering;

/// <summary>The sprites the game's own interface draws, by their Guids in the Sprites table: menu commands, currencies, notification and map badges, the shadows under what flies.</summary>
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

    /// <summary>The linked set drawn under whatever flies, by its Cardinal mask.</summary>
    public static readonly Guid Shadows = new("a65bc6c3-81f4-8fef-b92a-aef258ad2fe8");

    /// <summary>Every sprite the interface draws: the code users the Workshop lists for each.</summary>
    public static readonly IReadOnlyList<Guid> UsedByTheInterface = [Inventory, AbilityScore, Actions, AchievementCenter, Gold, Credit, LootBag, Shadows];
}
