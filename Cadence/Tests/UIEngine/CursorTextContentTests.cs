using Microsoft.Xna.Framework;
using UIEngine.Input;
using UIEngine.UI.Content;

namespace Cadence.Tests.UIEngine;

/// <summary>The cursor's one message line: a brief message shows over a held one, and neither ends the other.</summary>
[TestClass]
[DoNotParallelize]
public sealed class CursorTextContentTests
{
    private readonly object _owner = new();
    private readonly CursorTextContent _cursorText = new(new PointerState(), TestFonts.Shared);

    private void PassTheBriefMessage()
    {
        for (var frame = 0; frame < Engine.Utilities.GameTiming.FramesForSeconds(1f); frame++)
        {
            _cursorText.Update(new GameTime());
        }
    }

    [TestMethod]
    public void ABriefMessage_ShowsOverAHeldOne_WhichThenReturns()
    {
        _cursorText.ShowPersistent(_owner, "Drop");
        _cursorText.Show("Copied");
        Assert.AreEqual("Copied", _cursorText.ShownText);

        PassTheBriefMessage();

        Assert.AreEqual("Drop", _cursorText.ShownText);
    }

    [TestMethod]
    public void ShowingOrHidingAHeldMessage_LeavesABriefOneShowing()
    {
        _cursorText.Show("Copied");
        _cursorText.ShowPersistent(_owner, "Drop");
        Assert.AreEqual("Copied", _cursorText.ShownText);

        _cursorText.HidePersistent(_owner);
        Assert.AreEqual("Copied", _cursorText.ShownText);

        PassTheBriefMessage();
        Assert.AreEqual(string.Empty, _cursorText.ShownText);
    }

    [TestMethod]
    public void OnlyItsOwner_HidesAHeldMessage()
    {
        _cursorText.ShowPersistent(_owner, "Drop");

        _cursorText.HidePersistent(new object());
        Assert.AreEqual("Drop", _cursorText.ShownText);

        _cursorText.HidePersistent(_owner);
        Assert.AreEqual(string.Empty, _cursorText.ShownText);
    }
}
