using Cadence.Tests.WorkshopTests.DebugTab;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI;
using Workshop;

namespace Cadence.Tests.WorkshopTests.Shell;

/// <summary>A shell command's hotkey: run while typing, and held back while a question is open or, for one that waits for it, while an open list takes typed text.</summary>
[TestClass]
[DoNotParallelize]
public sealed class WorkshopCommandInputHandlerTests
{
    private static FrameKeys PressUndoKeys(bool isTyped = false)
    {
        var keys = new FrameKeys(InputActionMap.Empty);
        keys.Begin(new KeyboardState(Keys.LeftControl, Keys.Z), new KeyboardState());
        for (var pressIndex = 0; isTyped && pressIndex < keys.PressCount; pressIndex++)
        {
            keys.MarkUsed(pressIndex, KeyPressState.Typing);
        }

        return keys;
    }

    private readonly DebugTabHarness.RecordingStatus _status = new();
    private int _runs;

    private WorkshopCommandInputHandler HandlerOver(UiLayerStack layers, DropdownController? dropdowns = null, bool waitsForOpenList = false) =>
        new(new WorkshopCommand("Undo", Keys.Z, KeyModifiers.Control, _ => _runs++) { WaitsForOpenList = waitsForOpenList }, layers, dropdowns ?? new DropdownController(new ElementPoolService(), new UiRenderService()), _status);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ACommand_RunsWhetherOrNotSomethingIsTypedIn(bool isTyped)
    {
        HandlerOver(new UiLayerStack()).HandleKeys(PressUndoKeys(isTyped));

        Assert.AreEqual(1, _runs);
    }

    [TestMethod]
    public void WhileAQuestionIsOpen_NoCommandRuns()
    {
        var optionsPath = Path.Combine(Path.GetTempPath(), $"command-input-{Guid.NewGuid():N}.json");
        try
        {
            using var harness = new DebugTabHarness(optionsPath);
            var question = harness.Pool.CreateElement<Window>(null, new ElementOptions { Layout = new ElementLayoutOptions { Size = new Microsoft.Xna.Framework.Vector2(200, 100), DisplayMode = ElementDisplayMode.Fixed } });
            question.Initialize();
            harness.Layers.OpenMenuWindow(question);
            var handler = HandlerOver(harness.Layers);

            handler.HandleKeys(PressUndoKeys());
            Assert.AreEqual(0, _runs);

            harness.Layers.CloseMenuWindow(question);
            handler.HandleKeys(PressUndoKeys());
            Assert.AreEqual(1, _runs);
        }
        finally
        {
            File.Delete(optionsPath);
        }
    }

    [TestMethod]
    [DataRow(true, false, 0)]
    [DataRow(false, false, 1)]
    [DataRow(true, true, 1)]
    public void UnderAnOpenList_ACommandThatWaits_RunsOnlyWhenTheListIsTheTextBoxsOwn(bool waitsForOpenList, bool isTheBoxsOwnList, int expectedRuns)
    {
        var optionsPath = Path.Combine(Path.GetTempPath(), $"command-input-{Guid.NewGuid():N}.json");
        try
        {
            using var harness = new DebugTabHarness(optionsPath);
            var textBox = harness.Pool.CreateElement<TextBox>(null, new ElementOptions { Layout = new ElementLayoutOptions { Size = new Microsoft.Xna.Framework.Vector2(200, 24), DisplayMode = ElementDisplayMode.Fixed } });
            textBox.Initialize();
            harness.Layers.Add(UiLayer.DynamicHud, textBox);
            textBox.LeavesUndoToOwner = isTheBoxsOwnList;
            var dropdowns = harness.ContextMenus.Dropdowns;
            harness.Input.AddInputHandler(HandlerOver(harness.Layers, dropdowns, waitsForOpenList));
            harness.Input.FocusElement(textBox);
            textBox.HandleTextInput("abc");
            DropdownOption[] options = [new("Paste", null, true, static () => { })];
            if (isTheBoxsOwnList)
            {
                dropdowns.OpenBelow(textBox, options);
            }
            else
            {
                harness.ContextMenus.Open(new Microsoft.Xna.Framework.Vector2(300, 200), options);
            }

            Assert.IsTrue(dropdowns.IsOpen);
            harness.Input.Update(new KeyboardState(Keys.LeftControl, Keys.Z), new MouseState());

            Assert.AreEqual(expectedRuns, _runs);
            Assert.AreEqual("abc", textBox.OriginalText);
        }
        finally
        {
            File.Delete(optionsPath);
        }
    }
}
