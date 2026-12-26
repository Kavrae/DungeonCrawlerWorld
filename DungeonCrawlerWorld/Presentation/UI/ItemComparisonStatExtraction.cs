using Engine.Tags;
using Engine.Text;
using Engine.Tiles;
using Game;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Core.Components;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Effects;
using Game.Modules.Auras;
using Game.Modules.StatModifiers;
using Game.Views;
using Presentation.UI.Details;
using Presentation.UI.Targeting;

namespace Presentation.UI;

/// <summary>
/// One ItemComparisonStat per line ItemDetailsWindow's Effects/Activation sections show -- the
/// single source both plain single-item rendering and Item Details Comparison's own per-line
/// coloring read from, so the two can never drift out of sync about what lines exist or what they
/// say. Reuses EffectFormatting.FormatEntry for each effect entry's own DisplayText (the
/// same text a non-compared item already showed before this existed); activator lines are built
/// directly here rather than through ActionActivatorFormatting.BuildLines, since that method
/// returns one flat string list with no per-field Key to key comparisons off of.
/// </summary>
public static class ItemComparisonStatExtraction
{
    /// <summary>Every line a comparison compares, as mode shows them, for an item or an action.</summary>
    /// <param name="preview">The item or action as the player would use it (Game.Views.ActivationPreviews); null shows its own values.</param>
    public static IReadOnlyList<ItemComparisonStat> Extract(ActivatableDefinition definition, EffectTextNames names, ActivatablePreview? preview = null, DetailsMode mode = DetailsMode.Simple)
    {
        var stats = new List<ItemComparisonStat>(ExtractEffectStats(definition, names, mode, preview));
        stats.AddRange(ExtractCostStats(definition, names, preview));

        if (definition.ActivatorOrNone is { } activator)
        {
            stats.AddRange(ExtractActivatorStats(activator, preview, mode, names));
            stats.AddRange(BodyPartText.StatsOf(definition));
            if (definition.Toggle is null)
            {
                stats.AddRange(ExtractTargetingStats(activator, preview, mode, names));
            }

            if (ActivatableDetailsSections.AurasPlacedBy(definition, preview) is [var measuredAura, ..])
            {
                stats.Add(AuraRadiusStat(measuredAura));
            }

            stats.AddRange(ExtractResourceStats(activator));
        }

        return stats;
    }

    /// <summary>
    /// The Cost section's lines, one per entry: what using it takes (a toggle: turning it on), then what a toggle takes
    /// while on, each as the player would pay it when previewed, with no prefix: the section's own labels say when
    /// (IsUpkeep tells the two apart). A resource drain compares only with a drain of the same resource at the same point
    /// (its Key names both), lower being better and none best; anything else a use takes is shown but never ranked.
    /// </summary>
    public static IReadOnlyList<ItemComparisonStat> ExtractCostStats(ActivatableDefinition definition, EffectTextNames names, ActivatablePreview? preview = null)
    {
        var stats = new List<ItemComparisonStat>();
        AddCostStats(stats, definition.ActivationEffects, UseCostKeyPoint, names, preview);
        if (definition.Toggle?.Periodic is { } periodic)
        {
            AddCostStats(stats, periodic.Effects, UpkeepCostKeyPoint, names, preview);
        }

        return stats;
    }

    private const string UseCostKeyPoint = "use";
    private const string UpkeepCostKeyPoint = "upkeep";

    /// <summary>Whether a cost stat (ExtractCostStats) is what a toggle takes while on, not what using it takes.</summary>
    public static bool IsUpkeep(ItemComparisonStat costStat) => costStat.Key.StartsWith($"cost:{UpkeepCostKeyPoint}:", StringComparison.Ordinal);

    private static void AddCostStats(List<ItemComparisonStat> stats, IReadOnlyList<Effect> effects, string keyPoint, EffectTextNames names, ActivatablePreview? preview)
    {
        foreach (var effect in effects)
        {
            foreach (var entry in effect.Entries)
            {
                var text = EffectFormatting.FormatEntry(entry, new EffectTextContext(names, DetailsMode.Simple, preview?.Entries));
                if (entry is IResourceDrain drain)
                {
                    var amount = preview?.Of(entry)?.ValueOr(EffectAmount.ResourceDrained, drain.Amount) ?? drain.Amount;
                    stats.Add(new ItemComparisonStat($"cost:{keyPoint}:{drain.Resource}", text, amount, HigherIsBetter: false, ValueWhenAbsent: 0));
                    continue;
                }

                stats.Add(new ItemComparisonStat($"cost:{keyPoint}:{entry.GetType().Name}", text, null, HigherIsBetter: false, ValueWhenAbsent: 0));
            }
        }
    }

    /// <summary>Just the Effects-section half -- ItemDetailsWindow.BuildEffectsSection's own line source, since Effects and Activation render as separate sections with their own headers.</summary>
    public static IReadOnlyList<ItemComparisonStat> ExtractEffectStats(ActivatableDefinition definition, EffectTextNames names, DetailsMode mode, ActivatablePreview? preview = null) =>
        ExtractEffectStats(definition.Effects, names, mode, preview?.Entries);

    /// <summary>One or more lines per entry of effects -- what an action or item holds, or an aura applies -- each with its amounts as previews holds them, when it does.</summary>
    public static IReadOnlyList<ItemComparisonStat> ExtractEffectStats(IReadOnlyList<Effect> effects, EffectTextNames names, DetailsMode mode, IReadOnlyDictionary<IEffectEntry, EffectAmountPreview>? previews = null)
    {
        var stats = new List<ItemComparisonStat>();

        foreach (var effect in effects)
        {
            foreach (var entry in effect.Entries)
            {
                AddEffectStats(stats, entry, names, mode, previews);
            }
        }

        return stats;
    }

    /// <summary>One entry's lines, as ExtractEffectStats gives them for each entry in turn.</summary>
    public static IReadOnlyList<ItemComparisonStat> ExtractEntryStats(IEffectEntry entry, EffectTextNames names, DetailsMode mode, IReadOnlyDictionary<IEffectEntry, EffectAmountPreview>? previews = null)
    {
        var stats = new List<ItemComparisonStat>();
        AddEffectStats(stats, entry, names, mode, previews);
        return stats;
    }

    /// <summary>One line per entry, its breakdown in the tooltip when its amounts changed, then, in advanced mode, the change after it and the entry's qualifier lines ("Locked Duration"), keyed under it.</summary>
    private static void AddEffectStats(List<ItemComparisonStat> stats, IEffectEntry entry, EffectTextNames names, DetailsMode mode, IReadOnlyDictionary<IEffectEntry, EffectAmountPreview>? previews)
    {
        if (entry is DirectDamage damage)
        {
            AddDamageStats(stats, damage, new EffectTextContext(names, mode, previews));
            return;
        }

        var (title, description) = DescriptionOf(entry, names);
        var stat = ExtractEffectStat(entry, new EffectTextContext(names, mode, previews)) with { TooltipText = description, TooltipTitle = title };

        if (previews?.GetValueOrDefault(entry) is { } amounts)
        {
            stat = WithChange(stat, ShownValuesOf(entry, amounts, names), mode, names);
        }

        stats.Add(stat);
        if (mode != DetailsMode.Advanced)
        {
            return;
        }

        foreach (var (text, tooltip) in EffectFormatting.AdvancedQualifiers(entry))
        {
            stats.Add(new ItemComparisonStat($"{stat.Key}:{text}", text, null, HigherIsBetter: true, tooltip));
        }
    }

    /// <summary>The key of a hit's line for one damage type: "effect:damage:Damage.Fire".</summary>
    public static string DamageTypeKeyOf(GameplayTag damageType) => $"effect:damage:{damageType.Name}";

    /// <summary>A hit's lines, one per damage type (DirectDamage.Portions), each with its own amounts as used and its own breakdown and change, compared only with the same type's (DamageTypeKeyOf). There is no total line.</summary>
    private static void AddDamageStats(List<ItemComparisonStat> stats, DirectDamage damage, in EffectTextContext context)
    {
        var amounts = context.Previews?.GetValueOrDefault(damage);
        for (var index = 0; index < damage.Portions.Count; index++)
        {
            var portion = damage.Portions[index];
            var minimum = PortionValue(amounts, EffectAmount.DamageMinimum, portion.MinFlatDamage, index);
            var maximum = PortionValue(amounts, EffectAmount.DamageMaximum, portion.MaxFlatDamage, index);
            var stat = new ItemComparisonStat(DamageTypeKeyOf(portion.Type), EffectFormatting.FormatDamagePortion(damage, index, context), (minimum.Value + maximum.Value) / 2.0, HigherIsBetter: true,
                EffectFormatting.DescribeDamageType(portion.Type, context.Names), TooltipTitle: HeldEffectTooltip.TitleOfDamageType(portion.Type, context.Names));
            if (amounts is not null)
            {
                var shown = new List<ShownValue>(3);
                foreach (var (amount, value) in amounts.Values)
                {
                    if (value.Portion == index)
                    {
                        shown.Add(new ShownValue(LabelOf(amount), value, FormatOf(amount, framesPerDurationUnit: 1)));
                    }
                }

                stat = WithChange(stat, shown, context.Mode, context.Names);
            }

            stats.Add(stat);
        }
    }

    /// <summary>A portion's amount as its preview worked it out, else as declared.</summary>
    private static PreviewedValue PortionValue(EffectAmountPreview? amounts, EffectAmount amount, float declared, int portion) =>
        amounts is not null && amounts.TryGet(amount, out var value, portion) ? value : new PreviewedValue(declared, declared, [], portion);

    /// <summary>stat with its breakdown in its tooltip when shown changed, and, in advanced mode, the change after it.</summary>
    private static ItemComparisonStat WithChange(ItemComparisonStat stat, IReadOnlyList<ShownValue> shown, DetailsMode mode, EffectTextNames names)
    {
        if (PreviewedValueText.Change(shown) is not { } change)
        {
            return stat;
        }

        var (changeText, isBuff) = change;

        var breakdown = PreviewedValueText.Tooltip(shown, names);
        var tooltip = stat.TooltipText is { } description && breakdown is { } steps ? FormattedText.Join("\n", [description, steps]) : breakdown;
        return mode == DetailsMode.Advanced
            ? stat with { ChangeText = changeText, ChangeIsBuff = isBuff, TooltipText = tooltip }
            : stat with { TooltipText = tooltip };
    }

    /// <summary>Every amount entry's line shows, as its preview worked them out, each with its name and how one amount of it is written.</summary>
    private static IReadOnlyList<ShownValue> ShownValuesOf(IEffectEntry entry, EffectAmountPreview amounts, EffectTextNames names)
    {
        var framesPerDurationUnit = entry is StatusEffectGrant status ? names.FramesPerDurationTickOf(status.Type) : (ushort)1;
        var shown = new List<ShownValue>(amounts.Values.Count);
        foreach (var (amount, value) in amounts.Values)
        {
            shown.Add(new ShownValue(LabelOf(amount), value, FormatOf(amount, framesPerDurationUnit)));
        }

        return shown;
    }

    private static string LabelOf(EffectAmount amount) => amount switch
    {
        EffectAmount.DamageMinimum => "Lowest",
        EffectAmount.DamageMaximum => "Highest",
        EffectAmount.DamagePercentOfMaximumHealth or EffectAmount.HealPercentOfMaximumHealth => "Share of max health",
        EffectAmount.HealFlat => "Healing",
        EffectAmount.ManaRestoredFraction => "Share of max mana",
        EffectAmount.ResourceDrained => "Drained",
        EffectAmount.Stacks => "Stacks",
        EffectAmount.Duration => "Duration",
        EffectAmount.AuraPower => "Strength",
        EffectAmount.AuraSize => "Size",
        EffectAmount.ProcChance => "Chance",
        _ => amount.ToString(),
    };

    /// <summary>How one amount of amount is written; a duration counted in an effect's ticks of unknown length is written in ticks.</summary>
    private static Func<float, string> FormatOf(EffectAmount amount, ushort? framesPerDurationUnit) => amount switch
    {
        EffectAmount.DamagePercentOfMaximumHealth or EffectAmount.HealPercentOfMaximumHealth or EffectAmount.ManaRestoredFraction or EffectAmount.ProcChance =>
            static value => $"{value:P0}",
        EffectAmount.Duration when framesPerDurationUnit is { } framesPerUnit =>
            value => EffectFormatting.FormatDuration((int)MathF.Round(value * framesPerUnit)),
        EffectAmount.Duration => static value => $"{value:0} ticks",
        _ => static value => $"{value:0.#}",
    };

    /// <summary>What entry's line says on hover before any breakdown -- the title and description the same effect's tooltip carries where something holds it (HeldEffectTooltip): a status effect's or modifier's sentence, an immunity's what it stops; none for any other entry.</summary>
    private static (FormattedText? Title, FormattedText? Description) DescriptionOf(IEffectEntry entry, EffectTextNames names) => entry switch
    {
        StatusEffectGrant status => (HeldEffectTooltip.TitleOfStatusEffect(status.Type), EffectFormatting.DescribeStatusEffect(status.Type)),
        StatusEffectRemoval removal => (HeldEffectTooltip.TitleOfStatusEffect(removal.Type), EffectFormatting.DescribeStatusEffect(removal.Type)),
        StatModifierGrant modifier => (
            HeldEffectTooltip.TitleOfModifier(modifier.Target, modifier.Operation, modifier.Magnitude, modifier.ConditionTag, names),
            EffectFormatting.DescribeModifier(modifier.Target, modifier.Magnitude, modifier.ConditionTag, names)),
        ImmunityGrant grant when names.Immunities is { } immunities && immunities.TryGet(grant.ImmunityId, out var immunity) =>
            (HeldEffectTooltip.TitleOfImmunity(immunity), EffectFormatting.DescribeImmunity(immunity, names)),
        _ => default((FormattedText?, FormattedText?)), // A bare default would be two empty texts, not none: the other arms' type isn't nullable.
    };

    private static ItemComparisonStat ExtractEffectStat(IEffectEntry entry, in EffectTextContext context)
    {
        var displayText = EffectFormatting.FormatEntry(entry, context);
        var amounts = context.Previews?.GetValueOrDefault(entry);
        double AsUsed(EffectAmount amount, float own) => amounts?.ValueOr(amount, own) ?? own;

        return entry switch
        {
            DirectHeal heal => new ItemComparisonStat("effect:heal", displayText, AsUsed(EffectAmount.HealPercentOfMaximumHealth, heal.PercentOfMaxHealth) * 100 + AsUsed(EffectAmount.HealFlat, heal.FlatAmount), HigherIsBetter: true, Unit: heal.FlatAmount > 0 ? StatUnit.Number : StatUnit.Percent),
            DirectManaRestore mana => new ItemComparisonStat("effect:manaRestore", displayText, AsUsed(EffectAmount.ManaRestoredFraction, mana.Fraction) * 100, HigherIsBetter: true, Unit: StatUnit.Percent),
            StatusEffectGrant status => new ItemComparisonStat($"effect:status:{status.Type}", displayText, AsUsed(EffectAmount.Stacks, status.StackCount), HigherIsBetter: true),
            // Signed by Polarity regardless of Operation (Additive/Multiplicative) -- a simplification: this value only drives green/red ranking, not the actual applied math (see StatModifierGrant.Apply for that), so a buff always ranks "higher magnitude is better" and a debuff the opposite.
            StatModifierGrant modifier => new ItemComparisonStat($"effect:statmod:{modifier.Target}", displayText, modifier.Polarity == StatModifierPolarity.Buff ? modifier.Magnitude : -modifier.Magnitude, HigherIsBetter: true),
            HotkeyExpansionGrant expansion => new ItemComparisonStat("effect:hotkeySlots", displayText, expansion.Slots, HigherIsBetter: true),
            ChainedEffect chained => new ItemComparisonStat("effect:chained", displayText, AsUsed(EffectAmount.ProcChance, chained.TriggerChance) * 100, HigherIsBetter: true, Unit: StatUnit.Percent),
            ImmunityGrant immunity => new ItemComparisonStat($"effect:immunity:{immunity.ImmunityId}", displayText, immunity.DurationFrames is { } durationFrames ? AsUsed(EffectAmount.Duration, durationFrames) : null, HigherIsBetter: true, Unit: StatUnit.Frames),
            StatusEffectRemoval removal => new ItemComparisonStat($"effect:removal:{removal.Type}", displayText, null, HigherIsBetter: true),
            ActivationDisableGrant => new ItemComparisonStat("effect:disable", displayText, null, HigherIsBetter: true),
            TerrainChange terrainChange => new ItemComparisonStat($"effect:terrain:{terrainChange.TerrainId}", displayText, null, HigherIsBetter: true),
            DodgeActivation => new ItemComparisonStat("effect:dodge", displayText, null, HigherIsBetter: true),
            LayerChange change => new ItemComparisonStat($"effect:layer:{change.Direction}", displayText, null, HigherIsBetter: true),
            SizeChange change => new ItemComparisonStat($"effect:size:{change.Direction}", displayText, AsUsed(EffectAmount.Duration, change.DurationFrames), HigherIsBetter: true, Unit: StatUnit.Frames),
            LayerSenseGrant sense => new ItemComparisonStat($"effect:sense:{sense.Sense}", displayText, null, HigherIsBetter: true),
            AuraSourceGrant aura => new ItemComparisonStat($"effect:aura:{aura.Aura.Id}", displayText, AsUsed(EffectAmount.AuraPower, aura.Power), HigherIsBetter: true),
            _ => new ItemComparisonStat($"effect:{entry.GetType().Name}", displayText, null, HigherIsBetter: true),
        };
    }

    /// <summary>Just the Activation-section half -- ItemDetailsWindow.BuildActivationSection's own line source (targeting/timing/per-activator-type fields), excluding the shape-preview grid itself, which is a separate visual, not a text line.</summary>
    /// <param name="preview">The activation as the player would use it: a scroll's range and area with their Intelligence applied, and the lock its timing tooltip names. Null shows them as declared.</param>
    /// <param name="mode">
    /// Simple shows the timing as a word on its own only when it isn't Immediate; Advanced shows "Timing: X". Both
    /// carry the same tooltips. Targeting is never a line: it is the schematic's labels (ExtractTargetingStats).
    /// </param>
    public static IReadOnlyList<ItemComparisonStat> ExtractActivatorStats(IActionActivator activator, ActivatablePreview? preview = null, DetailsMode mode = DetailsMode.Advanced, EffectTextNames? names = null)
    {
        var stats = new List<ItemComparisonStat>();
        var category = activator.Timing.Category;

        var timingTitle = $"Timing: {TimingText.Word(category)}";
        if (mode == DetailsMode.Advanced)
        {
            stats.Add(new ItemComparisonStat("activator:timingCategory", timingTitle, null, HigherIsBetter: true, TimingText.Tooltip(category), TooltipTitle: timingTitle));
        }
        else if (category != ActionTimingCategory.Immediate)
        {
            stats.Add(new ItemComparisonStat("activator:timingCategory", TimingText.Word(category), null, HigherIsBetter: true, TimingText.Tooltip(category), TooltipTitle: timingTitle));
        }

        if (MapLayerText.Reaches(activator.Targeting) is { } reaches)
        {
            stats.Add(new ItemComparisonStat("activator:reaches", reaches, null, HigherIsBetter: true, MapLayerText.ReachesTooltip, TooltipTitle: reaches));
        }

        if (activator.Timing.CancelsWindup)
        {
            stats.Add(new ItemComparisonStat("activator:cancelsWindup", TimingText.CancelsWindup, null, HigherIsBetter: true, TimingText.CancelsWindupTooltip, TooltipTitle: TimingText.CancelsWindup));
        }

        if (activator.Timing.ActionLockFrames is { } actionLockFrames)
        {
            var windupText = $"Windup: {FormatSeconds(actionLockFrames)}";
            var actionLockText = $"Action Lock: {FormatSeconds(actionLockFrames)}";
            stats.Add(category == ActionTimingCategory.Delayed
                ? new ItemComparisonStat("activator:windup", windupText, actionLockFrames, HigherIsBetter: false, TimingText.WindupTooltip, Unit: StatUnit.Frames, ValueWhenAbsent: 0, TooltipTitle: windupText)
                : new ItemComparisonStat("activator:actionLock", actionLockText, actionLockFrames, HigherIsBetter: false, TimingText.ActionLockTooltip, Unit: StatUnit.Frames, ValueWhenAbsent: 0, TooltipTitle: actionLockText));
        }

        if (activator.Timing.CooldownFrames is { } cooldownFrames)
        {
            stats.Add(CooldownStat(cooldownFrames, FormatSeconds(cooldownFrames), TimingText.CooldownTooltip));
        }
        else if (activator.Timing.UsesMovementCooldown)
        {
            stats.Add(preview?.MovementCooldownFrames is { } stepFrames
                ? CooldownStat(stepFrames, TimingText.Seconds(stepFrames), TimingText.MovementCooldownTooltip)
                : new ItemComparisonStat("activator:cooldown", "Cooldown: one step", null, HigherIsBetter: false, TimingText.MovementCooldownTooltip, ValueWhenAbsent: 0, TooltipTitle: "Cooldown: one step"));
        }

        switch (activator)
        {
            case ISpellHoldingActivator holder:
                var useText = holder is WandActivator ? "Firing it casts" : "Reading it casts";
                var castsText = $"Casts: {holder.Spell.Name}";
                stats.Add(new ItemComparisonStat("activator:casts", castsText, null, HigherIsBetter: true, $"{useText} {holder.Spell.Name}, without the spell's own costs.", TooltipTitle: castsText));
                break;

        }

        return stats;
    }

    /// <summary>The Resources section's lines: what using it spends that it holds itself -- a wand's charges, later ammunition. Empty for anything that holds none.</summary>
    public static IReadOnlyList<ItemComparisonStat> ExtractResourceStats(IActionActivator activator) => activator switch
    {
        WandActivator wand => [new ItemComparisonStat("resource:charges", $"Charges: {wand.Charges}/{wand.MaxCharges}", wand.MaxCharges, HigherIsBetter: true, "Each use spends one charge.", TooltipTitle: $"Charges: {wand.Charges}/{wand.MaxCharges}")],
        _ => [],
    };

    /// <summary>
    /// The targeting's values, as used when previewed: its range when it has a path, and its shape's size when the shape
    /// has one. Advanced gives them as the target schematic's labels ("10", "r 3", plus the cone's width, a ring's inner
    /// radius and the callouts); Simple, which draws no schematic, as lines ("Range 10", "Radius 3", "Cone 4").
    /// </summary>
    /// <param name="mode">Advanced puts a scaled value's change after it. The tooltip is the same in both: it is titled by the value ("Lobbed 3", "Splash 2") over what it means, then a scaled value's breakdown; the range's says what its path does (TargetPathText).</param>
    public static IReadOnlyList<ItemComparisonStat> ExtractTargetingStats(IActionActivator activator, ActivatablePreview? preview = null, DetailsMode mode = DetailsMode.Advanced, EffectTextNames? names = null)
    {
        var declared = activator.Targeting;
        var targeting = preview?.Targeting ?? declared;
        var simple = mode == DetailsMode.Simple;
        var shownNames = names ?? EffectTextNames.None;
        var stats = new List<ItemComparisonStat>(2);
        if (TargetSchematicPlanner.ShowsRange(targeting))
        {
            var pathText = TargetPathText.Of(targeting);
            stats.Add(TargetingStat(TargetingRangeKey, "Range", simple ? "Range " : string.Empty, TargetPathText.Word(targeting), value => $"{pathText}\nCan be aimed up to {value} tiles away.", declared.MaximumRange, preview?.Range, mode, shownNames));
        }

        if (TargetSchematicPlanner.AreaMeasureOf(targeting) is { } measure)
        {
            var splashes = measure == TargetSchematicAreaMeasure.Radius && targeting.TargetModeAffects == TargetModeAffects.MarkedOnly;
            var shape = ShapeWordOf(targeting.Shape);
            var (label, prefix, simplePrefix, titleWord) = measure switch
            {
                TargetSchematicAreaMeasure.Radius when splashes => ("Splash radius", "Splash ", "Splash radius ", "Splash"),
                TargetSchematicAreaMeasure.Radius => ($"{shape} radius", "r ", "Radius ", shape),
                TargetSchematicAreaMeasure.Length => ($"{shape} length", string.Empty, $"{shape} ", shape),
                _ => ($"{shape} width", string.Empty, $"{shape} width ", shape),
            };
            stats.Add(TargetingStat(TargetingAreaSizeKey, label, simple ? simplePrefix : prefix, titleWord, value => AreaDescriptionOf(targeting, splashes, value), declared.AreaSize, preview?.AreaSize, mode, shownNames));
        }

        if (simple)
        {
            return stats;
        }

        if (targeting.Shape.HasFlag(TargetShape.Cone))
        {
            stats.Add(TargetingStat(TargetingKeyOf(TargetSchematicLabel.ConeWidth), "Cone width", string.Empty, "Cone Width", static value => $"The cone is {value} tiles wide at its far end.", declared.AreaSize, preview?.AreaSize, mode, shownNames));
        }

        if (targeting.Shape.HasFlag(TargetShape.Ring))
        {
            var innerRadius = System.Math.Max(0, (int)(preview?.AreaSize?.Value ?? declared.AreaSize) - 1);
            stats.Add(new ItemComparisonStat(TargetingKeyOf(TargetSchematicLabel.InnerRadius), $"r {innerRadius}", null, HigherIsBetter: true,
                $"The ring leaves everything within {innerRadius} tiles of its centre untouched.", TooltipTitle: $"Ring Inner Radius {innerRadius}"));
        }

        foreach (var callout in TargetSchematicPlanner.CalloutsOf(targeting))
        {
            stats.Add(CalloutStat(callout, targeting));
        }

        return stats;
    }

    /// <summary>The shape a targeting's area size measures, as its tooltip's title names it: "Circle", "Cone".</summary>
    private static string ShapeWordOf(TargetShape shape)
    {
        foreach (var named in (ReadOnlySpan<TargetShape>)[TargetShape.Circle, TargetShape.Ring, TargetShape.Square, TargetShape.Cross, TargetShape.Line, TargetShape.Cone, TargetShape.Wall])
        {
            if (shape.HasFlag(named))
            {
                return named.ToString();
            }
        }

        return shape.ToString();
    }

    /// <summary>What a targeting's area size covers: "Affects everything within 2 tiles of where it lands."</summary>
    private static string AreaDescriptionOf(TargetingSpec targeting, bool splashes, string value)
    {
        var atCaster = targeting.Anchor == TargetAnchor.Caster;
        var centre = atCaster ? "you" : "where it lands";
        var shape = targeting.Shape;
        return splashes ? $"Affects everything within {value} tiles of where it lands. In Target mode, only the creature you mark."
            : shape.HasFlag(TargetShape.Circle) ? $"Affects everything within {value} tiles of {centre}."
            : shape.HasFlag(TargetShape.Ring) ? $"Affects a band one tile thick, {value} tiles out from {centre}."
            : shape.HasFlag(TargetShape.Square) ? $"Affects a square reaching {value} tiles out from {centre} on every side."
            : shape.HasFlag(TargetShape.Cross) ? $"Affects a plus sign around {centre}, its arms {value} tiles long."
            : shape.HasFlag(TargetShape.Line) ? $"Affects a straight line {value} tiles long, {(atCaster ? "from you toward where you aim" : "onward from where it lands")}."
            : shape.HasFlag(TargetShape.Cone) ? $"Affects a cone {value} tiles long that widens as it goes, {(atCaster ? "from you toward where you aim" : "onward from where it lands")}."
            : $"Affects a line {value} tiles long across your aim, centred on {(atCaster ? "the tile beside you" : "where it lands")}.";
    }

    public const string TargetingRangeKey = "targeting:Range";

    public const string TargetingAreaSizeKey = "targeting:AreaSize";

    /// <summary>The label an aura's radius dimension shows: "r 4", its tooltip titled by the aura.</summary>
    public static ItemComparisonStat AuraRadiusStat(TargetSchematicAura aura) =>
        new(TargetingKeyOf(TargetSchematicLabel.AuraRadius), $"r {aura.Reach}", aura.Reach, HigherIsBetter: true,
            aura.IsLightOnly
                ? $"The {aura.Aura.Name} aura's light fades out {aura.Reach} tiles from where it is held or placed."
                : $"The {aura.Aura.Name} aura reaches {aura.Reach} tiles from where it is held or placed.",
            TooltipTitle: $"{aura.Aura.Name} Aura {aura.Reach}");

    /// <summary>The key of the targeting stat a schematic's label slot shows.</summary>
    public static string TargetingKeyOf(TargetSchematicLabel label) => $"targeting:{label}";

    /// <summary>An Advanced callout's text, its tooltip's title and its tooltip; a callout is never compared.</summary>
    private static ItemComparisonStat CalloutStat(TargetSchematicLabel callout, TargetingSpec targeting)
    {
        var (text, title, tooltip) = callout switch
        {
            TargetSchematicLabel.MinimumRange => ($"min {targeting.MinimumRange}", $"Minimum Range {targeting.MinimumRange}", $"It can't be aimed nearer than {targeting.MinimumRange} tiles away."),
            TargetSchematicLabel.HitCount => HitCountText(targeting.ProjectileHitCount),
            TargetSchematicLabel.PathEnd => ("Set distance", "Set Distance", "Unless something stops it, it flies on past the aimed tile to its full range."),
            TargetSchematicLabel.Walls when targeting.PathWalls == PathWallRule.BouncesOffWalls => ($"bounces ×{targeting.WallBounceCount}", $"Bounces ×{targeting.WallBounceCount}", $"It bounces off walls, up to {targeting.WallBounceCount} {(targeting.WallBounceCount == 1 ? "time" : "times")}."),
            TargetSchematicLabel.Walls => ("through walls", "Through Walls", "It goes on through walls."),
            TargetSchematicLabel.AimSight => ("Required LoS", "Line of Sight Required", "You must be able to see the tile you aim at."),
            TargetSchematicLabel.ShapeSight => ("Blocked by walls", "Blocked by Walls", "Walls block it from reaching what they hide from where it lands."),
            _ => ("one target", "One Target", "In Target mode it affects only the creature you mark."),
        };
        return new ItemComparisonStat(TargetingKeyOf(callout), text, null, HigherIsBetter: true, tooltip, TooltipTitle: title);
    }

    private static (string Text, string Title, string Tooltip) HitCountText(ushort hitCount) => hitCount switch
    {
        0 => ("hits none", "Hits None", "It passes over every creature on the way."),
        TargetingSpec.AllEntitiesOnPath => ("hits all", "Hits All", "It hits every creature in its path."),
        _ => ($"hits {hitCount}", $"Hits {hitCount}", $"It hits the creatures on the way, stopping on the {Ordinal(hitCount)}."),
    };

    private static string Ordinal(int number) => (number % 100) switch
    {
        11 or 12 or 13 => $"{number}th",
        _ => (number % 10) switch
        {
            1 => $"{number}st",
            2 => $"{number}nd",
            3 => $"{number}rd",
            _ => $"{number}th",
        },
    };

    /// <summary>prefix and the value as used, its tooltip titled "{titleWord} {value}" over what describe says of the value, then its breakdown (named by label) when it differs from declared; in Advanced mode, its change after it.</summary>
    private static ItemComparisonStat TargetingStat(string key, string label, string prefix, string titleWord, Func<string, string> describe, int declared, PreviewedValue? asUsed, DetailsMode mode, EffectTextNames names)
    {
        var value = asUsed?.Value ?? declared;
        var stat = new ItemComparisonStat(key, $"{prefix}{value}", value, HigherIsBetter: true, describe($"{value}"), TooltipTitle: $"{titleWord} {value}");
        if (asUsed is null)
        {
            return stat;
        }

        ShownValue[] shown = [new ShownValue(label, asUsed, static amount => $"{amount:0.#}")];
        if (PreviewedValueText.Change(shown) is var (changeText, isBuff))
        {
            var withBreakdown = stat with { TooltipText = FormattedText.Join("\n", [describe($"{value}"), PreviewedValueText.Tooltip(shown, names) ?? FormattedText.Empty]) };
            return mode == DetailsMode.Advanced ? withBreakdown with { ChangeText = changeText, ChangeIsBuff = isBuff } : withBreakdown;
        }

        return stat;
    }

    /// <summary>"Cooldown: 3s": lower is better, and none is best (ValueWhenAbsent 0).</summary>
    private static ItemComparisonStat CooldownStat(ushort frames, string seconds, string tooltip) =>
        new("activator:cooldown", $"Cooldown: {seconds}", frames, HigherIsBetter: false, tooltip, Unit: StatUnit.Frames, ValueWhenAbsent: 0, TooltipTitle: $"Cooldown: {seconds}");

    /// <summary>Same Ceiling(frames / GameFrameRate.FramesPerSecond) idiom ActionActivatorFormatting/ModifierDisplayFormatting already use.</summary>
    private static string FormatSeconds(ushort frames) => $"{(int)System.Math.Ceiling(frames / (float)GameFrameRate.FramesPerSecond)}s";
}
