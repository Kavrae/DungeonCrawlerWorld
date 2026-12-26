using Game.Content;

namespace Game.Modules.Actions;

/// <summary>The rule an ActionTiming keeps by itself: a use costing a step of its user's movement is FreeCast.</summary>
internal static class ActionTimingRules
{
    public static ContentRuleProblem? ProblemWith(ActionTimingCategory category, ActionCooldownKind cooldown) =>
        cooldown == ActionCooldownKind.CostsMovement && category != ActionTimingCategory.FreeCast
            ? new ContentRuleProblem(ActionTimingKeys.Cooldown, "Only a FreeCast timing can cost its user's movement (\"ck\": \"CostsMovement\").")
            : null;

    /// <summary>Why timing can't have the cooldowns it names, as a sentence; null when it names one or none.</summary>
    /// <remarks>Only a timing made in code can name both: a record holds one choice (ActionCooldownKind).</remarks>
    public static string? RivalCooldownsProblem(ActionTiming timing, string definedBy) =>
        timing is { UsesMovementCooldown: true, CooldownFrames: not null }
            ? $"{definedBy} costs its user's movement and has a cooldown of its own ({timing.CooldownFrames} frames): a timing has one or the other."
            : null;
}
