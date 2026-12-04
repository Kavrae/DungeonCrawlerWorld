using Engine.Tags;
using Engine.Text;
using Game;
using Game.Content;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Actions.Effects;
using Game.Modules.Auras;
using Game.Modules.Immunity;
using Game.Modules.StatModifiers;
using Game.Modules.StatusEffects;
using Game.Tags;

namespace Presentation.UI;

/// <summary>One short line per IEffectEntry: the one place an effect entry becomes text a player reads.</summary>
/// <remarks>
/// Every built-in entry has a case; the type name is only a fallback for one that doesn't, and
/// EffectFormattingTests fails while any built-in content reaches it. A line says what the entry does in as few words
/// as it can ("12-16 damage", "+5 Burning (10s)"): its keyword bold in its colour (EffectKeywords), the rest plain, a
/// duration last in brackets. Both modes word a line the same; AdvancedQualifiers gives the lines Item Details shows
/// under it in advanced mode ("Locked Duration"). ChainedEffect is the only recursive case: its trigger chance and every
/// nested entry, on the one line every entry gets.
/// </remarks>
public static class EffectFormatting
{
    public static FormattedText FormatEntry(IEffectEntry entry, in EffectTextContext context)
    {
        var amounts = new Amounts(context.Previews?.GetValueOrDefault(entry));
        var names = context.Names;
        return entry switch
        {
            DirectDamage damage => FormatDirectDamage(damage, names, amounts),
            DirectHeal heal => FormatDirectHeal(heal, amounts),
            DirectManaRestore mana => Line($"{amounts.Of(EffectAmount.ManaRestoredFraction, mana.Fraction):P0} ", "Mana", GameTextColorNames.Mana),
            ManaDrain drain => Line("", "Mana", GameTextColorNames.Mana, $" Drain {FormatAmount(amounts.Of(EffectAmount.ResourceDrained, drain.Amount))}"),
            HealthDrain drain => Line("", "Health", GameTextColorNames.Health, $" Drain {FormatAmount(amounts.Of(EffectAmount.ResourceDrained, drain.Amount))}"),
            StatusEffectGrant status => FormatStatusEffectGrant(status, names, amounts),
            ImmunityGrant immunity => FormatImmunityGrant(immunity, names, amounts),
            StatusEffectRemoval removal => Line("Cures ", StatusEffectTypeFacts.DisplayNameOf(removal.Type), EffectKeywords.StatusColorOf(removal.Type)),
            ActivationDisableGrant disable => FormatActivationDisableGrant(disable, names, amounts),
            TerrainChange terrainChange => Line("Ground becomes ", names.TerrainNameOf(terrainChange.TerrainKey), names.TerrainColorOf(terrainChange.TerrainKey)),
            DodgeActivation => Line("", "Dodge", null, " one tile"),
            StatModifierGrant modifier when IsDamageReduction(modifier) => FormatDamageReduction(modifier, names, amounts),
            StatModifierGrant modifier => FormatStatModifierGrant(modifier, names, amounts),
            AuraSourceGrant aura => FormatAuraSourceGrant(aura, amounts),
            HotkeyExpansionGrant expansion => Line($"+{expansion.Slots} ", expansion.Slots == 1 ? "hotkey slot" : "hotkey slots", null),
            SpellGrant spell => Line("Teaches ", spell.Spell.Name, EffectKeywords.FirstDamageColorOf(spell.Spell.Effects)),
            ChainedEffect chained => FormatChainedEffect(chained, context, amounts),
            _ => entry.GetType().Name,
        };
    }

    /// <summary>An entry's amounts: as used when a preview holds them, otherwise the entry's own.</summary>
    private readonly record struct Amounts(EffectAmountPreview? Preview)
    {
        public float Of(EffectAmount amount, float own) => Preview?.ValueOr(amount, own) ?? own;

        public float OfPortion(EffectAmount amount, float own, int portion) =>
            Preview is not null && Preview.TryGet(amount, out var value, portion) ? value.Value : own;

        public int? Whole(EffectAmount amount, int? own) => own is { } value ? (int)MathF.Round(Of(amount, (float)value)) : null;
    }

    /// <summary>before, then keyword bold in the colour colorName names (bold alone when null), then after.</summary>
    private static FormattedText Line(string before, string keyword, string? colorName, string after = "") =>
        new FormattedTextBuilder().Append(before).Append(keyword, EffectKeywords.Style(colorName)).Append(after).Build();

    /// <summary>A health or mana amount: whole numbers as they are, anything else to one decimal place.</summary>
    private static string FormatAmount(float amount) => $"{amount:0.#}";

    /// <summary>The text Item Details shows for an effect's "Locked Duration" line.</summary>
    public const string LockedDuration = "Locked Duration";

    /// <summary>The tooltip over a "Locked Duration" line.</summary>
    public const string LockedDurationTooltip = "This duration cannot be modified.";

    /// <summary>The lines Item Details shows under an entry in advanced mode, each with its tooltip, if any: "Locked Duration" for a duration nothing can change.</summary>
    public static IReadOnlyList<(string Text, string? Tooltip)> AdvancedQualifiers(IEffectEntry entry)
    {
        var lockedDuration = entry switch
        {
            StatModifierGrant modifier => modifier.FixedDuration && modifier.DurationFrames is not null,
            ActivationDisableGrant disable => disable.FixedDuration,
            _ => false,
        };

        return lockedDuration ? [(LockedDuration, LockedDurationTooltip)] : [];
    }

    /// <summary>frames as a player reads a length of time: seconds under a minute, then minutes, then hours, each rounded up ("90s" is "2m").</summary>
    public static string FormatDuration(int frames) => FormatDurationSeconds((int)System.Math.Ceiling(frames / (float)GameFrameRate.FramesPerSecond));

    /// <summary>FormatDuration of a length already in whole seconds.</summary>
    public static string FormatDurationSeconds(int seconds)
    {
        if (seconds < 60)
        {
            return $"{seconds}s";
        }

        var minutes = (int)System.Math.Ceiling(seconds / 60f);
        return minutes < 60 ? $"{minutes}m" : $"{(int)System.Math.Ceiling(minutes / 60f)}h";
    }

    /// <summary>" (10s)" for a duration, nothing without one -- a grant with none lasts while what holds it does, which its section already says.</summary>
    private static string DurationSuffix(int? durationFrames) => durationFrames is { } frames ? $" ({FormatDuration(frames)})" : string.Empty;

    /// <summary>" (12s)" for what is left of something held, nothing for one held for good -- the bracket every effect line puts its duration in.</summary>
    public static string RemainingSuffix(int? remainingSeconds) => remainingSeconds is { } seconds ? $" ({FormatDurationSeconds(seconds)})" : string.Empty;

    /// <summary>A hit on one line, where only one line fits (a chained effect, a cost): each portion's line (FormatDamagePortion), joined by ", ".</summary>
    private static FormattedText FormatDirectDamage(DirectDamage damage, EffectTextNames names, Amounts amounts)
    {
        if (damage.Portions.Count == 1)
        {
            return FormatDamagePortion(damage, 0, names, amounts);
        }

        var builder = new FormattedTextBuilder();
        for (var index = 0; index < damage.Portions.Count; index++)
        {
            if (index > 0)
            {
                builder.Append(", ");
            }

            builder.Append(FormatDamagePortion(damage, index, names, amounts));
        }

        return builder.Build();
    }

    /// <summary>One damage type's share of a hit, as used: "12-16 fire damage", "4 blunt damage", "10% max health damage" or both: its type in its colour -- a physical subtype bold with none, plain Physical not named at all.</summary>
    public static FormattedText FormatDamagePortion(DirectDamage damage, int portionIndex, in EffectTextContext context) =>
        FormatDamagePortion(damage, portionIndex, context.Names, new Amounts(context.Previews?.GetValueOrDefault(damage)));

    private static FormattedText FormatDamagePortion(DirectDamage damage, int portionIndex, EffectTextNames names, Amounts amounts)
    {
        var portion = damage.Portions[portionIndex];
        var amount = DamageAmountText(
            amounts.OfPortion(EffectAmount.DamageMinimum, portion.MinFlatDamage, portionIndex),
            amounts.OfPortion(EffectAmount.DamageMaximum, portion.MaxFlatDamage, portionIndex),
            portion.MaxFlatDamage,
            amounts.OfPortion(EffectAmount.DamagePercentOfMaximumHealth, portion.PercentageDamage, portionIndex),
            portion.PercentageDamage);

        if (portion.Type == GameTags.DamagePhysical)
        {
            return Line(amount, "damage", null);
        }

        return new FormattedTextBuilder()
            .Append(amount)
            .Append(names.DisplayNameOf(portion.Type).ToLowerInvariant(), EffectKeywords.Style(EffectKeywords.DamageTypeColorOf(portion.Type)))
            .Append(" ")
            .Append("damage", EffectKeywords.Style((string?)null))
            .Build();
    }

    /// <summary>"12-16 ", "10% max health " or "12-16 + 10% max health ": the flat range, as used, unless none was declared, then the share of maximum health, if any was.</summary>
    private static string DamageAmountText(float minimum, float maximum, int declaredMaximum, float percentage, float declaredPercentage)
    {
        var minimumText = FormatAmount(minimum);
        var maximumText = FormatAmount(maximum);
        var flat = minimumText == maximumText ? minimumText : $"{minimumText}-{maximumText}";
        return (declaredMaximum, declaredPercentage) switch
        {
            (0, > 0f) => $"{percentage:P0} max health ",
            (_, > 0f) => $"{flat} + {percentage:P0} max health ",
            _ => $"{flat} ",
        };
    }

    /// <summary>"16 Heal", "20% Heal" or "16 + 20% Heal" -- the flat part as used includes the user's ability-score bonus, so a percentage heal can gain one.</summary>
    private static FormattedText FormatDirectHeal(DirectHeal heal, Amounts amounts)
    {
        var flat = amounts.Of(EffectAmount.HealFlat, heal.FlatAmount);
        var percentage = amounts.Of(EffectAmount.HealPercentOfMaximumHealth, heal.PercentOfMaxHealth);
        var amount = (flat > 0, percentage > 0) switch
        {
            (true, true) => $"{FormatAmount(flat)} + {percentage:P0} ",
            (true, false) => $"{FormatAmount(flat)} ",
            _ => $"{percentage:P0} ",
        };

        return Line(amount, "Heal", GameTextColorNames.Health);
    }

    /// <summary>"+5 Burning (10s)"; a TopUpTo "+5 Poison (max 5)", its duration after the cap ("(max 5, 10s)").</summary>
    private static FormattedText FormatStatusEffectGrant(StatusEffectGrant status, EffectTextNames names, Amounts amounts)
    {
        var stackCount = amounts.Whole(EffectAmount.Stacks, status.StackCount) ?? status.StackCount;
        string? duration = null;
        if (amounts.Whole(EffectAmount.Duration, status.DurationTicks) is { } durationTicks)
        {
            duration = names.FramesPerDurationTickOf(status.Type) is { } framesPerTick
                ? FormatDuration(durationTicks * framesPerTick)
                : $"{durationTicks} ticks";
        }

        var bracketed = status.Mode == StatusEffectGrantMode.TopUpTo
            ? $"max {stackCount}{(duration is null ? "" : $", {duration}")}"
            : duration;

        return Line($"+{stackCount} ", StatusEffectTypeFacts.DisplayNameOf(status.Type), EffectKeywords.StatusColorOf(status.Type), bracketed is null ? "" : $" ({bracketed})");
    }

    /// <summary>"No spells (2s)": every tag the query names, by its plural, joined with "and"; the tags it excludes after "except".</summary>
    private static FormattedText FormatActivationDisableGrant(ActivationDisableGrant disable, EffectTextNames names, Amounts amounts)
    {
        var prevented = new List<string>();
        foreach (var tag in disable.Query.RequireAll)
        {
            prevented.Add(names.PluralDisplayNameOf(tag).ToLowerInvariant());
        }

        foreach (var tag in disable.Query.RequireAny)
        {
            prevented.Add(names.PluralDisplayNameOf(tag).ToLowerInvariant());
        }

        var after = string.Empty;
        if (!disable.Query.Exclude.IsEmpty)
        {
            var excluded = new List<string>();
            foreach (var tag in disable.Query.Exclude)
            {
                excluded.Add(names.PluralDisplayNameOf(tag).ToLowerInvariant());
            }

            after = $" except {JoinWithAnd(excluded)}";
        }

        return Line("No ", JoinWithAnd(prevented), null, after + DurationSuffix(amounts.Whole(EffectAmount.Duration, disable.DurationFrames)));
    }

    private static string JoinWithAnd(IReadOnlyList<string> parts) => parts.Count switch
    {
        0 => string.Empty,
        1 => parts[0],
        _ => $"{string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}",
    };

    /// <summary>A Multiplicative, negative IncomingDamage modifier: "50% Fire Resist" rather than the generic "-50% Fire damage taken".</summary>
    private static bool IsDamageReduction(StatModifierGrant modifier) =>
        IsDamageReduction(modifier.Target, modifier.Operation, modifier.Magnitude);

    private static bool IsDamageReduction(StatModifierTarget target, StatModifierOperation operation, float magnitude) =>
        target == StatModifierTarget.IncomingDamage && operation == StatModifierOperation.Multiplicative && magnitude < 0;

    /// <summary>"50% Fire Resist (10m)", the type in its colour; an unscoped reduction applies to every damage source, so it names none: "50% Resist".</summary>
    private static FormattedText FormatDamageReduction(StatModifierGrant modifier, EffectTextNames names, Amounts amounts) =>
        FormatModifier(modifier.Target, modifier.Operation, modifier.Magnitude, modifier.ConditionTag, names, DurationSuffix(amounts.Whole(EffectAmount.Duration, modifier.DurationFrames)));

    /// <summary>"+50% damage (10s)", "x4 Caution (2s)": the amount (EffectAmountModifierText.FormatAmount), the condition tag before what it changes, then its duration, or "(permanent)".</summary>
    private static FormattedText FormatStatModifierGrant(StatModifierGrant modifier, EffectTextNames names, Amounts amounts)
    {
        var duration = modifier.DurationFrames is null ? " (permanent)" : DurationSuffix(amounts.Whole(EffectAmount.Duration, modifier.DurationFrames));
        return FormatModifier(modifier.Target, modifier.Operation, modifier.Magnitude, modifier.ConditionTag, names, duration);
    }

    /// <summary>A modifier as every view words it, wherever it is granted or held, followed by after: "+50% damage", "x4 Caution", "50% Fire Resist" -- the keyword (what it changes, with its condition tag) bold in its colour.</summary>
    public static FormattedText FormatModifier(StatModifierTarget target, StatModifierOperation operation, float magnitude, GameplayTag conditionTag, EffectTextNames names, string after = "")
    {
        if (IsDamageReduction(target, operation, magnitude))
        {
            var reduction = $"{-magnitude:P0} ";
            return conditionTag.IsNone
                ? Line(reduction, "Resist", null, after)
                : Line(reduction, names.DisplayNameOf(conditionTag), EffectKeywords.DamageTypeColorOf(conditionTag), $" Resist{after}");
        }

        var subject = EffectAmountModifierText.ShortNameOf(target);
        var colorName = EffectKeywords.ModifierColorOf(target);
        if (!conditionTag.IsNone)
        {
            subject = $"{names.DisplayNameOf(conditionTag)} {subject}";
            colorName = EffectKeywords.DamageTypeColorOf(conditionTag) ?? colorName;
        }

        return Line($"{EffectAmountModifierText.FormatAmount(operation, magnitude)} ", subject, colorName, after);
    }

    /// <summary>A status effect as every view names it -- "+5 Burning", "Poison Immunity" -- its name bold in its colour (EffectKeywords.StatusColorOf), between before and after.</summary>
    public static FormattedText FormatStatusEffect(string before, StatusEffectType type, string after = "") =>
        Line(before, StatusEffectTypeFacts.DisplayNameOf(type), EffectKeywords.StatusColorOf(type), after);

    /// <summary>"Fire Immunity (5m)": the immunity's name in its colour (EffectKeywords.ImmunityColorOf), its Guid when the names hold no catalog.</summary>
    private static FormattedText FormatImmunityGrant(ImmunityGrant grant, EffectTextNames names, Amounts amounts) =>
        Line("", names.ImmunityNameOf(grant.ImmunityId), names.ImmunityColorOf(grant.ImmunityId), $" Immunity{DurationSuffix(amounts.Whole(EffectAmount.Duration, grant.DurationFrames))}");

    /// <summary>"Fire Immunity" as an ImmunityGrant line words it, the name in its colour (EffectKeywords.ImmunityColorOf), then after.</summary>
    public static FormattedText FormatImmunity(ImmunityDefinition immunity, string after = "") =>
        Line("", immunity.Name, EffectKeywords.ImmunityColorOf(immunity), $" Immunity{after}");

    /// <summary>A status effect something holds, as a StatusEffectGrant line words a grant of it: "5 Poison (18s)", the count once above 1; never Burning's duration, since its stack count already is its duration (one stack burns a second).</summary>
    public static FormattedText FormatHeldStatusEffect(StatusEffectType type, int stackCount, int? remainingSeconds) =>
        FormatStatusEffect(stackCount > 1 ? $"{stackCount} " : string.Empty, type, type == StatusEffectType.Burning ? string.Empty : RemainingSuffix(remainingSeconds));

    /// <summary>The tooltip an immunity carries wherever it is named, a grant's line or a held one's row: what it stops, the damage types on one line ("Damage: Fire") and the status effects on the next ("Status effects: Burning"), each only when it stops any.</summary>
    public static FormattedText DescribeImmunity(ImmunityDefinition immunity, EffectTextNames names)
    {
        var damageTypeNames = new List<string>(immunity.DamageTypes.Count);
        foreach (var damageType in immunity.DamageTypes)
        {
            damageTypeNames.Add(names.DisplayNameOf(damageType));
        }

        var lines = new List<string>(2);
        if (damageTypeNames.Count > 0)
        {
            lines.Add($"Damage: {string.Join(", ", damageTypeNames)}");
        }

        if (immunity.StatusEffects.Count > 0)
        {
            lines.Add($"Status effects: {string.Join(", ", immunity.StatusEffects.Select(StatusEffectTypeFacts.DisplayNameOf))}");
        }

        return string.Join("\n", lines);
    }

    /// <summary>"● Size 3 Light Aura", the dot and the aura's name in its glow colour. No duration for a grant without one: the only such grant is a toggle's, which lasts while the toggle is on, not for good.</summary>
    private static FormattedText FormatAuraSourceGrant(AuraSourceGrant aura, Amounts amounts)
    {
        var glow = EffectKeywords.Style(aura.Aura.GlowColor);
        return new FormattedTextBuilder()
            .Append("● ", glow with { Emphasis = TextEmphasis.None })
            .Append($"Size {amounts.Whole(EffectAmount.AuraSize, aura.Size)} ")
            .Append(aura.Aura.Name, glow)
            .Append($" Aura{DurationSuffix(amounts.Whole(EffectAmount.Duration, aura.DurationFrames))}")
            .Build();
    }

    /// <summary>"25%: +3 Burning (5s)", each nested entry after the chance, joined with "; ".</summary>
    private static FormattedText FormatChainedEffect(ChainedEffect chained, in EffectTextContext context, Amounts amounts)
    {
        var nestedLines = new List<FormattedText>();
        foreach (var triggeredEffect in chained.TriggeredEffects)
        {
            foreach (var nestedEntry in triggeredEffect.Entries)
            {
                nestedLines.Add(FormatEntry(nestedEntry, context));
            }
        }

        var chance = amounts.Of(EffectAmount.ProcChance, chained.TriggerChance);
        return nestedLines.Count == 0
            ? $"{chance:P0}: a further effect"
            : new FormattedTextBuilder().Append($"{chance:P0}: ").Append(FormattedText.Join("; ", nestedLines)).Build();
    }
}
