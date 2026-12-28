using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Engine.Diagnostics;

/// <summary>Reads diagnostics JSON -- report files and link messages -- so that a member declared non-nullable is never null.</summary>
/// <remarks>
/// A payload that leaves such a member out, or writes null for it, is refused as not the type, rather than handing back an object that
/// fails wherever the member is first used. A nullable member or a number may be left out, so a report from before it was added still reads.
/// </remarks>
internal static class DiagnosticsJson
{
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        Converters = { new JsonStringEnumConverter() },
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { RequireNonNullableReferences } },
    };

    /// <exception cref="JsonException">json is not a T, or is one with a non-nullable member missing or null.</exception>
    public static T? Read<T>(ReadOnlySpan<byte> json) => JsonSerializer.Deserialize<T>(json, ReadOptions);

    private static void RequireNonNullableReferences(JsonTypeInfo type)
    {
        foreach (var property in type.Properties)
        {
            if (property.AssociatedParameter is { IsNullable: false, HasDefaultValue: false } && !property.PropertyType.IsValueType)
            {
                property.IsRequired = true;
            }
        }
    }
}
