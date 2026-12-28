using Engine.Events;
using Game.World;

namespace Game.Modules.Health;

/// <summary>Announces that an entity's health ran out.</summary>
public static class EntityDeaths
{
    /// <summary>Publishes EntityDiedEvent for entityId, killed by source; nothing for the player, who doesn't die yet (TODO.md "Death at 0 HP").</summary>
    /// <remarks>For whoever involved, unlike EntityDamagedEvent, which only the player's own hits publish. The caller has checked entityId was alive until now.</remarks>
    public static void Publish(EventBus eventBus, IPlayerQuery playerQuery, int entityId, ActionSource source)
    {
        if (entityId != playerQuery.PlayerEntityId)
        {
            eventBus.Publish(new EntityDiedEvent(entityId, source));
        }
    }
}
