namespace Game.Modules.Class;

/// <summary>Published by ClassGrants once an entity has gained or lost a class, with everything the class brought already in place or gone.</summary>
public readonly record struct ClassesChangedEvent(int EntityId);
