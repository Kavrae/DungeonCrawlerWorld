using Engine.Content;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Fonts;
using UIEngine.Input;
using UIEngine.TileMaps;
using UIEngine.Rendering;
using UIEngine.UI;
using UIEngine.UI.Fields;
using UIEngine.UI.Selection;
using UIEngine.UI.Trees;
using Workshop.Editing;
using static Cadence.Tests.WorkshopTests.Editing.EditingTestSchema;

namespace Cadence.Tests.WorkshopTests.Editing;

/// <summary>The content inspector in a pane of its own, for the engine's tests of it and the game's of its own records in it.</summary>
/// <remarks>Compiled into the game's IDE tests as well (Workshop.Tests.csproj): it uses the shell library, which Cadence.Tests.Support can't reference.</remarks>
internal static class ContentInspectorTestKit
{
    public static readonly FontService SharedFonts = TestFonts.Shared;

    public static readonly Vector2 ScreenSize = new(1600, 900);

    public sealed class NoAdditions : IContentInspectorSource
    {
        public IReadOnlyList<ContentReferenceChoice> ReferenceChoices(string tableName) => [];

        public IReadOnlyList<string>? TextChoices(ContentSchema schema, ContentField field) => null;

        public string? NoteFor(ContentSchema schema, ContentField field, EditableContentRecord record) => null;

        public ContentInspectorDecoration? DecorationFor(ContentSchema schema) => null;
    }

    public sealed class Harness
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
            Pool.RegisterFactory(() => new IconElement(services, TestSpriteServices.Empty));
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

    public static string HeaderTitle(FieldSectionHeader header) => header.Title;

    public static string BoxWith(string fields) => $"{{\"id\":\"{ContentGuid.Format(BoxId)}\",\"n\":\"Crate\"{fields}}}";

    public sealed class WithoutPreviews(IContentInspectorSource inner) : DelegatingContentInspectorSource(inner)
    {
        public override ContentInspectorDecoration? DecorationFor(ContentSchema schema) => null;
    }

    public static (Harness Harness, EditableContentRecord Record) ShowEdited(string json, IContentInspectorSource source, ContentTypeRegistry? types = null, string tableName = TableName, Type? recordType = null)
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

    public static string[] ChoicesOf(Harness harness, string label) => [.. harness.Row(label).Description.Choices.Select(static choice => choice.Text)];

    public static void Choose(Harness harness, string label, string choice)
    {
        harness.Click(harness.Row(label).Editor.Rectangle.Center);
        harness.Click(OpenList(harness).ChildElements.OfType<Button>().Single(button => button.ChildElements.OfType<Label>().Any(text => text.Text == choice)).Rectangle.Center);
    }

    public static Dropdown OpenList(Harness harness) => harness.Layers[UiLayer.ContextMenu].OfType<Dropdown>().Single(dropdown => dropdown.IsVisible);
}
