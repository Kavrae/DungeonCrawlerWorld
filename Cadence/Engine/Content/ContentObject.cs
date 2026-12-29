using System.Diagnostics;
using System.Text.Json;
using Engine.Json;
using Engine.Tags;
using Engine.Text;

namespace Engine.Content;

/// <summary>One JSON object of content, read through the codec its schema belongs to: keyed fields with their defaults, nested values through their own codecs.</summary>
/// <remarks>
/// Made only by ContentObject.Read/ReadPolymorphic, which first check that every key the object holds is declared by
/// the codec's schema (an unknown key fails the record rather than being dropped: it is a typo or a field from a newer
/// codec, and either way the record wouldn't mean what was written). A missing field is its default; a malformed one, a
/// required one absent, an unknown discriminator or a reference to nothing throws ContentFormatException naming it.
/// </remarks>
public readonly struct ContentObject
{
    private readonly JsonElement _element;
    private readonly ContentTypeRegistry _types;
    private readonly IContentReferences _references;
    private readonly ContentSchema _schema;

    private ContentObject(JsonElement element, ContentTypeRegistry types, IContentReferences references, ContentSchema schema)
    {
        _element = element;
        _types = types;
        _references = references;
        _schema = schema;
    }

    private string TypeName => _schema.TypeName;

    /// <summary>Reads element as a T through T's registered codec.</summary>
    /// <param name="envelopeKeys">Table-level keys allowed beside the codec's own (a record's disabled flag and replacement).</param>
    public static T Read<T>(JsonElement element, ContentTypeRegistry types, IContentReferences references, IReadOnlySet<string>? envelopeKeys = null)
        where T : notnull =>
        (T)ReadWith(types.GetValueCodec(typeof(T)), element, types, references, discriminatorAllowed: false, envelopeKeys);

    /// <summary>Reads element as a member of baseType's family, chosen by its discriminator.</summary>
    public static object ReadPolymorphic(Type baseType, JsonElement element, ContentTypeRegistry types, IContentReferences references)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new ContentFormatException($"A {baseType.Name} must be an object.");
        }

        if (!element.TryGetProperty(ContentWriter.DiscriminatorKey, out var discriminator) || discriminator.ValueKind != JsonValueKind.String)
        {
            throw new ContentFormatException($"A {baseType.Name} needs a \"{ContentWriter.DiscriminatorKey}\" naming its type.");
        }

        var name = discriminator.GetString()!;
        if (!types.TryGetMember(baseType, name, out var codec))
        {
            throw new ContentFormatException($"No {baseType.Name} type is registered as \"{name}\".");
        }

        return ReadWith(codec, element, types, references, discriminatorAllowed: true, envelopeKeys: null);
    }

    private static object ReadWith(IContentCodec codec, JsonElement element, ContentTypeRegistry types, IContentReferences references, bool discriminatorAllowed, IReadOnlySet<string>? envelopeKeys)
    {
        var schema = codec.Schema;
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new ContentFormatException($"A {schema.TypeName} must be an object.");
        }

        var keysRead = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!keysRead.Add(property.Name))
            {
                throw new ContentFormatException($"{schema.TypeName} has \"{property.Name}\" more than once.");
            }

            var isDiscriminator = discriminatorAllowed && property.Name == ContentWriter.DiscriminatorKey;
            if (!isDiscriminator && !schema.HasKey(property.Name) && envelopeKeys?.Contains(property.Name) != true)
            {
                throw new ContentFormatException($"{schema.TypeName} has no field \"{property.Name}\".");
            }
        }

        foreach (var field in schema.Fields)
        {
            if (field.IsRequired && !element.TryGetProperty(field.Key, out _))
            {
                throw new ContentFormatException($"{schema.TypeName} needs \"{field.Key}\" ({field.DisplayName}).");
            }

            if (field.Kind == ContentFieldKind.Markup && element.TryGetProperty(field.Key, out var markup) && markup.ValueKind == JsonValueKind.String)
            {
                CheckMarkup(markup, field, schema, types, element);
            }
        }

        foreach (var field in schema.ConditionalFields)
        {
            if ((schema.UnreadProblem(field, element) ?? schema.MissingProblem(field, element)) is { } problem)
            {
                throw new ContentFormatException(problem);
            }
        }

        return codec.Read(new ContentObject(element, types, references, schema));
    }

    /// <summary>Throws for the first mistake in the markup value holds, at its place in the file.</summary>
    /// <remarks>Here rather than in String, so no codec can read a Markup field unchecked.</remarks>
    private static void CheckMarkup(JsonElement value, ContentField field, ContentSchema schema, ContentTypeRegistry types, JsonElement element)
    {
        if (FormattedText.TryParse(value.GetString()!, out _, out var problems, types.TextColorNames))
        {
            return;
        }

        var valueText = value.GetRawText();
        var moreProblems = problems.Count == 1 ? string.Empty : $" (and {problems.Count - 1} more in this text)";
        throw new ContentFormatException($"{schema.TypeName}'s \"{field.Key}\": {problems[0].Message}{moreProblems}", field.Key, valueText, element.GetRawText(), JsonStringText.IndexOfCharacter(valueText, problems[0].Position));
    }

    public string String(string key, string defaultValue = "")
    {
        CheckTextDefault(key, defaultValue);
        return TryGet(key, JsonValueKind.String, out var value) ? value.GetString()! : defaultValue;
    }

    public string? OptionalString(string key)
    {
        CheckNoDefault(key);
        return TryGet(key, JsonValueKind.String, out var value) ? value.GetString() : null;
    }

    public long Integer(string key, long defaultValue = 0)
    {
        CheckIntegerDefault(key, defaultValue);
        return TryGet(key, JsonValueKind.Number, out var value) ? GetInteger(key, value) : defaultValue;
    }

    public long? OptionalInteger(string key)
    {
        CheckNoDefault(key);
        return TryGet(key, JsonValueKind.Number, out var value) ? GetInteger(key, value) : null;
    }

    public uint UnsignedInteger(string key, uint defaultValue = 0)
    {
        CheckIntegerDefault(key, defaultValue);
        return TryGet(key, JsonValueKind.Number, out var value)
            ? value.TryGetUInt32(out var result) ? result : throw Malformed(key, "an unsigned integer")
            : defaultValue;
    }

    public float Number(string key, float defaultValue = 0f)
    {
        CheckNumberDefault(key, defaultValue);
        return TryGet(key, JsonValueKind.Number, out var value)
            ? value.TryGetSingle(out var result) && float.IsFinite(result) ? result : throw Malformed(key, $"a number between {float.MinValue} and {float.MaxValue}")
            : defaultValue;
    }

    public bool Boolean(string key, bool defaultValue = false)
    {
        CheckBooleanDefault(key, defaultValue);
        if (!_element.TryGetProperty(key, out var value))
        {
            return defaultValue;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw Malformed(key, "true or false"),
        };
    }

    public TEnum Enum<TEnum>(string key, TEnum defaultValue = default)
        where TEnum : struct, System.Enum
    {
        CheckEnumDefault(key, defaultValue);
        if (!TryGet(key, JsonValueKind.String, out var value))
        {
            return defaultValue;
        }

        return ReadEnum<TEnum>(key, value);
    }

    /// <summary>An enum by name whose omission means none at all, rather than its default member.</summary>
    public TEnum? OptionalEnum<TEnum>(string key)
        where TEnum : struct, System.Enum
    {
        CheckNoDefault(key);
        if (!TryGet(key, JsonValueKind.String, out var value))
        {
            return null;
        }

        return ReadEnum<TEnum>(key, value);
    }

    private TEnum ReadEnum<TEnum>(string key, JsonElement value)
        where TEnum : struct, System.Enum
    {
        var name = value.GetString()!;
        return EnumNames<TEnum>.Names(name) && System.Enum.TryParse<TEnum>(name, ignoreCase: false, out var result)
            ? result
            : throw new ContentFormatException($"{TypeName}'s \"{key}\" is \"{name}\", which isn't a {typeof(TEnum).Name}.");
    }

    public Guid Guid(string key)
    {
        CheckNoDefault(key);
        if (!TryGet(key, JsonValueKind.String, out var value))
        {
            throw new ContentFormatException($"{TypeName} needs \"{key}\".");
        }

        return ContentGuid.TryParse(value.GetString()!, out var result) ? result : throw Malformed(key, "a Guid");
    }

    public Guid? OptionalGuid(string key)
    {
        CheckNoDefault(key);
        if (!TryGet(key, JsonValueKind.String, out var value))
        {
            return null;
        }

        return ContentGuid.TryParse(value.GetString()!, out var result) ? result : throw Malformed(key, "a Guid");
    }

    /// <summary>The tag at key, which must be in the domain the schema names for it; None when absent.</summary>
    public GameplayTag Tag(string key)
    {
        CheckNoDefault(key);
        return TryGet(key, JsonValueKind.String, out var value) ? ReadTag(key, value) : GameplayTag.None;
    }

    /// <summary>The tags at key, each of which must be in the domain the schema names for it; empty when absent.</summary>
    public GameplayTagSet Tags(string key)
    {
        CheckNoDefault(key);
        if (!TryGet(key, JsonValueKind.Array, out var value))
        {
            return GameplayTagSet.Empty;
        }

        var tags = new List<GameplayTag>(value.GetArrayLength());
        foreach (var element in value.EnumerateArray())
        {
            tags.Add(element.ValueKind == JsonValueKind.String ? ReadTag(key, element) : throw Malformed(key, "a list of tag names"));
        }

        return GameplayTagSet.Create(tags.ToArray());
    }

    private GameplayTag ReadTag(string key, JsonElement value)
    {
        var name = value.GetString()!;
        if (!GameplayTag.TryGet(name, out var tag))
        {
            throw new ContentFormatException($"{TypeName}'s \"{key}\" holds \"{name}\", which isn't a tag name.", key, value.GetRawText(), _element.GetRawText());
        }

        if (_schema.TryGetField(key, out var field) && field.TagDomain is { } domain && _types.Tags.ProblemWith(domain, tag) is { } problem)
        {
            throw new ContentFormatException($"{TypeName}'s \"{key}\": {problem}", key, value.GetRawText(), _element.GetRawText());
        }

        return tag;
    }

    /// <summary>The record key names in the table it names -- throws when nothing has been loaded under that Guid.</summary>
    public T Reference<T>(string key)
        where T : class
    {
        var id = Guid(key);
        return _references.TryResolve<T>(id, out var value)
            ? value
            : throw new ContentFormatException($"{TypeName}'s \"{key}\" names {ContentGuid.Format(id)}, which no {typeof(T).Name} has.");
    }

    public T? Object<T>(string key)
        where T : class
    {
        CheckNoDefault(key);
        return _element.TryGetProperty(key, out var value) ? (T)ReadWith(_types.GetValueCodec(typeof(T)), value, _types, _references, false, null) : null;
    }

    /// <param name="defaultValue">What an omitted value means to the codec; the schema declares none for an object, since its meaning is the codec's own.</param>
    public T ValueObject<T>(string key, T defaultValue = default)
        where T : struct
    {
        CheckNoDefault(key);
        return _element.TryGetProperty(key, out var value) ? (T)ReadWith(_types.GetValueCodec(typeof(T)), value, _types, _references, false, null) : defaultValue;
    }

    public TBase? Polymorphic<TBase>(string key)
        where TBase : class
    {
        CheckNoDefault(key);
        return _element.TryGetProperty(key, out var value) ? (TBase)ReadPolymorphic(typeof(TBase), value, _types, _references) : null;
    }

    public IReadOnlyList<T> List<T>(string key)
        where T : notnull
    {
        CheckNoDefault(key);
        if (!TryGet(key, JsonValueKind.Array, out var value))
        {
            return [];
        }

        var isPolymorphic = _types.IsPolymorphicBase(typeof(T));
        var plainCodec = isPolymorphic ? null : _types.GetValueCodec(typeof(T));
        var results = new List<T>(value.GetArrayLength());
        foreach (var element in value.EnumerateArray())
        {
            results.Add(isPolymorphic
                ? (T)ReadPolymorphic(typeof(T), element, _types, _references)
                : (T)ReadWith(plainCodec!, element, _types, _references, false, null));
        }

        return results;
    }

    /// <summary>Each element through T's codec, a null element read as an empty slot in its place. The field must be declared ListOfOptional.</summary>
    public IReadOnlyList<T?> ListWithEmpties<T>(string key)
        where T : class
    {
        CheckNoDefault(key);
        if (!_schema.FieldOf(key).ElementsMayBeEmpty)
        {
            throw new InvalidOperationException($"The {_schema.TypeName} codec reads empty elements in '{key}', which its schema doesn't declare ListOfOptional.");
        }

        if (!TryGet(key, JsonValueKind.Array, out var value))
        {
            return [];
        }

        var codec = _types.GetValueCodec(typeof(T));
        var results = new List<T?>(value.GetArrayLength());
        foreach (var element in value.EnumerateArray())
        {
            results.Add(element.ValueKind == JsonValueKind.Null ? null : (T)ReadWith(codec, element, _types, _references, false, null));
        }

        return results;
    }

    /// <summary>A list of whole numbers, or null when the key is absent.</summary>
    public List<int>? OptionalIntegerList(string key)
    {
        CheckNoDefault(key);
        if (!TryGet(key, JsonValueKind.Array, out var value))
        {
            return null;
        }

        var results = new List<int>(value.GetArrayLength());
        foreach (var element in value.EnumerateArray())
        {
            results.Add(element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var number) ? number : throw Malformed(key, "a list of whole numbers"));
        }

        return results;
    }

    public IReadOnlyList<Guid> GuidList(string key)
    {
        CheckNoDefault(key);
        if (!TryGet(key, JsonValueKind.Array, out var value))
        {
            return [];
        }

        var results = new List<Guid>(value.GetArrayLength());
        foreach (var element in value.EnumerateArray())
        {
            results.Add(element.ValueKind == JsonValueKind.String && ContentGuid.TryParse(element.GetString()!, out var id) ? id : throw Malformed(key, "a list of Guids"));
        }

        return results;
    }

    public IReadOnlyList<string> StringList(string key)
    {
        CheckNoDefault(key);
        if (!TryGet(key, JsonValueKind.Array, out var value))
        {
            return [];
        }

        var results = new List<string>(value.GetArrayLength());
        foreach (var element in value.EnumerateArray())
        {
            results.Add(element.ValueKind == JsonValueKind.String ? element.GetString()! : throw Malformed(key, "a list of strings"));
        }

        return results;
    }

    [Conditional("DEBUG")]
    private void CheckTextDefault(string key, string defaultValue)
    {
        var field = _schema.FieldOf(key);
        if (field.Default is not string declared || declared != defaultValue)
        {
            throw _schema.DefaultMismatch(field, defaultValue);
        }
    }

    [Conditional("DEBUG")]
    private void CheckIntegerDefault(string key, long defaultValue)
    {
        var field = _schema.FieldOf(key);
        if (field.Default is not long declared || declared != defaultValue)
        {
            throw _schema.DefaultMismatch(field, defaultValue);
        }
    }

    [Conditional("DEBUG")]
    private void CheckNumberDefault(string key, float defaultValue)
    {
        var field = _schema.FieldOf(key);
        if (field.Default is not float declared || declared != defaultValue)
        {
            throw _schema.DefaultMismatch(field, defaultValue);
        }
    }

    [Conditional("DEBUG")]
    private void CheckBooleanDefault(string key, bool defaultValue)
    {
        var field = _schema.FieldOf(key);
        if (field.Default is not bool declared || declared != defaultValue)
        {
            throw _schema.DefaultMismatch(field, defaultValue);
        }
    }

    [Conditional("DEBUG")]
    private void CheckEnumDefault<TEnum>(string key, TEnum defaultValue)
        where TEnum : struct, System.Enum
    {
        var field = _schema.FieldOf(key);
        if (field.Default is not TEnum declared || !EqualityComparer<TEnum>.Default.Equals(declared, defaultValue))
        {
            throw _schema.DefaultMismatch(field, defaultValue);
        }
    }

    /// <summary>In Debug, checks key is declared, with no default value -- the reader's half of what the writer checks always.</summary>
    [Conditional("DEBUG")]
    private void CheckNoDefault(string key)
    {
        var field = _schema.FieldOf(key);
        if (field.Default is not null)
        {
            throw _schema.DefaultMismatch(field, null);
        }
    }

    private bool TryGet(string key, JsonValueKind expectedKind, out JsonElement value)
    {
        if (!_element.TryGetProperty(key, out value))
        {
            return false;
        }

        return value.ValueKind == expectedKind
            ? true
            : throw Malformed(key, expectedKind.ToString().ToLowerInvariant());
    }

    private long GetInteger(string key, JsonElement value) =>
        value.TryGetInt64(out var result) ? result : throw Malformed(key, "an integer");

    /// <summary>A failure of the value at key, for a rule its codec checks beyond its schema; located at that value when the object holds it.</summary>
    public ContentFormatException Problem(string key, string message) =>
        _element.TryGetProperty(key, out var value)
            ? new ContentFormatException($"{TypeName}'s \"{key}\": {message}", key, value.GetRawText(), _element.GetRawText())
            : new ContentFormatException($"{TypeName}: {message}");

    private ContentFormatException Malformed(string key, string expected) =>
        new($"{TypeName}'s \"{key}\" must be {expected}.");

    /// <summary>What a file may write for a TEnum: one of its members' names, or for a [Flags] enum several joined by commas. Enum.TryParse alone also accepts numbers, spaces and lists.</summary>
    private static class EnumNames<TEnum>
        where TEnum : struct, System.Enum
    {
        private static readonly HashSet<string> MemberNames = new(System.Enum.GetNames<TEnum>(), StringComparer.Ordinal);
        private static readonly bool IsFlags = typeof(TEnum).IsDefined(typeof(FlagsAttribute), inherit: false);

        public static bool Names(string text) =>
            MemberNames.Contains(text) || (IsFlags && text.Split(',').All(static part => MemberNames.Contains(part.Trim())));
    }
}
