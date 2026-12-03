using Engine.Content;
using Game.Modules.Lootboxes;

namespace Game.Content;

/// <summary>The colour names the game's formatted text can use, as in "[color=Fire]fire[/color]".</summary>
/// <remarks>What a name looks like is Presentation's (GameTextColors). Every damage type's last segment and every loot box rarity's name is one too.</remarks>
public static class GameTextColorNames
{
    public const string Fire = nameof(Fire);
    public const string Poison = nameof(Poison);
    public const string Energy = nameof(Energy);

    /// <summary>Magic that is no element: a spell's damage with no Damage type.</summary>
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

    public static IReadOnlyList<string> All { get; } = [Fire, Poison, Energy, Magic, Health, Mana, Positive, Negative, Emphasis, .. Enum.GetNames<LootboxRarity>()];

    internal static void Declare(ContentTypeDeclarations contentTypes)
    {
        foreach (var name in All)
        {
            contentTypes.DeclareTextColor(name);
        }
    }
}
