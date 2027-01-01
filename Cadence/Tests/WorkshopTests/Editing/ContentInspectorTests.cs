using System.Text.Json;
using Engine.Content;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.Fields;
using UIEngine.UI.Selection;
using Workshop.Editing;
using static Cadence.Tests.WorkshopTests.Editing.ContentInspectorTestKit;
using static Cadence.Tests.WorkshopTests.Editing.EditingTestSchema;

namespace Cadence.Tests.WorkshopTests.Editing;

/// <summary>The generated inspector over a real layer stack and UiInputController: a row for every field, values shown as written when they can't be edited, and every edit handed to its owner.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ContentInspectorTests
{
    private sealed class PartsClosedWeightAdvanced : IContentInspectorSource
    {
        public IReadOnlyList<ContentReferenceChoice> ReferenceChoices(string tableName) => [];

        public IReadOnlyList<string>? TextChoices(ContentSchema schema, ContentField field) => null;

        public string? NoteFor(ContentSchema schema, ContentField field, EditableContentRecord record) => null;

        public ContentInspectorDecoration? DecorationFor(ContentSchema schema) => null;

        public bool StartsClosed(ContentSchema schema, ContentField field) => field.Key == "pr";

        public string? GroupOf(ContentSchema schema, ContentField field) => field.Key is "w" or "s" ? "Advanced" : null;
    }

    private const string ThreeParts = ",\"pr\":[{\"$\":\"Peg\",\"ln\":1},{\"$\":\"Hook\",\"ln\":2,\"op\":true},{\"$\":\"Peg\",\"ln\":3}]";

    /// <summary>Shows current compared with baseline as "Master", every edit applied at once and the rows rebuilt, as a tab does.</summary>
    private static (Harness Harness, EditableContentRecord Record) ShowCompared(string baseline, string current)
    {
        var harness = new Harness();
        var record = new EditableContentRecord(TableName, typeof(Box), current);
        harness.Inspector.ComparisonOf = shown => new ContentComparison("Master", ContentRecordDiff.Compare(baseline, shown.Json, typeof(Box), Types));
        harness.Inspector.EditRequested += edit =>
        {
            edit.Apply(record);
            harness.Inspector.RequestRebuild([]);
        };
        harness.Inspector.Show(record, []);
        return (harness, record);
    }

    [TestMethod]
    [DataRow("Name")]
    [DataRow("Count")]
    public void UndoWhileTypingInAField_IsTheRecords_AndPutsBackWhatWasTyped(string label)
    {
        var harness = new Harness();
        harness.Inspector.Show(new EditableContentRecord(TableName, typeof(Box), BoxJson), []);
        var undos = 0;
        harness.Input.AddInputHandler(new KeyPressInputHandler(Keys.Z, () =>
        {
            undos++;
            Assert.IsTrue(harness.Inspector.RevertUncommitted());
        }, firesWhileTyping: true, KeyModifiers.Control));
        var textBox = (TextBox)harness.Row(label).Editor;
        var committedText = textBox.OriginalText;
        harness.Input.FocusElement(textBox);
        textBox.HandleTextInput("7");
        Assert.AreNotEqual(committedText, textBox.OriginalText);

        harness.Press(Keys.LeftControl, Keys.Z);

        Assert.AreEqual(1, undos);
        Assert.AreEqual(committedText, textBox.OriginalText);
        Assert.IsEmpty(harness.Edits);
    }

    [TestMethod]
    public void EveryFieldOfTheSchema_HasARow_InSchemaOrder()
    {
        var harness = new Harness();
        var record = new EditableContentRecord(TableName, typeof(Box), BoxJson);

        harness.Inspector.Show(record, []);

        CollectionAssert.AreEqual(new[] { "Id", "Name", "Count", "Weight", "Sealed", "Shade", "Part", "Type", "Length", "Note" }, harness.FieldRows.Select(row => row.Description.Label.Text).ToArray());
        CollectionAssert.AreEqual(new[] { "Lid (none)", "Parts (1)", "[0] Peg" }, harness.Headers.Select(HeaderTitle).ToArray());
        Assert.AreEqual(FieldValueKind.ReadOnlyText, harness.Row("Id").Description.Kind);
        Assert.AreEqual(FieldValueKind.Integer, harness.Row("Count").Description.Kind);
        Assert.AreEqual(FieldValueKind.Choice, harness.Row("Shade").Description.Kind);
        Assert.IsTrue(harness.Row("Count").Description.IsSet);
        Assert.IsFalse(harness.Row("Weight").Description.IsSet);
    }

    [TestMethod]
    public void AWrongKindAndAnUnknownKey_AreShownAsWritten_ReadOnly()
    {
        var harness = new Harness();
        var record = new EditableContentRecord(TableName, typeof(Box), $"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Crate\",\"c\":\"lots\",\"zz\":7}}");

        harness.Inspector.Show(record, ContentSchemaValidation.Validate(record, Types, AllReferencesExist.Instance));

        Assert.AreEqual(FieldValueKind.ReadOnlyText, harness.Row("Count").Description.Kind);
        Assert.AreEqual(FieldValueKind.ReadOnlyText, harness.Row("zz (unknown field)").Description.Kind);
        Assert.IsNotNull(harness.Row("Count").TooltipText);
    }

    [TestMethod]
    public void ANumberTypedAndSubmitted_IsOneEdit_NamingItsField()
    {
        var harness = new Harness();
        var record = new EditableContentRecord(TableName, typeof(Box), BoxJson);
        harness.Inspector.Show(record, []);
        harness.Frame();
        var field = (NumericField)harness.Row("Count").Editor;

        harness.Input.FocusElement(field);
        field.SetText("7");
        harness.Press(Keys.Enter);

        var edit = Assert.ContainsSingle(harness.Edits);
        Assert.AreEqual("c", edit.MergeKey);
        Assert.IsFalse(edit.ChangesShape);
        edit.Apply(record);
        Assert.AreEqual(7, record.Find(ContentPath.Root.Key("c"))!.GetValue<long>());
    }

    [TestMethod]
    public void AddingAnObject_IsAStructuralEdit_ThatRebuildsTheRows_AndNoRowOffersAButtonOfItsOwn()
    {
        var harness = new Harness();
        var record = new EditableContentRecord(TableName, typeof(Box), BoxJson);
        harness.Inspector.Show(record, []);
        harness.Inspector.EditRequested += edit =>
        {
            edit.Apply(record);
            harness.Inspector.RequestRebuild([]);
        };

        harness.Click(harness.Headers.First(header => header.Title == "Lid (none)").Buttons[0].Rectangle.Center);

        Assert.IsTrue(Assert.ContainsSingle(harness.Edits).ChangesShape);
        CollectionAssert.Contains(harness.Headers.Select(header => header.Title).ToArray(), "Lid");
        CollectionAssert.Contains(harness.FieldRows.Select(row => row.Description.Label.Text).ToArray(), "Height");
        Assert.IsFalse(harness.FieldRows.Any(row => row.ChildElements.OfType<Button>().Any(button => button.IsVisible)));
    }

    private static string FiveParts => BoxWith(",\"pr\":[" + string.Join(",", Enumerable.Range(1, 5).Select(length => $"{{\"$\":\"Peg\",\"ln\":{length}}}")) + "]");

    private static string LengthsOf(EditableContentRecord record) =>
        string.Concat(((System.Text.Json.Nodes.JsonArray)record.Find(ContentPath.Root.Key("pr"))!).Select(part => part!["ln"]!.ToJsonString()));

    [TestMethod]
    public void SeveralElementsSelected_AreRemovedByDelete_AsOneEdit_AndASecondDeleteIsTakenAndDoesNothing()
    {
        var (harness, record) = ShowCompared(FiveParts, FiveParts);
        var keysPastTheInspector = new List<Keys>();
        harness.Host.OnKeyPressed = key =>
        {
            keysPastTheInspector.Add(key);
            return false;
        };
        harness.ClickHandle(0);
        harness.ClickHandle(2, Keys.LeftControl);
        harness.ClickHandle(4, Keys.LeftControl);
        CollectionAssert.AreEqual(new[] { 0, 2, 4 }, harness.SelectedElements);
        Assert.IsTrue(harness.Elements[0].IsExpanded, "A click on a handle never opens or closes its heading.");

        harness.Press(Keys.Delete);

        Assert.AreEqual("Remove 3 of Parts", Assert.ContainsSingle(harness.Edits).Description);
        Assert.AreEqual("24", LengthsOf(record));
        Assert.IsEmpty(harness.SelectedElements);

        harness.Press(Keys.Delete);
        Assert.HasCount(1, harness.Edits);
        CollectionAssert.DoesNotContain(keysPastTheInspector, Keys.Delete);
    }

    [TestMethod]
    public void TwoElementsApart_MoveUpTogether_StaySelected_AndStopAsABlock()
    {
        var (harness, record) = ShowCompared(FiveParts, FiveParts);
        harness.ClickHandle(1);
        harness.ClickHandle(3, Keys.LeftControl);

        harness.Press(Keys.LeftControl, Keys.Up);

        Assert.AreEqual("21435", LengthsOf(record));
        CollectionAssert.AreEqual(new[] { 0, 2 }, harness.SelectedElements);
        Assert.IsFalse(harness.Elements[2].Buttons[0].Enabled);

        harness.Press(Keys.LeftControl, Keys.Up);
        Assert.HasCount(1, harness.Edits);

        harness.Click(harness.Elements[0].Buttons[1].Rectangle.Center);
        Assert.AreEqual("12345", LengthsOf(record));
        CollectionAssert.AreEqual(new[] { 1, 3 }, harness.SelectedElements);
    }

    [TestMethod]
    public void AnUnselectedElementsButton_ActsOnItAlone_AndTheSelectionFollows()
    {
        var (harness, record) = ShowCompared(FiveParts, FiveParts);
        harness.ClickHandle(2);
        harness.ClickHandle(3, Keys.LeftShift);

        harness.Click(harness.Elements[0].Buttons[2].Rectangle.Center);

        Assert.AreEqual("Remove Parts[0]", harness.Edits[^1].Description);
        Assert.AreEqual("2345", LengthsOf(record));
        CollectionAssert.AreEqual(new[] { 1, 2 }, harness.SelectedElements);
    }

    [TestMethod]
    public void AListChangedByAnythingElse_SelectsNothing_AndOneUnchangedKeepsItsSelection()
    {
        var (harness, record) = ShowCompared(FiveParts, FiveParts);
        harness.ClickHandle(1);

        harness.Inspector.RequestRebuild([]);
        harness.Frame();
        CollectionAssert.AreEqual(new[] { 1 }, harness.SelectedElements);

        record.RemoveElement(ContentPath.Root, "pr", 0);
        harness.Inspector.RequestRebuild([]);
        harness.Frame();
        Assert.IsEmpty(harness.SelectedElements);
    }

    [TestMethod]
    public void AnUnselectedElementsButton_LeavesTheScrollWhereItWas()
    {
        var parts = BoxWith(",\"pr\":[" + string.Join(",", Enumerable.Range(1, 30).Select(length => $"{{\"$\":\"Peg\",\"ln\":{length}}}")) + "]");
        var (harness, _) = ShowCompared(parts, parts);
        harness.ClickHandle(0);
        harness.Elements[25].BringIntoView();
        var scroll = harness.Host.ScrollOffset;
        Assert.IsGreaterThan(0f, scroll.Y);

        harness.Click(harness.Elements[25].Buttons[0].Rectangle.Center);

        Assert.AreEqual("Move Parts[25] up", Assert.ContainsSingle(harness.Edits).Description);
        Assert.AreEqual(scroll, harness.Host.ScrollOffset);
        CollectionAssert.AreEqual(new[] { 0 }, harness.SelectedElements);
    }

    [TestMethod]
    public void WhenTheFocusedElementIsHidden_TheOthersStaySelected_ThroughAMove()
    {
        var current = FiveParts.Replace("\"ln\":2", "\"ln\":7").Replace("\"ln\":4", "\"ln\":9");
        var (harness, record) = ShowCompared(FiveParts, current);
        harness.Inspector.ShowsChangedOnly = true;
        harness.Frame();
        harness.ClickHandle(1);
        harness.ClickHandle(3, Keys.LeftControl);

        var length = harness.FieldRows.Last(row => row.IsVisible && row.Editor is NumericField);
        harness.Click(length.Editor.Rectangle.Center);
        ((NumericField)length.Editor).SetText("4");
        Assert.IsTrue(length.CommitUncommitted());
        harness.Inspector.RequestRebuild([]);
        harness.Frame();
        Assert.AreEqual("17345", LengthsOf(record));
        CollectionAssert.AreEqual(new[] { 1 }, harness.SelectedElements);

        harness.Click(harness.Elements[1].Buttons[1].Rectangle.Center);

        Assert.AreEqual("13745", LengthsOf(record));
        CollectionAssert.AreEqual(new[] { 2 }, harness.SelectedElements);
    }

    [TestMethod]
    public void WithOnlyChangesShown_ASelectionNeverReachesAHiddenElement()
    {
        var current = FiveParts.Replace("\"ln\":2", "\"ln\":7").Replace("\"ln\":4", "\"ln\":9");
        var (harness, record) = ShowCompared(FiveParts, current);
        harness.Inspector.ShowsChangedOnly = true;
        harness.Frame();
        harness.ClickHandle(1);

        harness.Press(Keys.LeftControl, Keys.A);
        harness.Press(Keys.Delete);

        Assert.AreEqual("135", LengthsOf(record));
    }

    [TestMethod]
    public void FocusingAField_OpensWhatHidesIt_AndFocusesItsControl()
    {
        var harness = new Harness();
        var record = new EditableContentRecord(TableName, typeof(Box), BoxJson);
        harness.Inspector.Show(record, []);
        var parts = harness.Headers.First(header => header.Title == "Parts (1)");

        harness.Click(new Point(parts.Rectangle.Left + 30, parts.Rectangle.Center.Y));
        Assert.IsFalse(harness.FieldRows.Any(row => row.Description.Label == "Length"));

        harness.Inspector.FocusField(ContentPath.Root.Key("pr").Element(0).Key("ln"));
        harness.Frame();

        Assert.IsTrue(harness.Row("Length").Editor.IsFocused);
    }

    [TestMethod]
    public void AProblem_ColoursTheNearestRowShown()
    {
        var harness = new Harness();
        var record = new EditableContentRecord(TableName, typeof(Box), BoxJson);
        var problem = new ContentFieldProblem(ContentPath.Root.Key("pr").Element(0).Key("missing"), "Parts[0] > missing", "Something is wrong.");

        harness.Inspector.Show(record, [problem]);

        Assert.AreEqual("Something is wrong.", harness.Headers.First(header => HeaderTitle(header) == "[0] Peg").TooltipText);
    }

    [TestMethod]
    public void AHintInTheDisplayName_GoesToTheTooltip_AndAMultilineFieldGetsATallRow()
    {
        var harness = new Harness();
        var record = new EditableContentRecord(TableName, typeof(Box), BoxJson);

        harness.Inspector.Show(record, []);

        Assert.AreEqual("How many in the box", harness.Row("Count").Description.Hint);
        StringAssert.StartsWith(harness.Row("Count").TooltipText?.Text, "How many in the box");
        Assert.AreEqual(FieldValueKind.MultilineText, harness.Row("Note").Description.Kind);
        Assert.AreEqual(TwoLineRowHeight(harness.Row("Note")), harness.Row("Note").CurrentSize.Y, "An empty note is two lines tall.");
    }

    [TestMethod]
    public void AMultilineRow_FitsItsLines_WhenShown_AsItIsTypedOn_AndWhenShownAgain()
    {
        var harness = new Harness();
        var longNote = string.Join(" ", Enumerable.Repeat("A note long enough to wrap onto more lines than two.", 8));
        var record = new EditableContentRecord(TableName, typeof(Box), BoxJson.TrimEnd('}') + ",\"nt\":\"" + longNote + "\"}");

        harness.Inspector.Show(record, []);
        var shownTall = harness.Row("Note").CurrentSize.Y;
        var box = (TextBox)harness.Row("Note").Editor;

        Assert.IsGreaterThan(TwoLineRowHeight(harness.Row("Note")), shownTall, "A long note is taller than two lines from the start.");
        Assert.IsLessThanOrEqualTo(box.HeightForLines(FieldRow.MultilineMaximumLines) + RowChrome(harness.Row("Note")) + 0.5f, shownTall);
        Assert.AreEqual(harness.Row("Note").ContentSize.Y, box.CurrentSize.Y, 0.5f, "The box fills its row.");

        box.SetText("Short.");

        Assert.AreEqual(TwoLineRowHeight(harness.Row("Note")), harness.Row("Note").CurrentSize.Y, 0.5f);
        Assert.AreEqual(harness.Row("Note").ContentSize.Y, box.CurrentSize.Y, 0.5f);

        harness.Inspector.Show(record, []);

        Assert.AreEqual(shownTall, harness.Row("Note").CurrentSize.Y, 0.5f, "Shown again, the row is the height it was first shown at.");
    }

    private static float RowChrome(FieldRow row) => row.CurrentSize.Y - row.ContentSize.Y;

    private static float TwoLineRowHeight(FieldRow row) => System.Math.Max(FieldRow.RowHeight, ((TextBox)row.Editor).HeightForLines(2)) + RowChrome(row);

    [TestMethod]
    public void APressOnADisabledButton_IsTaken_AndNeverReachesTheHeadingBehindIt()
    {
        var harness = new Harness();
        var record = new EditableContentRecord(TableName, typeof(Box), BoxJson);
        harness.Inspector.Show(record, []);
        var element = harness.Headers.First(header => header.Title == "[0] Peg");
        var moveUp = element.Buttons[0];
        Assert.IsFalse(moveUp.Enabled);

        harness.Click(moveUp.Rectangle.Center);

        Assert.IsEmpty(harness.Edits);
        Assert.IsTrue(harness.Headers.First(header => header.Title == "[0] Peg").IsExpanded);
        Assert.IsTrue(harness.FieldRows.Any(row => row.Description.Label == "Length"));
    }

    [TestMethod]
    public void Tab_MovesToTheNextEditableControl_SkippingReadOnlyOnes_AndShiftTabGoesBack()
    {
        var harness = new Harness();
        var record = new EditableContentRecord(TableName, typeof(Box), BoxJson);
        harness.Inspector.Show(record, []);
        harness.Frame();

        harness.Input.FocusElement(harness.Row("Note").Editor);
        harness.Press(Keys.Tab);
        Assert.IsTrue(harness.Row("Name").Editor.IsFocused, "Tab wraps past the read-only Id");

        harness.Press(Keys.Tab);
        Assert.IsTrue(harness.Row("Count").Editor.IsFocused);

        harness.Press(Keys.Tab, Keys.LeftShift);
        Assert.IsTrue(harness.Row("Name").Editor.IsFocused);
    }

    [TestMethod]
    public void ARebuild_AndShowingTheRecordAgainInANewHost_KeepTheScroll()
    {
        var harness = new Harness();
        var parts = string.Join(",", Enumerable.Range(0, 40).Select(index => $"{{\"$\":\"Hook\",\"ln\":{index}}}"));
        var record = new EditableContentRecord(TableName, typeof(Box), $"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Crate\",\"pr\":[{parts}]}}");
        harness.Inspector.Show(record, []);
        harness.Frame();
        Assert.IsGreaterThan(300f, harness.Host.MaxScrollOffset.Y);

        harness.Host.ScrollTo(new Vector2(0, 300));
        harness.Inspector.RequestRebuild([]);
        harness.Frame();
        Assert.AreEqual(300f, harness.Host.ScrollOffset.Y);

        harness.Inspector.RememberScroll();
        harness.Pool.CloseAllChildren(harness.Host);
        harness.Host.ScrollTo(Vector2.Zero);
        harness.Inspector.Attach(harness.Host);
        harness.Inspector.Show(record, []);

        Assert.IsNotEmpty(harness.FieldRows);
        Assert.AreEqual(300f, harness.Host.ScrollOffset.Y);
    }

    [TestMethod]
    public void AddingASection_ScrollsItToTheTopOfTheRows()
    {
        var harness = new Harness();
        var parts = string.Join(",", Enumerable.Range(0, 40).Select(index => $"{{\"$\":\"Hook\",\"ln\":{index}}}"));
        var record = new EditableContentRecord(TableName, typeof(Box), $"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Crate\",\"pr\":[{parts}]}}");
        harness.Inspector.EditRequested += edit =>
        {
            edit.Apply(record);
            harness.Inspector.RequestRebuild([]);
        };
        harness.Inspector.Show(record, []);
        harness.Frame();

        harness.Click(harness.Headers.Single(header => header.Title == "Lid (none)").Buttons[0].Rectangle.Center);

        var lid = harness.Headers.Single(header => header.Title == "Lid");
        Assert.AreEqual(harness.Host.ContentAbsolutePosition.Y, lid.AbsolutePosition.Y, 1f);

        harness.Host.ScrollTo(Vector2.Zero);
        harness.Click(harness.Headers.Single(header => header.Title == "Parts (40)").Buttons[0].Rectangle.Center);

        var added = harness.Headers.Single(header => header.Title.StartsWith("[40] ", StringComparison.Ordinal));
        Assert.AreEqual(harness.Host.MaxScrollOffset.Y, harness.Host.ScrollOffset.Y, "The last part can go no higher than the end of the rows.");
        Assert.IsLessThan(harness.Host.ContentAbsolutePosition.Y + harness.Host.ContentSize.Y, added.AbsolutePosition.Y + added.CurrentSize.Y);
    }

    [TestMethod]
    public void AMultiChoiceList_DrawsACheckboxOnEveryChoice()
    {
        var harness = new Harness();
        var field = harness.Pool.CreateElement<MultiChoiceField>(harness.Host, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(200, 24), DisplayMode = ElementDisplayMode.Fixed },
        });
        field.Configure(["Adjacent", "Self"], [1]);
        field.Initialize();
        harness.Host.AddChild(field);

        harness.Click(field.Rectangle.Center);
        var rows = harness.Layers[UiLayer.ContextMenu].OfType<Dropdown>().Single(dropdown => dropdown.IsVisible).ChildElements.OfType<Toggle>().ToList();

        CollectionAssert.AreEqual(new[] { false, true }, rows.Select(row => row.IsOn).ToArray());
        CollectionAssert.AreEqual(new[] { "Adjacent", "Self" }, rows.Select(row => row.ChildElements.OfType<Label>().Single().Text).ToArray());
    }

    [TestMethod]
    public void ACheckboxIsItsOwnSquare_AndANumberOnlyAsWideAsItsLimitsNeed()
    {
        var harness = new Harness();
        var record = new EditableContentRecord(TableName, typeof(Box), BoxJson);

        harness.Inspector.Show(record, []);

        Assert.AreEqual(Toggle.CheckboxSize, harness.Row("Sealed").Editor.CurrentSize.X);
        Assert.IsLessThan(harness.Row("Name").Editor.CurrentSize.X / 2, harness.Row("Count").Editor.CurrentSize.X, "Text takes the row's width; a short number doesn't.");
    }

    [TestMethod]
    public void AListElementsMoveAndRemoveButtons_FollowItsTitle_AndAddStaysAtTheRight()
    {
        var harness = new Harness();
        var record = new EditableContentRecord(TableName, typeof(Box), BoxJson);

        harness.Inspector.Show(record, []);

        var element = harness.Headers.First(header => header.Title == "[0] Peg");
        Assert.IsLessThan(element.Rectangle.Center.X, element.Buttons[^1].Rectangle.Right);
        var parts = harness.Headers.First(header => header.Title == "Parts (1)");
        Assert.IsGreaterThan(parts.Rectangle.Center.X, parts.Buttons[0].Rectangle.Left);
    }

    [TestMethod]
    public void TabWithAListOpen_ClosesItKeepingWhatWasChosen_AndMovesOn()
    {
        var harness = new Harness();
        var record = new EditableContentRecord(TableName, typeof(Box), BoxJson);
        harness.Inspector.Show(record, []);
        harness.Frame();
        var shade = (DropdownField)harness.Row("Shade").Editor;

        harness.Click(shade.Rectangle.Center);
        Assert.IsTrue(shade.IsListOpen);
        harness.Press(Keys.Down);
        harness.Press(Keys.Tab);

        Assert.IsFalse(shade.IsListOpen);
        Assert.IsEmpty(harness.Edits);
        Assert.IsTrue(harness.Row("Part").Editor.IsFocused);
    }

    private static TElement AddField<TElement>(Harness harness, Action<TElement> configure)
        where TElement : Element
    {
        var field = harness.Pool.CreateElement<TElement>(harness.Host, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(400, 24), DisplayMode = ElementDisplayMode.Fixed },
        });
        configure(field);
        harness.Host.AddChild(field);
        harness.Frame();
        return field;
    }

    [TestMethod]
    public void TickingAMultiChoiceRow_KeepsTheListOpen_WithTheRowTurned()
    {
        var harness = new Harness();
        var chosen = new List<IReadOnlyList<int>>();
        var field = AddField<MultiChoiceField>(harness, multi =>
        {
            multi.Configure(["Adjacent", "Self", "Line"], [1]);
            multi.ChoicesChanged += chosen.Add;
        });

        harness.Click(field.Rectangle.Center);
        var adjacent = OpenList(harness).ChildElements.OfType<Toggle>().First();
        harness.Click(adjacent.Rectangle.Center);

        Assert.IsTrue(field.IsListOpen);
        Assert.IsTrue(adjacent.IsOn);
        CollectionAssert.AreEqual(new[] { 0, 1 }, chosen.Single().ToArray());

        harness.Click(adjacent.Rectangle.Center);

        Assert.IsTrue(field.IsListOpen);
        Assert.IsFalse(adjacent.IsOn);
        CollectionAssert.AreEqual(new[] { 1 }, field.ChosenIndices.ToArray());
    }

    [TestMethod]
    public void EnterInASearchableField_WithNoChoiceNamedExactly_CommitsWhatWasTyped()
    {
        var harness = new Harness();
        var chosen = new List<(int Index, string Text)>();
        var field = AddField<SearchableChoiceField>(harness, searchable =>
        {
            searchable.Configure(["Goblin", "Goblin Foreman", "Orc"], 0, allowsFreeText: true);
            searchable.Chosen += (index, text) => chosen.Add((index, text));
        });

        harness.Input.FocusElement(field);
        field.SetText("gob");
        Assert.IsTrue(field.IsListOpen);
        harness.Press(Keys.Enter);

        Assert.IsFalse(field.IsListOpen);
        Assert.AreEqual((-1, "gob"), chosen.Single());
    }

    [TestMethod]
    public void EnterInASearchableField_ChoosesTheChoiceTypedExactly()
    {
        var harness = new Harness();
        var field = AddField<SearchableChoiceField>(harness, searchable => searchable.Configure(["Goblin", "Goblin Foreman", "Orc"], 0, allowsFreeText: false));

        harness.Input.FocusElement(field);
        field.SetText("goblin foreman");
        harness.Press(Keys.Enter);

        Assert.AreEqual(1, field.SelectedIndex);
        Assert.AreEqual("Goblin Foreman", field.CommittedText);
    }

    [TestMethod]
    public void CommitUncommitted_TakesAColourAndASearchableFieldsTypedText()
    {
        var harness = new Harness();
        var committed = new List<FieldValue>();
        var colour = AddField<FieldRow>(harness, row =>
        {
            row.Configure(new FieldEditorDescription("Glow", FieldValueKind.Color), FieldValue.OfColor(Color.Red));
            row.Committed += committed.Add;
        });
        var sprite = AddField<FieldRow>(harness, row =>
        {
            row.Configure(new FieldEditorDescription("Sprite", FieldValueKind.SearchableChoice) { Choices = ["goblin", "orc"], AllowsFreeText = true }, FieldValue.OfChoice(0, "goblin"));
            row.Committed += committed.Add;
        });

        ((ColorField)colour.Editor).SetText("#00FF00");
        harness.Input.FocusElement(sprite.Editor);
        ((TextBox)sprite.Editor).SetText("troll");

        Assert.IsTrue(colour.CommitUncommitted());
        Assert.IsTrue(sprite.CommitUncommitted());
        Assert.IsFalse(colour.CommitUncommitted());

        Assert.AreEqual(new Color(0, 255, 0), committed[0].Color);
        Assert.AreEqual((-1, "troll"), (committed[1].ChoiceIndex, committed[1].Text));
    }

    [TestMethod]
    public void TabFromAWindowsOnlyTabStop_CyclesWindows()
    {
        var harness = new Harness();
        var other = harness.Pool.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(900, 20), Size = new Vector2(200, 200), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = false },
        });
        other.Initialize();
        harness.Layers.Add(UiLayer.Base, other);
        var box = AddField<TextBox>(harness, _ => { });

        harness.Input.FocusElement(box);
        harness.Press(Keys.Tab);

        Assert.IsFalse(box.IsFocused);
    }

    [TestMethod]
    public void EveryValueKind_RoundTripsThroughItsRowValue()
    {
        var schema = Types.GetValueCodec(typeof(Box)).Schema;
        using var document = JsonDocument.Parse($"{{\"n\":\"Crate\",\"c\":4,\"w\":2.5,\"s\":true,\"sh\":\"Dark\"}}");
        foreach (var key in new[] { "n", "c", "w", "s", "sh" })
        {
            Assert.IsTrue(schema.TryGetField(key, out var field));
            var values = ContentFieldValues.For(field, field.Kind, null, [], []);
            var json = document.RootElement.GetProperty(key);

            Assert.IsTrue(values.CanShow(json), key);
            Assert.AreEqual(json.GetRawText(), values.JsonOf(values.ValueOf(json))!.ToJsonString(), key);
        }
    }

    [TestMethod]
    public void ALabelLongerThanItsColumn_IsDrawnCut_WithTheWholeLabelInItsTooltip()
    {
        var harness = new Harness();
        const string longLabel = "[0] StatusEffectImmunityGrant with a label far too long for its column (removed)";
        var row = harness.Pool.CreateElement<FieldRow>(harness.Host, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = new Vector2(600, FieldRow.RowHeight), DisplayMode = ElementDisplayMode.Fixed },
        });
        row.Configure(new FieldEditorDescription(longLabel, FieldValueKind.ReadOnlyText) { Depth = 3 }, FieldValue.OfText("{}"));
        harness.Host.AddChild(row);
        var shortRow = harness.Pool.CreateElement<FieldRow>(harness.Host, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = new Vector2(600, FieldRow.RowHeight), DisplayMode = ElementDisplayMode.Fixed },
        });
        shortRow.Configure(new FieldEditorDescription("Name", FieldValueKind.Text), FieldValue.OfText("Crate"));
        harness.Host.AddChild(shortRow);

        StringAssert.EndsWith(row.DrawnLabel, "...");
        Assert.IsLessThan(longLabel.Length, row.DrawnLabel.Length);
        StringAssert.StartsWith(row.TooltipText?.Text, longLabel);
        Assert.AreEqual("Name", shortRow.DrawnLabel);
        Assert.IsNull(shortRow.TooltipText);
    }

    [TestMethod]
    public void ANewRow_GivesItsEditorTheRowsWholeHeight_FromItsFirstLayout()
    {
        var harness = new Harness();
        var size = new Vector2(400, FieldRow.RowHeight);
        var row = harness.Pool.CreateElement<FieldRow>(harness.Host, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = size, MinimumSize = size, MaximumSize = size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
        });
        row.Configure(new FieldEditorDescription("Strength", FieldValueKind.Integer) { Minimum = 1, Maximum = 300 }, FieldValue.OfNumber(5));
        harness.Host.AddChild(row);
        harness.Frame();
        Assert.AreEqual(FieldRow.RowHeight, row.Editor.CurrentSize.Y, "Sized before the row's padding went, the editor was shorter than the row and its text sat low.");
        Assert.AreEqual(row.AbsolutePosition.Y, row.Editor.AbsolutePosition.Y);
    }

    [TestMethod]
    public void AMultiLineReadOnlyValue_GrowsItsRow_AndShrinksItBackForOneLine()
    {
        var harness = new Harness();
        var row = harness.Pool.CreateElement<FieldRow>(harness.Host, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = new Vector2(600, FieldRow.RowHeight), MinimumSize = new Vector2(600, FieldRow.RowHeight), MaximumSize = new Vector2(600, FieldRow.RowHeight), DisplayMode = ElementDisplayMode.Fixed },
        });
        row.Configure(new FieldEditorDescription("Reward", FieldValueKind.ReadOnlyText), FieldValue.OfText("first line\nsecond line\nthird line"));
        harness.Host.AddChild(row);

        Assert.IsGreaterThan(FieldRow.RowHeight + 10, row.CurrentSize.Y);
        Assert.AreEqual(row.CurrentSize.Y, row.Editor.CurrentSize.Y, 1f, "The value takes the row's whole height.");

        row.ShowValue(FieldValue.OfText("one line"));

        Assert.AreEqual(FieldRow.RowHeight, row.CurrentSize.Y, 1f);
    }

    [TestMethod]
    public void ALabelOnlyRow_TakesTheRowsWidth_WithItsButtonRightAfterTheText_AndCutsOnlyPastIt()
    {
        var harness = new Harness();
        const string label = "[1] StatusEffectImmunityGrant (removed)";
        FieldRow LabelOnlyRow(string text, float width)
        {
            var row = harness.Pool.CreateElement<FieldRow>(harness.Host, new ElementOptions
            {
                Layout = new ElementLayoutOptions { Size = new Vector2(width, FieldRow.RowHeight), DisplayMode = ElementDisplayMode.Fixed },
            });
            row.Configure(new FieldEditorDescription(text, FieldValueKind.ReadOnlyText) { Depth = 3, IsSet = false, IsLabelOnly = true }, FieldValue.OfText(string.Empty));
            harness.Host.AddChild(row);
            row.SetChangeMarker(true, "Removed", "Put it back");
            return row;
        }

        var wide = LabelOnlyRow(label, 600);
        Assert.AreEqual(label, wide.DrawnLabel);
        Assert.IsFalse(wide.Editor.IsVisible);
        Assert.IsTrue(wide.RevertButton.IsVisible);
        Assert.IsLessThan(wide.Rectangle.Left + 450, wide.RevertButton.Rectangle.Left);

        var narrow = LabelOnlyRow(label + " with far more text than a row this narrow can hold", 300);
        StringAssert.EndsWith(narrow.DrawnLabel, "...");
        Assert.IsLessThanOrEqualTo(narrow.Rectangle.Right, narrow.RevertButton.Rectangle.Right);
    }

    [TestMethod]
    public void ChangedOnly_ShowsEachChangedValue_ItsHeadingsAndRemovedRows_AndHidesTheRest()
    {
        var baseline = BoxWith(",\"c\":3" + ThreeParts);
        var (harness, _) = ShowCompared(baseline, BoxWith(",\"c\":5,\"pr\":[{\"$\":\"Peg\",\"ln\":1},{\"$\":\"Peg\",\"ln\":7}]"));

        harness.Inspector.ShowsChangedOnly = true;
        harness.Frame();

        string[] Shown() => [.. harness.Host.ChildElements.Where(child => child.IsVisible).Select(child => child switch { FieldSectionHeader header => header.Title, FieldRow row => row.Description.Label.Text, _ => child.GetType().Name })];
        CollectionAssert.AreEqual(new[] { "Count", "Parts (2)", "[1] Hook (removed)", "[1] Peg", "Length" }, Shown(), string.Join(" | ", Shown()));

        harness.Inspector.ShowsChangedOnly = false;
        harness.Frame();
        CollectionAssert.Contains(Shown(), "Name");
    }

    [TestMethod]
    public void ChangedOnly_WithNothingChanged_SaysSo()
    {
        var (harness, _) = ShowCompared(BoxJson, BoxJson);

        harness.Inspector.ShowsChangedOnly = true;
        harness.Frame();

        Assert.IsFalse(harness.FieldRows.Any(row => row.IsVisible));
        Assert.IsTrue(harness.Host.ChildElements.OfType<TextWindow>().Any(note => note.IsVisible && note.OriginalText.Contains("Nothing differs from Master.", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void WithNothingToCompareWith_NoRowIsMarked()
    {
        var harness = new Harness();
        harness.Inspector.Show(new EditableContentRecord(TableName, typeof(Box), BoxJson), []);

        Assert.IsFalse(harness.FieldRows.Any(row => row.IsChangeMarked));
        Assert.IsFalse(harness.Headers.Any(header => header.IsChangeMarked));
        Assert.IsFalse(harness.FieldRows.Any(row => row.RevertButton.IsVisible));
    }

    [TestMethod]
    public void AChangedValue_IsMarked_WithTheBaselineInItsTooltip_AndEveryHeadingAboveIt_WithoutARevertOfTheirOwn()
    {
        var (harness, _) = ShowCompared(BoxWith(",\"c\":3" + ThreeParts), BoxWith(",\"c\":5" + ThreeParts.Replace("\"ln\":2", "\"ln\":8", StringComparison.Ordinal)));

        var count = harness.Row("Count");
        Assert.IsTrue(count.IsChangeMarked);
        StringAssert.Contains(count.TooltipText?.Text, "Master: 3");
        Assert.IsTrue(count.RevertButton.IsVisible);
        Assert.IsFalse(harness.Row("Name").IsChangeMarked);

        var hookLength = harness.FieldRows.Where(row => row.Description.Label == "Length").ElementAt(1);
        Assert.IsTrue(hookLength.IsChangeMarked);
        StringAssert.Contains(hookLength.TooltipText?.Text, "Master: 2");

        var parts = harness.Headers.Single(header => header.Title == "Parts (3)");
        var hook = harness.Headers.Single(header => header.Title == "[1] Hook");
        Assert.IsTrue(parts.IsChangeMarked);
        Assert.IsTrue(hook.IsChangeMarked);
        Assert.IsFalse(parts.RevertButton.IsVisible);
        Assert.IsFalse(harness.Headers.Single(header => header.Title == "[0] Peg").IsChangeMarked);
    }

    [TestMethod]
    public void AValueTypedBackToTheBaseline_IsNoLongerMarked()
    {
        var baseline = BoxWith(",\"c\":3");
        var harness = new Harness();
        var record = new EditableContentRecord(TableName, typeof(Box), BoxWith(",\"c\":5"));
        harness.Inspector.ComparisonOf = shown => new ContentComparison("Master", ContentRecordDiff.Compare(baseline, shown.Json, typeof(Box), Types));
        harness.Inspector.EditRequested += edit =>
        {
            edit.Apply(record);
            harness.Inspector.Refresh([]);
        };
        harness.Inspector.Show(record, []);
        harness.Frame();
        Assert.IsTrue(harness.Row("Count").IsChangeMarked);

        var field = (NumericField)harness.Row("Count").Editor;
        harness.Input.FocusElement(field);
        field.SetText("3");
        harness.Press(Keys.Enter);

        Assert.IsFalse(harness.Row("Count").IsChangeMarked);
        Assert.IsFalse(harness.Row("Count").RevertButton.IsVisible);
    }

    [TestMethod]
    public void AClosedHeading_CountsTheChangesItHides()
    {
        var (harness, _) = ShowCompared(BoxWith(ThreeParts), BoxWith(ThreeParts.Replace("\"ln\":2", "\"ln\":8", StringComparison.Ordinal).Replace("\"ln\":3", "\"ln\":9", StringComparison.Ordinal)));
        var parts = harness.Headers.Single(header => header.Title == "Parts (3)");
        Assert.AreEqual("Parts (3)", parts.DrawnTitle);

        harness.Click(new Point(parts.Rectangle.Left + 30, parts.Rectangle.Center.Y));

        Assert.AreEqual("Parts (3) - 2 changed", harness.Headers.Single(header => header.Title == "Parts (3)").DrawnTitle);
    }

    [TestMethod]
    public void ARemovedElement_HasADimmedRowInItsPlace_WhoseRevertPutsItBack()
    {
        var baseline = BoxWith(ThreeParts);
        var (harness, record) = ShowCompared(baseline, BoxWith(",\"pr\":[{\"$\":\"Peg\",\"ln\":1},{\"$\":\"Peg\",\"ln\":3}]"));

        var removed = harness.Row("[1] Hook (removed)");
        Assert.IsFalse(removed.Description.IsSet);
        Assert.AreEqual(FieldValueKind.ReadOnlyText, removed.Description.Kind);
        Assert.IsTrue(removed.IsChangeMarked);
        var order = harness.Host.ChildElements.ToList();
        Assert.IsGreaterThan(order.IndexOf(harness.Headers.Single(header => header.Title == "[0] Peg")), order.IndexOf(removed));
        Assert.IsLessThan(order.IndexOf(harness.Headers.Single(header => header.Title == "[1] Peg")), order.IndexOf(removed));

        harness.Click(removed.RevertButton.Rectangle.Center);

        Assert.AreEqual("Revert Parts[1] to Master", harness.Edits[^1].Description);
        Assert.IsEmpty(ContentRecordDiff.Compare(baseline, record.Json, typeof(Box), Types));
        Assert.IsFalse(harness.FieldRows.Any(row => row.Description.Label.Text.EndsWith("(removed)", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void AnAddedElement_IsMarkedAdded_AndItsRevertTakesItAway()
    {
        var baseline = BoxWith(",\"pr\":[{\"$\":\"Peg\",\"ln\":1}]");
        var (harness, record) = ShowCompared(baseline, BoxWith(",\"pr\":[{\"$\":\"Peg\",\"ln\":1},{\"$\":\"Hook\",\"ln\":4}]"));
        var added = harness.Headers.Single(header => header.Title == "[1] Hook");

        StringAssert.Contains(added.TooltipText?.Text, "Added: Master doesn't have it");
        harness.Click(added.RevertButton.Rectangle.Center);

        Assert.AreEqual(baseline, record.Json);
        Assert.IsFalse(harness.Headers.Any(header => header.IsChangeMarked));
    }

    [TestMethod]
    public void RevertingAField_IsOneStructuralEdit_ThatPutsTheBaselineValueBack()
    {
        var baseline = BoxWith(",\"c\":3,\"sh\":\"Dark\"");
        var (harness, record) = ShowCompared(baseline, BoxWith(",\"c\":5"));
        var shade = harness.Row("Shade");
        StringAssert.Contains(shade.TooltipText?.Text, "Master: Dark");

        harness.Click(harness.Row("Count").RevertButton.Rectangle.Center);
        harness.Click(harness.Row("Shade").RevertButton.Rectangle.Center);

        Assert.HasCount(2, harness.Edits);
        Assert.IsTrue(harness.Edits.All(edit => edit.ChangesShape));
        Assert.IsEmpty(ContentRecordDiff.Compare(baseline, record.Json, typeof(Box), Types));
        Assert.IsFalse(harness.FieldRows.Any(row => row.IsChangeMarked));
    }

    [TestMethod]
    public void AfterAnElementWithAnEmptyRequiredTextIsAdded_NothingTypedIsLeftToPutBack_SoUndoReachesTheAdd()
    {
        var harness = new Harness(SpriteFormat.SpriteManifest.Types);
        var record = new EditableContentRecord(SpriteFormat.SpriteManifest.TableName, typeof(SpriteFormat.SpriteManifestEntry), "{\"id\":\"0g4jldDoCYiNQeivevqfsQ\",\"n\":\"AbilityScore\",\"c\":[{\"sh\":\"a.png\",\"x\":2,\"y\":8}]}");
        harness.Inspector.EditRequested += edit =>
        {
            edit.Apply(record);
            harness.Inspector.RequestRebuild([]);
        };
        harness.Inspector.Show(record, []);
        harness.Frame();
        Assert.IsFalse(harness.Inspector.RevertUncommitted(), "before");

        var cells = harness.Headers.First(header => HeaderTitle(header).StartsWith("Cells", StringComparison.Ordinal));
        harness.Click(cells.Buttons[0].Rectangle.Center);
        harness.Frame();
        StringAssert.Contains(record.Json, "\"c\":[{\"sh\":\"a.png\",\"x\":2,\"y\":8},{");

        var reverting = harness.FieldRows.Where(row => row.RevertUncommitted()).Select(row => row.Description.Label).ToList();
        Assert.IsEmpty(reverting, string.Join(", ", reverting));
    }

    [TestMethod]
    public void AListTheSourceStartsClosed_ShowsOnlyItsHeading_UntilOpened_AndAGroupHoldsItsFieldsUnderOneClosedHeading()
    {
        var harness = new Harness(source: new PartsClosedWeightAdvanced());
        var record = new EditableContentRecord(TableName, typeof(Box), BoxWith(",\"w\":2,\"s\":true" + ThreeParts));

        harness.Inspector.Show(record, []);

        Assert.IsFalse(harness.Headers.Single(header => header.Title == "Parts (3)").IsExpanded);
        Assert.IsFalse(harness.Headers.Any(header => header.Title == "[0] Peg"));
        Assert.IsFalse(harness.Headers.Single(header => header.Title == "Advanced").IsExpanded);
        Assert.IsFalse(harness.FieldRows.Any(row => row.Description.Label == "Weight" || row.Description.Label == "Sealed"));
        Assert.IsTrue(harness.FieldRows.Any(row => row.Description.Label == "Name"));

        harness.Click(harness.Headers.Single(header => header.Title == "Advanced").Rectangle.Center);

        Assert.IsTrue(harness.Headers.Single(header => header.Title == "Advanced").IsExpanded);
        Assert.IsTrue(harness.FieldRows.Any(row => row.Description.Label == "Weight"));
        Assert.IsTrue(harness.FieldRows.Any(row => row.Description.Label == "Sealed"));
        Assert.IsFalse(harness.Headers.Single(header => header.Title == "Parts (3)").IsExpanded, "Opening one heading leaves the others as they were.");
    }

    [TestMethod]
    public void AListShownByAPicker_LeavesItsOwnRowsOut_BuildsThePickedElementUnderThePicker_AndAddsWhatThePickerGives()
    {
        var source = new PartsPicked();
        var harness = new Harness(source: source);
        var record = new EditableContentRecord(TableName, typeof(Box), BoxWith(ThreeParts));

        harness.Inspector.Show(record, []);

        var titles = harness.Headers.Select(HeaderTitle).ToList();
        Assert.IsFalse(titles.Any(title => title.StartsWith("Parts", StringComparison.Ordinal)), string.Join(", ", titles));
        Assert.DoesNotContain("[0] Peg", titles);
        Assert.IsLessThan(titles.IndexOf("Picked hook"), titles.IndexOf(PartsPicked.PickerTitle));
        Assert.IsLessThan(titles.IndexOf(PartsPicked.SecondPickerTitle), titles.IndexOf("Picked hook"), "Pickers before one field come in their order.");
        Assert.AreEqual(PartsPicked.AfterTitle, titles[^1], "A decoration placed after the fields comes after every one of them.");
        Assert.IsTrue(harness.FieldRows.Any(row => row.Description.Label == "Open"), "The picked element's fields are built under the picker.");
        Assert.IsNotNull(source.LastFill);

        source.LastFill!.AddTo(ContentPath.Root.Key("pr"), new System.Text.Json.Nodes.JsonObject { ["$"] = "Peg", ["ln"] = 9 });
        harness.Edits[^1].Apply(record);
        StringAssert.EndsWith(record.Json, "{\"$\":\"Peg\",\"ln\":9}]}");
    }

    [TestMethod]
    public void WhatAPickerIsGiven_CanStillBeReadAndChanged_AfterTheInspectorHasMovedOn()
    {
        var source = new PartsPicked();
        var harness = new Harness(source: source);
        var record = new EditableContentRecord(TableName, typeof(Box), BoxWith(ThreeParts));
        harness.Inspector.Show(record, []);
        var fill = source.LastFill!;

        harness.Inspector.Show(new EditableContentRecord(TableName, typeof(Box), BoxWith(ThreeParts)), []);

        Assert.AreEqual(3, fill.Json.GetProperty("pr").GetArrayLength());
        fill.Change("Clear the parts", changed => changed.SetField(fill.ObjectPath, fill.Schema, "pr", new System.Text.Json.Nodes.JsonArray()));
        harness.Edits[^1].Apply(record);
        StringAssert.Contains(record.Json, "\"pr\":[]");
    }

    [TestMethod]
    public void AnEmptyElementPicked_IsShownAsEmpty_WithNoRowsToEdit()
    {
        var harness = new Harness(source: new PartsPicked());

        harness.Inspector.Show(new EditableContentRecord(TableName, typeof(Box), BoxWith(",\"pr\":[{\"$\":\"Peg\",\"ln\":1},null]")), []);

        Assert.IsTrue(harness.Host.ChildElements.OfType<TextWindow>().Any(line => line.FormattedText.Text.Contains("Empty", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void GoingToAField_TellsTheSourceFirst_SoAPickerCanPickTheElementHoldingIt()
    {
        var source = new PartsPicked();
        var harness = new Harness(source: source);
        harness.Inspector.Show(new EditableContentRecord(TableName, typeof(Box), BoxWith(ThreeParts)), []);

        var path = ContentPath.Root.Key("pr").Element(2).Key("ln");
        harness.Inspector.FocusField(path);

        Assert.AreEqual(path, source.Focused);
    }

    [TestMethod]
    public void TheRows_FollowTheHostsWidth_WhenItChangesAfterTheyAreBuilt()
    {
        var harness = new Harness();
        harness.Inspector.Show(new EditableContentRecord(TableName, typeof(Box), BoxWith(ThreeParts)), []);
        harness.Frame();
        var narrow = harness.Row("Name").Rectangle.Width;

        harness.Host.SetMaximumSize(new Vector2(1200, 800));
        harness.Host.SetBounds(new Vector2(20, 20), new Vector2(1200, 800));
        harness.Frame();
        harness.Frame();

        Assert.AreEqual(narrow + 500, harness.Row("Name").Rectangle.Width, 1f);
        harness.Frame();
        Assert.AreEqual(narrow + 500, harness.Row("Name").Rectangle.Width, 1f, "Once built at the new width, the rows stay.");
    }

    private sealed class PartsPicked : IContentInspectorSource
    {
        public const string PickerTitle = "Pick a part";
        public const string SecondPickerTitle = "Pick another part";
        public const string AfterTitle = "After everything";

        public ContentInspectorPickerFill? LastFill { get; private set; }

        public ContentPath? Focused { get; private set; }

        public IReadOnlyList<ContentReferenceChoice> ReferenceChoices(string tableName) => [];

        public IReadOnlyList<string>? TextChoices(ContentSchema schema, ContentField field) => null;

        public string? NoteFor(ContentSchema schema, ContentField field, EditableContentRecord record) => null;

        public ContentInspectorDecoration? DecorationFor(ContentSchema schema) =>
            schema.TypeName == nameof(Box) ? new ContentInspectorDecoration(AfterTitle, null, 20f, static (_, _, _) => { }) { AfterFields = true } : null;

        public IReadOnlyList<ContentInspectorPicker> PickersFor(ContentSchema schema, JsonElement json) =>
            schema.TypeName == nameof(Box)
                ? [new ContentInspectorPicker(PickerTitle, "pr", static (_, _) => 30f, fill => LastFill = fill, static (_, _) => ContentPath.Root.Key("pr").Element(1), static _ => "Picked hook"), new ContentInspectorPicker(SecondPickerTitle, "pr", static (_, _) => 30f, static _ => { }, static (_, _) => null, static _ => "")]
                : [];

        public bool IsShownByPicker(ContentSchema schema, ContentField field) => field.Key == "pr";

        public void FocusingField(ContentPath path) => Focused = path;
    }

    [TestMethod]
    public void AnIntegerWithChoices_IsADropdownOfItsValues_InTheirOrder_WrittenAsTheNumber()
    {
        var field = ContentField.Integer("rot", "Turn", minimum: 0, maximum: 270) with { IntegerChoices = [0, 90, 180, 270] };
        var values = ContentFieldValues.For(field, field.Kind, null, [], []);
        using var ninety = JsonDocument.Parse("90");

        Assert.AreEqual(global::UIEngine.UI.Fields.FieldValueKind.Choice, values.Kind);
        CollectionAssert.AreEqual(new[] { "0", "90", "180", "270" }, values.ChoiceLabels.ToArray());
        Assert.IsTrue(values.CanShow(ninety.RootElement));
        Assert.AreEqual(1, values.ValueOf(ninety.RootElement).ChoiceIndex);
        Assert.AreEqual(0, values.ValueOf(null).ChoiceIndex);
        Assert.AreEqual("180", values.JsonOf(global::UIEngine.UI.Fields.FieldValue.OfChoice(2))!.ToJsonString());
    }

    private sealed class Refuses(params string[] refused) : IContentInspectorSource
    {
        public IReadOnlyList<ContentReferenceChoice> ReferenceChoices(string tableName) => [];

        public IReadOnlyList<string>? TextChoices(ContentSchema schema, ContentField field) => null;

        public string? NoteFor(ContentSchema schema, ContentField field, EditableContentRecord record) => null;

        public ContentInspectorDecoration? DecorationFor(ContentSchema schema) => null;

        public bool Offers(ContentInspectorPlace place, string choice) => !refused.Contains(choice);
    }

    [TestMethod]
    public void ARefusedChoice_IsNotListed_AndAddMakesTheFirstMemberOffered()
    {
        var (harness, record) = ShowEdited(BoxWith(string.Empty), new Refuses("Peg", "Dark"));

        CollectionAssert.AreEqual(new[] { "Bright", "Plain" }, ChoicesOf(harness, "Shade"));
        CollectionAssert.AreEqual(new[] { "(none)", "Hook" }, ChoicesOf(harness, "Part"));

        harness.Click(harness.Headers.Single(header => HeaderTitle(header).StartsWith("Parts", StringComparison.Ordinal)).Buttons[0].Rectangle.Center);
        harness.Frame();

        Assert.AreEqual("Hook", record.Root["pr"]![0]!["$"]!.GetValue<string>());
        CollectionAssert.AreEqual(new[] { "Hook" }, ChoicesOf(harness, "Type"));
    }

    [TestMethod]
    public void ARefusedDefault_IsStillShown_WhenTheFieldIsUnset()
    {
        var (harness, _) = ShowEdited(BoxWith(string.Empty), new Refuses("Plain"));

        CollectionAssert.AreEqual(new[] { "Bright", "Dark", "Plain" }, ChoicesOf(harness, "Shade"));
    }

    [TestMethod]
    public void ARefusedValueAlreadyHeld_StaysListed_UntilAnotherIsChosen()
    {
        var (harness, record) = ShowEdited(BoxWith(",\"sh\":\"Dark\",\"pr\":[{\"$\":\"Hook\"}]"), new Refuses("Hook", "Dark"));

        CollectionAssert.AreEqual(new[] { "Bright", "Dark", "Plain" }, ChoicesOf(harness, "Shade"));
        CollectionAssert.AreEqual(new[] { "Hook", "Peg" }, ChoicesOf(harness, "Type"));

        Choose(harness, "Shade", "Bright");
        harness.Frame();

        Assert.AreEqual("Bright", record.Root["sh"]!.GetValue<string>());
        CollectionAssert.AreEqual(new[] { "Bright", "Plain" }, ChoicesOf(harness, "Shade"));
    }

    private static void TypeCount(Harness harness, string text)
    {
        harness.Frame();
        var field = (NumericField)harness.Row("Count").Editor;
        harness.Input.FocusElement(field);
        field.SetText(text);
    }

    [TestMethod]
    public void TypedText_IsCommittedToItsOwnRecord_WhenAnotherIsShownOrNone()
    {
        var harness = new Harness();
        var first = new EditableContentRecord(TableName, typeof(Box), BoxJson);
        var second = new EditableContentRecord(TableName, typeof(Box), BoxJson);
        var committedTo = new List<EditableContentRecord?>();
        harness.Inspector.EditRequested += _ => committedTo.Add(harness.Inspector.Record);
        harness.Inspector.Show(first, []);
        TypeCount(harness, "7");

        harness.Inspector.Show(second, []);
        Assert.AreSame(first, Assert.ContainsSingle(committedTo));

        TypeCount(harness, "8");
        harness.Inspector.Clear(null);
        Assert.AreSame(second, committedTo[^1]);
        Assert.HasCount(2, committedTo);
    }

    [TestMethod]
    public void TypedText_IsCommittedBeforeAnEditThatChangesTheRows()
    {
        var harness = new Harness();
        var record = new EditableContentRecord(TableName, typeof(Box), BoxJson);
        harness.Inspector.EditRequested += edit =>
        {
            edit.Apply(record);
            if (edit.ChangesShape)
            {
                harness.Inspector.RequestRebuild([]);
            }
        };
        harness.Inspector.Show(record, []);
        TypeCount(harness, "7");

        harness.Click(harness.Headers.First(header => header.Title == "Lid (none)").Buttons[0].Rectangle.Center);

        Assert.AreEqual(7, record.Find(ContentPath.Root.Key("c"))!.GetValue<long>());
        Assert.IsNotNull(record.Find(ContentPath.Root.Key("lid")));
        Assert.IsFalse(harness.Edits[0].ChangesShape);
    }

    [TestMethod]
    public void AnOptionalTextJustTyped_IsTakenOut_WhenItIsClearedInTheSameRow()
    {
        var harness = new Harness(ContentTypeRegistry.ForOwners(new TagTypes()));
        var record = new EditableContentRecord("Tags", typeof(Tag), $"{{\"id\":\"{ContentGuid.Format(BoxId)}\"}}");
        harness.Inspector.EditRequested += edit => edit.Apply(record);
        harness.Inspector.Show(record, []);
        harness.Frame();
        var note = (TextBox)harness.Row("Remark").Editor;
        harness.Input.FocusElement(note);
        note.SetText("Fragile");
        harness.Inspector.CommitUncommitted();
        Assert.IsNotNull(record.Find(ContentPath.Root.Key("o")));

        note.SetText(string.Empty);
        harness.Inspector.CommitUncommitted();

        Assert.IsNull(record.Find(ContentPath.Root.Key("o")));
    }

    private sealed record Tag(Guid Id, string? Remark);

    private sealed class TagTypes : IContentTypeOwner
    {
        public string Name => "Tags";

        public void DeclareContentTypes(ContentTypeDeclarations contentTypes) => contentTypes.RegisterValue(new TagCodec());
    }

    private sealed class TagCodec : ContentCodec<Tag>
    {
        public override ContentSchema Schema { get; } = new(nameof(Tag),
        [
            ContentField.Guid(ContentTable.IdKey, "Id", isRequired: true),
            ContentField.OptionalText("o", "Remark"),
        ]);

        public override void WriteProperties(ContentWriter writer, Tag value) => throw new NotSupportedException();

        public override Tag Read(ContentObject element) => throw new NotSupportedException();
    }
}
