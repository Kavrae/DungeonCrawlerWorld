using System.Security.Cryptography;
using System.Text;
using Engine.Tags;
using Game.Effects;
using Game.Modules.Auras;
using Game.Modules.Health.Components;
using Game.Terrain;
using Microsoft.Xna.Framework;

namespace Tests.Fixtures;

/// <summary>What a test terrain does to whatever stands on it: the contact fields of a TerrainDefinition, gathered.</summary>
internal sealed record TestTerrainContact(
    IReadOnlyList<Effect> Effects,
    GameplayTagSet Tags = default,
    ushort? RepeatEveryFrames = null,
    BodyPartType? GroundContactBodyPart = null);

/// <summary>Terrain made for a test: a Guid derived from a readable key, its contact and auras laid into one effects list as content holds them.</summary>
internal static class TestTerrain
{
    /// <summary>The Guid a test terrain named key has: the same for the same key, so a test can name it again.</summary>
    public static Guid IdOf(string key) => new(MD5.HashData(Encoding.UTF8.GetBytes(key)));

    public static TerrainDefinition Define(
        string key,
        string name,
        string description = "",
        string glyph = ".",
        Color glyphColor = default,
        string? SpriteName = null,
        TestTerrainContact? Contact = null,
        AuraSourceGrant? Aura = null,
        bool BlocksMovement = false,
        string? LinkGroup = null) =>
        new(IdOf(key), name, description, glyph, glyphColor)
        {
            SpriteName = SpriteName,
            LinkGroup = LinkGroup,
            BlocksMovement = BlocksMovement,
            Effects = [.. Contact?.Effects ?? [], .. Aura is null ? [] : new[] { new Effect([Aura]) }],
            ContactTags = Contact?.Tags ?? default,
            ContactRepeatEveryFrames = Contact?.RepeatEveryFrames,
            GroundContactBodyPart = Contact?.GroundContactBodyPart,
        };
}
