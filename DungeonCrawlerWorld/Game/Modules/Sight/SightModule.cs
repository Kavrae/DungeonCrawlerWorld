using Engine.Modules;
using Engine.Settings;
using Game.Modules.Auras;
using Game.Modules.Core;
using Game.Modules.Movement;
using Game.Modules.Sight.Systems;

namespace Game.Modules.Sight;

/// <summary>Sight: what the player can see from where they stand and the light lets them, and what they have seen (PlayerSight, LightField).</summary>
public sealed class SightModule : IGameModule
{
    public static readonly Guid ModuleId = new("d9f6a1c4-8b2e-4f3a-9c1d-000000000031");

    /// <summary>The light every tile has before any source lights it, from 0 (the dungeon's darkness, the default) to 1 (everything fully lit).</summary>
    public static readonly SettingKey<float> AmbientLight = new(ModuleId, "AmbientLight");

    public Guid Id => ModuleId;

    public IReadOnlyList<Guid> Requires { get; } = [CoreModule.ModuleId, AurasModule.ModuleId];

    public IReadOnlyList<Guid> RunsAfter { get; } = [MovementModule.ModuleId];

    public void DeclareSettings(SettingsDeclarations settings) =>
        settings.Declare(AmbientLight, 0f, static value => value is >= 0f and <= 1f ? null : "must be from 0 to 1");

    public void RegisterComponents(ComponentRegistration registration)
    {
    }

    public void RegisterBehavior(BehaviorRegistration<GameModuleContext> registration)
    {
        var context = registration.Context;
        context.Light.AmbientLight = context.Settings.Get(AmbientLight);
        registration.SystemManager.Register(new SightSystem(context.PlayerSight));
    }
}
