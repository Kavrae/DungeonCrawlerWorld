namespace Game.Blueprints;

/// <summary>What a class, a class feature and a class combination may declare, checked as a blueprint is resolved: only what can be taken back from a live entity.</summary>
internal static class ClassDefinitionRules
{
    /// <exception cref="InvalidOperationException">definition is a class, a class feature or a class combination that breaks a rule; the message names both.</exception>
    public static void EnsureValid(BlueprintDefinition definition, BlueprintRegistry definitions)
    {
        string[] kinds =
        [
            .. definition.Class is not null ? ["class"] : (string[])[],
            .. definition.ClassFeature is not null ? ["class feature"] : (string[])[],
            .. definition.ClassCombination is not null ? ["class combination"] : (string[])[],
        ];
        if (kinds.Length == 0)
        {
            return;
        }

        if (kinds.Length > 1)
        {
            throw new InvalidOperationException($"'{definition.Name}' is both a {kinds[0]} and a {kinds[1]}; it can only be one.");
        }

        var kind = $"{char.ToUpperInvariant(kinds[0][0])}{kinds[0][1..]}";
        if (definition.Class is { } classFacet)
        {
            EnsureAdvancementValid(definition, classFacet, definitions);
        }

        if (definition.ClassCombination is { } combination)
        {
            EnsureNamesClasses(definition, combination, definitions);
        }

        if (NotReversible(definition) is { } declared)
        {
            throw new InvalidOperationException($"{kind} '{definition.Name}' declares {declared}, which can't be taken back when the class is lost.");
        }

        if (definition.Class is not null && GrantedDirectly(definition) is { } granted)
        {
            throw new InvalidOperationException($"Class '{definition.Name}' declares {granted} itself; what a class grants goes in a class feature it includes.");
        }

        foreach (var include in definition.Includes)
        {
            if (definitions.TryGetId(include, out var includeId) && definitions.Get(includeId) is { ClassFeature: null } other)
            {
                throw new InvalidOperationException($"{kind} '{definition.Name}' includes '{other.Name}', which isn't a class feature.");
            }
        }
    }

    private static void EnsureAdvancementValid(BlueprintDefinition definition, ClassFacet classFacet, BlueprintRegistry definitions)
    {
        foreach (var classId in classFacet.Subclasses.Concat(classFacet.Advancement.SelectMany(static rule => rule.Group)))
        {
            if (!definitions.Classes.TryGetId(classId, out _))
            {
                throw new InvalidOperationException($"Class '{definition.Name}' offers {classId}, which is not a registered class.");
            }
        }

        var floors = new HashSet<int>();
        var firstRepeatingFloor = classFacet.Advancement.Where(static rule => rule.IsForEachFloor).Select(static rule => rule.Floor).DefaultIfEmpty(int.MaxValue).Min();
        foreach (var rule in classFacet.Advancement)
        {
            var problem = rule switch
            {
                { Floor: <= ClassAdvancementRule.FirstClassFloor or > ushort.MaxValue } => $"must be after floor {ClassAdvancementRule.FirstClassFloor}, where the first class is chosen",
                { OffersSubclasses: false, OffersStartingClasses: false, Group.Count: 0 } => "offers nothing",
                { FeatureKeepChance: not (>= 0f and <= 1f) } => "has a keep chance outside 0 to 1",
                { FeatureKeepChance: > 0f, IsForEachFloor: false } => "has a keep chance for a class that is never lost",
                _ when rule.RequiredGroupHeld > rule.Group.Count => $"needs {rule.RequiredGroupHeld} of a group of {rule.Group.Count}",
                _ when !floors.Add(rule.Floor) => "is not the only one for that floor",
                _ when rule.Floor > firstRepeatingFloor => $"comes after one for every floor from {firstRepeatingFloor}",
                _ => null,
            };
            if (problem is not null)
            {
                throw new InvalidOperationException($"Class '{definition.Name}' has an advancement rule for floor {rule.Floor} that {problem}.");
            }
        }
    }

    private static void EnsureNamesClasses(BlueprintDefinition definition, ClassCombinationFacet combination, BlueprintRegistry definitions)
    {
        if (combination.Classes.Count < 2 || combination.Classes.Distinct().Count() != combination.Classes.Count)
        {
            throw new InvalidOperationException($"Class combination '{definition.Name}' must name two or more classes, each once.");
        }

        foreach (var classId in combination.Classes)
        {
            if (!definitions.Classes.TryGetId(classId, out _))
            {
                throw new InvalidOperationException($"Class combination '{definition.Name}' needs {classId}, which is not a registered class.");
            }
        }
    }

    private static string? NotReversible(BlueprintDefinition definition) => definition switch
    {
        { Race: not null } => "a race",
        { NonBlocking: not null } => "an occupancy",
        { Layer: not null } => "a map layer",
        { Size: not null } => "a size",
        { Lootbox: not null } => "a loot box",
        { Auras.Count: > 0 } => "an aura",
        _ => null,
    };

    private static string? GrantedDirectly(BlueprintDefinition definition) => definition switch
    {
        { Actions.Count: > 0 } => "actions",
        { StatModifiers.Count: > 0 } => "stat modifiers",
        { Immunities.Count: > 0 } => "immunities",
        { Behaviors.Count: > 0 } or { BehaviorModifiers.Count: > 0 } => "behaviors",
        _ => null,
    };
}
