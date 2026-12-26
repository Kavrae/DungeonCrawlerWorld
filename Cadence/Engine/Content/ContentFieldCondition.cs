namespace Engine.Content;

/// <summary>When a field is read: only while the Enum field Key of the same object holds one of Names.</summary>
/// <param name="IsRequired">The field must be there whenever it is read.</param>
/// <remarks>Declared on the field (ContentField.ReadWhen) and kept by the reader, so a value nothing would read fails its record rather than being ignored; an editor hides the field and offers to take such a value out.</remarks>
public sealed record ContentFieldCondition(string Key, IReadOnlyList<string> Names, bool IsRequired = false)
{
    public static ContentFieldCondition On<TEnum>(string key, bool isRequired, params TEnum[] members)
        where TEnum : struct, Enum =>
        new(key, [.. members.Select(static member => member.ToString())], isRequired);
}
