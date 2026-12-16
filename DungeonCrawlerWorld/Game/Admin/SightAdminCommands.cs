using Game.Modules.Sight;

namespace Game.Admin;

/// <summary>Admin Mode's sight: while it is on, the player sees every entity and the map is drawn all lit (PlayerSight.SeesEverything).</summary>
/// <remarks>The rules that act only on what the player sees (Target mode, which container takes a drop) read it through PlayerSight, so Admin Mode changes them in Game, never by Presentation answering for the player.</remarks>
public sealed class SightAdminCommands(PlayerSight playerSight)
{
    /// <summary>Whether the player sees everything.</summary>
    public bool SeesEverything
    {
        get => playerSight.SeesEverything;
        set => playerSight.SetSeesEverything(value);
    }
}
