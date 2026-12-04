using Engine.Content;
using Game.Modules.Lootboxes;

namespace Game.Content;

/// <summary>The colour names the game's formatted text can use, as in "[color=Fire]fire[/color]".</summary>
/// <remarks>What a name looks like is Presentation's (GameTextColors). Every damage type but Physical has one by its name, and every loot box rarity too.</remarks>
public static class GameTextColorNames
{
    public const string Fire = nameof(Fire);
    public const string Poison = nameof(Poison);
    public const string Energy = nameof(Energy);

    /// <summary>Lightning damage.</summary>
    public const string Lightning = nameof(Lightning);

    /// <summary>Blast damage: the force of an explosion.</summary>
    public const string Blast = nameof(Blast);

    /// <summary>Magic damage (Damage.Magic).</summary>
    public const string Magic = nameof(Magic);

    /// <summary>Health and healing.</summary>
    public const string Health = nameof(Health);

    public const string Mana = nameof(Mana);

    /// <summary>Something to the reader's advantage.</summary>
    public const string Positive = nameof(Positive);

    /// <summary>Something against the reader.</summary>
    public const string Negative = nameof(Negative);

    /// <summary>Something worth noticing, good or bad.</summary>
    public const string Emphasis = nameof(Emphasis);

    public static IReadOnlyList<string> All { get; } = [Fire, Poison, Energy, Lightning, Blast, Magic, Health, Mana, Positive, Negative, Emphasis, .. Enum.GetNames<LootboxRarity>()];

    internal static void Declare(ContentTypeDeclarations contentTypes)
    {
        foreach (var name in All)
        {
            contentTypes.DeclareTextColor(name);
        }
    }
}
