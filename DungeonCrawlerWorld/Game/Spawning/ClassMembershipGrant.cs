using Game.Modules.Class.Components;

namespace Game.Spawning;

/// <summary>How a class the player gains is recorded: how they came by it, the floor it ends after and the floor whose offer gave it (ClassMembershipComponent).</summary>
public readonly record struct ClassMembershipGrant(ClassGrantKind GrantedBy, ushort ExpiresAfterFloor, ushort AdvancementFloor);
