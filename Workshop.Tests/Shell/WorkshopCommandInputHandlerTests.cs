using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI;
using Workshop.Tests.DebugTab;

namespace Workshop.Tests.Shell;

/// <summary>A shell command's hotkey: run while typing, left to a text box that has its own use for it, and held back while a question is open.</summary>
[TestClass]
[DoNotParallelize]
public sealed class WorkshopCommandInputHandlerTests
{
    private static readonly KeyboardState UndoKeys = new(Keys.LeftControl, Keys.Z);

    private readonly DebugTabHarness.RecordingStatus _status = new();
    private int _runs;

    private WorkshopCommandInputHandler HandlerOver(UiLayerStack layers, Func<bool>? isLeftToTextBox = null) =>
        new(new WorkshopCommand("Undo", Keys.Z, KeyModifiers.Control, _ => _runs++) { IsLeftToTextBox = isLeftToTextBox }, layers, _status);

    [TestMethod]
    [DataRow(true, true, 0)]
    [DataRow(true, false, 1)]
    [DataRow(false, true, 1)]
    public void ACommandLeftToATextBox_RunsOnlyWhenNothingElseTakesTyping(bool isTakingTypedText, bool isLeftToTextBox, int expectedRuns)
    {
        HandlerOver(new UiLayerStack(), () => isLeftToTextBox).HandleKeys(UndoKeys, new KeyboardState(), isTakingTypedText);

        Assert.AreEqual(expectedRuns, _runs);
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

            handler.HandleKeys(UndoKeys, new KeyboardState(), isTakingTypedText: false);
            Assert.AreEqual(0, _runs);

            harness.Layers.CloseMenuWindow(question);
            handler.HandleKeys(UndoKeys, new KeyboardState(), isTakingTypedText: false);
            Assert.AreEqual(1, _runs);
        }
        finally
        {
            File.Delete(optionsPath);
        }
    }
}
