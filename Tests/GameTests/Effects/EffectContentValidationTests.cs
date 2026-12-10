using Engine.Modules;
using Engine.Tags;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules;
using Game.Modules.Auras;
using Game.Modules.Inventory;
using Game.Modules.StatModifiers;
using Game.Bootstrap;
using Game.Terrain;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Effects;

/// <summary>A build's content checks cover every effect entry, whatever holds it: an action, an item, a terrain contact, an aura, or another entry.</summary>
[TestClass]
public sealed class EffectContentValidationTests
{
    /// <summary>Under an Activation root, so content holding it reads, and fails only for being undeclared.</summary>
    private static readonly GameplayTag UndeclaredTag = GameplayTag.Get("Damage.EffectContentValidationTestsUndeclared");
    private static readonly Guid NamedOnlyByAnEffectAuraGuid = new("00000000-0000-0000-0000-0000000000d1");
    private static readonly Guid HolderAuraGuid = new("00000000-0000-0000-0000-0000000000d2");

    private sealed class RegisteringModule(Action<GameModuleContext> configure) : IGameModule
    {
        public void RegisterComponents(ComponentRegistration registration)
        {
        }

        public void Configure(GameModuleContext context) => configure(context);

        public void RegisterBehavior(BehaviorRegistration<GameModuleContext> registration)
        {
        }
    }

    private static Effect ModifierConditionedOn(GameplayTag tag) =>
        new([new StatModifierGrant(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, CanModify: true, -0.1f, DurationFrames: 60, tag)]);

    private static Effect GrantOf(AuraDefinition aura) => new([new AuraSourceGrant(aura, Power: 4, Size: 2)]);

    /// <summary>An aura nothing registers: only an effect entry names it, and its own effects use an undeclared tag.</summary>
    private static readonly AuraDefinition AuraWithAnUndeclaredTagInside = new(NamedOnlyByAnEffectAuraGuid, "Hidden Blight", Color.Purple, [ModifierConditionedOn(UndeclaredTag)]);

    /// <summary>Every built-in module and one registering what configure does, over content: auras and terrain are content, read through AurasModule's and TerrainModule's codecs.</summary>
    private static GameModuleBuild BuildAll(Action<GameModuleContext> configure, Engine.Content.ContentLayers? content = null) =>
        GameBuildPass.BuildModules(
            [.. GameBootstrapper.BuiltInModules(), .. BuiltInTestModules.Factories<GameModuleContext>([new RegisteringModule(configure)])], [], GameBuildPass.CreatePlaceholderMap(),
            content ?? TestContent.Layers, sessionSeed: 0, [], initialEntityCapacity: 10, initialComponentCapacity: 10);

    private static InvalidOperationException BuildWith(Action<GameModuleContext> configure, Engine.Content.ContentLayers? content = null) =>
        Assert.ThrowsExactly<InvalidOperationException>(() => BuildAll(configure, content));

    /// <summary>Builds with a terrain in the content radiating the aura HolderAuraGuid names, and auras -- that one among them -- in the content too: an aura's effects can name another aura.</summary>
    private static InvalidOperationException BuildWithBogRadiating(params AuraDefinition[] auras) =>
        BuildWith(_ => { }, TestContent.WithContent(auras, [TestTerrain.Define("test:bog", "Bog", "", "~", default, Aura: new AuraSourceGrant(auras.Single(aura => aura.Id == HolderAuraGuid), 4, 2))]));

    [TestMethod]
    public void TerrainContact_WhoseEffectNamesAnUndeclaredTag_ThrowsNamingTheTerrainAndTag()
    {
        var exception = BuildWith(context => context.Terrain.Register(TestTerrain.Define("test:bog", "Bog", "", "~", default,
            Contact: new TestTerrainContact([ModifierConditionedOn(UndeclaredTag)]))));

        Assert.Contains("Terrain 'Bog'", exception.Message);
        Assert.Contains(UndeclaredTag.Name, exception.Message);
    }

    [TestMethod]
    public void Aura_WhoseOwnTagIsUndeclared_ThrowsNamingTheAuraAndTag()
    {
        var exception = BuildWithBogRadiating(new AuraDefinition(HolderAuraGuid, "Miasma", Color.Green, Tags: [UndeclaredTag]));

        Assert.Contains("Aura 'Miasma'", exception.Message);
        Assert.Contains(UndeclaredTag.Name, exception.Message);
    }

    [TestMethod]
    public void Aura_WhoseEffectNamesAnUndeclaredTag_ThrowsNamingTheAuraAndTag()
    {
        var exception = BuildWithBogRadiating(new AuraDefinition(HolderAuraGuid, "Miasma", Color.Green, [ModifierConditionedOn(UndeclaredTag)]));

        Assert.Contains("Aura 'Miasma'", exception.Message);
        Assert.Contains(UndeclaredTag.Name, exception.Message);
    }

    /// <summary>No module registers an aura: one that only an effect entry names is registered by the build, however deep the entry sits.</summary>
    [TestMethod]
    public void AuraNamedOnlyByAnItemsChainedEffect_IsRegisteredByTheBuild()
    {
        var harmless = new AuraDefinition(NamedOnlyByAnEffectAuraGuid, "Quiet Glow", Color.Yellow);
        var chained = new Effect([new ChainedEffect(1f, [new Effect([new ChainedEffect(1f, [GrantOf(harmless)])])])]);

        var build = BuildAll(context => context.Items.Register(new ItemDefinition(Guid.NewGuid(), "Charm", null, "?", Color.White, [], [chained])));

        Assert.IsTrue(build.Context.Auras.TryGetId(NamedOnlyByAnEffectAuraGuid, out var auraId));
        Assert.AreSame(harmless, build.Context.Auras.Get(auraId));
    }

    /// <summary>Two different auras sharing a Guid: the catalog would keep the first, and the other would radiate effects and a colour it doesn't declare.</summary>
    [TestMethod]
    public void TwoDifferentAurasSharingAGuid_FailTheBuild_NamingBoth()
    {
        var first = new AuraDefinition(HolderAuraGuid, "Glimmer", Color.White);
        var second = new AuraDefinition(HolderAuraGuid, "Murk", Color.Purple);

        var exception = BuildWith(context =>
        {
            context.Items.Register(new ItemDefinition(Guid.NewGuid(), "Lamp", null, "?", Color.White, [], [GrantOf(first)]));
            context.Items.Register(new ItemDefinition(Guid.NewGuid(), "Shroud", null, "?", Color.White, [], [GrantOf(second)]));
        });

        Assert.Contains("Glimmer", exception.Message);
        Assert.Contains("Murk", exception.Message);
        Assert.Contains(HolderAuraGuid.ToString(), exception.Message);
    }

    /// <summary>Two sources of one aura share one definition, which is no conflict.</summary>
    [TestMethod]
    public void TwoHoldersOfTheSameAuraDefinition_Build()
    {
        var shared = new AuraDefinition(HolderAuraGuid, "Glimmer", Color.White);

        BuildAll(context =>
        {
            context.Items.Register(new ItemDefinition(Guid.NewGuid(), "Lamp", null, "?", Color.White, [], [GrantOf(shared)]));
            context.Items.Register(new ItemDefinition(Guid.NewGuid(), "Lantern", null, "?", Color.White, [], [GrantOf(shared)]));
        });
    }

    /// <summary>An aura found that way is content like any other: what its own effects name is checked too.</summary>
    [TestMethod]
    public void AuraATerrainRadiates_HasItsOwnEffectsChecked()
    {
        var exception = BuildWith(context => context.Terrain.Register(TestTerrain.Define("test:bog", "Bog", "", "~", default,
            Aura: new AuraSourceGrant(AuraWithAnUndeclaredTagInside, 4, 2))));

        Assert.Contains("Aura 'Hidden Blight'", exception.Message);
        Assert.Contains(UndeclaredTag.Name, exception.Message);
    }

    /// <summary>An aura radiated by another aura's effects is reached the same way.</summary>
    [TestMethod]
    public void AuraNamedOnlyByAnotherAurasEffects_HasItsOwnEffectsChecked()
    {
        var exception = BuildWithBogRadiating(new AuraDefinition(HolderAuraGuid, "Miasma", Color.Green, [new Effect([new ChainedEffect(1f, [GrantOf(AuraWithAnUndeclaredTagInside)])])]), AuraWithAnUndeclaredTagInside);

        Assert.Contains("Aura 'Hidden Blight'", exception.Message);
    }

    [TestMethod]
    public void Item_WhoseChainedEffectNamesAnUndeclaredTag_Throws()
    {
        var chained = new Effect([new ChainedEffect(1f, [ModifierConditionedOn(UndeclaredTag)])]);

        var exception = BuildWith(context => context.Items.Register(new ItemDefinition(Guid.NewGuid(), "Cursed Charm", null, "?", Color.White, [], [chained])));

        Assert.Contains(UndeclaredTag.Name, exception.Message);
    }
}
