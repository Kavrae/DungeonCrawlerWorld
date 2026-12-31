using Engine.Settings;
using Game.Modules.Actions;
using Microsoft.Xna.Framework.Input;
using Presentation.Input;
using Presentation.Settings;
using Presentation.UI;
using UIEngine.Input;

namespace Tests.Presentation;

[TestClass]
public sealed class GameInputActionsTests
{
    [TestMethod]
    public void NoTwoActions_ShareADefaultKey_OrASettingsEntry()
    {
        foreach (var action in GameInputActions.All)
        {
            Assert.IsNull(TestFrameKeys.DefaultGameActions.KeyTakenBy(action), action.Name);
            Assert.IsNull(action.Setting.Validate(action.Setting.DefaultValue), action.Name);
        }

        CollectionAssert.AllItemsAreUnique(GameInputActions.All.Select(static action => action.Setting.QualifiedName).ToArray());
        CollectionAssert.AllItemsAreUnique(GameInputActions.All.Select(static action => action.Name).ToArray());
    }

    [TestMethod]
    public void AKeyGivenToMovementInTheSettingsFile_Walks_AndNoLongerPressesItsSlot()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"GameInputActionsTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "settings.json");
            File.WriteAllText(path, """{ "Keybinds.MoveUp": "Key.E" }""");
            var reports = new List<string>();
            var inputActions = new InputActionMap(GameInputActions.All, UserSettingsStore.Open(path, TestPlayerSettings.All, static problem => Assert.Fail(problem)), reports.Add);

            Assert.AreEqual(MovementDirections.Up, MovementKeys.HeldIn(TestFrameKeys.Of(inputActions, new KeyboardState(Keys.E))));
            Assert.AreEqual(MovementDirections.None, MovementKeys.HeldIn(TestFrameKeys.Of(inputActions, new KeyboardState(Keys.W))));
            Assert.IsFalse(TestFrameKeys.Of(inputActions, new KeyboardState(Keys.E)).CanTake(GameInputActions.ForSlot(HotkeySlot.Base2)!));
            Assert.HasCount(1, reports);
        }
        finally
        {
            TestDirectory.TryDelete(directory);
        }
    }

    [TestMethod]
    [DataRow("None", true, true)]
    [DataRow("Key.K", true, true)]
    [DataRow("Shift+Key.K", false, true)]
    [DataRow("Control+Key.K", false, true)]
    [DataRow("Alt+Key.K", false, false)]
    [DataRow("Key.Escape", false, false)]
    [DataRow("Key.Tab", false, false)]
    [DataRow("Key.LeftShift", false, false)]
    [DataRow("Mouse.Left", false, false)]
    [DataRow("Mouse.Right", false, false)]
    [DataRow("Mouse.Middle", true, true)]
    [DataRow("Mouse.Side1", true, true)]
    [DataRow("Control+Mouse.Side2", false, true)]
    [DataRow("Alt+Mouse.Side2", false, false)]
    public void WhatCanBeBound(string binding, bool toMovement, bool toOthers)
    {
        var inputBinding = InputBinding.Parse(binding, null);

        Assert.AreEqual(toMovement, GameInputActions.MoveUp.Setting.Validate(inputBinding) is null);
        Assert.AreEqual(toOthers, GameInputActions.Pause.Setting.Validate(inputBinding) is null);
    }

    [TestMethod]
    [DataRow(Keys.D1, KeyModifiers.None, "Unlockable Slot 1")]
    [DataRow(Keys.D1, KeyModifiers.Shift, "Unlockable Slot 11")]
    [DataRow(Keys.D1, KeyModifiers.Alt, "Unlockable Slot 1")]
    [DataRow(Keys.Q, KeyModifiers.Shift, null)]
    [DataRow(Keys.A, KeyModifiers.None, "Move Left")]
    [DataRow(Keys.A, KeyModifiers.Control, "Select All Items")]
    [DataRow(Keys.W, KeyModifiers.Control, null)]
    [DataRow(Keys.W, KeyModifiers.Shift, "Move Up")]
    [DataRow(Keys.Space, KeyModifiers.Control, "Pause")]
    public void ADefaultKey_WithModifiers_IsOneActionsAtMost(Keys key, KeyModifiers modifiers, string? expectedAction)
    {
        var pressed = GameInputActions.All.Where(action => TestFrameKeys.DefaultGameActions.Matches(action, key, modifiers)).Select(static action => action.Name).ToArray();

        CollectionAssert.AreEqual(expectedAction is null ? Array.Empty<string>() : [expectedAction], pressed);
    }
}
