using Engine.Settings;
using Microsoft.Xna.Framework;
using Presentation.Settings;
using UIEngine.UI;

namespace Tests.Fixtures;

/// <summary>The player's settings for a test that keeps them all in one store, where a game has the application's and the character's apart.</summary>
internal static class TestPlayerSettings
{
    public static readonly IReadOnlyList<UserSetting> All = [.. PlayerSettings.Application, .. PlayerSettings.Gameplay, .. PlayerSettings.Visual];

    /// <summary>How the windows start when nothing was changed, saved nowhere.</summary>
    public static UserSettingsStore NewUiLayout() => UserSettingsStore.Unsaved(UiLayoutSettings.All, "A test saves nothing.", static _ => { });

    /// <summary>Every window at its default place, on a screen with room for it; where one is left is kept as long as the instance.</summary>
    public static PlacedWindows NewPlacedWindows() => new(NewUiLayout(), new Vector2(2000, 2000));
}
