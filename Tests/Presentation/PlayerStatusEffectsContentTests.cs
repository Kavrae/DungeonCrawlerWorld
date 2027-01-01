using Engine.ECS.Components;
using Engine.ECS.Systems;
using Engine.Math;
using Engine.Tags;
using Game.Modules.Actions.Activators;
using Game.Modules.Immunity;
using Game.Modules.Immunity.Components;
using Game.Modules.Inventory;
using Game.Modules.Paralysis.Components;
using Game.Modules.Poison;
using Game.Modules.Poison.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Modules.StatusEffects;
using Game.Tags;
using Game.Terrain;
using Game.Modules.Auras;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.UI;
using Presentation.UI.Content;
using UIEngine.Rendering;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.Chrome;

namespace Tests.Presentation;

/// <summary>The HUD's held-effect rows: what goes on which row and in what order, grouping, the immunity mark, the "+N" tile, and hovering an icon through the real hit-test (a UiInputController publishing the cursor) showing its titled tooltip.</summary>
[TestClass]
[DoNotParallelize]
public sealed class PlayerStatusEffectsContentTests
{
    private const int PlayerEntityId = 1;
    private static readonly Rectangle ScreenBounds = new(0, 0, 1920, 1080);

    private sealed record Harness(PlayerStatusEffectsContent Content, Window HostWindow, UiInputController Input, UiLayerStack Layers, ComponentManager ComponentManager, TerrainRegistry Terrain);

    private static Harness Build(bool withStatusEffects = true, bool withPotionCooldown = false)
    {
        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(20, 20, 1)), playerEntityId: PlayerEntityId);
        var fontService = TestFonts.Shared;
        var layers = new UiLayerStack();
        var pool = TestGameElementPools.Create(fontService);
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(20, 10));
        componentManager.Keys.Issue(PlayerEntityId);
        var terrain = new TerrainRegistry();

        if (withStatusEffects)
        {
            componentManager.GetPackedPool<PoisonTimerComponent>().Add(PlayerEntityId, new PoisonTimerComponent(nextTickFrame: 30, stackCount: 3, remainingDurationTicks: 3, ActionSource.Admin));
            componentManager.GetPackedPool<ParalysisTimerComponent>().Add(PlayerEntityId, new ParalysisTimerComponent(expiresAtFrame: 120));
        }

        if (withPotionCooldown)
        {
            componentManager.GetPackedPool<PotionCooldownComponent>().Add(PlayerEntityId, new PotionCooldownComponent(totalFrames: 600, expiresAtFrame: 600));
        }

        var statusEffectDisplays = new StatusEffectDisplayRegistry();
        statusEffectDisplays.Register(new TimerBasedStatusEffectDisplay<PoisonTimerComponent>(StatusEffectType.Poison, PoisonEffects.MaxStacks, componentManager.GetPackedPool<PoisonTimerComponent>(),
            (poison, now) => TimedStatusEffectStacks.RemainingFrames(poison, now, PoisonEffects.TickIntervalFrames), static poison => poison.Source));
        statusEffectDisplays.Register(new TimerBasedStatusEffectDisplay<ParalysisTimerComponent>(StatusEffectType.Paralysis, maxStacks: 1, componentManager.GetPackedPool<ParalysisTimerComponent>(),
            (paralysis, now) => FrameDeadline.Remaining(paralysis.ExpiresAtFrame, now)));

        pool.RegisterFactory<Tooltip>(() => new Tooltip(TestElementServices.For(pool, fontService)));
        var tooltipController = new TooltipController { ScreenBoundsOverrideForTests = ScreenBounds };
        tooltipController.Initialize(pool, layers);

        var pointerState = new PointerState();
        var content = new PlayerStatusEffectsContent(world, new HealthView(componentManager, BodyPartTestWorld.PartsOf(componentManager), TestContent.Immunities), new StatModifierView(componentManager),
            TestActionStateViews.Over(componentManager), new ItemCatalog(), TestGameplayTags.BuiltIn, fontService, new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver), statusEffectDisplays, new SimulationClock(),
            TestActionSources.Naming(terrain, new AuraCatalog(), componentManager.Keys), tooltipController, pointerState);
        var hostWindow = pool.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions
            {
                RelativePosition = new Vector2(1600, 60),
                Size = PlayerStatusEffectsContent.Size,
                DisplayMode = ElementDisplayMode.Fixed,
                IsTransparent = true,
            },
            Chrome = new ElementChromeOptions { ShowTitle = false, ShowBorder = false, CanUserFocus = false },
        });
        hostWindow.SetContent(content);
        hostWindow.Initialize();
        layers.Add(UiLayer.StaticHud, hostWindow);

        var input = new UiInputController(layers, new Vector2(ScreenBounds.Width, ScreenBounds.Height), pointerState, [], []);
        return new Harness(content, hostWindow, input, layers, componentManager, terrain);
    }

    private static void AddModifier(Harness harness, StatModifierTarget target, float magnitude, StatModifierPolarity polarity, ActionSource source, GameplayTag conditionTag = default) =>
        harness.ComponentManager.GetMultiPool<StatModifierComponent>().Add(PlayerEntityId, new StatModifierComponent(target, StatModifierOperation.Multiplicative, polarity,
            canModify: true, magnitude: magnitude, expiresAtFrame: FrameDeadline.Never, source, conditionTag));

    /// <summary>The centre of the icon at row and column, counting from the top left.</summary>
    private static Point IconCentre(Window hostWindow, int row, int column)
    {
        var iconSize = PlayerStatusEffectsContent.IconSize;
        var rowSpacing = PlayerStatusEffectsContent.Size.Y - 2f * iconSize;
        var centre = hostWindow.ContentDrawOrigin + new Vector2((iconSize + PlayerStatusEffectsContent.IconSpacing) * column + iconSize / 2f, (iconSize + rowSpacing) * row + iconSize / 2f);
        return new Point((int)centre.X, (int)centre.Y);
    }

    private static void HoverFor(Harness harness, Point position, int frameCount)
    {
        for (var frame = 0; frame < frameCount; frame++)
        {
            harness.Input.Update(default, new MouseState(position.X, position.Y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released));
            harness.Content.Update(new GameTime());
        }
    }

    private static Tooltip FindTooltip(UiLayerStack layers) => layers[UiLayer.Tooltip].OfType<Tooltip>().Single();

    [TestMethod]
    public void WithNoBuffs_TheDebuffsTakeTheTopRow()
    {
        var harness = Build();

        harness.Content.Update(new GameTime());

        CollectionAssert.AreEqual(new[] { StatusEffectType.Paralysis, StatusEffectType.Poison }, harness.Content.TopRow.Select(static effect => effect.StatusEffect).ToArray());
        Assert.IsEmpty(harness.Content.BottomRow);
        Assert.AreEqual(3, harness.Content.TopRow[1].Badge, "Poison's stacks are its badge.");
        Assert.IsNull(harness.Content.TopRow[0].Badge, "Paralysis never stacks.");
    }

    [TestMethod]
    public void WithABuff_BuffsAreOnTop_AndDebuffsBelow_ModifiersAfterStatusEffects()
    {
        var harness = Build();
        AddModifier(harness, StatModifierTarget.OutgoingDamage, 0.5f, StatModifierPolarity.Buff, ActionSource.Admin);
        AddModifier(harness, StatModifierTarget.OutgoingDamage, -0.5f, StatModifierPolarity.Debuff, ActionSource.Admin);

        harness.Content.Update(new GameTime());

        CollectionAssert.AreEqual(new[] { HudHeldEffectKind.Modifier }, harness.Content.TopRow.Select(static effect => effect.Kind).ToArray());
        CollectionAssert.AreEqual(new[] { HudHeldEffectKind.StatusEffect, HudHeldEffectKind.StatusEffect, HudHeldEffectKind.Modifier }, harness.Content.BottomRow.Select(static effect => effect.Kind).ToArray());
        Assert.AreEqual(HeldEffectIconMark.Buff, harness.Content.TopRow[0].Icon.Mark);
        Assert.AreEqual(HeldEffectIconMark.Debuff, harness.Content.BottomRow[2].Icon.Mark);
    }

    [TestMethod]
    public void ModifiersOfOneTargetConditionAndPolarity_FromTwoSources_ShareAnIcon_WhoseTooltipListsEachSource()
    {
        var harness = Build(withStatusEffects: false);
        var holyGroundId = harness.Terrain.Register(TestTerrain.Define("test:holy", "Holy Ground", "", ".", default));
        AddModifier(harness, StatModifierTarget.IncomingDamage, -0.5f, StatModifierPolarity.Buff, ActionSource.Admin, GameTags.DamageFire);
        AddModifier(harness, StatModifierTarget.IncomingDamage, -0.25f, StatModifierPolarity.Buff, ActionSource.FromTerrain(holyGroundId), GameTags.DamageFire);
        AddModifier(harness, StatModifierTarget.IncomingDamage, -0.25f, StatModifierPolarity.Buff, ActionSource.Admin, GameTags.DamageToxic);

        HoverFor(harness, IconCentre(harness.HostWindow, 0, 0), HoverDelays.FramesFor(HoverActionDelay.Immediate));

        Assert.HasCount(2, harness.Content.TopRow);
        Assert.AreEqual(2, harness.Content.TopRow[0].ModifierCount);
        Assert.AreEqual(GameTags.DamageFire, harness.Content.TopRow[0].ConditionTag);
        var tooltip = FindTooltip(harness.Layers);
        Assert.IsTrue(tooltip.IsVisible);
        Assert.AreEqual("🛡 🔥 Fire Resist", tooltip.TitleText.Text);
        Assert.HasCount(2, tooltip.Rows);
    }

    [TestMethod]
    public void AModifierLimitedToADamageType_ShowsThatTypesIcon_AndNoOtherModifierDoes()
    {
        var harness = Build(withStatusEffects: false);
        AddModifier(harness, StatModifierTarget.IncomingDamage, -0.5f, StatModifierPolarity.Buff, ActionSource.Admin, GameTags.DamageFire);
        AddModifier(harness, StatModifierTarget.IncomingDamage, -0.25f, StatModifierPolarity.Buff, ActionSource.Admin);
        AddModifier(harness, StatModifierTarget.OutgoingDamage, 0.25f, StatModifierPolarity.Buff, ActionSource.Admin, GameTags.Magic);

        harness.Content.Update(new GameTime());

        Assert.HasCount(3, harness.Content.TopRow);
        foreach (var effect in harness.Content.TopRow)
        {
            Assert.AreEqual(effect.ConditionTag == GameTags.DamageFire ? HeldEffectIcons.DamageType(GameTags.DamageFire) : null, effect.ConditionIcon);
        }
    }

    [TestMethod]
    public void AnImmunity_IsInsideAShield_AndComesAfterTheModifiers()
    {
        var harness = Build(withStatusEffects: false);
        harness.ComponentManager.GetMultiPool<ImmunityComponent>().Add(PlayerEntityId, TestImmunities.Permanent(BuiltInImmunityIds.Fire));
        AddModifier(harness, StatModifierTarget.OutgoingDamage, 0.5f, StatModifierPolarity.Buff, ActionSource.Admin);

        HoverFor(harness, IconCentre(harness.HostWindow, 0, 1), HoverDelays.FramesFor(HoverActionDelay.Immediate));

        CollectionAssert.AreEqual(new[] { HudHeldEffectKind.Modifier, HudHeldEffectKind.Immunity }, harness.Content.TopRow.Select(static effect => effect.Kind).ToArray());
        Assert.AreEqual(HeldEffectIconMark.InsideShield, harness.Content.TopRow[1].Icon.Mark);
        Assert.AreEqual("🔥 Fire Immunity", FindTooltip(harness.Layers).TitleText.Text);
    }

    [TestMethod]
    public void ARowHoldingMoreThanFits_EndsWithAPlusTile_WhoseTooltipListsTheRest()
    {
        var harness = Build(withStatusEffects: false);
        GameplayTag[] conditions = [default, GameTags.DamagePhysical, GameTags.DamageMagic, GameTags.DamageLightning, GameTags.DamageEnergy, GameTags.DamageFire, GameTags.DamageToxic, GameTags.DamageBlast,
            GameTags.DamagePhysicalSlashing, GameTags.DamagePhysicalPiercing, GameTags.DamagePhysicalBlunt];
        foreach (var condition in conditions)
        {
            AddModifier(harness, StatModifierTarget.OutgoingDamage, 0.5f, StatModifierPolarity.Buff, ActionSource.Admin, condition);
            AddModifier(harness, StatModifierTarget.IncomingDamage, -0.5f, StatModifierPolarity.Buff, ActionSource.Admin, condition);
        }

        var iconsPerRow = PlayerStatusEffectsContent.IconsPerRow;
        HoverFor(harness, IconCentre(harness.HostWindow, 0, iconsPerRow - 1), HoverDelays.FramesFor(HoverActionDelay.Immediate));

        Assert.HasCount(22, harness.Content.TopRow);
        var hiddenCount = 22 - (iconsPerRow - 1);
        var tooltip = FindTooltip(harness.Layers);
        Assert.IsTrue(tooltip.IsVisible);
        Assert.AreEqual($"{hiddenCount} more", tooltip.TitleText.Text);
        Assert.HasCount(hiddenCount, tooltip.OriginalText.Split('\n'));
    }

    [TestMethod]
    public void HoveringAStatusEffect_AfterTheDelay_ShowsTheHealthWindowsTooltipForIt()
    {
        var harness = Build();
        var tooltip = FindTooltip(harness.Layers);

        HoverFor(harness, IconCentre(harness.HostWindow, 0, 1), HoverDelays.FramesFor(HoverActionDelay.Immediate) - 1);
        Assert.IsFalse(tooltip.IsVisible);

        HoverFor(harness, IconCentre(harness.HostWindow, 0, 1), 1);
        Assert.IsTrue(tooltip.IsVisible);
        Assert.AreEqual("3 ☠ Poison", tooltip.TitleText.Text);
        Assert.AreEqual($"{EffectFormatting.DescribeStatusEffect(StatusEffectType.Poison).Text}\n3s remaining\n", tooltip.OriginalText);
    }

    [TestMethod]
    public void ThePotionCooldown_ShowsItsSecondsAsABadge_AndItsTitledTooltip()
    {
        var harness = Build(withPotionCooldown: true);
        var tooltip = FindTooltip(harness.Layers);

        HoverFor(harness, IconCentre(harness.HostWindow, 0, 2), HoverDelays.FramesFor(HoverActionDelay.Immediate));

        Assert.AreEqual(HudHeldEffectKind.PotionCooldown, harness.Content.TopRow[2].Kind);
        Assert.AreEqual(10, harness.Content.TopRow[2].Badge);
        Assert.IsTrue(tooltip.IsVisible);
        Assert.AreEqual("Potion Cooldown", tooltip.TitleText.Text);
        Assert.AreEqual($"{HeldEffectTooltip.PotionCooldownDescription}\n10s remaining", tooltip.OriginalText);
    }

    [TestMethod]
    public void MovingOffTheIcon_HidesTheTooltip()
    {
        var harness = Build();
        var tooltip = FindTooltip(harness.Layers);
        HoverFor(harness, IconCentre(harness.HostWindow, 0, 1), HoverDelays.FramesFor(HoverActionDelay.Immediate));

        HoverFor(harness, new Point(10, 10), 1);

        Assert.IsFalse(tooltip.IsVisible);
    }

    [TestMethod]
    public void HoveringAnEffectThatRecordsNoSource_ShowsNothing()
    {
        var harness = Build();

        HoverFor(harness, IconCentre(harness.HostWindow, 0, 0), HoverDelays.FramesFor(HoverActionDelay.Immediate));

        Assert.IsFalse(FindTooltip(harness.Layers).IsVisible);
    }
}
