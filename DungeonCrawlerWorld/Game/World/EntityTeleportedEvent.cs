namespace Game.World;

/// <summary>Published when an entity is teleported (EntityTeleporter), after its EntityMovedEvent, so what an entity was walking toward ends.</summary>
/// <remarks>Immediate, not IBufferedEvent. PlayerCommands stops the player's walk and drops the buffered command on it.</remarks>
public readonly record struct EntityTeleportedEvent(int EntityId);
