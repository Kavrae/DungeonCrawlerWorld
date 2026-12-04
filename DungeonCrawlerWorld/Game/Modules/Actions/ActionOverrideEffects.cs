
using Engine.Tags;
using Game.Effects;
using Game.Effects.Entries;

namespace Game.Modules.Actions;

/// <summary>
/// Builds a per-instance ActionDefinition.Override for the common "flat damage differs per race"
/// case (ActionInstanceComponent.Override's own doc comment) -- finds the portion of damageType in every
/// DirectDamage entry across baseDefinition's Effects and replaces its flat range with a fixed value, preserving
/// every other portion, every other field on that entry (e.g. BodyPart) and everything else on the definition.
/// Centralizes the with-reconstruction in one tested place instead of every grant site hand-rolling
/// it and risking a silently-dropped field, mirroring WandGrantEffects.Grant's identical role for
/// item Overrides.
/// </summary>
public static class ActionOverrideEffects
{
    /// <exception cref="InvalidOperationException">baseDefinition deals no damage of damageType.</exception>
    public static ActionDefinition OverrideFlatDamage(ActionDefinition baseDefinition, GameplayTag damageType, ushort flatDamage)
    {
        var replaced = false;
        var effects = baseDefinition.Effects
            .Select(effect => effect with { Entries = effect.Entries.Select(entry => ReplaceFlatDamage(entry, damageType, flatDamage, ref replaced)).ToList() })
            .ToList();

        return replaced
            ? baseDefinition with { Effects = effects }
            : throw new InvalidOperationException($"An override of '{baseDefinition.Name}' sets its {damageType} damage, but it deals none.");
    }

    private static IEffectEntry ReplaceFlatDamage(IEffectEntry entry, GameplayTag damageType, ushort flatDamage, ref bool replaced)
    {
        if (entry is not DirectDamage directDamage)
        {
            return entry;
        }

        var portions = new DamagePortion[directDamage.Portions.Count];
        var replacedHere = false;
        for (var index = 0; index < portions.Length; index++)
        {
            var portion = directDamage.Portions[index];
            if (portion.Type == damageType)
            {
                portion = portion with { Minimum = (short)flatDamage, Maximum = (short)flatDamage };
                replacedHere = true;
            }

            portions[index] = portion;
        }

        if (!replacedHere)
        {
            return entry;
        }

        replaced = true;
        return directDamage with { Portions = portions };
    }
}
