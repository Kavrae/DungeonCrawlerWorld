using Engine.Content;
using Engine.Modules;
using Game.Modules;
using Game.Modules.Auras;
using Game.Modules.Burning;

namespace Game.Terrain;

/// <summary>Terrain: the Terrain table's codec, and the session's TerrainRegistry filled from it. Terrain has no components or systems of its own; its behaviour lives in the systems that read definitions (contacts, auras).</summary>
/// <remarks>
/// Requires AurasModule, whose codec its records' aura grants decode through, and BurningModule, which lava's content
/// grants. Areas name terrain by Guid and resolve it through the registry, so AreasModule requires this one.
/// </remarks>
public sealed class TerrainModule : IGameModule
{
    public static readonly Guid ModuleId = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000020");

    public Guid Id => ModuleId;

    public IReadOnlyList<Guid> Requires { get; } = [AurasModule.ModuleId, BurningModule.ModuleId];

    public void DeclareContentTypes(ContentTypeDeclarations contentTypes)
    {
        contentTypes.ContentVersion = 2;
        TerrainContentCodecs.Register(contentTypes);
    }

    /// <summary>Registers every terrain the content's layers hold, in table order, and the replacement each disabled one names.</summary>
    public void Configure(GameModuleContext context)
    {
        var terrain = context.Terrain;
        foreach (var (from, to) in context.Content.TerrainRedirects)
        {
            terrain.AddRedirect(from, to);
        }

        foreach (var record in context.Content.Terrain)
        {
            terrain.Register(record.Value);
        }
    }

    public void RegisterComponents(ComponentRegistration registration)
    {
    }

    public void RegisterBehavior(BehaviorRegistration<GameModuleContext> registration)
    {
    }
}
