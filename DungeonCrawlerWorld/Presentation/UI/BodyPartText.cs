using Engine.Tags;
using Engine.Text;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Actions;
using Game.Modules.Health;
using Game.Modules.Health.Components;

namespace Presentation.UI;

/// <summary>Which body parts an action or item lands on, as its Activation section reads it: "Single body part" or "Split between all body parts", the rule in the tooltip.</summary>
/// <remarks>
/// Read from its damage, heal and status entries, nested ones included; a status held on the entity as a whole names no
/// part and adds nothing. One line when every entry agrees, otherwise one per rule, each led by the keyword of the first
/// entry using it ("Heal: Split between all body parts").
/// </remarks>
public static class BodyPartText
{
    public const string Single = "Single body part";

    public const string Split = "Split between all body parts";

    public const string SplitTooltip = "The amount is divided evenly between every body part.";

    /// <summary>The lines for definition: none when nothing it does names a body part.</summary>
    public static IReadOnlyList<ItemComparisonStat> StatsOf(ActivatableDefinition definition)
    {
        var rules = new List<(string Text, string Tooltip, FormattedText Keyword)>();
        Collect(definition.Effects, definition.Tags, rules);
        if (rules.Count == 0)
        {
            return [];
        }

        var distinct = rules.DistinctBy(static rule => (rule.Text, rule.Tooltip)).ToList();
        if (distinct.Count == 1)
        {
            return [new ItemComparisonStat("bodyPart", distinct[0].Text, null, HigherIsBetter: true, distinct[0].Tooltip)];
        }

        return distinct.Select((rule, index) => new ItemComparisonStat(
            $"bodyPart:{index}",
            new FormattedTextBuilder().Append(rule.Keyword).Append($": {rule.Text}").Build(),
            null,
            HigherIsBetter: true,
            rule.Tooltip)).ToList();
    }

    private static void Collect(IReadOnlyList<Effect> effects, GameplayTagSet tags, List<(string Text, string Tooltip, FormattedText Keyword)> rules)
    {
        foreach (var effect in effects)
        {
            foreach (var entry in effect.Entries)
            {
                switch (entry)
                {
                    case DirectDamage damage:
                        rules.Add(Rule(damage.BodyPartTargetMode, damage.BodyPart, "Damage", EffectKeywords.DamageTypeColorOf(damage.Portions[0].Type)));
                        break;
                    case DirectHeal heal:
                        rules.Add(Rule(heal.BodyPartTargetMode, heal.BodyPart, "Heal", Game.Content.GameTextColorNames.Health));
                        break;
                    case StatusEffectGrant status when status.BodyPart.Kind != BodyPartTargetingKind.Unspecified:
                        rules.Add((Single, SingleTooltip(status.BodyPart, BodyPartTargetMode.SingleTarget), EffectFormatting.FormatStatusEffect(string.Empty, status.Type)));
                        break;
                }

                Collect(entry.NestedEffects, tags, rules);
            }
        }
    }

    private static (string Text, string Tooltip, FormattedText Keyword) Rule(BodyPartTargetMode mode, BodyPartTargeting bodyPart, string keyword, string? colorName) =>
        mode == BodyPartTargetMode.All
            ? (Split, SplitTooltip, KeywordOf(keyword, colorName))
            : (Single, SingleTooltip(bodyPart, mode), KeywordOf(keyword, colorName));

    private static FormattedText KeywordOf(string keyword, string? colorName) =>
        new FormattedTextBuilder().Append(keyword, EffectKeywords.Style(colorName)).Build();

    /// <summary>Which one part it lands on: the part bodyPart names, else mode's pick.</summary>
    private static string SingleTooltip(BodyPartTargeting bodyPart, BodyPartTargetMode mode) => bodyPart.Kind switch
    {
        BodyPartTargetingKind.Type => $"Lands on {PartName(bodyPart.PartType)}.",
        BodyPartTargetingKind.GroundContact => "Lands on the part touching the ground: the feet.",
        BodyPartTargetingKind.Random => "Lands on a random body part.",
        _ => mode == BodyPartTargetMode.LowestPercentage ? "Lands on the most hurt body part." : "Lands on a random body part.",
    };

    private static string PartName(BodyPartType type) => type switch
    {
        BodyPartType.Head => "the head",
        BodyPartType.Torso => "the torso",
        BodyPartType.Arm => "an arm",
        BodyPartType.Leg => "a leg",
        BodyPartType.Hand => "a hand",
        BodyPartType.Foot => "a foot",
        BodyPartType.Internal => "an internal organ",
        BodyPartType.Wing => "a wing",
        BodyPartType.Binding => "the binding",
        _ => type.ToString().ToLowerInvariant(),
    };
}
