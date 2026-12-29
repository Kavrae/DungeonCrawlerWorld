namespace Game.Blueprints;

/// <summary>What a class and its features may declare, checked as a blueprint is resolved: only what can be taken back from a live entity.</summary>
internal static class ClassDefinitionRules
{
    /// <exception cref="InvalidOperationException">definition is a class or a class feature that breaks a rule; the message names both.</exception>
    public static void EnsureValid(BlueprintDefinition definition, BlueprintRegistry definitions)
    {
        if (definition.Class is null && definition.ClassFeature is null)
        {
            return;
        }

        var kind = definition.Class is not null ? "Class" : "Class feature";
        if (definition.Class is not null && definition.ClassFeature is not null)
        {
            throw new InvalidOperationException($"'{definition.Name}' is both a class and a class feature; it can only be one.");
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
