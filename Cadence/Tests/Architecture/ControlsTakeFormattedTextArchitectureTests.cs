using System.Reflection;
using System.Runtime.CompilerServices;
using Engine.Text;
using UIEngine.UI;

namespace Cadence.Tests.Architecture;

/// <summary>
/// Every UIEngine control takes FormattedText wherever it shows words. Each string in a public member of its UI types --
/// on its own, or inside a list, a tuple or a delegate -- is listed here with why it is plain, so a new control can't
/// quietly take its words as plain text.
/// </summary>
[TestClass]
public sealed class ControlsTakeFormattedTextArchitectureTests
{
    /// <summary>The members that use a plain string, and why each isn't words a control is given to show.</summary>
    private static readonly Dictionary<string, string> PlainStringMembers = new()
    {
        ["Button.SetIcon(glyph)"] = Glyph,
        ["FolderOptions.FallbackGlyph"] = Glyph,
        ["GlyphIcon.Glyph"] = Glyph,
        ["GlyphIcon.constructor(Glyph)"] = Glyph,
        ["IconElement.Configure(glyph)"] = Glyph,
        ["IconElement.Glyph"] = Glyph,
        ["ListViewRow.IconGlyph"] = Glyph,
        ["ListViewRow.constructor(IconGlyph)"] = Glyph,

        ["Button.ShowKeyLabel(key)"] = KeyOrCount,
        ["DropdownOption.HotkeyText"] = KeyOrCount,
        ["DropdownOption.constructor(HotkeyText)"] = KeyOrCount,

        ["ListFilterChoice.Id"] = Id,
        ["ListFilterChoice.constructor(id)"] = Id,
        ["ListFilterGroup.Id"] = Id,
        ["ListFilterGroup.constructor(id)"] = Id,
        ["ListFilterSelection.CheckedIds"] = Id,
        ["ListFilterSelection.ChoiceIds"] = Id,
        ["ListFilterSelection.IndexOf(choiceId)"] = Id,
        ["ListFilterSelection.SetCheckedIds(checkedIds)"] = Id,
        ["ListFilterSelection.constructor(choiceIds)"] = Id,
        ["UiLayerNameParser.Parse(name)"] = Id,
        ["UiLayerNameParser.ToPersistedName"] = Id,

        ["Button.Text"] = CharactersAlone,
        ["CursorTextContent.ShownLabelText"] = CharactersAlone,
        ["FieldRow.DrawnLabel"] = CharactersAlone,
        ["FieldSectionHeader.DrawnTitle"] = CharactersAlone,
        ["FieldSectionHeader.Title"] = CharactersAlone,
        ["Label.ShownText"] = CharactersAlone,
        ["ITypeAheadItems.TypeAheadTextOf"] = CharactersAlone,
        ["Label.Text"] = CharactersAlone,
        ["ListView.ClipboardTextOf"] = CharactersAlone,
        ["IClipboard.GetText"] = ClipboardText,
        ["IClipboard.SetText(text)"] = ClipboardText,
        ["MemoryClipboard.GetText"] = ClipboardText,
        ["MemoryClipboard.SetText(text)"] = ClipboardText,
        ["MemoryClipboard.Text"] = ClipboardText,
        ["SystemClipboard.GetText"] = ClipboardText,
        ["SystemClipboard.SetText(text)"] = ClipboardText,
        ["TextWindow.OriginalText"] = CharactersAlone,

        ["ColorField.Format"] = Value,
        ["ColorField.TryParse(text)"] = Value,
        ["ComponentPropertyFields.Describe(shownValue)"] = Value,
        ["ComponentPropertyFields.ValueOf(shownValue)"] = Value,
        ["FieldValue.OfChoice(text)"] = Value,
        ["FieldValue.OfText(text)"] = Value,
        ["FieldValue.Text"] = Value,
        ["FieldValue.constructor(Text)"] = Value,
        ["KeybindField.Text"] = CharactersAlone,
        ["SearchableChoiceField.Chosen"] = Value,
        ["SearchableChoiceField.CommittedText"] = Value,
        ["SearchableChoiceField.Configure(freeText)"] = Value,
        ["SearchableChoiceField.SetValue(freeText)"] = Value,
        ["WindowPlacement.Parse(text)"] = SavedText,
        ["WindowPlacement.TryParse(text)"] = SavedText,

        ["AskForText.BeginInvoke(saved)"] = TypedText,
        ["AskForText.Invoke(saved)"] = TypedText,
        ["DebouncedTextFilter.AppliedText"] = TypedText,
        ["DebouncedTextFilter.Update(currentText)"] = TypedText,
        ["DirectListFolderEdits.Create(name)"] = TypedText,
        ["DirectListFolderEdits.Rename(name)"] = TypedText,
        ["GridControl.AppliedSearchText"] = TypedText,
        ["GridControl.SearchFilterChanged"] = TypedText,
        ["GridControlToolbar.AppliedSearchText"] = TypedText,
        ["GridControlToolbar.SearchFilterChanged"] = TypedText,
        ["IElementContent.HandleTextInput(text)"] = TypedText,
        ["IListFolderEdits.Create(name)"] = TypedText,
        ["IListFolderEdits.Rename(name)"] = TypedText,
        ["ListFolder.Name"] = TypedText,
        ["ListFolder.constructor(Name)"] = TypedText,
        ["ListFolders.NameProblem(name)"] = TypedText,
        ["TextBox.TextChanged"] = TypedText,
        ["TextBox.TextSubmitted"] = TypedText,
        ["TextEntryDialog.Show(saved)"] = TypedText,
        ["TextEntryRequest.InitialText"] = TypedText,
        ["TextEntryRequest.ProblemOf"] = TypedText,
        ["TextEntryRequest.constructor(InitialText)"] = TypedText,
        ["TypeAheadSearch.Type(typedText)"] = TypedText,
        ["TreeChoiceNode.SearchText"] = CharactersAlone,
        ["TreeChoices.SearchText"] = TypedText,
        ["TreeChoices.SetSearchText(searchText)"] = TypedText,
        ["TreeView.SetSearchText(searchText)"] = TypedText,
    };

    private const string Glyph = "One symbol, drawn as an icon.";
    private const string KeyOrCount = "A key's name, a count or a symbol beside words.";
    private const string Id = "Names something in code or in what is saved; never shown.";
    private const string CharactersAlone = "The characters of text whose formatting the control keeps.";
    private const string Value = "A value being edited or compared, which is the characters alone.";
    private const string TypedText = "What the user typed, which is never formatted.";
    private const string ClipboardText = "The clipboard's text, which holds characters alone.";
    private const string SavedText = "A setting's text in its file, which no control shows.";

    [TestMethod]
    public void EveryPublicString_IsListedWithWhyItIsPlain()
    {
        var found = FindStringMembers(typeof(Element).Assembly.GetExportedTypes().Where(IsUiType)).ToHashSet();

        var unlisted = found.Except(PlainStringMembers.Keys).Order(StringComparer.Ordinal).ToList();
        var noLongerThere = PlainStringMembers.Keys.Except(found).Order(StringComparer.Ordinal).ToList();

        Assert.IsEmpty(unlisted, $"Words a control shows are FormattedText. Make each of these one, or list it with why it is plain:{Environment.NewLine}{string.Join(Environment.NewLine, unlisted)}");
        Assert.IsEmpty(noLongerThere, $"These are listed but no longer use a string:{Environment.NewLine}{string.Join(Environment.NewLine, noLongerThere)}");
    }

    private static bool IsUiType(Type type) => type.Namespace == "UIEngine.UI" || type.Namespace?.StartsWith("UIEngine.UI.", StringComparison.Ordinal) == true;

    /// <summary>The members must be found however they use a string, or the test above proves nothing.</summary>
    [TestMethod]
    public void TheSearch_FindsAStringHoweverItIsUsed_AndPassesFormattedText()
    {
        string[] expected =
        [
            $"{nameof(StringUser)}.constructor(name)",
            $"{nameof(StringUser)}.{nameof(StringUser.Name)}",
            $"{nameof(StringUser)}.{nameof(StringUser.OptionalNames)}",
            $"{nameof(StringUser)}.{nameof(StringUser.Field)}",
            $"{nameof(StringUser)}.{nameof(StringUser.Changed)}",
            $"{nameof(StringUser)}.{nameof(StringUser.Show)}(choices)",
            $"{nameof(StringUser)}.{nameof(StringUser.Read)}",
        ];

        CollectionAssert.AreEquivalent(expected, FindStringMembers([typeof(StringUser)]).ToArray());
    }

    private static IEnumerable<string> FindStringMembers(IEnumerable<Type> types)
    {
        const BindingFlags DeclaredPublicMembers = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        foreach (var type in types)
        {
            var typeName = type.Name.Split('`')[0];
            foreach (var property in type.GetProperties(DeclaredPublicMembers).Where(static property => UsesString(property.PropertyType)))
            {
                yield return $"{typeName}.{property.Name}";
            }

            foreach (var field in type.GetFields(DeclaredPublicMembers).Where(static field => !field.IsLiteral && UsesString(field.FieldType)))
            {
                yield return $"{typeName}.{field.Name}";
            }

            foreach (var changeEvent in type.GetEvents(DeclaredPublicMembers).Where(static changeEvent => UsesString(changeEvent.EventHandlerType!)))
            {
                yield return $"{typeName}.{changeEvent.Name}";
            }

            foreach (var constructor in type.GetConstructors(DeclaredPublicMembers).Where(IsWritten))
            {
                foreach (var parameter in constructor.GetParameters().Where(static parameter => UsesString(parameter.ParameterType)))
                {
                    yield return $"{typeName}.constructor({parameter.Name})";
                }
            }

            foreach (var method in type.GetMethods(DeclaredPublicMembers).Where(static method => !method.IsSpecialName && method.Name != nameof(ToString) && IsWritten(method)))
            {
                foreach (var parameter in method.GetParameters().Where(static parameter => UsesString(parameter.ParameterType)))
                {
                    yield return $"{typeName}.{method.Name}({parameter.Name})";
                }

                if (UsesString(method.ReturnType))
                {
                    yield return $"{typeName}.{method.Name}";
                }
            }
        }
    }

    /// <summary>Whether the member is in the source, rather than made by the compiler (a record's Deconstruct).</summary>
    private static bool IsWritten(MethodBase method) => !method.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false);

    private static bool UsesString(Type type) =>
        type == typeof(string) ||
        type.HasElementType && UsesString(type.GetElementType()!) ||
        type.IsGenericType && type.GetGenericArguments().Any(UsesString);

    private sealed class StringUser(string name)
    {
        public string Name { get; } = name;

        public IReadOnlyList<string>? OptionalNames { get; init; }

        public string[] Field = [];

        public event Action<string>? Changed;

        public FormattedText Words { get; set; }

        public FormattedText? OptionalWords { get; set; }

        public IReadOnlyList<FormattedText> ListedWords { get; } = [];

        public void Show(IReadOnlyList<(string Label, bool IsOn)> choices) => Changed?.Invoke(choices[0].Label);

        public void ShowWords(FormattedText words) => Words = words;

        public string Read() => Name;

        public override string ToString() => Name;
    }
}
