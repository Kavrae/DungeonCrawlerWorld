using Game.Content;
using Game.Modules.Lootboxes;
using Microsoft.Xna.Framework;
using Presentation.UI.Chrome;
using Presentation.UI.Details;

namespace Presentation.UI.ColorPalettes;

/// <summary>What each of the game's text colour names (GameTextColorNames) looks like, on the game windows' dark panels.</summary>
public static class GameTextColors
{
    public static IReadOnlyDictionary<string, Color> ByName { get; } = BuildByName();

    private static Dictionary<string, Color> BuildByName()
    {
        var colorsByName = new Dictionary<string, Color>(StringComparer.Ordinal)
        {
            [GameTextColorNames.Fire] = new Color(255, 130, 70),
            [GameTextColorNames.Poison] = new Color(170, 220, 60),
            [GameTextColorNames.Energy] = new Color(255, 225, 80),
            [GameTextColorNames.Lightning] = new Color(255, 225, 80),
            [GameTextColorNames.Blast] = new Color(255, 240, 168),
            [GameTextColorNames.Magic] = new Color(195, 160, 255),
            [GameTextColorNames.Health] = HealthBarPalette.TextColor,
            [GameTextColorNames.Mana] = ManaBarPalette.TextColor,
            [GameTextColorNames.Positive] = ActivatableDetailsSections.BuffColor,
            [GameTextColorNames.Negative] = ActivatableDetailsSections.DebuffColor,
            [GameTextColorNames.Emphasis] = new Color(255, 235, 150),
        };

        foreach (var rarity in Enum.GetValues<LootboxRarity>())
        {
            colorsByName.Add(rarity.ToString(), LootboxChrome.RarityColor(rarity));
        }

        return colorsByName;
    }
}
