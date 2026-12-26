using Engine.Tiles;
using Game.Content;
using Game.Modules.Core.Components;

namespace Game.Modules.Actions;

/// <summary>Checks that every activation the build's registered content defines has targeting that means what it says: Target mode only where it makes sense, and no setting that would do nothing.</summary>
/// <remarks>
/// A melee swing (Delivery.Melee) and an Adjacent shape anchored on the caster strike the tiles around the caster, with no
/// tile aimed at to mark anyone on, so either must be TargetingModes.GroundOnly. A minimum range past the aim's maximum
/// (TargetingSpec.AimRanges) fails, and so does any setting the targeting never reads: a maximum range on a Placed shape
/// anchored on its caster (aimed within its own area), Self away from the caster or SingleTarget on it, an area size on
/// shapes with no size, a Lobbed path that doesn't land on its aim, hit counts and path ends without a Projectile, wall
/// rules without a path, bounces without BouncesOffWalls, and what Target mode affects where only tiles are aimed at (GroundOnly). Layers to reach between (CrossLayers) are refused on a melee
/// swing and on a shape anchored on its caster, which strike around the caster where it stands, and must be at least two. Never marking its
/// user (NeverMarksUser) is refused where nobody is marked (GroundOnly) and where the user is the target (a Self shape on the
/// caster, GameTags.TargetingSelf). ProblemsOf is the same rules for one definition, for one made at
/// runtime. Run beside ToggleContentValidation, so a mod breaking it fails
/// its dry run.
/// </remarks>
internal static class TargetingContentValidation
{
    /// <exception cref="InvalidOperationException">A definition offers Target mode it can't have, naming the definition and why.</exception>
    public static void EnsureValid(GameModuleContext context)
    {
        foreach (var action in context.Actions.Definitions)
        {
            ThrowFirst(ProblemsOf(action));
        }

        foreach (var item in context.Items.Definitions)
        {
            ThrowFirst(ProblemsOf(item));
        }
    }

    /// <summary>Every targeting rule action breaks, as a sentence naming it.</summary>
    public static IReadOnlyList<string> ProblemsOf(ActionDefinition action) => [.. ProblemsOf(action.Activator.Targeting, TargetingUse.Of(action), $"Action '{action.Name}'").Select(static problem => problem.Message)];

    /// <summary>Every targeting rule item breaks, as a sentence naming it; none for an item with no activator.</summary>
    public static IReadOnlyList<string> ProblemsOf(Inventory.ItemDefinition item) =>
        item.Activator is { } activator ? [.. ProblemsOf(activator.Targeting, TargetingUse.Of(item), $"Item '{item.Name}'").Select(static problem => problem.Message)] : [];

    /// <summary>The shapes AreaSize sizes.</summary>
    private const TargetShape SizedShapes = TargetShape.Line | TargetShape.Cone | TargetShape.Circle | TargetShape.Ring | TargetShape.Wall | TargetShape.Square | TargetShape.Cross;

    /// <summary>The settings (TargetingKeys) that targeting never reads as use's: any value but the default in one is refused, blaming it (a potion's minimum range by PotionTargetingContentValidation).</summary>
    public static IReadOnlySet<string> UnreadKeysOf(TargetingSpec targeting, TargetingUse use)
    {
        var isPlacedOnCaster = targeting.Anchor == TargetAnchor.Caster && targeting.Path == TargetPath.Placed;
        var hasSize = (targeting.Shape & SizedShapes) != 0;
        var marksNobody = targeting.Modes == TargetingModes.GroundOnly;
        var unread = new HashSet<string>(StringComparer.Ordinal);
        AddWhen(isPlacedOnCaster, TargetingKeys.MaximumRange);
        AddWhen(!hasSize, TargetingKeys.AreaSize);
        AddWhen(use.IsPotion || (isPlacedOnCaster && !hasSize), TargetingKeys.MinimumRange);
        AddWhen(targeting.Path != TargetPath.Projectile, TargetingKeys.PathEnd);
        AddWhen(targeting.Path != TargetPath.Projectile, TargetingKeys.ProjectileHitCount);
        AddWhen(targeting.Path == TargetPath.Placed, TargetingKeys.PathWalls);
        AddWhen(targeting.Path == TargetPath.Placed || targeting.PathWalls != PathWallRule.BouncesOffWalls, TargetingKeys.WallBounceCount);
        AddWhen(marksNobody, TargetingKeys.TargetModeAffects);
        AddWhen(marksNobody || targeting.IsSelfOnly || use.IsTaggedSelf, TargetingKeys.NeverMarksUser);
        AddWhen(use.IsMelee || targeting.Anchor == TargetAnchor.Caster, TargetingKeys.CrossLayers);
        return unread;

        void AddWhen(bool isUnread, string key)
        {
            if (isUnread)
            {
                unread.Add(key);
            }
        }
    }

    /// <summary>Every rule targeting breaks as use's, each blaming a field of the spec.</summary>
    /// <remarks>
    /// The order fields lead in: Path, Shape, Anchor, then the rest, so a shape its anchor doesn't fit blames the anchor. It
    /// blames the shape where no anchor could fit: a Self potion, a SingleTarget toggle, or both shapes at once.
    /// </remarks>
    public static IReadOnlyList<ContentRuleProblem> ProblemsOf(TargetingSpec targeting, TargetingUse use, string definedBy)
    {
        var problems = new List<ContentRuleProblem>();
        var unread = UnreadKeysOf(targeting, use);
        AddUnreadSettings(targeting, use, unread, definedBy, problems);

        if (!unread.Contains(TargetingKeys.MinimumRange) && targeting.MinimumRange > targeting.AimRanges.MaximumRange)
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.MinimumRange, $"{definedBy} has a minimum range ({targeting.MinimumRange}) past the farthest it can be aimed ({targeting.AimRanges.MaximumRange}): nothing could be aimed at."));
        }

        if (targeting.CrossLayers != MapLayers.None)
        {
            AddCrossLayerProblems(targeting, use, definedBy, problems);
        }

        if (targeting.NeverMarksUser)
        {
            AddNeverMarksUserProblems(targeting, use, definedBy, problems);
        }

        if (targeting.Modes == TargetingModes.GroundOnly)
        {
            return problems;
        }

        if (use.IsMelee)
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.Modes, $"{definedBy} is Delivery.Melee but offers Target mode: a melee activation must be TargetingModes.GroundOnly."));
        }

        if ((targeting.Shape & TargetShape.Adjacent) != 0 && targeting.Anchor == TargetAnchor.Caster)
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.Modes, $"{definedBy} has an Adjacent shape anchored on its caster but offers Target mode: it strikes the tiles around its caster, so it must be TargetingModes.GroundOnly."));
        }

        return problems;
    }

    private static void AddNeverMarksUserProblems(TargetingSpec targeting, TargetingUse use, string definedBy, List<ContentRuleProblem> problems)
    {
        if (targeting.Modes == TargetingModes.GroundOnly)
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.NeverMarksUser, $"{definedBy} never marks its user but offers no Target mode, so it never marks anyone: leave the setting out."));
        }

        if (targeting.IsSelfOnly)
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.NeverMarksUser, $"{definedBy} never marks its user but has a Self shape anchored on its caster, which reaches no one else."));
        }

        if (use.IsTaggedSelf)
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.NeverMarksUser, $"{definedBy} never marks its user but is tagged Targeting.Self, which uses it on them."));
        }
    }

    private static void AddCrossLayerProblems(TargetingSpec targeting, TargetingUse use, string definedBy, List<ContentRuleProblem> problems)
    {
        if (System.Numerics.BitOperations.PopCount((uint)targeting.CrossLayers) < 2)
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.CrossLayers, $"{definedBy} reaches between map layers but names only {targeting.CrossLayers}: name every layer it reaches between, its user's included, or none."));
        }

        if (use.IsMelee)
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.CrossLayers, $"{definedBy} is Delivery.Melee but reaches between map layers ({targeting.CrossLayers}): a melee activation stays on its user's own."));
        }

        if (targeting.Anchor == TargetAnchor.Caster)
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.CrossLayers, $"{definedBy} is anchored on its caster but reaches between map layers ({targeting.CrossLayers}): it lands around its caster, on the caster's own."));
        }
    }

    /// <summary>Adds each setting targeting holds that it never reads, naming the definition and the setting.</summary>
    private static void AddUnreadSettings(TargetingSpec targeting, TargetingUse use, IReadOnlySet<string> unread, string definedBy, List<ContentRuleProblem> problems)
    {
        if (targeting.MaximumRange != 0 && unread.Contains(TargetingKeys.MaximumRange))
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.MaximumRange, $"{definedBy} has a maximum range ({targeting.MaximumRange}) but is placed around its caster, where it is aimed within its own area size: leave the maximum range out."));
        }

        if (targeting.MinimumRange != 0 && !use.IsPotion && unread.Contains(TargetingKeys.MinimumRange))
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.MinimumRange, $"{definedBy} has a minimum range ({targeting.MinimumRange}) but its shape ({targeting.Shape}) is placed around its caster and has no size: leave the minimum range out."));
        }

        var hasSelf = (targeting.Shape & TargetShape.Self) != 0;
        var hasSingleTarget = (targeting.Shape & TargetShape.SingleTarget) != 0;
        if (targeting.Anchor == TargetAnchor.PathEnd && hasSelf)
        {
            problems.Add(new ContentRuleProblem(use.IsPotion || hasSingleTarget ? TargetingKeys.Shape : TargetingKeys.Anchor, $"{definedBy} has a Self shape where its path ends: Self is the caster's own tiles, at a Caster anchor; the end tile is SingleTarget."));
        }

        if (targeting.Anchor == TargetAnchor.Caster && hasSingleTarget)
        {
            problems.Add(new ContentRuleProblem(use.IsToggleAction || hasSelf ? TargetingKeys.Shape : TargetingKeys.Anchor, $"{definedBy} has a SingleTarget shape anchored on its caster: SingleTarget is the end tile, at a PathEnd anchor; the caster's own tiles are Self."));
        }

        if (targeting.AreaSize != 0 && unread.Contains(TargetingKeys.AreaSize))
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.AreaSize, $"{definedBy} has an area size ({targeting.AreaSize}) but its shape ({targeting.Shape}) has no size: leave the area size out."));
        }

        if (targeting.PathEnd != ProjectilePathEnd.AtAimedTile && unread.Contains(TargetingKeys.PathEnd))
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.PathEnd, targeting.Path == TargetPath.Lobbed
                ? $"{definedBy} has a Lobbed path ending {targeting.PathEnd}: a Lobbed path always lands on its aimed tile, so leave the path end out."
                : $"{definedBy} has a projectile path end ({targeting.PathEnd}) but its path is {targeting.Path}: only a Projectile reads it."));
        }

        if (targeting.ProjectileHitCount != 0 && unread.Contains(TargetingKeys.ProjectileHitCount))
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.ProjectileHitCount, $"{definedBy} has a projectile hit count ({targeting.ProjectileHitCount}) but its path is {targeting.Path}: only a Projectile reads it."));
        }

        if (targeting.TargetModeAffects != TargetModeAffects.Area && unread.Contains(TargetingKeys.TargetModeAffects))
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.TargetModeAffects, $"{definedBy} says what Target mode affects ({targeting.TargetModeAffects}) but offers no Target mode: leave the setting out."));
        }

        if (targeting.PathWalls != PathWallRule.StopsAtWall && unread.Contains(TargetingKeys.PathWalls))
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.PathWalls, $"{definedBy} has a path wall rule ({targeting.PathWalls}) but no path: leave it out."));
        }

        if (targeting.WallBounceCount != 0 && unread.Contains(TargetingKeys.WallBounceCount))
        {
            problems.Add(new ContentRuleProblem(TargetingKeys.WallBounceCount, $"{definedBy} has a wall bounce count ({targeting.WallBounceCount}) but its path doesn't bounce off walls: leave it out."));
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
