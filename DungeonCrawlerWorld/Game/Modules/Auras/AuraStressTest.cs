using Engine.Content;
using Engine.ECS.Components;
using Engine.Math;
using Engine.Settings;
using Game.Modules.Auras.Components;
using Game.Modules.Race.Components;
using Game.Spawning;

namespace Game.Modules.Auras;

/// <summary>The aura stress benchmark: every built creature, or a share of them, radiates three of the content's auras -- one small, one medium and one large.</summary>
/// <remarks>
/// <para>
/// Off unless StressAuraCreaturePercent is above 0 (<c>--setting=AurasModule.StressAuraCreaturePercent=100</c>), so a
/// normal game never sees it; the phase-performance-testing script passes it through <c>-ExtraArguments</c>.
/// StressAuraSizePercent scales every reach.
/// </para>
/// <para>
/// Content drives the benchmark: it has no auras of its own, and picks from every aura the session's content holds,
/// so what it stresses follows the content as the game does. A creature's three picks come from its spawn seed over
/// the auras in Guid order, so a seed still replays exactly whatever was loaded first, and the spawn-record rebuild
/// draws the same three.
/// </para>
/// </remarks>
public static class AuraStressTest
{
    public static readonly SettingKey<int> CreaturePercent = new(AurasModule.ModuleId, "StressAuraCreaturePercent");
    public static readonly SettingKey<int> SizePercent = new(AurasModule.ModuleId, "StressAuraSizePercent");

    private static readonly byte[] BaseSizes = [3, 8, 15];
    private static readonly ushort[] Powers = [1, 2, 3];
    private static readonly ulong StressSalt = SeedMix.Of(new Guid("5e0c3f1a-0000-4000-8000-a0a5a5a5a5a5"));

    public static void Declare(SettingsDeclarations settings)
    {
        settings.Declare(CreaturePercent, 0, static value => value is >= 0 and <= 100 ? null : "must be from 0 to 100");
        settings.Declare(SizePercent, 100, static value => value is >= 1 and <= 1000 ? null : "must be from 1 to 1000");
    }

    /// <summary>Every aura the benchmark can pick from: the content's, in Guid order.</summary>
    public static IReadOnlyList<AuraDefinition> PickableAuras(GameModuleContext context) =>
        [.. context.Content.Auras.OrderBy(static aura => aura.Id, ContentGuid.FileOrder)];

    /// <summary>Registers the auras the benchmark picks from -- as many as the catalog has room for -- and adds the build step that hands them out, when the benchmark is on.</summary>
    /// <exception cref="InvalidOperationException">The benchmark is on and the content holds no aura it can register.</exception>
    public static void Wire(GameModuleContext context, SettingValues settings)
    {
        var creaturePercent = settings.Get(CreaturePercent);
        if (creaturePercent == 0)
        {
            return;
        }

        var auraIds = RegisterWithinCapacity(context.Auras, PickableAuras(context));
        if (auraIds.Length == 0)
        {
            throw new InvalidOperationException("The aura stress benchmark is on, but the content holds no aura it can register to radiate.");
        }

        var sizePercent = settings.Get(SizePercent);
        var sizes = BaseSizes.Select(size => (byte)Math.Clamp(size * sizePercent / 100, 1, byte.MaxValue)).ToArray();
        context.EntityFactory.AddBuildStep(new StressAuraBuildStep(auraIds, sizes, creaturePercent));
    }

    /// <summary>The ids of pickable, in order: each one the catalog already holds, and each new one while the catalog has room -- the rest left out, so the benchmark never takes room a session needs.</summary>
    private static byte[] RegisterWithinCapacity(AuraCatalog auras, IReadOnlyList<AuraDefinition> pickable)
    {
        var auraIds = new List<byte>(pickable.Count);
        foreach (var aura in pickable)
        {
            if (auras.TryGetId(aura.Id, out var auraId))
            {
                auraIds.Add(auraId);
            }
            else if (auras.Count < AuraCatalog.Capacity)
            {
                auraIds.Add(auras.Register(aura));
            }
        }

        return [.. auraIds];
    }

    /// <summary>Gives a built creature its three stress auras: one small, one medium, one large, each an aura its spawn seed picks.</summary>
    private sealed class StressAuraBuildStep(byte[] auraIds, byte[] sizes, int creaturePercent) : IEntityBuildStep
    {
        public void Built(ComponentManager componentManager, int entityId)
        {
            if (!componentManager.GetPackedPool<RaceSlotsComponent>().Has(entityId)
                || !componentManager.GetDirectPool<SpawnRecordComponent>().TryGetReadonly(entityId, out var record))
            {
                return;
            }

            var roll = SeedMix.Mix(record.Seed, StressSalt);
            if ((int)(roll % 100) >= creaturePercent)
            {
                return;
            }

            var sources = componentManager.GetMultiPool<AuraSourceComponent>();
            Span<int> picked = stackalloc int[sizes.Length];
            for (var sizeIndex = 0; sizeIndex < sizes.Length && sizeIndex < auraIds.Length; sizeIndex++)
            {
                roll = SeedMix.Mix(roll, (ulong)sizeIndex + 1);
                var index = (int)((roll >> 8) % (ulong)auraIds.Length);
                while (picked[..sizeIndex].Contains(index))
                {
                    index = (index + 1) % auraIds.Length;
                }

                picked[sizeIndex] = index;
                sources.Add(entityId, new AuraSourceComponent(auraIds[index], Powers[sizeIndex], sizes[sizeIndex]));
            }
        }

        public void Applied(ComponentManager componentManager, int entityId)
        {
        }
    }
}
