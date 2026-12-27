using Game.Content;
using Game.Modules.Rarity;

namespace Presentation.Rendering;

/// <summary>The sprites the game's own interface draws, by their Guids in the Sprites table: menu commands, currencies, notification and map badges, damage types, status effects, stat modifiers.</summary>
/// <remarks>Interface code names a sprite through one of these, never a Guid literal; what game content draws is named by the content (or BuiltInSpriteIds).</remarks>
public static class PresentationSpriteIds
{
    /// <summary>The Health window's menu command.</summary>
    public static readonly Guid Health = new("6b9e73f8-e6be-4feb-a633-76518529372a");

    /// <summary>The menu command that switches between Target and Ground targeting.</summary>
    public static readonly Guid TargetingMode = new("63610822-ee95-437e-9baa-5ca599c35cdd");

    public static readonly Guid Inventory = new("14f16aff-7b07-8b74-91b0-9c11e4c1de45");

    public static readonly Guid AbilityScore = new("95230ed2-e8d0-8809-8d41-e8af7afa9fb1");

    /// <summary>The Actions window's menu command.</summary>
    public static readonly Guid Actions = new("67bb5f47-e545-4b16-bf87-25d5e8e63bdb");

    public static readonly Guid AchievementCenter = new("92f0a46c-873e-8962-992c-806cacf8b3b9");

    public static readonly Guid Gold = new("addb6ce1-9b21-8632-b824-b1119a0f8c91");

    public static readonly Guid Credit = new("78cad99b-d174-8656-ab85-f42bd022f342");

    /// <summary>The badge on something that holds loot.</summary>
    public static readonly Guid LootBag = new("a794b4d9-9a01-8944-8795-b99812399e41");

    /// <summary>The wall torch as it hangs on a wall running along x (WallMounts); one along y takes the fixture's own sprite.</summary>
    public static readonly Guid WallTorchMirrored = new("1b2e9b56-5b5d-85ee-91a1-cf49d4ffe172");

    /// <summary>Physical damage and every kind of it.</summary>
    public static readonly Guid PhysicalDamage = new("1ea9881d-62ae-4e82-9e3c-4b4c26ceddff");

    public static readonly Guid MagicDamage = new("e0745316-95d2-48d0-a20a-84a89fa04d3d");

    public static readonly Guid LightningDamage = new("c1f4eee5-ddbc-4e32-a6b8-a847433b58d2");

    public static readonly Guid EnergyDamage = new("7711e46d-7af5-4634-a258-e22a53d0741d");

    /// <summary>Fire damage, and Burning.</summary>
    public static readonly Guid FireDamage = new("462326ec-7037-4e3a-9f04-f2717a807a09");

    /// <summary>Toxic damage, and Poison.</summary>
    public static readonly Guid ToxicDamage = new("13139eb8-0f06-4526-9c03-b02cea4c3d27");

    public static readonly Guid BlastDamage = new("b36fed8b-39d1-4f1a-94e9-a6c9190df89f");

    public static readonly Guid Paralysis = new("e462956d-08c4-4af7-b512-d60c355d556b");

    /// <summary>A modifier of the damage something deals.</summary>
    public static readonly Guid DamageDealtModifier = new("298fd797-68ac-4f2a-9017-7e77f9454403");

    /// <summary>A modifier of the damage something takes.</summary>
    public static readonly Guid DamageTakenModifier = new("234baf29-cf74-42a0-97de-5bc573d69c60");

    public static readonly Guid MovementSpeedModifier = new("8306b460-474a-4786-b637-a8663af88b5c");

    /// <summary>A modifier of how long buffs or debuffs last.</summary>
    public static readonly Guid EffectDurationModifier = new("4c536836-5ffc-43e0-876e-485648718232");

    /// <summary>A modifier of maximum health, healing or health drains.</summary>
    public static readonly Guid HealthModifier = new("2f2e1566-b4a6-445c-9252-53b2de1470d0");

    /// <summary>A modifier of maximum mana, mana restored or mana costs.</summary>
    public static readonly Guid ManaModifier = new("bab3002c-67b5-4c12-ac62-50c9d46bf0fb");

    /// <summary>A modifier of the action lock.</summary>
    public static readonly Guid ActionSpeedModifier = new("18f98103-0de2-431f-9b0f-f5e26bb10151");

    public static readonly Guid AbilityScoreModifier = new("0ca25d22-d592-456e-af49-d3719e23d00b");

    public static readonly Guid StatusStacksModifier = new("ad816f71-a824-40ed-870e-b2a45e840cdb");

    /// <summary>A modifier of an aura's power or size.</summary>
    public static readonly Guid AuraModifier = new("e96b3399-bf33-42a4-9bd2-5624fc2e8be3");

    public static readonly Guid CautionModifier = new("cae113ce-2c01-46e2-b1e2-c0d336dc4bb4");

    public static readonly Guid AggressionModifier = new("f167eb3a-1cb3-4f2e-8cc5-198f50273f42");

    public static readonly Guid CriticalHitModifier = new("a772006b-5c40-4486-a080-21af0d040046");

    public static readonly Guid ProcChanceModifier = new("095c5086-131b-4a70-ba9a-b3579d758d18");

    /// <summary>The empty shield drawn around what an immunity stops.</summary>
    public static readonly Guid ImmunityShield = new("17718dbb-f10f-404a-bf99-88b2d57d3af0");

    /// <summary>The size of something Tiny, in an inspected entity's characteristic row.</summary>
    public static readonly Guid TinySize = new("099d4cb6-0b6a-45fe-af2c-0d547fbb0161");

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
    public static readonly IReadOnlyList<Guid> UsedByTheInterface = [Health, TargetingMode, Inventory, AbilityScore, Actions, AchievementCenter, Gold, Credit, LootBag, WallTorchMirrored, BuiltInSpriteIds.WallTorch, PhysicalDamage, MagicDamage, LightningDamage, EnergyDamage, FireDamage, ToxicDamage, BlastDamage, DamageDealtModifier, DamageTakenModifier, MovementSpeedModifier, EffectDurationModifier, HealthModifier, ManaModifier, ActionSpeedModifier, AbilityScoreModifier, StatusStacksModifier, AuraModifier, CautionModifier, AggressionModifier, CriticalHitModifier, ProcChanceModifier, Paralysis, ImmunityShield, TinySize, .. RarityFrames.Values];
}
