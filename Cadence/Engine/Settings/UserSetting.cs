using System.Globalization;

namespace Engine.Settings;

/// <summary>One setting a user can change while the program runs, kept in a UserSettingsStore.</summary>
/// <remarks>A module's settings, fixed when the program starts, are SettingDefinition's.</remarks>
public abstract class UserSetting(string group, string name)
{
    /// <summary>The name its entry in the file has: "Group.Name".</summary>
    public string QualifiedName { get; } = $"{group}.{name}";

    internal abstract object DefaultValueObject { get; }

    /// <summary>Reads text as this setting's value and checks it.</summary>
    /// <returns>Null on success, otherwise why the text was rejected.</returns>
    internal abstract string? TryParse(string text, out object? value);

    /// <summary>A setting of a type that reads itself from text: a number, a bool, a string.</summary>
    /// <param name="validate">Null for an acceptable value, otherwise why it isn't.</param>
    public static UserSetting<T> Of<T>(string group, string name, T defaultValue, Func<T, string?>? validate = null)
        where T : IParsable<T> =>
        new(group, name, defaultValue, static text => T.TryParse(text, CultureInfo.InvariantCulture, out var value) ? (true, value) : default, validate);

    /// <summary>A setting that is one of an enum's named values.</summary>
    public static UserSetting<T> OfEnum<T>(string group, string name, T defaultValue)
        where T : struct, Enum =>
        new(group, name, defaultValue, static text => Enum.TryParse<T>(text, out var value) && Enum.IsDefined(value) ? (true, value) : default, validate: null);
}

/// <summary>A setting of type T.</summary>
public sealed class UserSetting<T> : UserSetting
    where T : notnull
{
    private readonly Func<string, (bool IsParsed, T Value)> _parse;
    private readonly Func<T, string?>? _validate;

    internal UserSetting(string group, string name, T defaultValue, Func<string, (bool IsParsed, T Value)> parse, Func<T, string?>? validate)
        : base(group, name)
    {
        DefaultValue = defaultValue;
        _parse = parse;
        _validate = validate;
    }

    public T DefaultValue { get; }

    internal override object DefaultValueObject => DefaultValue;

    /// <summary>Null when value is acceptable, otherwise why it isn't.</summary>
    public string? Validate(T value) => _validate?.Invoke(value);

    internal static string Format(T value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

    internal override string? TryParse(string text, out object? value)
    {
        value = null;
        var (isParsed, parsed) = _parse(text);
        if (!isParsed)
        {
            return $"'{text}' is not a valid {typeof(T).Name}.";
        }

        if (Validate(parsed) is { } rejection)
        {
            return rejection;
        }

        value = parsed;
        return null;
    }
}
