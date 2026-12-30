using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.Events;
using Engine.Math;
using Game.Blueprints;
using Game.Floors;
using Game.Modules.Class.Components;
using Game.Notifications;
using Game.World;

namespace Game.Modules.Class;

/// <summary>The classes the player may choose, and gains, by reaching floors: a first class, then what that class's rules give (ClassAdvancementRule).</summary>
/// <remarks>
/// Nothing is stored for an offer: it is open while the player has reached its floor, holds no class gained from it
/// (ClassMembershipComponent.AdvancementFloor) and has something left to choose. So one left alone waits across floors, and a
/// first class chosen late still gives what the floors since would have, except a class for one floor, whose offer lapses with
/// the floor. Only the first class's rules are read, the one
/// taken from FirstClassFloor's offer: holding four of a group never makes four sets of offers, and a class from an achievement or
/// Admin Mode never changes the path.
/// </remarks>
public sealed class ClassAdvancement(ComponentManager componentManager, BlueprintRegistry definitions, ClassGrants classGrants, FloorProgress floorProgress, IPlayerQuery playerQuery, EventBus eventBus, MathUtility keptFeaturesRandom)
{
    private readonly PackedComponentPool<ClassSlotsComponent> _slots = componentManager.GetPackedPool<ClassSlotsComponent>();
    private readonly MultiComponentPool<ClassMembershipComponent> _memberships = componentManager.GetMultiPool<ClassMembershipComponent>();

    /// <summary>Every choice open to the player now, earliest floor first.</summary>
    public IReadOnlyList<ClassOffer> Offers()
    {
        if (floorProgress.CurrentFloor < ClassAdvancementRule.FirstClassFloor)
        {
            return [];
        }

        var held = ReadHeld();
        if (held.FirstClassId is null)
        {
            var startingClasses = StartingClassesNotIn(held);
            return startingClasses.Count == 0 ? [] : [new ClassOffer(ClassAdvancementRule.FirstClassFloor, startingClasses)];
        }

        return [.. OpenRules(held).Where(static open => !open.Rule.IsAutomatic).Select(static open => new ClassOffer(open.Floor, open.Choices, open.Rule.IsForEachFloor))];
    }

    /// <summary>Gives the player classId from floor's offer, for good or for that floor as the offer says, then whatever that makes automatic. False, changing nothing, when no open offer of that floor has it.</summary>
    /// <remarks>Between frames only.</remarks>
    public bool Take(int floor, ushort classId)
    {
        if (Offers().Where(offer => offer.Floor == floor && offer.ClassIds.Contains(classId)).ToList() is not [var taken]
            || !Grant(classId, floor, taken.IsForThisFloorOnly))
        {
            return false;
        }

        GrantAutomatic();
        return true;
    }

    /// <summary>Gives the player every class their first class's automatic rules now do.</summary>
    /// <remarks>Between frames only. Called on entering a floor and after each class the player gains, but not after one is lost, which would give an automatic class straight back.</remarks>
    public void GrantAutomatic()
    {
        var hasGranted = true;
        while (hasGranted)
        {
            hasGranted = false;
            foreach (var (rule, floor, choices) in OpenRules(ReadHeld()).Where(static open => open.Rule.IsAutomatic))
            {
                foreach (var classId in choices)
                {
                    hasGranted |= Grant(classId, floor, rule.IsForEachFloor);
                }
            }
        }
    }

    /// <summary>Takes every class the player holds only until floor ends, keeping each of its features by its rule's chance, and notifies them of what was kept and lost.</summary>
    /// <remarks>Between frames only. A feature the player already keeps, or that another class they hold brings, isn't rolled.</remarks>
    public void EndClassesFor(int floor)
    {
        var playerEntityId = playerQuery.PlayerEntityId;
        var ending = new List<ClassMembershipComponent>();
        _memberships.CopyAll(playerEntityId, ending);
        ending.RemoveAll(membership => !membership.EndsWith(floor));
        if (ending.Count == 0)
        {
            return;
        }

        var firstClassRules = ReadHeld().FirstClassId is { } firstClassId ? definitions.Classes.Get(firstClassId).Class!.Advancement : [];
        var advancementKeepChance = firstClassRules.FirstOrDefault(static rule => rule.IsForEachFloor)?.FeatureKeepChance ?? 0f;
        foreach (var membership in ending.OrderBy(static membership => membership.AcquisitionOrder))
        {
            var keepChance = membership.AdvancementFloor > 0 ? advancementKeepChance : 0f;
            var features = classGrants.FeaturesLostWith(playerEntityId, membership.ClassId);
            var kept = features.Where(_ => keptFeaturesRandom.NextDouble() < keepChance).ToList();
            classGrants.Keep(playerEntityId, membership.ClassId, kept);
            classGrants.Remove(playerEntityId, membership.ClassId);
            NotifyEnded(membership.ClassId, kept, [.. features.Except(kept)]);
        }
    }

    private void NotifyEnded(ushort classId, IReadOnlyList<ushort> kept, IReadOnlyList<ushort> lost)
    {
        var text = $"Kept for good: {NamesOf(kept)}\nLost: {NamesOf(lost)}";
        eventBus.Publish(new NotificationRequestedEvent(NotificationCategory.System, text, ShowImmediately: true, Title: $"{definitions.Get(classId).Name} has ended"));

        string NamesOf(IReadOnlyList<ushort> featureIds) => featureIds.Count == 0 ? "nothing" : string.Join(", ", featureIds.Select(id => definitions.Get(id).Name));
    }

    private bool Grant(ushort classId, int floor, bool isForThisFloorOnly) => isForThisFloorOnly
        ? classGrants.Grant(playerQuery.PlayerEntityId, classId, ClassGrantKind.TemporaryForFloor, expiresAfterFloor: (ushort)floor, advancementFloor: (ushort)floor)
        : classGrants.Grant(playerQuery.PlayerEntityId, classId, ClassGrantKind.Advancement, advancementFloor: (ushort)floor);

    /// <summary>The first class's rules that apply now and have something left to give, earliest floor first.</summary>
    /// <returns>Each with the floor it applies to: the current one for a rule that IsForEachFloor.</returns>
    private List<(ClassAdvancementRule Rule, int Floor, List<ushort> Choices)> OpenRules(HeldClasses held)
    {
        var open = new List<(ClassAdvancementRule, int, List<ushort>)>();
        if (held.FirstClassId is not { } firstClassId)
        {
            return open;
        }

        var firstClass = definitions.Classes.Get(firstClassId).Class!;
        foreach (var rule in firstClass.Advancement.OrderBy(static rule => rule.Floor))
        {
            var floor = rule.IsForEachFloor ? floorProgress.CurrentFloor : rule.Floor;
            if (rule.Floor > floorProgress.CurrentFloor
                || held.AdvancementFloors.Contains(floor)
                || rule.Group.Count(classGuid => held.All.Contains(definitions.GetId(classGuid))) < rule.RequiredGroupHeld)
            {
                continue;
            }

            var choices = (rule.OffersSubclasses ? firstClass.Subclasses : [])
                .Concat(rule.Group)
                .Select(definitions.GetId)
                .Where(classId => !held.ForGood.Contains(classId))
                .Concat(rule.OffersStartingClasses ? StartingClassesNotIn(held) : [])
                .Distinct()
                .ToList();
            if (choices.Count > 0)
            {
                open.Add((rule, floor, choices));
            }
        }

        return open;
    }

    private List<ushort> StartingClassesNotIn(HeldClasses held)
    {
        var startingClasses = new List<ushort>();
        for (var id = (ushort)1; id <= definitions.Count; id++)
        {
            if (definitions.Get(id).Class is { IsStartingClass: true } && !held.ForGood.Contains(id))
            {
                startingClasses.Add(id);
            }
        }

        return startingClasses;
    }

    private HeldClasses ReadHeld()
    {
        var playerEntityId = playerQuery.PlayerEntityId;
        var all = new List<ushort>();
        ClassQueries.CopyTo(_slots, _memberships, playerEntityId, all);

        var memberships = new List<ClassMembershipComponent>();
        _memberships.CopyAll(playerEntityId, memberships);
        return new HeldClasses(
            memberships.Where(static membership => membership.AdvancementFloor == ClassAdvancementRule.FirstClassFloor).Select(static membership => (ushort?)membership.ClassId).FirstOrDefault(),
            all,
            [.. all.Except(memberships.Where(static membership => !membership.IsPermanent).Select(static membership => membership.ClassId))],
            [.. memberships.Where(static membership => membership.AdvancementFloor > 0).Select(static membership => (int)membership.AdvancementFloor)]);
    }

    /// <param name="ForGood">The classes of All that no floor's end takes.</param>
    /// <param name="AdvancementFloors">The floors whose offers the player has taken.</param>
    private sealed record HeldClasses(ushort? FirstClassId, List<ushort> All, HashSet<ushort> ForGood, HashSet<int> AdvancementFloors);
}
