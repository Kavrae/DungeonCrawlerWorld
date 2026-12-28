using System.Diagnostics.CodeAnalysis;
using Engine.Modules;
using Engine.Tags;
using Engine.Text;

namespace Engine.Content;

/// <summary>Every content codec a build's modules registered: one per plain value type, and the named members of each polymorphic family (effect entries, activators, contents).</summary>
/// <remarks>
/// Built once per build from every module's DeclareContentTypes, before any module registers components, so every codec
/// exists before a Configure reads a manifest. A mod adds members to a family the same way a built-in does; a module
/// replaced by a mod registers nothing, and its replacement registers its own.
/// </remarks>
public sealed class ContentTypeRegistry
{
    /// <summary>A module's content version until it declares another (ContentTypeDeclarations.ContentVersion).</summary>
    public const int DefaultContentVersion = 1;

    private readonly Dictionary<Type, IContentCodec> _valueCodecsByType = [];
    private readonly Dictionary<Type, PolymorphicFamily> _familiesByBaseType = [];
    private readonly Dictionary<IContentCodec, string> _moduleNamesByCodec = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, int> _contentVersionsByModuleName = new(StringComparer.Ordinal);
    private readonly HashSet<string> _textColorNames = new(StringComparer.Ordinal);

    private ContentTypeRegistry(GameplayTagRegistry tags) => Tags = tags;

    /// <summary>Runs every module's DeclareContentTypes, in order.</summary>
    /// <param name="tags">The same modules' gameplay tags, which a tag field's domain is checked against as content is read.</param>
    public static ContentTypeRegistry Declare(IEnumerable<IModule> modules, GameplayTagRegistry tags)
    {
        var registry = new ContentTypeRegistry(tags);
        foreach (var module in modules)
        {
            module.DeclareContentTypes(new ContentTypeDeclarations(registry, module.Name));
        }

        return registry;
    }

    /// <summary>Runs every module's DeclareContentTypes, in order, then every owner's.</summary>
    /// <param name="owners">Owners of content types no module declares (IContentTypeOwner), each under its own name.</param>
    public static ContentTypeRegistry Declare(IEnumerable<IModule> modules, GameplayTagRegistry tags, IEnumerable<IContentTypeOwner> owners)
    {
        var registry = Declare(modules, tags);
        foreach (var owner in owners)
        {
            owner.DeclareContentTypes(new ContentTypeDeclarations(registry, owner.Name));
        }

        return registry;
    }

    /// <summary>A registry holding only owners' content types, with no modules and so no gameplay tags: for a host that reads a table of its own outside any build.</summary>
    public static ContentTypeRegistry ForOwners(params IContentTypeOwner[] owners) =>
        Declare([], GameplayTagRegistry.Declare([]), owners);

    /// <summary>A registry holding everything this one does, then every owner's content types: a host's view of a build's content with its own presentation tables beside it.</summary>
    /// <remarks>This registry is left as it was; the copy shares its codecs and tags.</remarks>
    public ContentTypeRegistry WithOwners(params IContentTypeOwner[] owners)
    {
        var registry = new ContentTypeRegistry(Tags);
        foreach (var (valueType, codec) in _valueCodecsByType)
        {
            registry._valueCodecsByType[valueType] = codec;
        }

        foreach (var (baseType, family) in _familiesByBaseType)
        {
            var copy = new PolymorphicFamily();
            foreach (var member in family.Members)
            {
                copy.CodecsByName[member.Name] = member.Codec;
                copy.MembersByType[member.Codec.ValueType] = member;
                copy.Members.Add(member);
            }

            registry._familiesByBaseType[baseType] = copy;
        }

        foreach (var (codec, moduleName) in _moduleNamesByCodec)
        {
            registry._moduleNamesByCodec[codec] = moduleName;
        }

        foreach (var (moduleName, version) in _contentVersionsByModuleName)
        {
            registry._contentVersionsByModuleName[moduleName] = version;
        }

        registry._textColorNames.UnionWith(_textColorNames);
        foreach (var owner in owners)
        {
            owner.DeclareContentTypes(new ContentTypeDeclarations(registry, owner.Name));
        }

        return registry;
    }

    /// <summary>The build's gameplay tags and domains: what a Tag or TagSet field's values are checked against on read.</summary>
    public GameplayTagRegistry Tags { get; }

    /// <summary>The colour names markup can use: what a Markup field's colour tags are checked against on read.</summary>
    public IReadOnlySet<string> TextColorNames => _textColorNames;

    /// <summary>The plain value types with a codec.</summary>
    public IEnumerable<Type> ValueTypes => _valueCodecsByType.Keys;

    /// <summary>The base types with a polymorphic family.</summary>
    public IEnumerable<Type> PolymorphicBaseTypes => _familiesByBaseType.Keys;

    public bool IsPolymorphicBase(Type type) => _familiesByBaseType.ContainsKey(type);

    public bool TryGetValueCodec(Type valueType, [MaybeNullWhen(false)] out IContentCodec codec) => _valueCodecsByType.TryGetValue(valueType, out codec);

    public IContentCodec GetValueCodec(Type valueType) =>
        _valueCodecsByType.TryGetValue(valueType, out var codec)
            ? codec
            : throw new InvalidOperationException($"No content codec is registered for {valueType.Name}.");

    /// <summary>Every member of baseType's family: its discriminator and its codec, in registration order.</summary>
    public IReadOnlyList<(string Name, IContentCodec Codec)> MembersOf(Type baseType) =>
        _familiesByBaseType.TryGetValue(baseType, out var family) ? family.Members : [];

    /// <summary>The discriminator and codec for value's runtime type within baseType's family.</summary>
    public (string Name, IContentCodec Codec) GetMember(Type baseType, Type valueType)
    {
        var family = GetFamily(baseType);
        return family.MembersByType.TryGetValue(valueType, out var member)
            ? member
            : throw new InvalidOperationException($"{valueType.Name} has no content codec registered as a {baseType.Name}.");
    }

    /// <summary>The codec registered under name in baseType's family -- false for a name nothing registered (a removed mod's type).</summary>
    public bool TryGetMember(Type baseType, string name, [MaybeNullWhen(false)] out IContentCodec codec)
    {
        codec = null;
        return _familiesByBaseType.TryGetValue(baseType, out var family) && family.CodecsByName.TryGetValue(name, out codec);
    }

    /// <summary>The name of the module that registered codec.</summary>
    public string ModuleOf(IContentCodec codec) =>
        _moduleNamesByCodec.TryGetValue(codec, out var moduleName)
            ? moduleName
            : throw new InvalidOperationException($"The {codec.ValueType.Name} codec isn't registered here.");

    /// <summary>The content version moduleName declared: what a table written through its codecs records in its header.</summary>
    public int ContentVersionOf(string moduleName) => _contentVersionsByModuleName.GetValueOrDefault(moduleName, DefaultContentVersion);

    /// <summary>The content version of every module that registered a codec or declared a version, by module name in ordinal order.</summary>
    public IReadOnlyDictionary<string, int> ModuleContentVersions =>
        new SortedDictionary<string, int>(
            _moduleNamesByCodec.Values.Concat(_contentVersionsByModuleName.Keys).Distinct(StringComparer.Ordinal).ToDictionary(moduleName => moduleName, ContentVersionOf, StringComparer.Ordinal),
            StringComparer.Ordinal);

    internal void SetContentVersion(string moduleName, int version)
    {
        if (version < DefaultContentVersion)
        {
            throw new ArgumentOutOfRangeException(nameof(version), version, $"{moduleName}'s content version must be at least {DefaultContentVersion}.");
        }

        _contentVersionsByModuleName[moduleName] = version;
    }

    internal void AddTextColorName(string name, string moduleName)
    {
        if (!TextColorReference.IsValidName(name))
        {
            throw new InvalidOperationException($"{moduleName} declares the text colour '{name}', which isn't a name a tag can use: ASCII letters and digits, starting with a letter.");
        }

        if (!_textColorNames.Add(name))
        {
            throw new InvalidOperationException($"{moduleName} declares the text colour '{name}', which is already declared.");
        }
    }

    internal void AddValueCodec(IContentCodec codec, string moduleName)
    {
        if (!_valueCodecsByType.TryAdd(codec.ValueType, codec))
        {
            throw new InvalidOperationException($"{moduleName} registers a content codec for {codec.ValueType.Name}, which already has one.");
        }

        _moduleNamesByCodec[codec] = moduleName;
    }

    internal void AddPolymorphicCodec(Type baseType, string name, IContentCodec codec, string moduleName)
    {
        if (!_familiesByBaseType.TryGetValue(baseType, out var family))
        {
            family = new PolymorphicFamily();
            _familiesByBaseType[baseType] = family;
        }

        if (!family.CodecsByName.TryAdd(name, codec))
        {
            throw new InvalidOperationException($"{moduleName} registers '{name}' as a {baseType.Name}, a name another codec already has.");
        }

        if (!family.MembersByType.TryAdd(codec.ValueType, (name, codec)))
        {
            throw new InvalidOperationException($"{moduleName} registers {codec.ValueType.Name} as a {baseType.Name} twice.");
        }

        family.Members.Add((name, codec));
        _moduleNamesByCodec[codec] = moduleName;
    }

    private PolymorphicFamily GetFamily(Type baseType) =>
        _familiesByBaseType.TryGetValue(baseType, out var family)
            ? family
            : throw new InvalidOperationException($"No content codecs are registered as a {baseType.Name}.");

    private sealed class PolymorphicFamily
    {
        public Dictionary<string, IContentCodec> CodecsByName { get; } = new(StringComparer.Ordinal);

        public Dictionary<Type, (string Name, IContentCodec Codec)> MembersByType { get; } = [];

        public List<(string Name, IContentCodec Codec)> Members { get; } = [];
    }
}
