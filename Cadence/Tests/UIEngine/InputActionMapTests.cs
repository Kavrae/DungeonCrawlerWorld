using System.Text.Json;
using Engine.Settings;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;

namespace Cadence.Tests.UIEngine;

[TestClass]
public sealed class InputActionMapTests
{
    private const KeyModifiers AnyModifiers = KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Alt;

    private static readonly InputAction Walk = ActionOn("Walk", InputBinding.Of(Keys.A), KeyModifiers.Shift | KeyModifiers.Alt);
    private static readonly InputAction Slot = ActionOn("Slot", InputBinding.Of(Keys.D1), KeyModifiers.Control | KeyModifiers.Alt);
    private static readonly InputAction ShiftSlot = ActionOn("ShiftSlot", InputBinding.Of(Keys.D1, KeyModifiers.Shift), KeyModifiers.Control | KeyModifiers.Alt);
    private static readonly InputAction Pause = ActionOn("Pause", InputBinding.Of(Keys.Space), AnyModifiers);
    private static readonly InputAction SelectAll = new(UserSetting.Of("Test", "SelectAll", InputBinding.Of(Keys.A, KeyModifiers.Control)), "SelectAll", "Test") { IsFixed = true };
    private static readonly InputAction[] All = [Walk, Slot, ShiftSlot, Pause, SelectAll];

    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"InputActionMapTests-{Guid.NewGuid():N}");
    private readonly List<string> _reports = [];

    private static InputAction ActionOn(string name, InputBinding defaultBinding, KeyModifiers toleratedModifiers) =>
        new(UserSetting.Of("Test", name, defaultBinding), name, "Test") { ToleratedModifiers = toleratedModifiers };

    [TestCleanup]
    public void DeleteDirectory()
    {
        if (Directory.Exists(_directory))
        {
            TestDirectory.TryDelete(_directory);
        }
    }

    private UserSettingsStore OpenSettings(params (InputAction Action, string Binding)[] entries) => OpenSettingsOver(null, entries);

    private UserSettingsStore OpenSettingsOver(UserSettingsStore? below, params (InputAction Action, string Binding)[] entries)
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, below is null ? "settings.json" : "over.json");
        File.WriteAllText(path, JsonSerializer.Serialize(entries.ToDictionary(static entry => entry.Action.Setting.QualifiedName, static entry => entry.Binding)));
        return UserSettingsStore.Open(path, [.. All.Where(static action => !action.IsFixed).Select(static action => action.Setting)], _reports.Add, below: below);
    }

    [TestMethod]
    [DataRow(Keys.D1, KeyModifiers.None, "Slot")]
    [DataRow(Keys.D1, KeyModifiers.Shift, "ShiftSlot")]
    [DataRow(Keys.D1, KeyModifiers.Alt, "Slot")]
    [DataRow(Keys.D1, KeyModifiers.Shift | KeyModifiers.Alt, "ShiftSlot")]
    [DataRow(Keys.A, KeyModifiers.Shift, "Walk")]
    [DataRow(Keys.A, KeyModifiers.Control, "SelectAll")]
    [DataRow(Keys.A, KeyModifiers.Control | KeyModifiers.Shift, null)]
    [DataRow(Keys.Space, AnyModifiers, "Pause")]
    [DataRow(Keys.B, KeyModifiers.None, null)]
    public void APress_IsOneActionsAtMost(Keys key, KeyModifiers heldModifiers, string? expectedAction)
    {
        var inputActions = new InputActionMap(All);

        var pressed = All.Where(action => inputActions.Matches(action, key, heldModifiers)).Select(static action => action.Name).ToArray();

        CollectionAssert.AreEqual(expectedAction is null ? Array.Empty<string>() : [expectedAction], pressed);
    }

    [TestMethod]
    public void AMoreSpecificBinding_WinsOverOneThatToleratesTheModifier()
    {
        var settings = OpenSettings((Slot, "Shift+Key.A"));
        var inputActions = new InputActionMap(All, settings);

        Assert.IsTrue(inputActions.Matches(Slot, Keys.A, KeyModifiers.Shift));
        Assert.IsFalse(inputActions.Matches(Walk, Keys.A, KeyModifiers.Shift));
        Assert.IsTrue(inputActions.Matches(Walk, Keys.A, KeyModifiers.None));
    }

    [TestMethod]
    public void AChangedSetting_ChangesTheBindingAndItsNames()
    {
        var settings = OpenSettings();
        var inputActions = new InputActionMap(All, settings);
        var version = inputActions.Version;

        settings.Set(Pause.Setting, InputBinding.Of(Keys.PageUp));

        Assert.AreNotEqual(version, inputActions.Version);
        Assert.IsFalse(inputActions.Matches(Pause, Keys.Space, KeyModifiers.None));
        Assert.IsTrue(inputActions.Matches(Pause, Keys.PageUp, KeyModifiers.None));
        Assert.AreEqual("PgUp", inputActions.ShortNameOf(Pause));
        Assert.AreEqual("Page Up", inputActions.LongNameOf(Pause));
    }

    [TestMethod]
    public void AnActionBoundToNothing_HasNoKey_AndIsNoConflict()
    {
        var inputActions = new InputActionMap(All, OpenSettings((Pause, "None"), (Slot, "None")), _reports.Add);

        Assert.AreEqual(InputBinding.None, inputActions.BindingOf(Pause));
        Assert.AreEqual(string.Empty, inputActions.ShortNameOf(Pause));
        Assert.IsNull(inputActions.KeyTakenBy(Pause));
        Assert.IsNull(inputActions.KeyTakenBy(Slot));
        Assert.IsEmpty(_reports);
    }

    [TestMethod]
    public void AKeyTheUserChose_IsTakenFromTheActionWhoseDefaultItIs()
    {
        var settings = OpenSettings((Pause, "Key.A"));
        var inputActions = new InputActionMap(All, settings, _reports.Add);

        Assert.AreEqual(InputBinding.Of(Keys.A), inputActions.BindingOf(Pause));
        Assert.AreEqual(InputBinding.None, inputActions.BindingOf(Walk));
        Assert.AreSame(Pause, inputActions.KeyTakenBy(Walk));
        Assert.HasCount(1, _reports);

        settings.Reset([Pause.Setting]);

        Assert.AreEqual(InputBinding.Of(Keys.A), inputActions.BindingOf(Walk));
        Assert.IsNull(inputActions.KeyTakenBy(Walk));
    }

    [TestMethod]
    public void AKeyChosenTwice_GoesToTheFirstListed()
    {
        var inputActions = new InputActionMap(All, OpenSettings((Pause, "Key.K"), (Slot, "Key.K")));

        Assert.AreEqual(InputBinding.Of(Keys.K), inputActions.BindingOf(Slot));
        Assert.AreSame(Slot, inputActions.KeyTakenBy(Pause));
    }

    [TestMethod]
    [DataRow("Key.K", "Key.K", "Pause")]
    [DataRow("Key.K", null, "Slot")]
    [DataRow(null, "Key.D1", "Pause")]
    public void AKeySetInTheStore_IsTakenFromOneChosenBelow_AndThatFromADefault(string? slotBelow, string? pauseOver, string expectedHolder)
    {
        var below = OpenSettings(slotBelow is null ? [] : [(Slot, slotBelow), (Walk, slotBelow)]);
        var inputActions = new InputActionMap(All, OpenSettingsOver(below, pauseOver is null ? [] : [(Pause, pauseOver)]));

        var holder = expectedHolder == "Pause" ? Pause : slotBelow is null ? Slot : Walk;

        Assert.IsFalse(inputActions.BindingOf(holder).IsNone);
        Assert.AreSame(holder, inputActions.KeyTakenBy(Slot));
    }

    [TestMethod]
    public void AKeySetToTheDefault_KeepsItFromOneChosenBelow()
    {
        var below = OpenSettings((Walk, "Key.Space"));
        Assert.AreSame(Walk, new InputActionMap(All, below).KeyTakenBy(Pause));

        var inputActions = new InputActionMap(All, OpenSettingsOver(below, (Pause, "Key.Space")));

        Assert.AreEqual(InputBinding.Of(Keys.Space), inputActions.BindingOf(Pause));
        Assert.AreSame(Pause, inputActions.KeyTakenBy(Walk));
    }

    [TestMethod]
    public void AFixedAction_KeepsItsKeyFromOneTheUserChoseItFor()
    {
        var inputActions = new InputActionMap(All, OpenSettings((Pause, "Control+Key.A")));

        Assert.AreEqual(InputBinding.None, inputActions.BindingOf(Pause));
        Assert.AreSame(SelectAll, inputActions.KeyTakenBy(Pause));
    }
}
