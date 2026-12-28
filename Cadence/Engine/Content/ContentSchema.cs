using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Engine.Tags;

namespace Engine.Content;

/// <summary>What kind of value a content field holds -- what an editor draws for it and how it is written.</summary>
public enum ContentFieldKind : byte
{
    Text,

    /// <summary>Text holding formatting tags (Engine.Text.FormattedText.Parse), read and written as Text is; a mistake in them, an unknown colour name included, fails the record.</summary>
    Markup,

    Integer,
    Number,
    Boolean,

    /// <summary>A member of ContentField.ValueType, written by name.</summary>
    Enum,

    Guid,

    /// <summary>The Guid of a record in ContentField.ReferencedTable.</summary>
    Reference,

    /// <summary>A packed RGBA colour.</summary>
    Color,

    Tag,
    TagSet,

    /// <summary>A value of ContentField.ValueType, written by its registered codec.</summary>
    Object,

    /// <summary>A value of a registered polymorphic family (ContentField.ValueType is its base), written with its discriminator first.</summary>
    Polymorphic,

    /// <summary>A list of ContentField.ElementKind values of ContentField.ValueType.</summary>
    List,
}

/// <summary>One field a codec reads and writes: its key in the file, its name for an editor, its kind, and what limits it.</summary>
/// <param name="Key">The JSON key -- short, since the format is compact.</param>
/// <param name="ValueType">The enum, object or polymorphic base type for Enum, Object and Polymorphic fields, and the element type of a List.</param>
/// <param name="ElementKind">For a List: the kind of each element.</param>
/// <param name="IsRequired">The field must be present; every other field may be omitted, meaning its default.</param>
/// <param name="ReferencedTable">For a Reference (or a List of them): the table the Guid names a record in.</param>
/// <param name="TagDomain">For a Tag or TagSet: the domain every tag it holds must be in -- the reader fails a record holding any other.</param>
/// <param name="Default">
/// What an omitted field means: a string for Text and Markup, a long for Integer and Color, a float for Number, a bool for Boolean,
/// the enum's member for Enum. Null when an omitted field holds no value at all -- an optional Text or Integer, and every
/// Guid, Reference, Tag, TagSet, Object, Polymorphic and List. The codec passes the same value to the writer and the reader,
/// and both check it against this one (the writer always, the reader in Debug), so it is never a second, drifting copy.
/// </param>
/// <param name="IsMultiline">For Text and Markup: prose an editor shows on several lines (a description); reading and writing are the same either way.</param>
/// <param name="EditorWidthInCharacters">For Text: how many characters an editor makes room for -- a short code such as a glyph; null for the editor's full width. Reading and writing are the same either way.</param>
/// <param name="ElementsMayBeEmpty">For a List of objects: an element may be empty, kept in its place and written as JSON null (an unfinished linked set's slot).</param>
/// <remarks>A DisplayName may end in a hint in parentheses -- "Action lock in frames (none: the entity's own)" -- which an editor shows in the field's tooltip rather than its label.</remarks>
public sealed record ContentField(
    string Key,
    string DisplayName,
    ContentFieldKind Kind,
    Type? ValueType = null,
    ContentFieldKind? ElementKind = null,
    bool IsRequired = false,
    string? ReferencedTable = null,
    double? Minimum = null,
    double? Maximum = null,
    GameplayTagDomain? TagDomain = null,
    object? Default = null,
    bool IsMultiline = false,
    int? EditorWidthInCharacters = null,
    bool ElementsMayBeEmpty = false)
{
    /// <summary>For Integer: the only values an editor offers, in this order, as a list to choose from; null for any number in its range. Reading and writing are the same either way.</summary>
    public IReadOnlyList<long>? IntegerChoices { get; init; }

    /// <summary>What must be chosen beside it for the field to be read at all; null when it always is.</summary>
    public ContentFieldCondition? ReadWhen { get; init; }

    public static ContentField Text(string key, string displayName, bool isRequired = false, string defaultValue = "") => new(key, displayName, ContentFieldKind.Text, IsRequired: isRequired, Default: defaultValue);

    /// <summary>A Markup field: the codec reads and writes it as a string, and what shows it calls FormattedText.Parse.</summary>
    /// <remarks>Only a field of its own: the elements of a List can't be markup.</remarks>
    public static ContentField Markup(string key, string displayName) => new(key, displayName, ContentFieldKind.Markup, Default: string.Empty);

    /// <summary>A Text field whose omission means no text at all, rather than an empty one.</summary>
    public static ContentField OptionalText(string key, string displayName) => new(key, displayName, ContentFieldKind.Text);

    public static ContentField Integer(string key, string displayName, double? minimum = null, double? maximum = null, long defaultValue = 0) => new(key, displayName, ContentFieldKind.Integer, Minimum: minimum, Maximum: maximum, Default: defaultValue);

    /// <summary>An Integer field whose omission means no number at all; any value it holds, zero included, is written.</summary>
    public static ContentField OptionalInteger(string key, string displayName, double? minimum = null, double? maximum = null) => new(key, displayName, ContentFieldKind.Integer, Minimum: minimum, Maximum: maximum);

    public static ContentField Number(string key, string displayName, double? minimum = null, double? maximum = null, float defaultValue = 0f) => new(key, displayName, ContentFieldKind.Number, Minimum: minimum, Maximum: maximum, Default: defaultValue);

    public static ContentField Boolean(string key, string displayName, bool defaultValue = false) => new(key, displayName, ContentFieldKind.Boolean, Default: defaultValue);

    public static ContentField Enum<TEnum>(string key, string displayName, TEnum defaultValue = default, bool isRequired = false) where TEnum : struct, System.Enum => new(key, displayName, ContentFieldKind.Enum, typeof(TEnum), IsRequired: isRequired, Default: defaultValue);

    /// <summary>An Enum field whose omission means no member at all; any member it holds, the first included, is written.</summary>
    public static ContentField OptionalEnum<TEnum>(string key, string displayName) where TEnum : struct, System.Enum => new(key, displayName, ContentFieldKind.Enum, typeof(TEnum));

    public static ContentField Guid(string key, string displayName, bool isRequired = false) => new(key, displayName, ContentFieldKind.Guid, IsRequired: isRequired);

    public static ContentField Reference(string key, string displayName, string referencedTable, bool isRequired = false) => new(key, displayName, ContentFieldKind.Reference, IsRequired: isRequired, ReferencedTable: referencedTable);

    /// <param name="defaultPacked">The packed colour an omitted field means -- the engine knows no colour type, so the game names it.</param>
    public static ContentField Color(string key, string displayName, uint defaultPacked) => new(key, displayName, ContentFieldKind.Color, Default: (long)defaultPacked);

    public static ContentField Tag(string key, string displayName, GameplayTagDomain domain) => new(key, displayName, ContentFieldKind.Tag, TagDomain: domain);

    public static ContentField TagSet(string key, string displayName, GameplayTagDomain domain) => new(key, displayName, ContentFieldKind.TagSet, TagDomain: domain);

    public static ContentField Object<T>(string key, string displayName, bool isRequired = false) => new(key, displayName, ContentFieldKind.Object, typeof(T), IsRequired: isRequired);

    public static ContentField Polymorphic<TBase>(string key, string displayName, bool isRequired = false) => new(key, displayName, ContentFieldKind.Polymorphic, typeof(TBase), IsRequired: isRequired);

    public static ContentField ListOf<T>(string key, string displayName, ContentFieldKind elementKind) => new(key, displayName, ContentFieldKind.List, typeof(T), elementKind);

    /// <summary>A List of objects whose elements may be empty, each empty slot kept in its place (ContentWriter.ListWithEmpties, ContentObject.ListWithEmpties).</summary>
    public static ContentField ListOfOptional<T>(string key, string displayName) => new(key, displayName, ContentFieldKind.List, typeof(T), ContentFieldKind.Object, ElementsMayBeEmpty: true);
}

/// <summary>Every field one codec reads and writes, in the order it writes them -- what a generic editor is generated from.</summary>
public sealed class ContentSchema
{
    private readonly Dictionary<string, ContentField> _fieldsByKey;
    private readonly List<ContentField> _conditionalFields = [];

    public ContentSchema(string typeName, IReadOnlyList<ContentField> fields)
    {
        TypeName = typeName;
        Fields = fields;
        _fieldsByKey = new Dictionary<string, ContentField>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            if (field.ElementKind == ContentFieldKind.Markup)
            {
                throw new ArgumentException($"{typeName}'s '{field.Key}' is a list of markup, whose tags nothing would check.", nameof(fields));
            }

            if (!_fieldsByKey.TryAdd(field.Key, field))
            {
                throw new ArgumentException($"{typeName} declares the key '{field.Key}' twice.", nameof(fields));
            }
        }

        foreach (var field in fields)
        {
            if (field.ReadWhen is not { } condition)
            {
                continue;
            }

            if (!_fieldsByKey.TryGetValue(condition.Key, out var choice) || choice.Kind != ContentFieldKind.Enum || !condition.Names.All(Enum.GetNames(choice.ValueType!).Contains))
            {
                throw new ArgumentException($"{typeName}'s '{field.Key}' is read by '{condition.Key}', which isn't an enum field of its own with every name it asks for.", nameof(fields));
            }

            _conditionalFields.Add(field);
        }
    }

    /// <summary>The fields read only beside a choice (ContentField.ReadWhen).</summary>
    public IReadOnlyList<ContentField> ConditionalFields => _conditionalFields;

    /// <summary>Whether json's choices have field read: always, for one with no condition, and where the choice is malformed, which is its own problem.</summary>
    public bool IsRead(ContentField field, JsonElement json)
    {
        if (field.ReadWhen is not { } condition)
        {
            return true;
        }

        var choice = _fieldsByKey[condition.Key];
        var name = !json.TryGetProperty(condition.Key, out var value) ? choice.Default?.ToString()
            : value.ValueKind == JsonValueKind.String ? value.GetString()
            : null;
        return name is null || condition.Names.Contains(name) || !Enum.GetNames(choice.ValueType!).Contains(name);
    }

    /// <summary>Whether json holds a value for field that leaving it out wouldn't mean: not its default written out, nor an empty list.</summary>
    public static bool HoldsMoreThanDefault(ContentField field, JsonElement json) =>
        json.TryGetProperty(field.Key, out var value) && value.ValueKind switch
        {
            JsonValueKind.Array => value.GetArrayLength() > 0,
            JsonValueKind.String => value.GetString() != field.Default?.ToString(),
            JsonValueKind.True or JsonValueKind.False => !(field.Default is bool isOn && isOn == value.GetBoolean()),
            JsonValueKind.Number => field.Default switch
            {
                long whole => !value.TryGetInt64(out var held) || held != whole,
                float number => !value.TryGetSingle(out var held) || held != number,
                _ => true,
            },
            _ => true,
        };

    /// <summary>Why json's value of a field its choices leave unread fails the record; null when it is read, isn't there, or says nothing (HoldsMoreThanDefault).</summary>
    public string? UnreadProblem(ContentField field, JsonElement json) =>
        IsRead(field, json) || !HoldsMoreThanDefault(field, json)
            ? null
            : $"{TypeName}'s \"{field.Key}\" is read only when \"{field.ReadWhen!.Key}\" is {string.Join(" or ", field.ReadWhen.Names)}: leave it out, or change \"{field.ReadWhen.Key}\".";

    /// <summary>Why json fails without a field its choices ask for; null when it is there or isn't asked for.</summary>
    public string? MissingProblem(ContentField field, JsonElement json) =>
        field.ReadWhen is { IsRequired: true } condition && !json.TryGetProperty(field.Key, out _) && IsRead(field, json)
            ? $"{TypeName} needs \"{field.Key}\" ({field.DisplayName}) when \"{condition.Key}\" is {string.Join(" or ", condition.Names)}."
            : null;

    public string TypeName { get; }

    public IReadOnlyList<ContentField> Fields { get; }

    public bool HasKey(string key) => _fieldsByKey.ContainsKey(key);

    public bool TryGetField(string key, [MaybeNullWhen(false)] out ContentField field) => _fieldsByKey.TryGetValue(key, out field);

    /// <summary>The field declared under key; throws, naming the type, for a key the schema doesn't declare.</summary>
    public ContentField FieldOf(string key) =>
        _fieldsByKey.TryGetValue(key, out var field)
            ? field
            : throw new InvalidOperationException($"The {TypeName} codec uses '{key}', which its schema doesn't declare.");

    /// <summary>The failure for a codec that treats an omitted field as passed (null for no value) where its schema declares another default.</summary>
    public InvalidOperationException DefaultMismatch(ContentField field, object? passed) =>
        new($"The {TypeName} codec treats an omitted '{field.Key}' as {DescribeDefault(passed)}, but its schema declares {DescribeDefault(field.Default)}.");

    /// <summary>A default as the messages name it: "none" for no value.</summary>
    public static string DescribeDefault(object? value) => value switch
    {
        null => "none",
        string text => $"\"{text}\"",
        _ => value.ToString() ?? "none",
    };
}
