using Engine.Settings;
using Presentation.Input;
using Presentation.Settings;
using UIEngine.Input;

namespace Tests.Fixtures;

/// <summary>The game's actions with some of them on keys a player chose.</summary>
internal static class TestInputActions
{
    /// <param name="choices">Each action's binding, as the settings file writes one.</param>
    public static InputActionMap With(params (InputAction Action, string Binding)[] choices)
    {
        var path = Path.Combine(Path.GetTempPath(), $"TestInputActions-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, $"{{ {string.Join(", ", choices.Select(static choice => $"\"{choice.Action.Setting.QualifiedName}\": \"{choice.Binding}\""))} }}");
        try
        {
            return new InputActionMap(GameInputActions.All, UserSettingsStore.Open(path, TestPlayerSettings.All, static problem => Assert.Fail(problem)));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
