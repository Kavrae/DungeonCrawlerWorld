using Engine.ECS.Properties;

namespace Game.Modules.Achievements.Components;

/// <summary>A class an unlocked achievement owes the player, waiting for them to close that achievement's notification and, after that, for the first floor a crawler can have a class on.</summary>
/// <param name="achievementId">The achievement that owes the class.</param>
/// <param name="classId">The class, as a BlueprintRegistry id.</param>
/// <param name="isClaimed">Whether the notification has been closed.</param>
[DescribedComponent]
public readonly partial struct UnclaimedAchievementClassComponent(Guid achievementId, ushort classId, bool isClaimed = false)
{
    [PropertyMeaning(GamePropertyMeanings.AchievementId)]
    [ReadOnlyProperty]
    public Guid AchievementId { get; init; } = achievementId;

    [PropertyMeaning(GamePropertyMeanings.BlueprintId)]
    [ReadOnlyProperty]
    public ushort ClassId { get; init; } = classId;

    [ReadOnlyProperty]
    public bool IsClaimed { get; init; } = isClaimed;
}
