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
    public static string FormatDuration(int frames) => FormatDurationSeconds(ModifierDisplayFormatting.SecondsShown(frames));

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

    /// <summary>One damage type's share of a hit, as used: "12-16 🔥 fire damage", "4 ⚔ blunt damage", "10% max health damage" or both: its type's icon and name (AppendDamageTypeName) -- plain Physical marked but not named: "4 ⚔ damage".</summary>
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

        var builder = new FormattedTextBuilder().Append(amount);
        if (portion.Type == GameTags.DamagePhysical)
        {
            AppendDamageTypeIcon(builder, portion.Type);
        }
        else
        {
            AppendDamageTypeName(builder, portion.Type, names.DisplayNameOf(portion.Type).ToLowerInvariant(), isBold: true).Append(" ");
        }

        return builder.Append("damage", EffectKeywords.Style((string?)null)).Build();
    }

    /// <summary>Whether tag is a damage type: anything under Damage, never Damage itself.</summary>
    private static bool IsDamageType(GameplayTag tag) => tag != GameTags.Damage && tag.IsSelfOrDescendantOf(GameTags.Damage);

    /// <summary>Appends a damage type's name wherever one is written: its icon (AppendDamageTypeIcon), then name in the type's colour, bold as a line's keyword or plain in a sentence or list.</summary>
    /// <param name="name">The type's name as the line writes it: "fire", "Fire Damage".</param>
    public static FormattedTextBuilder AppendDamageTypeName(FormattedTextBuilder builder, GameplayTag damageType, string name, bool isBold)
    {
        var style = EffectKeywords.Style(EffectKeywords.DamageTypeColorOf(damageType));
        return AppendDamageTypeIcon(builder, damageType).Append(name, isBold ? style : style with { Emphasis = TextEmphasis.None });
    }

    /// <summary>Appends a damage type's icon and a space, or nothing for a type with none and for any other tag.</summary>
    private static FormattedTextBuilder AppendDamageTypeIcon(FormattedTextBuilder builder, GameplayTag damageType) =>
        HeldEffectIcons.DamageType(damageType) is { } icon ? AppendIcon(builder, icon) : builder;

    /// <summary>Appends an icon -- its sprite, or its glyph in its colour -- and a space.</summary>
    /// <remarks>The glyph is never bold: the bold face has no fallback for it. It lets a player who can't tell the names' colours apart tell what they name apart.</remarks>
    internal static FormattedTextBuilder AppendIcon(FormattedTextBuilder builder, HeldEffectIcon icon)
    {
        var style = EffectKeywords.Style(icon.ColorName) with { Emphasis = TextEmphasis.None };
        return icon.SpriteId is { } spriteId
            ? builder.AppendIcon(spriteId, icon.Glyph, style).Append(" ", style)
            : builder.Append($"{icon.Glyph} ", style);
    }

    /// <summary>Appends a tag's display name, a damage type's with its icon and colour ("Melee", "🔥 Fire").</summary>
    public static FormattedTextBuilder AppendTagName(FormattedTextBuilder builder, GameplayTag tag, EffectTextNames names) =>
        IsDamageType(tag) ? AppendDamageTypeName(builder, tag, names.DisplayNameOf(tag), isBold: false) : builder.Append(names.DisplayNameOf(tag));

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

    /// <summary>A modifier as every view words it, wherever it is granted or held, followed by after: "+50% 🗡 Damage", "x4 😨 Caution", "50% 🛡 🔥 Fire Resist" -- the amount, then its name (AppendModifierName).</summary>
    public static FormattedText FormatModifier(StatModifierTarget target, StatModifierOperation operation, float magnitude, GameplayTag conditionTag, EffectTextNames names, string after = "")
    {
        var builder = new FormattedTextBuilder().Append($"{ModifierAmountOf(target, operation, magnitude)} ");
        return AppendModifierName(builder, target, operation, magnitude, conditionTag, names).Append(after).Build();
    }

    /// <summary>Appends a modifier's name wherever one is written, "🗡 Damage" or "🛡 🔥 Fire Resist": the icon of what it changes (HeldEffectIcons.Modifier), its condition's damage type's when it has one, then its name (ModifierNameOf) bold, all in its colour.</summary>
    public static FormattedTextBuilder AppendModifierName(FormattedTextBuilder builder, StatModifierTarget target, StatModifierOperation operation, float magnitude, GameplayTag conditionTag, EffectTextNames names)
    {
        var (name, colorName) = ModifierNameOf(target, operation, magnitude, conditionTag, names);
        AppendIcon(builder, HeldEffectIcons.Modifier(target, StatModifierPolarity.Buff, conditionTag));
        return AppendDamageTypeIcon(builder, conditionTag).Append(name, EffectKeywords.Style(colorName));
    }

    /// <summary>A modifier's amount as its line starts: "+2", "+50%", or "50%" for a damage reduction (which its name calls a Resist).</summary>
    public static string ModifierAmountOf(StatModifierTarget target, StatModifierOperation operation, float magnitude) =>
        IsDamageReduction(target, operation, magnitude) ? $"{-magnitude:P0}" : EffectAmountModifierText.FormatAmount(operation, magnitude);

    /// <summary>What a modifier is called, every word capitalised: "Fire Resist", "Damage Resist", "Damage", "Fire Damage Taken", "Max Health" -- its line's name, after the amount and icons -- with its keyword's colour.</summary>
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
    public static FormattedTextBuilder AppendStatusEffectName(FormattedTextBuilder builder, StatusEffectType type, bool isBold)
    {
        var icon = HeldEffectIcons.StatusEffect(type);
        var nameStyle = EffectKeywords.Style(icon.ColorName);
        return AppendIcon(builder, icon)
            .Append(StatusEffectTypeFacts.DisplayNameOf(type), isBold ? nameStyle : nameStyle with { Emphasis = TextEmphasis.None });
    }

    /// <summary>"🔥 Fire Immunity (5m)" as FormatImmunity words it; the bare Guid when the names hold no catalog.</summary>
    private static FormattedText FormatImmunityGrant(ImmunityGrant grant, EffectTextNames names, Amounts amounts)
    {
        var duration = DurationSuffix(amounts.Whole(EffectAmount.Duration, grant.DurationFrames));
        return names.Immunities is not null && names.Immunities.TryGet(grant.ImmunityId, out var immunity)
            ? FormatImmunity(immunity, duration)
            : Line("", names.ImmunityNameOf(grant.ImmunityId), null, $"{ImmunitySuffix}{duration}");
    }

    private const string ImmunitySuffix = " Immunity";

    /// <summary>"Fire Immunity": the words FormatImmunity shows after the icon, which its row is ordered by.</summary>
    internal static string ImmunityTextOf(ImmunityDefinition immunity) => immunity.Name + ImmunitySuffix;

    /// <summary>"🔥 Fire Immunity" as an ImmunityGrant line or a held immunity's row words it: its icon (HeldEffectIcons.ImmunityOrNone) and its name in its colour (EffectKeywords.ImmunityColorOf), then after.</summary>
    public static FormattedText FormatImmunity(ImmunityDefinition immunity, string after = "")
    {
        var builder = new FormattedTextBuilder();
        if (HeldEffectIcons.ImmunityOrNone(immunity) is { } icon)
        {
            AppendIcon(builder, icon);
        }

        return builder
            .Append(immunity.Name, EffectKeywords.Style(EffectKeywords.ImmunityColorOf(immunity)))
            .Append($"{ImmunitySuffix}{after}")
            .Build();
    }

    /// <summary>A status effect something holds, as a StatusEffectGrant line words a grant of it: "5 Poison (18s)", the count once above 1; never Burning's duration, since its stack count already is its duration (one stack burns a second).</summary>
    public static FormattedText FormatHeldStatusEffect(StatusEffectType type, int stackCount, int? remainingSeconds) =>
        FormatStatusEffect(stackCount > 1 ? $"{stackCount} " : string.Empty, type, type == StatusEffectType.Burning ? string.Empty : RemainingSuffix(remainingSeconds));

    /// <summary>The tooltip an immunity carries wherever it is named, a grant's line or a held one's row: what it stops, the damage types on one line ("Damage: 🔥 Fire") and the status effects on the next ("Status effects: 🔥 Burning"), each only when it stops any.</summary>
    public static FormattedText DescribeImmunity(ImmunityDefinition immunity, EffectTextNames names)
    {
        var description = new FormattedTextBuilder();
        var separator = "Damage: ";
        foreach (var damageType in immunity.DamageTypes)
        {
            AppendDamageTypeName(description.Append(separator), damageType, names.DisplayNameOf(damageType), isBold: false);
            separator = ", ";
        }

        if (immunity.StatusEffects.Count > 0)
        {
            description.Append(immunity.DamageTypes.IsEmpty ? "Status effects: " : "\nStatus effects: ");
            for (var index = 0; index < immunity.StatusEffects.Count; index++)
            {
                AppendStatusEffectName(index == 0 ? description : description.Append(", "), immunity.StatusEffects[index], isBold: false);
            }
        }

        return description.Build();
    }

    /// <summary>The sentence a status effect's tooltip says it does with (StatusEffectTypeFacts.DescriptionOf), the damage type it names with its icon: "Takes 1 🔥 fire damage per stack every second".</summary>
    public static FormattedText DescribeStatusEffect(StatusEffectType type)
    {
        var description = StatusEffectTypeFacts.DescriptionOf(type);
        var damageType = StatusEffectTypeFacts.DamageTypeOf(type);
        var name = damageType.IsNone ? string.Empty : damageType.LastSegment.ToLowerInvariant();
        var start = damageType.IsNone ? -1 : description.IndexOf($"{name} damage", StringComparison.Ordinal);
        return start < 0
            ? description
            : AppendDamageTypeName(new FormattedTextBuilder().Append(description[..start]), damageType, name, isBold: false).Append(description[(start + name.Length)..]).Build();
    }

    /// <summary>One sentence saying what a modifier does to whoever holds it, by whether it raises or lowers what it changes: "Takes less 🔥 fire damage.", "Moves slower.", "Deals more damage (Melee only)."</summary>
    /// <remarks>A damage-type condition on a damage target names the type ("fire damage"); any other condition follows in brackets.</remarks>
    public static FormattedText DescribeModifier(StatModifierTarget target, float magnitude, GameplayTag conditionTag, EffectTextNames names)
    {
        var raises = magnitude > 0f;
        var more = raises ? "more" : "less";
        if (target is StatModifierTarget.OutgoingDamage or StatModifierTarget.IncomingDamage && (conditionTag.IsNone || IsDamageType(conditionTag)))
        {
            return DescribeDamageModifier(target, conditionTag, more, raises, names);
        }

        var sentence = target switch
        {
            StatModifierTarget.OutgoingDamage => $"Deals {more} damage",
            StatModifierTarget.IncomingDamage => $"Takes {more} damage",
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

        var condition = conditionTag.IsNone ? string.Empty : $" ({names.DisplayNameOf(conditionTag)} only)";
        return $"{sentence}{condition}.";
    }

    /// <summary>A modifier of all damage or of one type's: "Deals more damage.", and for damage taken that reaches status effects' ticks "Takes less 🔥 fire damage, including status effects (min 1)." -- a resistance never taking a tick below HealthDamage.MinimumStatusEffectTickDamage.</summary>
    private static FormattedText DescribeDamageModifier(StatModifierTarget target, GameplayTag damageType, string more, bool raises, EffectTextNames names)
    {
        var builder = new FormattedTextBuilder().Append($"{(target == StatModifierTarget.IncomingDamage ? "Takes" : "Deals")} {more} ");
        if (!damageType.IsNone)
        {
            AppendDamageTypeName(builder, damageType, names.DisplayNameOf(damageType).ToLowerInvariant(), isBold: false).Append(" ");
        }

        builder.Append("damage");
        if (target == StatModifierTarget.IncomingDamage && ReachesStatusEffects(damageType))
        {
            builder.Append(raises ? ", including status effects" : $", including status effects (min {HealthDamage.MinimumStatusEffectTickDamage:0})");
        }

        return builder.Append(".").Build();
    }

    /// <summary>Whether any status effect's ticks deal damageType, or any damage at all when it is None.</summary>
    private static bool ReachesStatusEffects(GameplayTag damageType)
    {
        foreach (var type in Enum.GetValues<StatusEffectType>())
        {
            var tickDamageType = StatusEffectTypeFacts.DamageTypeOf(type);
            if (!tickDamageType.IsNone && (damageType.IsNone || tickDamageType.IsSelfOrDescendantOf(damageType)))
            {
                return true;
            }
        }

        return false;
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
