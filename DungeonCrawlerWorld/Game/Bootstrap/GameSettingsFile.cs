using Engine.Settings;

namespace Game.Bootstrap;

/// <summary>The module settings the game ships, the lowest layer over the defaults in code (SettingsLayer.Game).</summary>
public static class GameSettingsFile
{
    /// <summary>The copy in the program's own output, from Content/Settings.</summary>
    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "Settings", FileSettingsSource.FileName);

    public static ISettingsSource Read() => FileSettingsSource.Read(DefaultPath, SettingsLayer.Game);
}
