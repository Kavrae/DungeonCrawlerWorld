namespace Game.Notifications;

/// <summary>
/// The extra fields an achievement notification shows beyond the base Text/Title -- lives in
/// Game (like NotificationCategory) so a Game-layer achievement system can build one without
/// referencing Presentation. LootboxLabel is null when the achievement carries no lootbox
/// (an achievement always comes with 0 or 1, never more).
/// </summary>
/// <param name="AchievementId">The achievement this notification announces -- what closing it claims the loot box of and class of (see AchievementRewardClaims).</param>
/// <param name="ClassLabel">The class the achievement grants, with the floor it is granted from when that is still to come; null for none.</param>
public sealed record AchievementNotificationDetails(Guid AchievementId, string RequirementText, string? LootboxLabel, string RewardText, string? ClassLabel = null);
