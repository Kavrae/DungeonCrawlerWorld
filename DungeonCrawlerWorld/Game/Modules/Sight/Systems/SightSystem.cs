using Engine.ECS.Systems;

namespace Game.Modules.Sight.Systems;

/// <summary>Keeps the player's sight up to date: asks PlayerSight to work out what is in view again, which it does only when the player or the walls have changed.</summary>
/// <remarks>Runs after movement (SightModule.RunsAfter), so the view a frame ends with is from where the player stands.</remarks>
public sealed class SightSystem(PlayerSight playerSight) : ISystem
{
    public byte StripeCount => 1;

    public void Update(EngineTime time, byte stripeIndex) => playerSight.Refresh();
}
