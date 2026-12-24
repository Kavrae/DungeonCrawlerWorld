using Game.Modules.Health.Components;

namespace Game.Modules.Health;

/// <summary>One part of a race's body plan, shared by every creature of the race -- see EntityBodyParts.</summary>
/// <remarks>
/// BaseMaximumHealth is the part's maximum before the entity's MaximumHealth modifiers, and the health it starts at without
/// any. VerticalPosition is higher-is-higher-up-the-body, meaningful only relative to the same race's other parts --
/// BodyPlanMerge places one race's parts on another's body, and BodyPartSelection.PickTopmost/PickBottommost read it.
/// Among level parts the one listed first wins, so a race lists its head first.
/// </remarks>
public readonly record struct BodyPartTemplate(string Name, BodyPartType Type, float VerticalPosition, float BaseMaximumHealth, bool IsVital);
