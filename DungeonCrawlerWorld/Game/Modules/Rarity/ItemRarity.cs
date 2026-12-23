namespace Game.Modules.Rarity;

/// <summary>How rare something is, from the most common to the rarest: an item's, or the loot box that granted it.</summary>
/// <remarks>The members' order is the rarity order, and their names are text colour names (GameTextColorNames).</remarks>
public enum ItemRarity : byte
{
    Bronze,
    Silver,
    Gold,
    Platinum,
    Legendary,
    Celestial
}
