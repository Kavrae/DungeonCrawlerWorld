using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI;
using UIEngine.UI.Selection;

namespace Cadence.Tests.UIEngine;

/// <summary>Several rows of a ListEditor selected by their handles, then moved and removed together, through a real UiInputController.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ListEditorSelectionTests
{
    private sealed class Letters
    {
        private readonly ControlTestHarness _harness = new();

        public Letters(string letters, float height = 300)
        {
            Items = [.. letters.Select(letter => letter.ToString())];
            Editor = _harness.AddRoot<ListEditor>(new Vector2(50, 50), new Vector2(300, height), list => list.Configure(rowHeight: 24));
            Editor.RemoveRequested += rows =>
            {
                Requests++;
                ListRowMoves.Remove(Items, rows);
                Fill();
            };
            Editor.MoveRequested += (rows, step) =>
            {
                Requests++;
                ListRowMoves.Move(Items, rows, step);
                Fill();
            };
            Fill();
        }

        public List<string> Items { get; }

        public ListEditor Editor { get; }

        public int Requests { get; private set; }

        public string Text => string.Concat(Items);

        public string Selected => string.Concat(Editor.SelectedRows.Select(row => Items[row]));

        public void Fill() => Editor.SetRows(Items.Count, (_, _) => { });

        public void ClickHandle(int row, params Keys[] heldKeys) => _harness.Click(Editor.RowHandles.ElementAt(row).Rectangle.Center, heldKeys);

        public Button ButtonOf(int row, string label) => Editor.RowButtons.Where(button => ButtonContent.TextOf(button) == label).ElementAt(row);

        public void ClickButton(int row, string label) => _harness.Click(ButtonOf(row, label));

        public void ScrollTo(int row) => Editor.RowHandles.ElementAt(row).BringIntoView();

        public void Press(params Keys[] keys) => _harness.Press(keys);
    }

    [TestMethod]
    public void HandleClicks_SelectOne_Toggle_AndRange()
    {
        var letters = new Letters("abcde");

        letters.ClickHandle(1);
        Assert.AreEqual("b", letters.Selected);
        letters.ClickHandle(3, Keys.LeftShift);
        Assert.AreEqual("bcd", letters.Selected);
        letters.ClickHandle(2, Keys.LeftControl);
        Assert.AreEqual("bd", letters.Selected);
        letters.ClickHandle(0);
        Assert.AreEqual("a", letters.Selected);
        Assert.AreEqual(0, letters.Requests);
    }

    [TestMethod]
    public void Delete_RemovesEverySelectedRow_AsOneRequest_AndASecondDeleteRemovesNothing()
    {
        var letters = new Letters("abcde");
        letters.ClickHandle(0);
        letters.ClickHandle(2, Keys.LeftControl);
        letters.ClickHandle(3, Keys.LeftControl);

        letters.Press(Keys.Delete);

        Assert.AreEqual("be", letters.Text);
        Assert.AreEqual(1, letters.Requests);
        Assert.AreEqual("", letters.Selected);

        letters.Press(Keys.Delete);
        Assert.AreEqual(1, letters.Requests);
        letters.Press(Keys.Up);
        Assert.AreEqual("b", letters.Selected, "The keys go on from the row in the removed one's place.");
    }

    [TestMethod]
    public void ASelectedRowsButtons_ActOnEverySelectedRow_AnyOthersOnItsOwn()
    {
        var letters = new Letters("abcde");
        letters.ClickHandle(1);
        letters.ClickHandle(2, Keys.LeftControl);

        letters.ClickButton(4, ListEditor.RemoveLabel);
        Assert.AreEqual("abcd", letters.Text);
        Assert.AreEqual("bc", letters.Selected);

        letters.ClickButton(1, ListEditor.RemoveLabel);
        Assert.AreEqual("ad", letters.Text);
        Assert.AreEqual(2, letters.Requests);
    }

    [TestMethod]
    public void RowsApart_MoveTogether_KeepingTheirGap_AndStopAsABlock()
    {
        var letters = new Letters("abcde");
        letters.ClickHandle(1);
        letters.ClickHandle(3, Keys.LeftControl);

        letters.Press(Keys.LeftControl, Keys.Up);

        Assert.AreEqual("badce", letters.Text);
        Assert.AreEqual("bd", letters.Selected);
        Assert.AreEqual(1, letters.Requests);
        Assert.IsFalse(letters.ButtonOf(0, ListEditor.MoveUpLabel).Enabled);
        Assert.IsFalse(letters.ButtonOf(2, ListEditor.MoveUpLabel).Enabled, "A selected row can't leave the block behind.");
        Assert.IsTrue(letters.ButtonOf(3, ListEditor.MoveUpLabel).Enabled);

        letters.Press(Keys.LeftControl, Keys.Up);
        Assert.AreEqual("badce", letters.Text);
        Assert.AreEqual(1, letters.Requests);

        letters.ClickButton(2, ListEditor.MoveDownLabel);
        Assert.AreEqual("abcde", letters.Text);
        Assert.AreEqual("bd", letters.Selected);
    }

    [TestMethod]
    public void RowsSetByTheOwnerUnasked_SelectNothing()
    {
        var letters = new Letters("abc");
        letters.ClickHandle(1);

        letters.Items.Reverse();
        letters.Fill();

        Assert.IsEmpty(letters.Editor.SelectedRows);
    }

    [TestMethod]
    public void ARequestTheOwnerRefuses_KeepsTheSelection()
    {
        var harness = new ControlTestHarness();
        var editor = harness.AddRoot<ListEditor>(new Vector2(50, 50), new Vector2(300, 200), list => list.Configure(rowHeight: 24));
        editor.SetRows(3, (_, _) => { });

        harness.Click(editor.RowHandles.ElementAt(1));
        harness.Press(Keys.Delete);

        CollectionAssert.AreEqual(new[] { 1 }, editor.SelectedRows.ToArray());
    }

    [TestMethod]
    public void MovingByKeys_ScrollsTheFocusedRowIntoView()
    {
        var letters = new Letters("abcdefghij", height: 110);
        letters.ClickHandle(0);

        letters.Press(Keys.End);

        Assert.AreEqual("j", letters.Selected);
        Assert.IsTrue(letters.Editor.ContentRectangle.Contains(letters.Editor.RowHandles.Last().Rectangle));
        letters.Press(Keys.LeftControl, Keys.Up);
        Assert.AreEqual("abcdefghji", letters.Text);
        Assert.IsTrue(letters.Editor.ContentRectangle.Contains(letters.Editor.RowHandles.ElementAt(8).Rectangle));
    }

    [TestMethod]
    public void AnUnselectedRowsButton_LeavesTheScrollWhereItWas()
    {
        var letters = new Letters("abcdefghij", height: 110);
        letters.ClickHandle(0);
        letters.ScrollTo(row: 8);
        var top = letters.Editor.RowHandles.ElementAt(8).Rectangle.Y;

        letters.ClickButton(8, ListEditor.MoveUpLabel);

        Assert.AreEqual("abcdefgihj", letters.Text);
        Assert.AreEqual("a", letters.Selected);
        Assert.AreEqual(top, letters.Editor.RowHandles.ElementAt(8).Rectangle.Y);
    }

    [TestMethod]
    public void KeysInARowsTextBox_NeverReachTheSelectedRows()
    {
        var harness = new ControlTestHarness();
        var editor = harness.AddRoot<ListEditor>(new Vector2(50, 50), new Vector2(300, 200), list => list.Configure(rowHeight: 24));
        var textBoxes = new List<TextBox>();
        var requests = 0;
        editor.RemoveRequested += _ => requests++;
        editor.MoveRequested += (_, _) => requests++;
        editor.SetRows(3, (content, _) =>
        {
            var textBox = harness.Pool.CreateElement<TextBox>(content, new ElementOptions
            {
                Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = content.ContentSize, DisplayMode = ElementDisplayMode.Fixed },
            });
            content.AddChild(textBox);
            textBoxes.Add(textBox);
        });

        harness.Click(editor.RowHandles.ElementAt(1));
        harness.Click(textBoxes[2]);
        harness.Press(Keys.Delete);
        harness.Press(Keys.LeftControl, Keys.Up);

        Assert.AreEqual(0, requests);
        CollectionAssert.AreEqual(new[] { 1 }, editor.SelectedRows.ToArray());
    }
}
