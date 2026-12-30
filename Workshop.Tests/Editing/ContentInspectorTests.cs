using System.Text.Json;
using Engine.Content;
using Game.Content;
using Game.Modules.Inventory;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Fonts;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI;
using UIEngine.UI.Fields;
using UIEngine.UI.Selection;
using UIEngine.UI.Trees;
using Workshop.Editing;
using static Workshop.Tests.Editing.EditingTestSchema;
using UIEngine.TileMaps;

namespace Workshop.Tests.Editing;

/// <summary>The generated inspector over a real layer stack and UiInputController: a row for every field, values shown as written when they can't be edited, and every edit handed to its owner.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ContentInspectorTests
{
    private static readonly FontService SharedFonts = TestFonts.Shared;
    private static readonly Vector2 ScreenSize = new(1600, 900);

    private sealed class NoAdditions : IContentInspectorSource
    {
        public IReadOnlyList<ContentReferenceChoice> ReferenceChoices(string tableName) => [];

        public IReadOnlyList<string>? TextChoices(ContentSchema schema, ContentField field) => null;

        public string? NoteFor(ContentSchema schema, ContentField field, EditableContentRecord record) => null;

        public ContentInspectorDecoration? DecorationFor(ContentSchema schema) => null;
    }

    private sealed class PartsClosedWeightAdvanced : IContentInspectorSource
    {
        public IReadOnlyList<ContentReferenceChoice> ReferenceChoices(string tableName) => [];

        public IReadOnlyList<string>? TextChoices(ContentSchema schema, ContentField field) => null;

        public string? NoteFor(ContentSchema schema, ContentField field, EditableContentRecord record) => null;

        public ContentInspectorDecoration? DecorationFor(ContentSchema schema) => null;

        public bool StartsClosed(ContentSchema schema, ContentField field) => field.Key == "pr";

        public string? GroupOf(ContentSchema schema, ContentField field) => field.Key is "w" or "s" ? "Advanced" : null;
    }

    private sealed class Harness
    {
        private KeyboardState _keyboard;

        public Harness(ContentTypeRegistry? types = null, IContentInspectorSource? source = null)
        {
            var render = new UiRenderService();
            Pool = new ElementPoolService();
            Layers = new UiLayerStack();
            var services = new ElementServices(SharedFonts, TestTextColors.Empty, TestSpriteServices.Empty, Pool, render);
            var dropdowns = new DropdownController(Pool, render) { ScreenBoundsOverrideForTests = new Rectangle(0, 0, (int)ScreenSize.X, (int)ScreenSize.Y) };
            Pool.RegisterFactory(() => new Window(services));
            Pool.RegisterFactory(() => new TextWindow(services));
            Pool.RegisterFactory(() => new Button(services));
            Pool.RegisterFactory(() => new Label(services));
            Pool.RegisterFactory(() => new IconElement(services, new SpriteSheetService(null, "Spritesheets", SpriteManifestResolver.Load(TestMaster.PathOf(SpriteFormat.SpriteManifest.FileName), global::Presentation.MapRendering.GameMapView.PlacementRules))));
            Pool.RegisterFactory(() => new Dropdown(services));
            Pool.RegisterFactory(() => new Toggle(services));
            Pool.RegisterFactory(() => new TextBox(services));
            Pool.RegisterFactory(() => new NumericField(services));
            Pool.RegisterFactory(() => new ColorField(services));
            Pool.RegisterFactory(() => new DropdownField(services, dropdowns));
            Pool.RegisterFactory(() => new SearchableChoiceField(services, dropdowns));
            Pool.RegisterFactory(() => new MultiChoiceField(services, dropdowns));
            Pool.RegisterFactory(() => new TreeRow(services));
            Pool.RegisterFactory(() => new TreeView(services));
            Pool.RegisterFactory(() => new TreeChoicePopup(services));
            Pool.RegisterFactory(() => new TreeChoiceField(services, dropdowns));
            Pool.RegisterFactory(() => new FieldRow(services));
            Pool.RegisterFactory(() => new FieldSectionHeader(services));
            Pool.RegisterFactory(() => new RowSelectionHandle(services));
            dropdowns.Initialize(Layers);
            Input = new UiInputController(Layers, ScreenSize, new PointerState(), [], [], dropdowns) { StartTextInput = static () => { }, StopTextInput = static () => { } };

            Host = Pool.CreateElement<Window>(null, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
                Layout = new ElementLayoutOptions { RelativePosition = new Vector2(20, 20), Size = new Vector2(700, 800), DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = false, CanUserScrollVertical = true },
            });
            Host.Initialize();
            Layers.Add(UiLayer.Base, Host);

            Inspector = new ContentInspector(Pool, types ?? Types, source ?? new NoAdditions(), element => Input.FocusElement(element));
            Inspector.Attach(Host);
            Inspector.EditRequested += edit => Edits.Add(edit);
        }

        public ElementPoolService Pool { get; }

        public UiLayerStack Layers { get; }

        public UiInputController Input { get; }

        public Window Host { get; }

        public ContentInspector Inspector { get; }

        public List<ContentInspectorEdit> Edits { get; } = [];

        public void Frame() => Frame(new MouseState());

        public void Press(params Keys[] keys)
        {
            _keyboard = new KeyboardState(keys);
            Frame();
            _keyboard = new KeyboardState();
            Frame();
        }

        public void Click(Point position, params Keys[] heldKeys)
        {
            Frame(Mouse(position, ButtonState.Released));
            _keyboard = new KeyboardState(heldKeys);
            Frame(Mouse(position, ButtonState.Pressed));
            Frame(Mouse(position, ButtonState.Released));
            _keyboard = new KeyboardState();
            Frame(Mouse(position, ButtonState.Released));
        }

        /// <summary>The headings of list elements, in order: those with a selection handle.</summary>
        public IReadOnlyList<FieldSectionHeader> Elements => [.. Headers.Where(header => header.SelectionHandle is not null)];

        public void ClickHandle(int index, params Keys[] heldKeys) => Click(Elements[index].SelectionHandle!.Rectangle.Center, heldKeys);

        /// <summary>The indexes of the elements shown selected.</summary>
        public int[] SelectedElements => [.. Enumerable.Range(0, Elements.Count).Where(index => Elements[index].SelectionHandle!.IsSelected)];

        private static MouseState Mouse(Point position, ButtonState left) =>
            new(position.X, position.Y, 0, left, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);

        private void Frame(MouseState mouse)
        {
            Input.Update(_keyboard, mouse);
            foreach (var layer in UiLayerStack.LayersAscending())
            {
                foreach (var element in Layers[layer].ToArray())
                {
                    element.Update(new GameTime());
                }
            }

            Inspector.Update();
        }

        public IReadOnlyList<FieldRow> FieldRows => [.. Host.ChildElements.OfType<FieldRow>()];

        public IReadOnlyList<FieldSectionHeader> Headers => [.. Host.ChildElements.OfType<FieldSectionHeader>()];

        public FieldRow Row(string label) => FieldRows.First(row => row.Description.Label == label);
    }

    private static string HeaderTitle(FieldSectionHeader header) => header.Title;

    private static string BoxWith(string fields) => $"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Crate\"{fields}}}";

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
        var longNote = string.Join(" ", Enumerable.Repeat("A note long enough to wrap onto more lines than two.", 4));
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
        Assert.IsLessThan(80f, harness.Row("Count").Editor.CurrentSize.X);
        Assert.IsGreaterThan(300f, harness.Row("Name").Editor.CurrentSize.X);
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
        Assert.IsGreaterThan(parts.Rectangle.Right - 80, parts.Buttons[0].Rectangle.Left);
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

    private static Dropdown OpenList(Harness harness) => harness.Layers[UiLayer.ContextMenu].OfType<Dropdown>().Single(dropdown => dropdown.IsVisible);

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
    public void TheHealthPotionsOnlyEffectEntry_Deleted_LeavesADimmedRowInItsPlace()
    {
        var types = ItemSession.Value.Catalogs.ContentTypes;
        var potion = File.ReadAllLines(TestMaster.PathOf(GameContent.ItemsFileName)).Single(line => line.Contains("\"n\":\"Health Potion\"", StringComparison.Ordinal));
        var harness = new Harness(types);
        var record = new EditableContentRecord(GameContent.ItemsTable, typeof(ItemDefinition), potion);
        harness.Inspector.ComparisonOf = shown => new ContentComparison("Master", ContentRecordDiff.Compare(potion, shown.Json, typeof(ItemDefinition), types));
        harness.Inspector.EditRequested += edit =>
        {
            edit.Apply(record);
            harness.Inspector.RequestRebuild([]);
        };
        harness.Inspector.Show(record, []);
        var directHeal = harness.Headers.Single(header => header.Title == "[0] DirectHeal");

        harness.Click(directHeal.Buttons[2].Rectangle.Center);

        Assert.AreEqual("Remove Entries[0]", harness.Edits[^1].Description, record.Json);
        var titles = string.Join(" | ", harness.Host.ChildElements.Select(child => child switch { FieldSectionHeader header => header.DrawnTitle, FieldRow row => row.Description.Label, _ => child.GetType().Name }));
        Assert.IsTrue(harness.FieldRows.Any(row => row.Description.Label == "[0] DirectHeal (removed)"), titles);
    }

    [TestMethod]
    public void AnAurasLightExtension_IsShownOnlyWhileItEmitsLight_AndEmittingLightBuildsTheRowsAgain()
    {
        const string LightExtensionLabel = "Light extension";
        var session = ItemSession.Value;
        var harness = new Harness(session.Catalogs.ContentTypes, new Builders.Editing.GameInspectorSource(new Builders.Editing.ContentWorkspace(session), new ElementPoolService()));
        var record = new EditableContentRecord(GameContent.AurasTable, typeof(Game.Modules.Auras.AuraDefinition), $"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Glow\"}}");
        harness.Inspector.EditRequested += edit =>
        {
            edit.Apply(record);
            if (edit.ChangesShape)
            {
                harness.Inspector.RequestRebuild([]);
            }
            else
            {
                harness.Inspector.Refresh([]);
            }
        };
        harness.Inspector.Show(record, []);
        harness.Frame();
        Assert.IsFalse(harness.FieldRows.Any(row => row.Description.Label == LightExtensionLabel));

        harness.Click(harness.Row("Emits light").Editor.Rectangle.Center);
        harness.Frame();
        Assert.IsTrue(harness.FieldRows.Any(row => row.Description.Label == LightExtensionLabel), string.Join(" | ", harness.FieldRows.Select(row => row.Description.Label.Text)));

        harness.Click(harness.Row("Emits light").Editor.Rectangle.Center);
        harness.Frame();
        Assert.IsFalse(harness.FieldRows.Any(row => row.Description.Label == LightExtensionLabel));
    }

    private sealed class OffersNewAuras(string? refusal) : IContentInspectorSource
    {
        public IReadOnlyList<ContentReferenceChoice> ReferenceChoices(string tableName) => [];

        public IReadOnlyList<string>? TextChoices(ContentSchema schema, ContentField field) => null;

        public string? NoteFor(ContentSchema schema, ContentField field, EditableContentRecord record) => null;

        public ContentInspectorDecoration? DecorationFor(ContentSchema schema) => null;

        public string? Refusal { get; set; } = refusal;

        public int NewRecordOffersVersion { get; set; }

        public ContentInspectorNewOffer? NewRecordOffer(ContentSchema schema, ContentField field) => field.ReferencedTable == GameContent.AurasTable ? new ContentInspectorNewOffer("Make a new aura", Refusal) : null;
    }

    private static (Harness Harness, EditableContentRecord Record, List<ContentInspectorNewReference> Requests) ShowTorch(string? refusal) =>
        ShowTorch(new OffersNewAuras(refusal));

    private static (Harness Harness, EditableContentRecord Record, List<ContentInspectorNewReference> Requests) ShowTorch(OffersNewAuras source)
    {
        var types = ItemSession.Value.Catalogs.ContentTypes;
        var torch = File.ReadAllLines(TestMaster.PathOf(GameContent.ActionsFileName)).Single(line => line.Contains("\"n\":\"Torch\"", StringComparison.Ordinal));
        var harness = new Harness(types, source);
        var record = new EditableContentRecord(GameContent.ActionsTable, typeof(Game.Modules.Actions.ActionDefinition), torch);
        var requests = new List<ContentInspectorNewReference>();
        harness.Inspector.NewReferenceRequested += requests.Add;
        harness.Inspector.Show(record, []);
        return (harness, record, requests);
    }

    private sealed class OffersSelectOfSprites : IContentInspectorSource
    {
        public IReadOnlyList<ContentReferenceChoice> ReferenceChoices(string tableName) => [];

        public IReadOnlyList<string>? TextChoices(ContentSchema schema, ContentField field) => null;

        public string? NoteFor(ContentSchema schema, ContentField field, EditableContentRecord record) => null;

        public ContentInspectorDecoration? DecorationFor(ContentSchema schema) => null;

        public ContentInspectorNewOffer? NewRecordOffer(ContentSchema schema, ContentField field) => field.ReferencedTable == GameContent.SpritesTable ? new ContentInspectorNewOffer("Make a new sprite", null) : null;

        public Engine.Text.FormattedText? SelectRecordOffer(ContentSchema schema, ContentField field) => field.ReferencedTable == GameContent.SpritesTable ? "Choose it on the Sprites tab" : null;
    }

    [TestMethod]
    public void ASpriteRow_OffersNewThenSelect_AndSelectAsksForTheSpriteTable_FromTheSpriteItNames()
    {
        var types = ItemSession.Value.Catalogs.ContentTypes;
        var torch = File.ReadAllLines(TestMaster.PathOf(GameContent.ActionsFileName)).Single(line => line.Contains("\"n\":\"Torch\"", StringComparison.Ordinal));
        var harness = new Harness(types, new OffersSelectOfSprites());
        var named = Guid.NewGuid();
        var record = new EditableContentRecord(GameContent.ActionsTable, typeof(Game.Modules.Actions.ActionDefinition), torch);
        record.SetField(ContentPath.Root, types.GetValueCodec(typeof(Game.Modules.Actions.ActionDefinition)).Schema, "sp", System.Text.Json.Nodes.JsonValue.Create(ContentGuid.Format(named)));
        var requests = new List<ContentInspectorSelectReference>();
        harness.Inspector.SelectReferenceRequested += requests.Add;
        harness.Inspector.Show(record, []);
        var spriteRow = harness.Row("Sprite");

        CollectionAssert.AreEqual(new[] { ContentInspector.NewReferenceLabel, ContentInspector.SelectReferenceLabel }, spriteRow.ActionButtons.Select(static button => button.Text).ToArray());
        Assert.IsLessThan(spriteRow.ActionButtons[1].Rectangle.Left, spriteRow.ActionButtons[0].Rectangle.Right, "New... comes first, Select... after it.");
        Assert.IsLessThan(spriteRow.RevertButton.Rectangle.Left, spriteRow.ActionButtons[1].Rectangle.Right, "Both sit before the revert button's place.");

        harness.Click(spriteRow.ActionButtons[1].Rectangle.Center);

        var request = Assert.ContainsSingle(requests);
        Assert.AreEqual(GameContent.SpritesTable, request.TableName);
        Assert.AreEqual(named, request.Current);
        Assert.AreEqual("sp", request.FieldPath);
        var chosen = Guid.NewGuid();
        request.PointAt(chosen)(record);
        StringAssert.Contains(record.Json, $"\"sp\":\"{ContentGuid.Format(chosen)}\"");
    }

    [TestMethod]
    public void TheTorchGrantsAuraRow_OffersNew_WhichAsksForAnAura_AndPointsTheGrantAtIt()
    {
        var (harness, record, requests) = ShowTorch(refusal: null);
        var auraRow = harness.Row("Aura");
        var newButton = auraRow.ActionButtons.SingleOrDefault();
        Assert.IsNotNull(newButton);
        Assert.AreEqual(ContentInspector.NewReferenceLabel, newButton.Text);
        Assert.IsTrue(newButton.Enabled);
        Assert.IsLessThan(auraRow.RevertButton.Rectangle.Left, newButton.Rectangle.Right, "New... sits before the revert button's place.");
        Assert.IsLessThanOrEqualTo(newButton.Rectangle.Left, auraRow.Editor.Rectangle.Right, "The picker ends before New....");
        Assert.IsTrue(harness.FieldRows.Where(row => row != auraRow).All(row => row.ActionButtons.Count == 0), "Only a reference to a table that makes records offers New....");

        harness.Click(newButton.Rectangle.Center);

        var request = Assert.ContainsSingle(requests);
        Assert.AreEqual(GameContent.AurasTable, request.TableName);
        Assert.AreEqual("fx[0].e[0].au", request.FieldPath);
        Assert.IsEmpty(harness.Edits);
        var made = Guid.NewGuid();
        request.PointAt(made)(record);
        StringAssert.Contains(record.Json, $"\"au\":\"{ContentGuid.Format(made)}\"");
    }

    [TestMethod]
    public void NewRefused_IsADisabledButton_SayingWhy_AndAPressOnItAsksForNothing()
    {
        var (harness, _, requests) = ShowTorch(refusal: "The game holds at most 256 auras");
        var newButton = harness.Row("Aura").ActionButtons[0];

        Assert.IsFalse(newButton.Enabled);
        Assert.AreEqual("The game holds at most 256 auras", newButton.TooltipText?.Text);

        harness.Click(newButton.Rectangle.Center);

        Assert.IsEmpty(requests);
    }

    [TestMethod]
    public void NewRefused_ThenAllowedOnceTheSourcesVersionMoves_IsEnabledWithItsTooltip_WithoutTheRowsRebuilt()
    {
        var source = new OffersNewAuras("The game holds at most 256 auras");
        var (harness, _, _) = ShowTorch(source);
        var auraRow = harness.Row("Aura");
        var newButton = auraRow.ActionButtons[0];

        source.Refusal = null;
        harness.Inspector.Update();

        Assert.IsFalse(newButton.Enabled, "Nothing is asked again until the version moves.");

        source.NewRecordOffersVersion++;
        harness.Inspector.Update();

        Assert.AreSame(auraRow, harness.Row("Aura"));
        Assert.IsTrue(newButton.Enabled);
        Assert.AreEqual("Make a new aura", newButton.TooltipText?.Text);

        source.Refusal = "The game holds at most 256 auras";
        source.NewRecordOffersVersion++;
        harness.Inspector.Update();

        Assert.IsFalse(newButton.Enabled);
        Assert.AreEqual("The game holds at most 256 auras", newButton.TooltipText?.Text);
    }

    [TestMethod]
    public void TheHealthPotionGivenASecondEntry_ThenLosingItsFirst_ShowsTheFirstDimmed_AndTheSecondAdded()
    {
        var types = ItemSession.Value.Catalogs.ContentTypes;
        var potion = File.ReadAllLines(TestMaster.PathOf(GameContent.ItemsFileName)).Single(line => line.Contains("\"n\":\"Health Potion\"", StringComparison.Ordinal));
        var harness = new Harness(types);
        var record = new EditableContentRecord(GameContent.ItemsTable, typeof(ItemDefinition), potion);
        harness.Inspector.ComparisonOf = shown => new ContentComparison("Master", ContentRecordDiff.Compare(potion, shown.Json, typeof(ItemDefinition), types));
        harness.Inspector.EditRequested += edit =>
        {
            edit.Apply(record);
            harness.Inspector.RequestRebuild([]);
        };
        harness.Inspector.Show(record, []);

        harness.Click(harness.Headers.Single(header => header.Title == "Entries (1)").Buttons[0].Rectangle.Center);
        var added = harness.Headers.Single(header => header.Title.StartsWith("[1] ", StringComparison.Ordinal));
        Assert.AreNotEqual("[1] DirectHeal", added.Title);
        harness.Host.ScrollTo(Vector2.Zero);
        harness.Click(harness.Headers.Single(header => header.Title == "[0] DirectHeal").Buttons[2].Rectangle.Center);

        var removed = harness.Row("[0] DirectHeal (removed)");
        Assert.IsTrue(removed.IsChangeMarked);
        var remaining = harness.Headers.Single(header => header.Title.StartsWith("[0] ", StringComparison.Ordinal));
        StringAssert.Contains(remaining.TooltipText?.Text, "Added: Master doesn't have it");
        var order = harness.Host.ChildElements.ToList();
        Assert.IsLessThan(order.IndexOf(remaining), order.IndexOf(removed));
    }

    private static readonly Lazy<Game.Bootstrap.GameSession> ItemSession = new(() => DungeonCrawlerWorld.Workshop.ContentSession.Build(DungeonCrawlerWorld.Workshop.ContentSession.ValidateMods(Path.Combine(AppContext.BaseDirectory, "NoMods"), WorkshopTestContent.Master, []), WorkshopTestContent.Master, [], TextWriter.Null));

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

        Assert.AreEqual(UIEngine.UI.Fields.FieldValueKind.Choice, values.Kind);
        CollectionAssert.AreEqual(new[] { "0", "90", "180", "270" }, values.ChoiceLabels.ToArray());
        Assert.IsTrue(values.CanShow(ninety.RootElement));
        Assert.AreEqual(1, values.ValueOf(ninety.RootElement).ChoiceIndex);
        Assert.AreEqual(0, values.ValueOf(null).ChoiceIndex);
        Assert.AreEqual("180", values.JsonOf(UIEngine.UI.Fields.FieldValue.OfChoice(2))!.ToJsonString());
    }

    [TestMethod]
    [DataRow(false, 1)]
    [DataRow(true, 2)]
    public void AnItemsAppearancePreview_ShowsItsMapSpriteBesideItsIcon_OnlyWhenItHasOne(bool hasMapSprite, int expectedIcons)
    {
        var session = ItemSession.Value;
        var harness = new Harness(session.Catalogs.ContentTypes, new Builders.Editing.GameInspectorSource(new Builders.Editing.ContentWorkspace(session), new ElementPoolService()));
        var source = new Builders.Editing.GameInspectorSource(new Builders.Editing.ContentWorkspace(session), harness.Pool);
        var item = session.Catalogs.ItemCatalog.Get(Game.Modules.Inventory.BuiltInItemIds.HealthPotion) with { MapSpriteId = hasMapSprite ? Game.Content.BuiltInSpriteIds.Chest : null };
        using var json = JsonDocument.Parse(ContentTable.WriteLine(item, session.Catalogs.ContentTypes));
        var host = harness.Pool.CreateElement<Window>(null, new ElementOptions { Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Floating }, Layout = new ElementLayoutOptions { Size = new Vector2(200f, 40f), DisplayMode = ElementDisplayMode.Fixed } });

        source.DecorationFor(session.Catalogs.ContentTypes.GetValueCodec(typeof(Game.Modules.Inventory.ItemDefinition)).Schema)!.Fill(host, json.RootElement, 200f);

        var icons = host.ChildElements.OfType<IconElement>().ToList();
        Assert.HasCount(expectedIcons, icons);
        Assert.HasCount(expectedIcons, icons.Select(icon => icon.RelativePosition.X).Distinct().ToList());
    }

    private sealed class Refuses(params string[] refused) : IContentInspectorSource
    {
        public IReadOnlyList<ContentReferenceChoice> ReferenceChoices(string tableName) => [];

        public IReadOnlyList<string>? TextChoices(ContentSchema schema, ContentField field) => null;

        public string? NoteFor(ContentSchema schema, ContentField field, EditableContentRecord record) => null;

        public ContentInspectorDecoration? DecorationFor(ContentSchema schema) => null;

        public bool Offers(ContentInspectorPlace place, string choice) => !refused.Contains(choice);
    }

    private sealed class WithoutPreviews(IContentInspectorSource inner) : DelegatingContentInspectorSource(inner)
    {
        public override ContentInspectorDecoration? DecorationFor(ContentSchema schema) => null;
    }

    private static (Harness Harness, EditableContentRecord Record) ShowEdited(string json, IContentInspectorSource source, ContentTypeRegistry? types = null, string tableName = TableName, Type? recordType = null)
    {
        var harness = new Harness(types, source);
        var record = new EditableContentRecord(tableName, recordType ?? typeof(Box), json);
        harness.Inspector.EditRequested += edit =>
        {
            edit.Apply(record);
            if (edit.ChangesShape)
            {
                harness.Inspector.RequestRebuild([]);
            }
            else
            {
                harness.Inspector.Refresh([]);
            }
        };
        harness.Inspector.Show(record, []);
        harness.Frame();
        return (harness, record);
    }

    private static string[] ChoicesOf(Harness harness, string label) => [.. harness.Row(label).Description.Choices.Select(static choice => choice.Text)];

    private static void Choose(Harness harness, string label, string choice)
    {
        harness.Click(harness.Row(label).Editor.Rectangle.Center);
        harness.Click(OpenList(harness).ChildElements.OfType<Button>().Single(button => button.ChildElements.OfType<Label>().Any(text => text.Text == choice)).Rectangle.Center);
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

    private const string TagsKey = "t";

    private static string AuraWith(string fields) => $"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Glow\"{fields}}}";

    /// <summary>An aura holding fields, in the inspector as the Workshop shows one, less its previews.</summary>
    private static (Harness Harness, EditableContentRecord Record) ShowAura(string fields)
    {
        var session = ItemSession.Value;
        var source = new WithoutPreviews(new Builders.Editing.GameInspectorSource(new Builders.Editing.ContentWorkspace(session), new ElementPoolService()));
        return ShowEdited(AuraWith(fields), source, session.Catalogs.ContentTypes, GameContent.AurasTable, typeof(Game.Modules.Auras.AuraDefinition));
    }

    private static TreeChoiceField TagField(Harness harness, string label) => (TreeChoiceField)harness.Row(label).Editor;

    private static string[] TagsOf(EditableContentRecord record) => [.. record.Root[TagsKey]!.AsArray().Select(static tag => tag!.GetValue<string>())];

    /// <summary>Clicks tagName's row in the tree of the field labelled label, opening it first when it is closed.</summary>
    private static void ClickTag(Harness harness, string label, string tagName)
    {
        var field = TagField(harness, label);
        if (!field.IsListOpen)
        {
            harness.Click(field.Rectangle.Center);
        }

        var nodes = harness.Row(label).Description.ChoiceTree!;
        var row = field.Popup!.Tree.RowOf(Enumerable.Range(0, nodes.Count).Single(index => nodes[index].FullName.Text == tagName));
        row.BringIntoView();
        harness.Frame();
        harness.Click(row.Rectangle.Center);
    }

    private static TreeChoiceNode? NodeOf(Harness harness, string label, string tagName) =>
        harness.Row(label).Description.ChoiceTree!.SingleOrDefault(node => node.FullName.Text == tagName);

    [TestMethod]
    public void UntickingARefusedTag_KeepsTheTreeOpen_AndTheTagOnlyGroupsOnceClosed()
    {
        var (harness, record) = ShowAura(",\"t\":[\"Damage\"]");
        Assert.IsTrue(NodeOf(harness, "Tags", "Damage")!.IsChoice);

        ClickTag(harness, "Tags", "Damage");

        Assert.IsEmpty(TagsOf(record));
        Assert.IsTrue(TagField(harness, "Tags").IsListOpen);
        Assert.IsTrue(NodeOf(harness, "Tags", "Damage")!.IsChoice);

        harness.Press(Keys.Escape);
        harness.Frame();

        Assert.IsFalse(NodeOf(harness, "Tags", "Damage")!.IsChoice);
        Assert.IsTrue(TagField(harness, "Tags").IsFocused);
    }

    [TestMethod]
    public void ATagNoRecordCanHold_HasNoRow()
    {
        var (harness, _) = ShowAura(string.Empty);

        Assert.IsNull(NodeOf(harness, "Tags", Game.Tags.GameTags.ItemJunk.Name));
        Assert.IsNotNull(NodeOf(harness, "Tags", Game.Tags.GameTags.ItemWand.Name));
    }

    [TestMethod]
    public void EachTick_IsOneEdit_AndAParentReplacesWhatIsUnderIt()
    {
        var (harness, record) = ShowAura(",\"t\":[\"Delivery.Melee.Unarmed\",\"Delivery.Ranged\"]");

        ClickTag(harness, "Tags", "Magic");
        CollectionAssert.AreEqual(new[] { "Delivery.Melee.Unarmed", "Delivery.Ranged", "Magic" }, TagsOf(record));
        ClickTag(harness, "Tags", "Delivery");
        CollectionAssert.AreEqual(new[] { "Delivery", "Magic" }, TagsOf(record));

        Assert.HasCount(2, harness.Edits);
        Assert.IsTrue(harness.Edits.All(static edit => !edit.ChangesShape));
    }

    [TestMethod]
    public void Undo_TakesBackOneTick()
    {
        var session = ItemSession.Value;
        var workspace = new Builders.Editing.ContentWorkspace(session);
        var auras = new ContentEditingTable<Game.Modules.Auras.AuraDefinition>(workspace, GameContent.AurasTable, "Auras", session.Content.Auras, static aura => aura.Name, static _ => null, static _ => []);
        var aura = auras.CreateNew(AuraWith(string.Empty), "New aura")!;
        var harness = new Harness(session.Catalogs.ContentTypes, new WithoutPreviews(new Builders.Editing.GameInspectorSource(workspace, new ElementPoolService())));
        harness.Inspector.EditRequested += edit =>
        {
            auras.Apply(aura, edit);
            harness.Inspector.Refresh([]);
        };
        harness.Inspector.Show(aura.Record, []);
        harness.Frame();
        ClickTag(harness, "Tags", "Magic");
        ClickTag(harness, "Tags", "Spell");
        CollectionAssert.AreEqual(new[] { "Magic", "Spell" }, TagsOf(aura.Record));

        workspace.Undo();

        CollectionAssert.AreEqual(new[] { "Magic" }, TagsOf(aura.Record));
    }

    [TestMethod]
    public void ATagTheFieldDoesNotAccept_StaysShown_ThroughAChangeToTheRest_UntilUnticked()
    {
        var (harness, record) = ShowAura(",\"t\":[\"Missing.Mod\"]");

        ClickTag(harness, "Tags", "Magic");
        CollectionAssert.AreEqual(new[] { "Magic", "Missing.Mod" }, TagsOf(record));

        ClickTag(harness, "Tags", "Missing.Mod");
        CollectionAssert.AreEqual(new[] { "Magic" }, TagsOf(record));

        harness.Press(Keys.Escape);
        harness.Frame();
        Assert.IsNull(NodeOf(harness, "Tags", "Missing"));
    }

    [TestMethod]
    [DataRow("StatModifierGrant", "Condition tag", "Magic", DisplayName = "A condition tag")]
    [DataRow("DirectDamage", "Damage type", "Damage.Fire", DisplayName = "A damage type")]
    public void AFieldOfOneTag_TakesTheOneChosen_AndCloses(string entryType, string label, string tagName)
    {
        var portion = entryType == "DirectDamage" ? ",\"p\":[{\"mn\":3}]" : string.Empty;
        var (harness, record) = ShowAura($",\"fx\":[{{\"e\":[{{\"$\":\"{entryType}\"{portion}}}]}}]");

        ClickTag(harness, label, tagName);
        harness.Frame();

        Assert.IsFalse(TagField(harness, label).IsListOpen);
        Assert.HasCount(1, harness.Edits);
        StringAssert.Contains(record.Json, $"\"{tagName}\"");
        Assert.IsFalse(NodeOf(harness, label, "Damage")!.IsChoice);
    }

    [TestMethod]
    public void AFieldOfOneTag_HoldingOneItDoesNotAccept_ShowsIt()
    {
        var (harness, _) = ShowAura(",\"fx\":[{\"e\":[{\"$\":\"StatModifierGrant\",\"ct\":\"Missing.Mod\"}]}]");

        Assert.AreEqual("Missing.Mod", TagField(harness, "Condition tag").ChildElements.OfType<Label>().Single().Text);
    }

    [TestMethod]
    public void ChoosingAPath_ChangesWhatTheFieldsThatFollowItOffer_AndLeavesTheirValues()
    {
        var session = ItemSession.Value;
        var source = new WithoutPreviews(new Builders.Editing.GameInspectorSource(new Builders.Editing.ContentWorkspace(session), new ElementPoolService()));
        var json = $"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Bolt\",\"g\":\"?\",\"ac\":{{\"$\":\"Direct\",\"tg\":{{\"sh\":\"SingleTarget\",\"r\":5,\"an\":\"Caster\"}},\"tm\":{{}}}}}}";
        var (harness, record) = ShowEdited(json, source, session.Catalogs.ContentTypes, GameContent.ActionsTable, typeof(Game.Modules.Actions.ActionDefinition));

        CollectionAssert.AreEqual(new[] { "Direct", "Spell" }, ChoicesOf(harness, "Activator"));
        CollectionAssert.AreEqual(new[] { "Caster", "PathEnd" }, ChoicesOf(harness, "Anchor"), "The refused anchor it holds stays listed.");
        Assert.IsFalse(Shows(harness, "Path walls"), "Nothing travels, so nothing reaches a wall.");

        harness.Row("Path").Editor.BringIntoView();
        harness.Frame();
        Choose(harness, "Path", "Projectile");
        harness.Frame();

        Assert.HasCount(3, ChoicesOf(harness, "Path walls"));
        Assert.AreEqual("Caster", record.Root["ac"]!["tg"]!["an"]!.GetValue<string>());
    }

    [TestMethod]
    [DataRow("Scroll")]
    [DataRow("Wand")]
    public void AHeldSpell_ListsOnlyWhatItCanCast_AndTheOneItHolds_AndSelectCarriesTheRefusal(string activatorName)
    {
        var session = ItemSession.Value;
        var workspace = new Builders.Editing.ContentWorkspace(session);
        _ = new ContentEditingTable<Game.Modules.Actions.ActionDefinition>(workspace, GameContent.ActionsTable, "Actions", session.Catalogs.ActionCatalog.Definitions, static action => action.Name, static _ => null, action => workspace.Checks.ProblemsOf(action), Builders.Editing.ActivatableAppearance.Of, Builders.Editing.ActivatableAppearance.Fields, Builders.Actions.ActionsTab.PlaceholderJsonOf, newRecords: Builders.Actions.ActionsTab.NewRecords);
        var source = new WithoutPreviews(new Builders.Editing.GameInspectorSource(workspace, new ElementPoolService()));
        var actions = session.Catalogs.ActionCatalog.Definitions;
        var refused = actions.Where(static action => action.Activator is not Game.Modules.Actions.Activators.SpellActivator || action.Toggle is not null).ToList();
        var held = refused[0];
        var castable = actions.Except(refused).Select(static action => action.Name).ToList();
        var json = $"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Holder\",\"g\":\"?\",\"ac\":{{\"$\":\"{activatorName}\",\"{Game.Modules.Actions.ActivatableContent.HeldSpellKey}\":\"{ContentGuid.Format(held.Id)}\"}}}}";
        var (harness, _) = ShowEdited(json, source, session.Catalogs.ContentTypes, GameContent.ItemsTable, typeof(Game.Modules.Inventory.ItemDefinition));
        var requests = new List<ContentInspectorSelectReference>();
        harness.Inspector.SelectReferenceRequested += requests.Add;

        CollectionAssert.AreEquivalent(castable.Append(held.Name).ToList(), ChoicesOf(harness, "Spell"));

        var select = harness.Row("Spell").ActionButtons[^1];
        select.BringIntoView();
        harness.Frame();
        harness.Click(select.Rectangle.Center);

        Assert.HasCount(1, requests);
        StringAssert.Contains(requests[0].RefusalOf(held.Id), held.Name);
        Assert.IsNull(requests[0].RefusalOf(actions.First(action => action.Name == castable[0]).Id));
    }

    private static (Harness Harness, EditableContentRecord Record) ShowTiming(string timing)
    {
        var session = ItemSession.Value;
        var source = new WithoutPreviews(new Builders.Editing.GameInspectorSource(new Builders.Editing.ContentWorkspace(session), new ElementPoolService()));
        var json = $"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Wand\",\"g\":\"?\",\"ac\":{{\"$\":\"Wand\",\"tm\":{timing}}}}}";
        return ShowEdited(json, source, session.Catalogs.ContentTypes, GameContent.ItemsTable, typeof(Game.Modules.Inventory.ItemDefinition));
    }

    private static bool Shows(Harness harness, string label) => harness.FieldRows.Any(row => row.Description.Label == label);

    [TestMethod]
    public void AFieldReadOnlyBesideAChoice_IsShownWithIt_AndHiddenWithout()
    {
        var (harness, record) = ShowTiming("{\"c\":\"FreeCast\"}");
        Assert.IsFalse(Shows(harness, "Cooldown in frames"));

        Choose(harness, "Cooldown", "NumberOfFrames");
        harness.Frame();
        Assert.IsTrue(Shows(harness, "Cooldown in frames"));
        Assert.IsNull(record.Find(ContentPath.Root.Key("ac").Key("tm").Key("cd")), "The number is left for the user to fill in.");

        Choose(harness, "Cooldown", "CostsMovement");
        harness.Frame();
        Assert.IsFalse(Shows(harness, "Cooldown in frames"));
    }

    [TestMethod]
    public void AValueNothingReadsAnyMore_KeepsItsRow_UntilItsRemoveTakesItOut()
    {
        var (harness, record) = ShowTiming("{\"ck\":\"NumberOfFrames\",\"cd\":60}");
        Assert.IsEmpty(harness.Row("Cooldown in frames").ActionButtons);

        Choose(harness, "Cooldown", "None");
        harness.Frame();
        Assert.AreEqual(60, record.Root["ac"]!["tm"]!["cd"]!.GetValue<int>());

        var remove = Assert.ContainsSingle(harness.Row("Cooldown in frames").ActionButtons);
        remove.BringIntoView();
        harness.Frame();
        harness.Click(remove.Rectangle.Center);
        harness.Frame();

        Assert.IsFalse(Shows(harness, "Cooldown in frames"));
        Assert.IsFalse(record.Root["ac"]!["tm"]!.AsObject().ContainsKey("cd"));
    }

    [TestMethod]
    [DataRow("{\"ck\":\"NumberOfFrames\"}", true)]
    [DataRow("{\"cd\":60}", false)]
    public void AFieldItsChoiceAsksFor_IsMissing_AndOneItLeavesUnread_IsWrong_EachAtTheField(string timing, bool isMissing)
    {
        var types = ItemSession.Value.Catalogs.ContentTypes;
        var record = new EditableContentRecord(GameContent.ItemsTable, typeof(Game.Modules.Inventory.ItemDefinition), $"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Wand\",\"g\":\"?\",\"ac\":{{\"$\":\"ToggleItem\",\"tm\":{timing}}}}}");

        var problem = Assert.ContainsSingle(ContentSchemaValidation.Validate(record, types, new Builders.Editing.ContentWorkspace(ItemSession.Value)));

        Assert.AreEqual("ac.tm.cd", problem.Path.Text);
        Assert.AreEqual(isMissing, problem.IsMissing);
    }

    private static readonly string[] ProjectileLabels = ["Projectile path end", "Projectile hit count", "Path walls"];

    private static (Harness Harness, EditableContentRecord Record) ShowGameRecord(string tableName, Type recordType, string fields)
    {
        var session = ItemSession.Value;
        var source = new WithoutPreviews(new Builders.Editing.GameInspectorSource(new Builders.Editing.ContentWorkspace(session), new ElementPoolService()));
        return ShowEdited($"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Test\",\"g\":\"?\",{fields}}}", source, session.Catalogs.ContentTypes, tableName, recordType);
    }

    private static void ClickRemove(Harness harness, string label)
    {
        var remove = Assert.ContainsSingle(harness.Row(label).ActionButtons);
        remove.BringIntoView();
        harness.Frame();
        harness.Click(remove.Rectangle.Center);
        harness.Frame();
    }

    [TestMethod]
    public void ASelfActionsTargeting_ShowsNoRangeOrPathFields_UntilItsPathIsAProjectile_AndAHitCountLeftBehindStaysUntilRemoved()
    {
        var (harness, record) = ShowGameRecord(GameContent.ActionsTable, typeof(Game.Modules.Actions.ActionDefinition), "\"ac\":{\"$\":\"Direct\",\"tg\":{\"sh\":\"Self\",\"an\":\"Caster\"},\"tm\":{}}");
        foreach (var label in (string[])["Maximum range", "Minimum range", "Area size", "Wall bounce count", .. ProjectileLabels])
        {
            Assert.IsFalse(Shows(harness, label), label);
        }

        var labels = harness.FieldRows.Select(static row => row.Description.Label.Text).ToList();
        Assert.IsLessThan(labels.IndexOf("Shape"), labels.IndexOf("Path"));
        Assert.IsLessThan(labels.IndexOf("Anchor"), labels.IndexOf("Shape"));

        var schema = ItemSession.Value.Catalogs.ContentTypes.GetValueCodec(typeof(Game.Modules.Actions.TargetingSpec)).Schema;
        var targeting = ContentPath.Root.Key("ac").Key("tg");
        SetAndRefresh("Projectile");
        foreach (var label in ProjectileLabels)
        {
            Assert.IsTrue(Shows(harness, label), label);
            Assert.IsEmpty(harness.Row(label).ActionButtons, label);
        }

        record.SetField(targeting, schema, "ph", System.Text.Json.Nodes.JsonValue.Create(2));
        SetAndRefresh("Placed");
        Assert.IsTrue(Shows(harness, "Projectile hit count"));
        Assert.IsFalse(Shows(harness, "Path walls"));

        ClickRemove(harness, "Projectile hit count");
        Assert.IsFalse(Shows(harness, "Projectile hit count"));
        Assert.IsNull(record.Find(targeting.Key("ph")));

        void SetAndRefresh(string path)
        {
            record.SetField(targeting, schema, "pa", System.Text.Json.Nodes.JsonValue.Create(path));
            harness.Inspector.Refresh([]);
            harness.Frame();
        }
    }

    [TestMethod]
    [DataRow("Wand", false, false)]
    [DataRow("Scroll", false, false)]
    [DataRow("Potion", true, false)]
    [DataRow("ToggleItem", true, true)]
    public void AnItemsEffectsAndToggle_AreShownOnlyForAnActivatorThatUsesThem(string activatorName, bool showsEffects, bool showsToggle)
    {
        var (harness, _) = ShowGameRecord(GameContent.ItemsTable, typeof(Game.Modules.Inventory.ItemDefinition), $"\"ac\":{{\"$\":\"{activatorName}\"}}");

        Assert.AreEqual(showsEffects, ShowsHeader(harness, "Effects (0)"));
        Assert.AreEqual(showsToggle, harness.Headers.Any(static header => header.Title.StartsWith("Toggle", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void AShownObjectThatBecomesSomethingElse_IsRefreshedAndRebuilt_AndBackAgain()
    {
        var (harness, record) = ShowGameRecord(GameContent.ItemsTable, typeof(Game.Modules.Inventory.ItemDefinition), "\"ac\":{\"$\":\"ToggleItem\",\"tm\":{}}");
        var types = ItemSession.Value.Catalogs.ContentTypes;
        var activatorPath = ContentPath.Root.Key("ac");
        var activatorSchema = types.GetMember(typeof(Game.Modules.Actions.IActionActivator), typeof(Game.Modules.Actions.Activators.ToggleItemActivator)).Codec.Schema;
        Assert.IsTrue(Shows(harness, "Cooldown"));

        SetTiming(System.Text.Json.Nodes.JsonValue.Create(5));
        Assert.IsFalse(Shows(harness, "Cooldown"));

        SetTiming(new System.Text.Json.Nodes.JsonObject());
        Assert.IsTrue(Shows(harness, "Cooldown"));

        void SetTiming(System.Text.Json.Nodes.JsonNode timing)
        {
            record.SetField(activatorPath, activatorSchema, "tm", timing);
            harness.Inspector.RequestRebuild([]);
            harness.Inspector.Refresh([]);
            harness.Frame();
        }
    }

    [TestMethod]
    public void AWandsOwnEffects_StayShown_UntilRemovedWhole()
    {
        var (harness, record) = ShowGameRecord(GameContent.ItemsTable, typeof(Game.Modules.Inventory.ItemDefinition), "\"fx\":[{}],\"ac\":{\"$\":\"Wand\"}".Replace("fx", Game.Modules.Actions.ActivatableContent.EffectsKey, StringComparison.Ordinal));
        var problem = Assert.ContainsSingle(Builders.Editing.ActivatableRecordRules.ProblemsOf(record, ItemSession.Value.Catalogs.ContentTypes));
        Assert.AreEqual(Game.Modules.Actions.ActivatableContent.EffectsKey, problem.Path.Text);

        var header = harness.Headers.Single(static header => header.Title == "Effects (1)");
        header.BringIntoView();
        harness.Frame();
        harness.Click(Assert.ContainsSingle(header.Buttons).Rectangle.Center);
        harness.Frame();

        Assert.IsFalse(ShowsHeader(harness, "Effects (0)"));
        Assert.IsNull(record.Root[Game.Modules.Actions.ActivatableContent.EffectsKey]);
    }

    private static bool ShowsHeader(Harness harness, string label) => harness.Headers.Any(header => header.Title == label);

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
