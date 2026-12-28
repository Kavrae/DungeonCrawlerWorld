using Engine.Tags;
using Game.Effects;
using Game.Modules;
using Game.Modules.AbilityScores;
using Game.Modules.Actions;
using Game.Modules.Auras;

namespace Game.Tags;

/// <summary>Checks that every gameplay tag the build's registered content uses is declared by one of its modules and belongs to the domain of the field that holds it.</summary>
/// <remarks>
/// Run once every module is configured, so a mod whose content names an undeclared tag (a typo, or one it forgot to
/// declare) fails its dry run instead of silently never matching. Covers the tags of every action, item, terrain
/// contact and aura registered by then, and every tag an effect entry any of them holds names -- all of them
/// Activation tags (GameTagDomains) -- every damage type a hit deals (a Damage type tag), and the tags code holds in one role (AbilityScoreTagBonus's table). Content read
/// from a file is checked against its fields' domains as it is read; these checks cover what code declares too, and refuse the Damage root
/// itself anywhere: it is never a type, and Item.Junk: only the player gives it, to a stack. The
/// per-record forms (ProblemsOf) are the same rules for one definition, which a definition made at runtime is checked
/// with (Game.Content.ContentChecks).
/// </remarks>
/// <cleanupVersion>1</cleanupVersion>
public static class ContentTagValidation
{
    private const string BareDamageProblem = "'Damage', the root of the damage types, which is never a type itself: name one (Damage.Fire).";

    private const string JunkProblem = "'Item.Junk', which only the player gives, to a stack they mark: no content holds it.";

    /// <exception cref="InvalidOperationException">A definition uses a tag no module declared or that its field's domain doesn't accept, naming both.</exception>
    internal static void EnsureDeclared(GameModuleContext context)
    {
        var gameplayTags = context.GameplayTags;

        foreach (var action in context.Actions.Definitions)
        {
            ThrowFirst(ProblemsOf(gameplayTags, action, $"Action '{action.Name}'"));
        }

        foreach (var item in context.Items.Definitions)
        {
            ThrowFirst(ProblemsOf(gameplayTags, item, $"Item '{item.Name}'"));
        }

        var terrain = context.Terrain;
        for (var terrainTypeId = 1; terrainTypeId <= terrain.Count; terrainTypeId++)
        {
            if (terrain.TryGet((ushort)terrainTypeId, out var terrainDefinition))
            {
                var heldBy = $"Terrain '{terrainDefinition.Name}'";
                ThrowFirst(ProblemsOf(gameplayTags, terrainDefinition, heldBy));
            }
        }

        var auras = context.Auras;
        for (var auraId = 0; auraId < auras.Count; auraId++)
        {
            var aura = auras.Get((byte)auraId);
            ThrowFirst(ProblemsOf(gameplayTags, aura, $"Aura '{aura.Name}'"));
        }

        ThrowFirst(DomainProblemsOf(gameplayTags, GameTagDomains.AbilityScore, AbilityScoreTagBonus.Tags, nameof(AbilityScoreTagBonus)));
    }

    /// <summary>Whether a definition or an entry it holds may use tag, its domain aside: any but Damage, the root of the damage types, and Item.Junk, the player's mark on a stack.</summary>
    public static bool CanBeHeld(GameplayTag tag) => ProblemWithHolding(tag) is null;

    private static string? ProblemWithHolding(GameplayTag tag) =>
        tag == GameTags.Damage ? BareDamageProblem
        : tag == GameTags.ItemJunk ? JunkProblem
        : null;

    /// <summary>Every tag definition or an entry it holds uses that no module declared or that isn't an Activation tag, as a sentence naming heldBy.</summary>
    public static IReadOnlyList<string> ProblemsOf(GameplayTagRegistry gameplayTags, ActivatableDefinition definition, string heldBy)
    {
        var problems = new List<string>();
        AddProblems(gameplayTags, definition.Tags, heldBy, problems);
        EffectEntries.ForEach(definition, entry => AddReferenceProblems(gameplayTags, entry, heldBy, problems));
        return problems;
    }

    /// <summary>Every tag aura or an entry of its effects uses that no module declared or that isn't an Activation tag, as a sentence naming heldBy.</summary>
    public static IReadOnlyList<string> ProblemsOf(GameplayTagRegistry gameplayTags, AuraDefinition aura, string heldBy) =>
        ProblemsOf(gameplayTags, aura.Tags, aura.Effects, heldBy);

    /// <summary>Every tag terrain's contact tags or an entry of its effects uses that no module declared or that isn't an Activation tag, as a sentence naming heldBy.</summary>
    public static IReadOnlyList<string> ProblemsOf(GameplayTagRegistry gameplayTags, Game.Terrain.TerrainDefinition terrain, string heldBy) =>
        ProblemsOf(gameplayTags, terrain.ContactTags, terrain.Effects, heldBy);

    private static IReadOnlyList<string> ProblemsOf(GameplayTagRegistry gameplayTags, GameplayTagSet tags, IReadOnlyList<Effect> effects, string heldBy)
    {
        var problems = new List<string>();
        AddProblems(gameplayTags, tags, heldBy, problems);
        EffectEntries.ForEach(effects, entry => AddReferenceProblems(gameplayTags, entry, heldBy, problems));
        return problems;
    }

    private static IReadOnlyList<string> DomainProblemsOf(GameplayTagRegistry gameplayTags, GameplayTagDomain domain, IEnumerable<GameplayTag> tags, string heldBy)
    {
        var problems = new List<string>();
        foreach (var tag in tags)
        {
            if (gameplayTags.ProblemWith(domain, tag) is { } problem)
            {
                problems.Add($"{heldBy}: {problem}");
            }
        }

        return problems;
    }

    private static void AddProblems(GameplayTagRegistry gameplayTags, GameplayTagSet tags, string heldBy, List<string> problems)
    {
        foreach (var tag in tags)
        {
            if (!gameplayTags.IsDeclared(tag))
            {
                problems.Add($"{heldBy} uses gameplay tag '{tag}', which no module in this build declares.");
                continue;
            }

            if (gameplayTags.ProblemWith(GameTagDomains.Activation, tag) is { } problem)
            {
                problems.Add($"{heldBy}: {problem}");
            }
            else if (ProblemWithHolding(tag) is { } holdingProblem)
            {
                problems.Add($"{heldBy} uses {holdingProblem}");
            }
        }
    }

    private static void AddReferenceProblems(GameplayTagRegistry gameplayTags, IEffectEntry entry, string heldBy, List<string> problems)
    {
        foreach (var tag in entry.ReferencedTags)
        {
            if (!gameplayTags.IsDeclared(tag))
            {
                problems.Add($"{heldBy} has an effect that names gameplay tag '{tag}', which no module in this build declares.");
                continue;
            }

            if (gameplayTags.ProblemWith(GameTagDomains.Activation, tag) is { } problem)
            {
                problems.Add($"{heldBy} has an effect that names a tag outside its domain: {problem}");
            }
            else if (ProblemWithHolding(tag) is { } holdingProblem)
            {
                problems.Add($"{heldBy} has an effect that names {holdingProblem}");
            }
        }

        foreach (var damageType in entry.ReferencedDamageTypes)
        {
            if (!gameplayTags.IsDeclared(damageType))
            {
                problems.Add($"{heldBy} has an effect that deals damage of type '{damageType}', which no module in this build declares.");
                continue;
            }

            if (gameplayTags.ProblemWith(GameTagDomains.DamageType, damageType) is { } problem)
            {
                problems.Add($"{heldBy} has an effect that deals damage of a type outside its domain: {problem}");
            }
        }
    }

    private static void ThrowFirst(IReadOnlyList<string> problems)
    {
        if (problems.Count > 0)
        {
            throw new InvalidOperationException(problems[0]);
        }
    }
}
