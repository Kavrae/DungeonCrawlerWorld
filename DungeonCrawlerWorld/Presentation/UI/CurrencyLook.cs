using Game.Modules.Currency;
using Microsoft.Xna.Framework;
using Presentation.Rendering;

namespace Presentation.UI;

/// <summary>How a currency is named and drawn wherever it appears: its sprite, and the letter and colour that stand in for a missing one.</summary>
public readonly record struct CurrencyLook(string Label, Guid SpriteId, string Glyph, Color GlyphColor)
{
    public static readonly CurrencyLook Gold = new("Gold", PresentationSpriteIds.Gold, "G", Color.Gold);

    public static readonly CurrencyLook Credits = new("Credits", PresentationSpriteIds.Credit, "C", Color.LightBlue);

    public static CurrencyLook Of(CurrencyType type) => type switch
    {
        CurrencyType.Gold => Gold,
        CurrencyType.Credits => Credits,
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };
}
