using Engine.Math;
using Game.Blueprints;
using Game.Modules.Class;
using Game.Modules.Class.Components;
using Game.Spawning;
using Game.World;

namespace Game.Admin;

/// <summary>A blueprint an admin command can name: its registry id and what to call it.</summary>
/// <cleanupVersion>1</cleanupVersion>
public readonly record struct BlueprintChoice(ushort BlueprintId, string Name);

/// <summary>Admin Mode's spawn, apply and class removal commands: every blueprint that can be spawned where the cursor is, or applied to an entity under it, and every class that can be taken back from one.</summary>
/// <remarks>
/// A debugging tool over EntityFactory, not a gameplay path. The lists are read from the registry
/// each time they are asked for, so a blueprint composed at runtime appears in them too.
/// </remarks>
/// <cleanupVersion>1</cleanupVersion>
public sealed class BlueprintAdminCommands(EntityFactory factory, BlueprintRegistry definitions, ClassGrants classGrants, ClassAdvancement classAdvancement, IPlayerQuery playerQuery)
{
    /// <summary>Every blueprint that declares enough to be spawned on its own, by name.</summary>
    public IReadOnlyList<BlueprintChoice> Spawnable() => Choices(static blueprint => blueprint.IsSpawnable);

    /// <summary>Every race, and every other blueprint that can't be spawned alone but does something when built onto an entity -- a class, a trait -- by name. A class feature comes only with its class, and a combination with its classes.</summary>
    public IReadOnlyList<BlueprintChoice> Applicable() => Choices(IsApplicable);

    /// <summary>Spawns blueprintId at position, on position's layer; false when it landed off the map.</summary>
    public bool Spawn(ushort blueprintId, Vector3Int position)
    {
        factory.LoadContentFor(blueprintId);
        return factory.Spawn(SpawnRequest.At(blueprintId, position)) != EntityFactory.NoEntity;
    }

    /// <summary>Whether blueprintId can be applied to entityId, and why not: one that brings a class keeps to ClassGrants' rules.</summary>
    public bool CanApply(int entityId, ushort blueprintId, out string? reason)
    {
        reason = BringsClass(blueprintId)
            ? classGrants.RefusalOf(entityId, blueprintId) switch
            {
                ClassGrantRefusal.None => null,
                ClassGrantRefusal.AlreadyHeld => "already has it",
                ClassGrantRefusal.NpcClassLimit => $"an NPC can have {ClassSlotsComponent.MaximumClasses} classes",
                ClassGrantRefusal.BeforeFirstClassFloor => $"from floor {ClassAdvancementRule.FirstClassFloor}",
                var refusal => throw new System.Diagnostics.UnreachableException($"{refusal} for a permanent class."),
            }
            : null;
        return reason is null;
    }

    /// <summary>Applies blueprintId to entityId, through ClassGrants when it brings a class, and gives the player any class that makes automatic. False, changing nothing, when CanApply refuses it.</summary>
    /// <remarks>While the player's first class is still to be chosen, applying one they could choose is choosing it, as taking the offer is: it sets what later floors offer, and closes the offer.</remarks>
    public bool Apply(int entityId, ushort blueprintId)
    {
        if (BringsClass(blueprintId))
        {
            var isPlayer = entityId == playerQuery.PlayerEntityId;
            if (isPlayer && classAdvancement.Take(ClassAdvancementRule.FirstClassFloor, blueprintId))
            {
                return true;
            }

            if (!classGrants.Grant(entityId, blueprintId, ClassGrantKind.Direct))
            {
                return false;
            }

            if (isPlayer)
            {
                classAdvancement.GrantAutomatic();
            }

            return true;
        }

        factory.Apply(entityId, blueprintId);
        return true;
    }

    private bool BringsClass(ushort blueprintId) => definitions.Resolve(blueprintId).Classes.Count > 0;

    /// <summary>Every class entityId can lose, in the order it gained them (ClassGrants.RemovableClasses).</summary>
    public IReadOnlyList<BlueprintChoice> RemovableClasses(int entityId) =>
        [.. classGrants.RemovableClasses(entityId).Select(classId => new BlueprintChoice(classId, definitions.Get(classId).Name))];

    /// <inheritdoc cref="ClassGrants.Remove"/>
    public bool RemoveClass(int entityId, ushort classId) => classGrants.Remove(entityId, classId);

    /// <summary>A race, or not spawnable with something to build: a blueprint, a race or class, actions, stat modifiers, immunities, auras or occupancy -- a definition that only declares appearance would change nothing on a live entity.</summary>
    private bool IsApplicable(ResolvedBlueprint blueprint)
    {
        if (blueprint.Definition.Race is not null)
        {
            return true;
        }

        if (blueprint.IsSpawnable || blueprint.Definition.ClassFeature is not null || blueprint.Definition.ClassCombination is not null)
        {
            return false;
        }

        foreach (var partId in blueprint.BuildOrder)
        {
            var part = definitions.Get(partId);
            if (part.Build is not null || part.Race is not null || part.Class is not null || part.Actions.Count > 0 || part.StatModifiers.Count > 0 || part.Immunities.Count > 0 || part.Auras.Count > 0 || part.NonBlocking is not null)
            {
                return true;
            }
        }

        return false;
    }

    private List<BlueprintChoice> Choices(Func<ResolvedBlueprint, bool> include)
    {
        var choices = new List<BlueprintChoice>();
        for (var id = (ushort)1; id <= definitions.Count; id++)
        {
            var blueprint = definitions.Resolve(id);
            if (include(blueprint))
            {
                choices.Add(new BlueprintChoice(id, blueprint.Definition.Name));
            }
        }

        choices.Sort(static (left, right) => string.Compare(left.Name, right.Name, StringComparison.Ordinal));
        return choices;
    }
}
