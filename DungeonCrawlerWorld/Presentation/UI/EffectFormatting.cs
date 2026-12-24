using Engine.Tags;
using Engine.Text;
using Game;
using Game.Content;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Core.Components;
using Game.Modules.AbilityScores;
using Game.Modules.Actions.Effects;
using Game.Modules.Auras;
using Game.Modules.Health;
using Game.Modules.Immunity;
using Game.Modules.Sight;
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
            StatusEffectRemoval removal => FormatStatusEffect("Cures ", removal.Type),
            ActivationDisableGrant disable => FormatActivationDisableGrant(disable, names, amounts),
            TerrainChange terrainChange => Line("Ground becomes ", names.TerrainNameOf(terrainChange.TerrainId), names.TerrainColorOf(terrainChange.TerrainId)),
            DodgeActivation => Line("", "Dodge", null, " one tile"),
            LayerChange change => Line("", change.Direction == LayerDirection.Up ? "Rise" : "Sink", null, " one layer"),
            SizeChange change => Line("", change.Direction == SizeChangeDirection.Grow ? "Grow" : "Shrink", null, $" one size{DurationSuffix(amounts.Whole(EffectAmount.Duration, change.DurationFrames))}"),
            LayerSenseGrant sense => Line("", sense.Sense == LayerSense.Sky ? "Sky Sense" : "Earth Sense", null),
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

    /// <summary>One damage type's share of a hit, as used: "12-16 🔥 fire damage", "4 ⚔ blunt damage", "10% max health damage" or both: its type's glyph (HeldEffectIcons.DamageType, never bold) and name in its colour -- a physical subtype bold with none, plain Physical neither named nor marked.</summary>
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

        var style = EffectKeywords.Style(EffectKeywords.DamageTypeColorOf(portion.Type));
        return new FormattedTextBuilder()
            .Append(amount)
            .Append($"{HeldEffectIcons.DamageType(portion.Type).Glyph} ", style with { Emphasis = TextEmphasis.None })
            .Append(names.DisplayNameOf(portion.Type).ToLowerInvariant(), style)
            .Append(" ")
            .Append("damage", EffectKeywords.Style((string?)null))
            .Build();
    }

    /// <summary>What a damage type is, as its tag declares it ("Toxic damage: venom, rot and corrosive chemicals.") -- the tooltip over a hit's line for it; null when the names hold no tag registry.</summary>
    public static FormattedText? DescribeDamageType(GameplayTag damageType, EffectTextNames names) =>
        names.Tags is null ? null : names.DescriptionOf(damageType);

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

        return FormatStatusEffect($"+{stackCount} ", status.Type, bracketed is null ? "" : $" ({bracketed})");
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

    /// <summary>A modifier as every view words it, wherever it is granted or held, followed by after: "+50% 🗡 Damage", "x4 😨 Caution", "50% 🛡 Fire Resist" -- the amount, its icon's glyph (HeldEffectIcons.Modifier, never bold) and its name (ModifierNameOf) bold, both in its colour.</summary>
    public static FormattedText FormatModifier(StatModifierTarget target, StatModifierOperation operation, float magnitude, GameplayTag conditionTag, EffectTextNames names, string after = "")
    {
        var (name, colorName) = ModifierNameOf(target, operation, magnitude, conditionTag, names);
        var style = EffectKeywords.Style(colorName);
        return new FormattedTextBuilder()
            .Append($"{ModifierAmountOf(target, operation, magnitude)} ")
            .Append($"{HeldEffectIcons.Modifier(target, StatModifierPolarity.Buff, conditionTag).Glyph} ", style with { Emphasis = TextEmphasis.None })
            .Append(name, style)
            .Append(after)
            .Build();
    }

    /// <summary>A modifier's amount as its line starts: "+2", "+50%", or "50%" for a damage reduction (which its name calls a Resist).</summary>
    public static string ModifierAmountOf(StatModifierTarget target, StatModifierOperation operation, float magnitude) =>
        IsDamageReduction(target, operation, magnitude) ? $"{-magnitude:P0}" : EffectAmountModifierText.FormatAmount(operation, magnitude);

    /// <summary>What a modifier is called, every word capitalised: "Fire Resist", "Damage Resist", "Damage", "Fire Damage Taken", "Max Health" -- its line's name, after the amount and icon -- with its keyword's colour.</summary>
    public static (string Name, string? ColorName) ModifierNameOf(StatModifierTarget target, StatModifierOperation operation, float magnitude, GameplayTag conditionTag, EffectTextNames names)
    {
        if (IsDamageReduction(target, operation, magnitude))
        {
            return conditionTag.IsNone
                ? ("Damage Resist", null)
                : ($"{names.DisplayNameOf(conditionTag)} Resist", EffectKeywords.DamageTypeColorOf(conditionTag));
        }

        var (subject, colorName) = ModifierSubjectOf(target, conditionTag, names);
        return (CapitaliseEachWord(subject), colorName);
    }

    private static string CapitaliseEachWord(string text)
    {
        var words = text.Split(' ');
        for (var index = 0; index < words.Length; index++)
        {
            if (words[index].Length > 0)
            {
                words[index] = char.ToUpperInvariant(words[index][0]) + words[index][1..];
            }
        }

        return string.Join(' ', words);
    }

    /// <summary>A modifier's keyword: what it changes ("damage"), its condition tag first ("Fire damage"), in the condition's damage colour or else the target's.</summary>
    private static (string Subject, string? ColorName) ModifierSubjectOf(StatModifierTarget target, GameplayTag conditionTag, EffectTextNames names)
    {
        var subject = EffectAmountModifierText.ShortNameOf(target);
        var colorName = EffectKeywords.ModifierColorOf(target);
        if (!conditionTag.IsNone)
        {
            subject = $"{names.DisplayNameOf(conditionTag)} {subject}";
            colorName = EffectKeywords.DamageTypeColorOf(conditionTag) ?? colorName;
        }

        return (subject, colorName);
    }

    /// <summary>A status effect as every view names it -- "+5 🔥 Burning", "Cures ☠ Poison" -- between before and after: its name as AppendStatusEffectName writes it.</summary>
    public static FormattedText FormatStatusEffect(string before, StatusEffectType type, string after = "") =>
        AppendStatusEffectName(new FormattedTextBuilder().Append(before), type, isBold: true).Append(after).Build();

    /// <summary>Appends a status effect's name wherever one is written: its glyph (HeldEffectIcons.StatusEffect) in its colour, a space, then the name in its colour (EffectKeywords.StatusColorOf), bold as a line's keyword or plain in a list.</summary>
    /// <remarks>The glyph is never bold: the bold face has no fallback for it. It lets a player who can't tell the names' colours apart tell the effects apart.</remarks>
    public static FormattedTextBuilder AppendStatusEffectName(FormattedTextBuilder builder, StatusEffectType type, bool isBold)
    {
        var icon = HeldEffectIcons.StatusEffect(type);
        var nameStyle = EffectKeywords.Style(icon.ColorName);
        return builder
            .Append($"{icon.Glyph} ", nameStyle with { Emphasis = TextEmphasis.None })
            .Append(StatusEffectTypeFacts.DisplayNameOf(type), isBold ? nameStyle : nameStyle with { Emphasis = TextEmphasis.None });
    }

    /// <summary>"🔥 Fire Immunity (5m)" as FormatImmunity words it; the bare Guid when the names hold no catalog.</summary>
    private static FormattedText FormatImmunityGrant(ImmunityGrant grant, EffectTextNames names, Amounts amounts)
    {
        var duration = DurationSuffix(amounts.Whole(EffectAmount.Duration, grant.DurationFrames));
        return names.Immunities is not null && names.Immunities.TryGet(grant.ImmunityId, out var immunity)
            ? FormatImmunity(immunity, duration)
            : Line("", names.ImmunityNameOf(grant.ImmunityId), null, $" Immunity{duration}");
    }

    /// <summary>"🔥 Fire Immunity" as an ImmunityGrant line or a held immunity's row words it: its icon's glyph (HeldEffectIcons.Immunity, never bold) and its name in its colour (EffectKeywords.ImmunityColorOf), then after.</summary>
    public static FormattedText FormatImmunity(ImmunityDefinition immunity, string after = "")
    {
        var style = EffectKeywords.Style(EffectKeywords.ImmunityColorOf(immunity));
        return new FormattedTextBuilder()
            .Append($"{HeldEffectIcons.Immunity(immunity).Glyph} ", style with { Emphasis = TextEmphasis.None })
            .Append(immunity.Name, style)
            .Append($" Immunity{after}")
            .Build();
    }

    /// <summary>A status effect something holds, as a StatusEffectGrant line words a grant of it: "5 Poison (18s)", the count once above 1; never Burning's duration, since its stack count already is its duration (one stack burns a second).</summary>
    public static FormattedText FormatHeldStatusEffect(StatusEffectType type, int stackCount, int? remainingSeconds) =>
        FormatStatusEffect(stackCount > 1 ? $"{stackCount} " : string.Empty, type, type == StatusEffectType.Burning ? string.Empty : RemainingSuffix(remainingSeconds));

    /// <summary>The tooltip an immunity carries wherever it is named, a grant's line or a held one's row: what it stops, the damage types on one line ("Damage: Fire") and the status effects on the next ("Status effects: 🔥 Burning"), each only when it stops any.</summary>
    public static FormattedText DescribeImmunity(ImmunityDefinition immunity, EffectTextNames names)
    {
        var damageTypeNames = new List<string>(immunity.DamageTypes.Count);
        foreach (var damageType in immunity.DamageTypes)
        {
            damageTypeNames.Add(names.DisplayNameOf(damageType));
        }

        var description = new FormattedTextBuilder();
        if (damageTypeNames.Count > 0)
        {
            description.Append($"Damage: {string.Join(", ", damageTypeNames)}");
        }

        if (immunity.StatusEffects.Count > 0)
        {
            description.Append(damageTypeNames.Count > 0 ? "\nStatus effects: " : "Status effects: ");
            for (var index = 0; index < immunity.StatusEffects.Count; index++)
            {
                AppendStatusEffectName(index == 0 ? description : description.Append(", "), immunity.StatusEffects[index], isBold: false);
            }
        }

        return description.Build();
    }

    /// <summary>The sentence a status effect's tooltip says it does with (StatusEffectTypeFacts.DescriptionOf).</summary>
    public static FormattedText DescribeStatusEffect(StatusEffectType type) => StatusEffectTypeFacts.DescriptionOf(type);

    /// <summary>One sentence saying what a modifier does to whoever holds it, by whether it raises or lowers what it changes: "Takes less fire damage.", "Moves slower.", "Deals more damage (Melee only)."</summary>
    /// <remarks>A damage-type condition on a damage target names the type ("fire damage"); any other condition follows in brackets.</remarks>
    public static FormattedText DescribeModifier(StatModifierTarget target, float magnitude, GameplayTag conditionTag, EffectTextNames names)
    {
        var raises = magnitude > 0f;
        var isDamageTarget = target is StatModifierTarget.OutgoingDamage or StatModifierTarget.IncomingDamage;
        var damageCondition = isDamageTarget && !conditionTag.IsNone && conditionTag.Name.StartsWith(GameTags.Damage.Name + ".", StringComparison.Ordinal);
        var damage = damageCondition ? $"{names.DisplayNameOf(conditionTag).ToLowerInvariant()} damage" : "damage";
        var more = raises ? "more" : "less";

        var sentence = target switch
        {
            StatModifierTarget.OutgoingDamage => $"Deals {more} {damage}",
            StatModifierTarget.IncomingDamage => $"Takes {more} {damage}",
            StatModifierTarget.MaximumHealth => $"Has {more} maximum health",
            StatModifierTarget.HealthRegen => $"Regenerates health {(raises ? "faster" : "slower")}",
            StatModifierTarget.MaximumMana => $"Has {more} maximum mana",
            StatModifierTarget.ManaRegen => $"Regenerates mana {(raises ? "faster" : "slower")}",
            StatModifierTarget.CritChance => $"Lands critical hits {more} often",
            StatModifierTarget.CritMultiplier => $"Critical hits deal {more} damage",
            StatModifierTarget.MovementCooldownFrames => raises ? "Moves slower" : "Moves faster",
            StatModifierTarget.ActionLockFrames => raises ? "Acts slower" : "Acts faster",
            StatModifierTarget.OutgoingHealing => $"Heals for {more}, its own regeneration included",
            StatModifierTarget.IncomingHealing => $"Is healed for {more}, regeneration included",
            StatModifierTarget.OutgoingBuffDuration => $"Buffs it gives last {(raises ? "longer" : "shorter")}",
            StatModifierTarget.IncomingBuffDuration => $"Buffs it receives last {(raises ? "longer" : "shorter")}",
            StatModifierTarget.OutgoingDebuffDuration => $"Debuffs it inflicts last {(raises ? "longer" : "shorter")}",
            StatModifierTarget.IncomingDebuffDuration => $"Debuffs on it last {(raises ? "longer" : "shorter")}",
            StatModifierTarget.OutgoingManaRestore => $"Restores {more} mana",
            StatModifierTarget.IncomingManaRestore => $"Receives {more} mana from restores",
            StatModifierTarget.OutgoingManaDrain => $"Drains {more} mana",
            StatModifierTarget.IncomingManaDrain => $"Pays {more} mana for costs and drains",
            StatModifierTarget.OutgoingHealthDrain => $"Drains {more} health",
            StatModifierTarget.IncomingHealthDrain => $"Pays {more} health for costs and drains",
            StatModifierTarget.OutgoingStatusStacks => $"Applies {(raises ? "more" : "fewer")} status effect stacks",
            StatModifierTarget.IncomingStatusStacks => $"Receives {(raises ? "more" : "fewer")} status effect stacks",
            StatModifierTarget.OutgoingProcChance => $"Triggers chained effects {more} often",
            StatModifierTarget.IncomingProcChance => $"Chained effects trigger on it {more} often",
            StatModifierTarget.OutgoingAuraPower => $"Its auras are {(raises ? "stronger" : "weaker")}",
            StatModifierTarget.IncomingAuraPower => $"Auras it carries are {(raises ? "stronger" : "weaker")}",
            StatModifierTarget.OutgoingAuraSize => $"Its auras reach {(raises ? "farther" : "less far")}",
            StatModifierTarget.IncomingAuraSize => $"Auras it carries reach {(raises ? "farther" : "less far")}",
            StatModifierTarget.BehaviorAggression => $"Is {more} likely to choose an aggressive action",
            StatModifierTarget.BehaviorCaution => $"Is {more} likely to choose a cautious action",
            _ when AbilityScoreMath.FromStatModifierTarget(target) is not null => $"{(raises ? "Raises" : "Lowers")} {target}",
            _ => $"Changes {EffectAmountModifierText.ShortNameOf(target)}",
        };

        if (target == StatModifierTarget.IncomingDamage && (conditionTag.IsNone || damageCondition) && DescribeDamageTakenWithStatusEffects(conditionTag, more, raises, names) is { } withStatusEffects)
        {
            return withStatusEffects;
        }

        var condition = conditionTag.IsNone || damageCondition ? string.Empty : $" ({names.DisplayNameOf(conditionTag)} only)";
        return $"{sentence}{condition}.";
    }

    /// <summary>A damage-taken modifier that reaches status effects' ticks: "Takes less fire damage, including status effects (min 1).", "Takes less damage, including status effects (min 1)." -- a resistance never taking a tick below HealthDamage.MinimumStatusEffectTickDamage. Null when it reaches none.</summary>
    private static FormattedText? DescribeDamageTakenWithStatusEffects(GameplayTag conditionTag, string more, bool raises, EffectTextNames names)
    {
        var reachesStatusEffects = false;
        foreach (var type in Enum.GetValues<StatusEffectType>())
        {
            var damageType = StatusEffectTypeFacts.DamageTypeOf(type);
            reachesStatusEffects |= !damageType.IsNone && (conditionTag.IsNone || damageType.IsSelfOrDescendantOf(conditionTag));
        }

        if (!reachesStatusEffects)
        {
            return null;
        }

        var damage = conditionTag.IsNone ? "damage" : $"{names.DisplayNameOf(conditionTag).ToLowerInvariant()} damage";
        var ending = raises ? "." : $" (min {HealthDamage.MinimumStatusEffectTickDamage:0}).";
        return $"Takes {more} {damage}, including status effects{ending}";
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
