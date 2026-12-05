using Engine.Tags;
using Engine.Text;
using Game.Modules.Immunity;
using Game.Modules.Inventory;
using Game.Modules.StatModifiers;
using Game.Modules.StatusEffects;
using Game.Views;
using Game.World;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI;

/// <summary>A tooltip's three parts: its title, its body and the rows under the body.</summary>
public readonly record struct HeldEffectTooltipContent(FormattedText Title, FormattedText Body, IReadOnlyList<TooltipRow> Rows);

/// <summary>The tooltip of a status effect, modifier, immunity or the potion cooldown something holds, the same wherever it is shown (a Health window row, a HUD icon): its row's words as the title, then what it does, its time left, an empty line, and where it came from.</summary>
/// <remarks>The title is the row without its duration ("5 ☠ Poison", "+2 🗡 Damage", "🔥 Fire Immunity"), written by the same EffectFormatting call, so the two never differ. A grant's line in Item Details and Action Details is titled by the effect's name (TitleOfStatusEffect, TitleOfModifier) over the same description (ItemComparisonStatExtraction).</remarks>
internal static class HeldEffectTooltip
{
    /// <summary>Everything a held status effect's tooltip is built from, as its cache key: the entity holding it, the source, the effect with no duration, the remaining duration as shown (whole seconds, so it is rebuilt once a second) and whether the source is the entity itself.</summary>
    public readonly record struct StatusEffectKey(int EntityId, ActionSource Source, HealthWindow.StatusEffectRow Effect, int? RemainingSeconds, bool IsOwnSource);

    /// <summary>The tooltip's key for effectType on entityId as of now. False when the effect isn't active or records no source.</summary>
    public static bool TryDescribeStatusEffect(StatusEffectDisplayRegistry statusEffectDisplays, ActionSourceNaming actionSourceNaming, int entityId, StatusEffectType effectType, long now, out StatusEffectKey key)
    {
        if (!statusEffectDisplays.TryGet(effectType, out var display)
            || display.GetStackCount(entityId) <= 0
            || display.GetSource(entityId) is not { } source)
        {
            key = default;
            return false;
        }

        var effect = HealthWindow.StatusEffectRowOf(display, effectType, entityId, now) with { RemainingSeconds = null };
        key = new StatusEffectKey(entityId, source, effect, ModifierDisplayFormatting.RemainingSecondsShown(display.GetRemainingDurationFrames(entityId, now)), actionSourceNaming.IsOwnSource(source, entityId));
        return true;
    }

    /// <summary>A held status effect's tooltip: its row as the title ("5 ☠ Poison"), what it does, its time left, then its source.</summary>
    public static HeldEffectTooltipContent StatusEffect(StatusEffectKey key, ActionSourceNaming actionSourceNaming) =>
        new(HealthWindow.FormatStatusEffectRow(key.Effect),
            BodyBeforeSources(EffectFormatting.DescribeStatusEffect(key.Effect.Type), key.RemainingSeconds),
            ModifierDisplayFormatting.SourceRows(actionSourceNaming, key.Source, key.EntityId));

    /// <summary>A held modifier's tooltip: its row as the title ("+2 🗡 Damage"), what it does, its time left, then its source.</summary>
    public static HeldEffectTooltipContent Modifier(HealthWindow.ModifierRow modifier, int entityId, int? remainingSeconds, ActionSourceNaming actionSourceNaming, EffectTextNames names) =>
        new(HealthWindow.FormatModifierRow(modifier with { RemainingSeconds = null }, names),
            BodyBeforeSources(EffectFormatting.DescribeModifier(modifier.Target, modifier.Magnitude, modifier.ConditionTag, names), remainingSeconds),
            ModifierDisplayFormatting.SourceRows(actionSourceNaming, modifier.Source, entityId));

    /// <summary>The tooltip of modifiers sharing a HUD icon (one target, operation, condition and polarity, from any source): a lone one's is its Health window row's (Modifier); several are titled by their name ("🛡 Fire Resist"), then what they do, an empty line, and a row per source with its own amount and time left ("Holy Ground", "+2 (12s)").</summary>
    public static HeldEffectTooltipContent ModifierGroup(IReadOnlyList<HealthWindow.ModifierRow> members, int entityId, ActionSourceNaming actionSourceNaming, EffectTextNames names)
    {
        var first = members[0];
        if (members.Count == 1)
        {
            return Modifier(first, entityId, ModifierDisplayFormatting.RemainingSecondsShown(first.RemainingDurationFrames), actionSourceNaming, names);
        }

        var rows = new List<TooltipRow>(members.Count);
        foreach (var member in members)
        {
            var amount = EffectFormatting.ModifierAmountOf(member.Target, member.Operation, member.Magnitude);
            var remaining = ModifierDisplayFormatting.FormatDuration(member.RemainingDurationFrames);
            rows.Add(new TooltipRow(actionSourceNaming.Describe(member.Source, entityId), $"{amount} ({remaining})", WindowPalette.TitleTextColor));
        }

        return new(TitleOfModifier(first.Target, first.Operation, first.Magnitude, first.ConditionTag, names),
            ModifierDisplayFormatting.BeforeSourceRows(new FormattedTextBuilder().Append(EffectFormatting.DescribeModifier(first.Target, first.Magnitude, first.ConditionTag, names))).Build(),
            rows);
    }

    /// <summary>A held immunity's tooltip: its row as the title ("🔥 Fire Immunity"), what it stops, the time its longest-lasting instance has left, then a row per source holding it with that instance's own time left.</summary>
    public static HeldEffectTooltipContent Immunity(ImmunityDefinition immunity, int? remainingSeconds, IReadOnlyList<TooltipRow> sourceRows, EffectTextNames names) =>
        new(EffectFormatting.FormatImmunity(immunity), BodyBeforeSources(EffectFormatting.DescribeImmunity(immunity, names), remainingSeconds), sourceRows);

    /// <summary>The potion cooldown's tooltip: its row as the title ("Potion Cooldown"), what it means and its time left. It has no source.</summary>
    public static HeldEffectTooltipContent PotionCooldown(ItemCatalog itemCatalog, int remainingSeconds) =>
        new(HealthWindow.FormatPotionCooldown(itemCatalog),
            new FormattedTextBuilder().Append(PotionCooldownDescription).Append($"\n{ModifierDisplayFormatting.FormatRemainingSeconds(remainingSeconds)}").Build(),
            []);

    /// <summary>What the potion cooldown means, under its title.</summary>
    public const string PotionCooldownDescription = "Time until potions are safe to drink again. Drinking one sooner risks poison.";

    private static FormattedText BodyBeforeSources(FormattedText description, int? remainingSeconds) =>
        ModifierDisplayFormatting.BeforeSourceRows(new FormattedTextBuilder()
            .Append(description)
            .Append($"\n{ModifierDisplayFormatting.FormatRemainingSeconds(remainingSeconds)}")).Build();

    /// <summary>"🔥 Burning": the status effect's name as every view writes it (EffectFormatting.AppendStatusEffectName).</summary>
    public static FormattedText TitleOfStatusEffect(StatusEffectType effectType) =>
        EffectFormatting.AppendStatusEffectName(new FormattedTextBuilder(), effectType, isBold: true).Build();

    /// <summary>"🛡 Fire Resist", "🗡 Damage": a modifier's line without its amount -- its icon's glyph and name (EffectFormatting.ModifierNameOf), in its keyword's colour.</summary>
    public static FormattedText TitleOfModifier(StatModifierTarget target, StatModifierOperation operation, float magnitude, GameplayTag conditionTag, EffectTextNames names)
    {
        var (name, colorName) = EffectFormatting.ModifierNameOf(target, operation, magnitude, conditionTag, names);
        var style = EffectKeywords.Style(colorName);
        return new FormattedTextBuilder()
            .Append($"{HeldEffectIcons.Modifier(target, StatModifierPolarity.Buff, conditionTag).Glyph} ", style with { Emphasis = TextEmphasis.None })
            .Append(name, style)
            .Build();
    }

    /// <summary>"🔥 Fire Damage": a damage type's glyph and name, as a hit's line for it marks it, in its colour.</summary>
    public static FormattedText TitleOfDamageType(GameplayTag damageType, EffectTextNames names)
    {
        var style = EffectKeywords.Style(EffectKeywords.DamageTypeColorOf(damageType));
        return new FormattedTextBuilder()
            .Append($"{HeldEffectIcons.DamageType(damageType).Glyph} ", style with { Emphasis = TextEmphasis.None })
            .Append($"{names.DisplayNameOf(damageType)} Damage", style)
            .Build();
    }

    /// <summary>"🔥 Fire Immunity", as its line names it.</summary>
    public static FormattedText TitleOfImmunity(ImmunityDefinition immunity) => EffectFormatting.FormatImmunity(immunity);
}
