using Game.Modules.Rarity;
using Microsoft.Xna.Framework;

namespace Presentation.UI.Chrome;

/// <summary>The colours that identify each rarity.</summary>
public static class RarityChrome
{
    /// <summary>The colour of rarity in text and chrome -- a loot box results header's text, for one -- and of the outline drawn for its frame when the frame's sprite can't be (RarityFrameRenderer).</summary>
    /// <remarks>The frame sprites are coloured to match these by choice, not by rule.</remarks>
    public static Color ColorOf(ItemRarity rarity) => rarity switch
    {
        ItemRarity.Bronze => new Color(205, 127, 50),
        ItemRarity.Silver => new Color(192, 192, 192),
        ItemRarity.Gold => new Color(255, 215, 0),
        ItemRarity.Platinum => new Color(160, 230, 225),
        ItemRarity.Legendary => new Color(255, 128, 0),
        ItemRarity.Celestial => new Color(190, 140, 255),
        _ => Color.White,
    };
}
