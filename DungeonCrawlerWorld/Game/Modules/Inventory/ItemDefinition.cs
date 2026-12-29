using Engine.Tags;
using Game.Effects;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Rarity;
using Microsoft.Xna.Framework;

namespace Game.Modules.Inventory;

/// <summary>Represents the definition of an item in the game.</summary>
/// <param name="Id">The unique identifier for the item.</param>
/// <param name="Name">The name of the item.</param>
/// <param name="SpriteId">The name of the sprite representing the item. Falls back to the Glyph if not provided.</param>
/// <param name="Glyph">The fallback character used to represent the item in the UI.</param>
/// <param name="GlyphColor">The color of the item's glyph.</param>
/// <param name="Tags">The item's own tags; its activator's implied tags are added to them.</param>
/// <param name="Effects">An optional list of effects triggered by the item; one that holds a spell has its spell's, whatever is passed (ISpellHoldingActivator).</param>
/// <param name="Description">The full description of the item.</param>
/// <param name="Summary">A brief summary of the item.</param>
/// <param name="Activator">The optional activator type for the item that determines how the effects are activated, if any.</param>
/// <param name="GoldValue">The item's base worth in Gold -- what a shop's buy/sell price is computed from (see Game/Modules/Shops/ShopActions.cs), and shown in the item details window. Not itself a price; a shop applies its own buy/sell multiplier on top.</param>
/// <param name="MaximumShopStock">The stock level at which a shop's overstock price curve bottoms out (see Game/Modules/Shops/ShopStockPricing.cs). Null falls back to ShopStockPricing.DefaultMaximumShopStock (999), which covers most items -- only a handful of rare/heavy items need a lower override.</param>
/// <param name="Contents">What the item grants when it's opened; null for an item that isn't opened.</param>
/// <param name="CanTrade">False for an item that never leaves its owner's inventory: it can't be traded, looted, sold, bought, dropped or destroyed (a loot box). See InventoryActions.MoveUnits.</param>
/// <param name="Toggle">Set exactly when Activator is a ToggleItemActivator: what the item holds, takes and does as a toggle.</param>
/// <remarks>Max stack size is not an item property -- every item stack shares whichever entity holds it own cap instead (see InventoryActions.GetEffectiveMaxStackSize/MaxStackSizeComponent), uniformly across every item that entity carries.</remarks>
/// <cleanupVersion>1</cleanupVersion>
public sealed record ItemDefinition(
    Guid Id,
    string Name,
    Guid? SpriteId,
    string Glyph,
    Color GlyphColor,
    GameplayTagSet Tags,
    IReadOnlyList<Effect> Effects,
    string Description = "",
    string Summary = "",
    IActionActivator? Activator = null,
    int GoldValue = 0,
    int? MaximumShopStock = null,
    IItemContents? Contents = null,
    bool CanTrade = true,
    ToggleSpec? Toggle = null)
    : ActivatableDefinition(Id, Name, SpriteId, Glyph, GlyphColor, (Activator is null ? Tags : Tags.Union(Activator.ImpliedTags)).Union(EffectEntries.ImpliedTagsOf(Effects)), Effects, Description, Summary, Toggle)
{
    /// <summary>The item's effects; one that holds a spell always has its spell's (ISpellHoldingActivator), read from the activator it holds now, so a copy with another applies that one's spell.</summary>
    public override IReadOnlyList<Effect> Effects
    {
        get => Activator is ISpellHoldingActivator holder ? holder.Spell.Effects : base.Effects;
        init => base.Effects = value;
    }

    /// <summary>The sprite it is drawn as while it lies on the ground; null draws SpriteId, its icon, there too.</summary>
    public Guid? MapSpriteId { get; init; }

    /// <summary>The rarity its icon is framed for; null for none. Set by the feature that makes the item (only loot boxes today); it isn't in the Items table.</summary>
    public ItemRarity? Rarity { get; init; }

    public override GameplayTagSet DeclaredTags { get; } = Tags;

    public override IActionActivator? ActivatorOrNone => Activator;
}
