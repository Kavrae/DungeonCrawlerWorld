using Engine.Tiles;
using Game.Modules.Actions;

namespace Presentation.UI;

/// <summary>How an activation's path reads in a details window: the word its range's tooltip is titled by ("Lobbed 3") and the sentence saying what the path does.</summary>
public static class TargetPathText
{
    public const string Placed = "Appears where you aim, ignoring everything in between.";

    public const string Direct = "Flies in a straight line until it hits something.";

    public const string Lobbed = "Arcs over creatures and obstacles to land where you aim, but hits walls.";

    /// <summary>"Placed", "Direct" or "Lobbed".</summary>
    public static string Word(TargetingSpec spec) => spec.Path switch
    {
        TargetPath.Projectile => "Direct",
        TargetPath.Lobbed => "Lobbed",
        _ => "Placed",
    };

    /// <summary>What spec's path does on the way to its aim; a Direct one adds what its hit count lets it pass.</summary>
    public static string Of(TargetingSpec spec) => spec.Path switch
    {
        TargetPath.Projectile => HitCountSentence(spec.ProjectileHitCount) is { } hits ? $"{Direct} {hits}" : Direct,
        TargetPath.Lobbed => Lobbed,
        _ => Placed,
    };

    /// <summary>What a Direct path's hit count lets it pass; nothing for one hit, the default.</summary>
    private static string? HitCountSentence(ushort hitCount) => hitCount switch
    {
        0 => "Passes over every creature.",
        1 => null,
        TargetingSpec.AllEntitiesOnPath => "Passes through every creature.",
        _ => $"Passes through up to {hitCount - 1} {(hitCount - 1 == 1 ? "creature" : "creatures")}.",
    };
}
