using Engine.Events;
using Game.Notifications;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.UI.Chrome;
using UIEngine.Input;
using Presentation.UI.Notifications;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>
/// Covers NotificationCenter's active/unread bookkeeping and the fix for Old's
/// destroy-and-requeue "minimize" hack: closing now goes through Window's real Closed
/// event, verified here by confirming a closed notification's screen position stops being
/// clickable (its Window has actually been detached from the active list, not just hidden).
///
/// Click routing/hit-testing is no longer NotificationCenter's job (Window Chrome Phase A1)
/// -- production code (UiInputController) hit-tests UiLayer.DynamicHud directly. ClickDynamicHud
/// below mirrors that exact topmost-first TryHitTestInteraction-then-HandleClick sequence,
/// against the same UiLayerStack this NotificationCenter was constructed with, so these tests
/// still exercise real click-to-window routing rather than only NotificationCenter's own
/// bookkeeping.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class NotificationCenterTests
{
    private static Point FirstActiveNotificationTopLeft => new((int)NotificationChrome.ActiveNotificationBasePosition.X, (int)NotificationChrome.ActiveNotificationBasePosition.Y);

    /// <summary>A point on the collapsed Folder's icon.</summary>
    private static Point OnTheFolderIcon => new((int)NotificationChrome.FolderPosition.X + 5, (int)NotificationChrome.FolderPosition.Y + 5);

    private static ElementPoolService CreateWindowService()
    {
        var fontService = TestFonts.Shared;
        var windowService = TestGameElementPools.Create(fontService);
        windowService.RegisterFactory<Folder>(() => new Folder(TestElementServices.For(windowService, fontService), new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver)));
        return windowService;
    }

    private static NotificationCenter CreateNotificationCenter(ElementPoolService windowService, UiLayerStack layers, EventBus? eventBus = null)
    {
        var contextMenuController = new ContextMenuController(new DropdownController(windowService, TestElementServices.RenderFor(windowService)));
        contextMenuController.Dropdowns.Initialize(layers);

        var notificationCenter = new NotificationCenter(windowService, eventBus ?? new EventBus(), layers, contextMenuController);
        notificationCenter.Initialize();
        return notificationCenter;
    }

    private static bool ClickDynamicHud(UiLayerStack layers, Point position)
    {
        var dynamicHudWindows = layers[UiLayer.DynamicHud];
        for (var index = dynamicHudWindows.Count - 1; index >= 0; index--)
        {
            var interaction = dynamicHudWindows[index].TryHitTestInteraction(position);
            if (interaction.Element is not null)
            {
                interaction.Element.HandleClick(position);
                return true;
            }
        }

        return false;
    }

    [TestMethod]
    public void AddNotification_ShowImmediately_CreatesAClickableActiveWindow()
    {
        var layers = new UiLayerStack();
        var notificationCenter = CreateNotificationCenter(CreateWindowService(), layers);

        notificationCenter.AddNotification(NotificationCategory.Quest, "Hello", showImmediately: true);

        Assert.IsTrue(ClickDynamicHud(layers, FirstActiveNotificationTopLeft));
    }

    /// <summary>Feature: opening a notification (fresh, via showImmediately: true) should let a caller (UiInputController, in production) focus the new popup -- see ActiveNotificationOpened.</summary>
    [TestMethod]
    public void AddNotification_ShowImmediately_RaisesActiveNotificationOpenedWithTheNewWindow()
    {
        var layers = new UiLayerStack();
        var notificationCenter = CreateNotificationCenter(CreateWindowService(), layers);
        Window? openedWindow = null;
        notificationCenter.ActiveNotificationOpened += window => openedWindow = window;

        notificationCenter.AddNotification(NotificationCategory.Quest, "Hello", showImmediately: true);

        Assert.IsNotNull(openedWindow);
        Assert.Contains(openedWindow, layers[UiLayer.DynamicHud]);
    }

    /// <summary>Same event, via the other path a popup can appear through -- promoting a queued/unread notification back to active.</summary>
    [TestMethod]
    public void OpenNextNotification_RaisesActiveNotificationOpenedWithThePromotedWindow()
    {
        var layers = new UiLayerStack();
        var notificationCenter = CreateNotificationCenter(CreateWindowService(), layers);
        notificationCenter.AddNotification(NotificationCategory.Quest, "Hello", showImmediately: false);
        Window? openedWindow = null;
        notificationCenter.ActiveNotificationOpened += window => openedWindow = window;

        notificationCenter.OpenNextNotification(NotificationCategory.Quest);

        Assert.IsNotNull(openedWindow);
        Assert.Contains(openedWindow, layers[UiLayer.DynamicHud]);
    }

    [TestMethod]
    public void AddNotification_NotShownImmediately_CreatesNoActiveWindow()
    {
        var layers = new UiLayerStack();
        var notificationCenter = CreateNotificationCenter(CreateWindowService(), layers);

        notificationCenter.AddNotification(NotificationCategory.Quest, "Hello", showImmediately: false);

        Assert.IsFalse(ClickDynamicHud(layers, FirstActiveNotificationTopLeft));
    }

    [TestMethod]
    public void CloseNotification_ActiveNotification_RemovesItFromActiveList()
    {
        var layers = new UiLayerStack();
        var notificationCenter = CreateNotificationCenter(CreateWindowService(), layers);
        var notificationId = notificationCenter.AddNotification(NotificationCategory.Quest, "Hello", showImmediately: true);

        var closed = notificationCenter.CloseNotification(notificationId);

        Assert.IsTrue(closed);
        Assert.IsFalse(ClickDynamicHud(layers, FirstActiveNotificationTopLeft));
    }

    private static (ElementPoolService WindowService, Func<Folder> GetFolder) CreateWindowServiceCapturingFolder()
    {
        var fontService = TestFonts.Shared;
        var windowService = TestGameElementPools.Create(fontService);
        Folder? capturedFolder = null;
        windowService.RegisterFactory<Folder>(() =>
        {
            capturedFolder = new Folder(TestElementServices.For(windowService, fontService), new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver));
            return capturedFolder;
        });
        return (windowService, () => capturedFolder ?? throw new InvalidOperationException("Folder not created yet."));
    }

    /// <summary>Closing a notification auto-tidies the HUD back down once nothing is left unread anywhere -- see NotificationCenter.OnActiveNotificationClosed.</summary>
    [TestMethod]
    public void CloseNotification_WithNoUnreadNotificationsRemaining_MinimizesTheFolder()
    {
        var (windowService, getFolder) = CreateWindowServiceCapturingFolder();
        var notificationCenter = CreateNotificationCenter(windowService, new UiLayerStack());
        var notificationId = notificationCenter.AddNotification(NotificationCategory.Quest, "Hello", showImmediately: true);
        var folder = getFolder();

        // Force-expand first -- proves the close itself re-collapses it, not that it just never opened.
        folder.HandleClick(OnTheFolderIcon);
        Assert.AreEqual(ElementDisplayMode.WrapContent, folder.DisplayMode);

        notificationCenter.CloseNotification(notificationId);

        Assert.AreEqual(ElementDisplayMode.Minimized, folder.DisplayMode);
    }

    /// <summary>The Folder stays open for the user to keep working through what's left -- auto-minimize only triggers once every category's unread queue is actually empty, not just because one popup closed.</summary>
    [TestMethod]
    public void CloseNotification_WithUnreadNotificationsStillQueued_DoesNotMinimizeTheFolder()
    {
        var (windowService, getFolder) = CreateWindowServiceCapturingFolder();
        var notificationCenter = CreateNotificationCenter(windowService, new UiLayerStack());
        var activeId = notificationCenter.AddNotification(NotificationCategory.Quest, "Active", showImmediately: true);
        notificationCenter.AddNotification(NotificationCategory.Achievement, "Queued", showImmediately: false);
        var folder = getFolder();
        folder.HandleClick(OnTheFolderIcon);

        notificationCenter.CloseNotification(activeId);

        Assert.AreEqual(ElementDisplayMode.WrapContent, folder.DisplayMode);
    }

    [TestMethod]
    public void CloseNotification_UnknownId_ReturnsFalse()
    {
        var notificationCenter = CreateNotificationCenter(CreateWindowService(), new UiLayerStack());

        Assert.IsFalse(notificationCenter.CloseNotification(Guid.NewGuid()));
    }

    [TestMethod]
    public void OpenNextNotification_WithUnreadNotification_PromotesItToActive()
    {
        var layers = new UiLayerStack();
        var notificationCenter = CreateNotificationCenter(CreateWindowService(), layers);
        notificationCenter.AddNotification(NotificationCategory.Quest, "Hello", showImmediately: false);

        notificationCenter.OpenNextNotification(NotificationCategory.Quest);

        Assert.IsTrue(ClickDynamicHud(layers, FirstActiveNotificationTopLeft));
    }

    [TestMethod]
    public void ClickingACategoryBadge_OpensOne_AndDoubleClickingItOpensTheRest()
    {
        var (windowService, getFolder) = CreateWindowServiceCapturingFolder();
        var layers = new UiLayerStack();
        var notificationCenter = CreateNotificationCenter(windowService, layers);
        for (var index = 0; index < 3; index++)
        {
            notificationCenter.AddNotification(NotificationCategory.Quest, $"Quest {index}", showImmediately: false);
        }

        var opened = new List<Window>();
        notificationCenter.ActiveNotificationOpened += opened.Add;
        var folder = getFolder();
        folder.HandleClick(OnTheFolderIcon);
        var questBadge = folder.ChildElements.OfType<TextWindow>().Single(badge => badge.OriginalText.StartsWith("Quest", StringComparison.Ordinal));
        var controller = new UiInputController(layers, new Vector2(2000, 2000), new PointerState(), [], []);
        var badgeCenter = questBadge.Rectangle.Center;

        ClickThroughController(controller, badgeCenter);
        Assert.HasCount(1, opened, "A click is the menu's Open: one notification.");

        ClickThroughController(controller, badgeCenter);
        Assert.HasCount(3, opened, "The second click of a double-click is Open All: the rest of them.");
    }

    private static void ClickThroughController(UiInputController controller, Point position)
    {
        MouseState At(ButtonState leftButton) =>
            new(position.X, position.Y, 0, leftButton, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
        var noKeys = new KeyboardState();
        controller.Update(noKeys, At(ButtonState.Released));
        controller.Update(noKeys, At(ButtonState.Pressed));
        controller.Update(noKeys, At(ButtonState.Released));
    }

    [TestMethod]
    public void OpenNextNotification_WithNoUnreadNotifications_DoesNothing()
    {
        var layers = new UiLayerStack();
        var notificationCenter = CreateNotificationCenter(CreateWindowService(), layers);

        notificationCenter.OpenNextNotification(NotificationCategory.Quest);

        Assert.IsFalse(ClickDynamicHud(layers, FirstActiveNotificationTopLeft));
    }

    /// <summary>
    /// Regression guard for the pooled-window handler leak: WindowService reuses closed
    /// Window instances for later notifications, so NotificationCenter's Closed subscription
    /// must detach itself on fire -- otherwise a second notification reusing the same pooled
    /// window would accumulate a second (stale) handler and double-process on close.
    /// </summary>
    [TestMethod]
    public void CloseNotification_TwiceAcrossPooledWindowReuse_DoesNotThrow()
    {
        var notificationCenter = CreateNotificationCenter(CreateWindowService(), new UiLayerStack());

        var firstId = notificationCenter.AddNotification(NotificationCategory.Quest, "First", showImmediately: true);
        notificationCenter.CloseNotification(firstId);

        // The TextWindow instance just closed is now sitting in WindowService's pool and
        // will very likely be handed back out here.
        var secondId = notificationCenter.AddNotification(NotificationCategory.Quest, "Second", showImmediately: true);
        var closed = notificationCenter.CloseNotification(secondId);

        Assert.IsTrue(closed);
    }

    /// <summary>
    /// Regression test for the reported bug: clicking a summary count badge (e.g. "Quest: 1")
    /// did nothing -- the click correctly routed all the way down to the specific summary
    /// TextWindow, but nothing called OpenNextNotification from there. Unlike
    /// OpenNextNotification_WithUnreadNotification_PromotesItToActive above (which calls
    /// OpenNextNotification directly and would have passed even with the bug present), this
    /// drives it through the summary badge's actual screen position, exercising the
    /// click-to-callback wiring itself.
    /// </summary>
    [TestMethod]
    public void ClickingSummaryBadge_WithUnreadNotification_OpensItAsActive()
    {
        var (windowService, capturedBadges) = CreateWindowServiceCapturingTextWindows();
        var layers = new UiLayerStack();
        var notificationCenter = CreateNotificationCenter(windowService, layers);
        notificationCenter.AddNotification(NotificationCategory.Quest, "Explore the dungeon.", showImmediately: false);

        // The Folder starts collapsed (see Folder.Initialize) -- clicking anywhere within its
        // small icon-sized header expands it, tiling the
        // category badges vertically beneath. Only then does Quest's badge have a real,
        // clickable on-screen position -- read via WindowRectangle (its exact layout depends
        // on border/title-icon sizing) rather than hand-derived pixel math.
        Assert.IsTrue(ClickDynamicHud(layers, OnTheFolderIcon));

        var questBadge = capturedBadges.Single(badge => badge.OriginalText == "Quest: 1");
        var handled = ClickDynamicHud(layers, questBadge.Rectangle.Center);

        Assert.IsTrue(handled);
        Assert.IsTrue(ClickDynamicHud(layers, FirstActiveNotificationTopLeft));
    }

    [TestMethod]
    public void ClickingSummaryBadge_WithNoUnreadNotifications_DoesNotOpenAnything()
    {
        var (windowService, capturedBadges) = CreateWindowServiceCapturingTextWindows();
        var layers = new UiLayerStack();
        _ = CreateNotificationCenter(windowService, layers);

        Assert.IsTrue(ClickDynamicHud(layers, OnTheFolderIcon)); // expand the Folder
        var questBadge = capturedBadges.Single(badge => badge.OriginalText == "Quest: 0");
        ClickDynamicHud(layers, questBadge.Rectangle.Center);

        Assert.IsFalse(ClickDynamicHud(layers, FirstActiveNotificationTopLeft));
    }

    [TestMethod]
    public void HasBlockingNotification_SystemNotificationActive_IsTrue()
    {
        var notificationCenter = CreateNotificationCenter(CreateWindowService(), new UiLayerStack());

        notificationCenter.AddNotification(NotificationCategory.System, "You have entered the dungeon", showImmediately: true);

        Assert.IsTrue(notificationCenter.HasBlockingNotification);
    }

    [TestMethod]
    public void HasBlockingNotification_OnlyQuestNotificationActive_IsFalse()
    {
        var notificationCenter = CreateNotificationCenter(CreateWindowService(), new UiLayerStack());

        notificationCenter.AddNotification(NotificationCategory.Quest, "Take your first steps!", showImmediately: true);

        Assert.IsFalse(notificationCenter.HasBlockingNotification);
    }

    [TestMethod]
    public void HasBlockingNotification_AfterClosingTheSystemNotification_IsFalseAgain()
    {
        var notificationCenter = CreateNotificationCenter(CreateWindowService(), new UiLayerStack());
        var notificationId = notificationCenter.AddNotification(NotificationCategory.System, "You have entered the dungeon", showImmediately: true);

        notificationCenter.CloseNotification(notificationId);

        Assert.IsFalse(notificationCenter.HasBlockingNotification);
    }

    [TestMethod]
    public void AchievementNotification_OpensAsAMenuWindow()
    {
        var layers = new UiLayerStack();
        var notificationCenter = CreateNotificationCenter(CreateWindowService(), layers);
        Window? popup = null;
        notificationCenter.ActiveNotificationOpened += window => popup = window;

        notificationCenter.AddNotification(NotificationCategory.Achievement, "First blood", showImmediately: true, achievement: AchievementDetails());

        Assert.IsNotNull(popup);
        Assert.IsTrue(layers.IsMenuWindow(popup));
        Assert.IsTrue(layers.IsMenuModeActive);
    }

    [TestMethod]
    public void AchievementNotificationOpenedBeforeAnotherMenuWindow_StaysAMenuWindow()
    {
        var layers = new UiLayerStack();
        var notificationCenter = CreateNotificationCenter(CreateWindowService(), layers);
        Window? popup = null;
        notificationCenter.ActiveNotificationOpened += window => popup = window;
        notificationCenter.AddNotification(NotificationCategory.Achievement, "First blood", showImmediately: true, achievement: AchievementDetails());
        var menuWindow = TestGameElementPools.Create(TestFonts.Shared).CreateElement<Window>(null, new ElementOptions());
        layers.Add(UiLayer.DynamicHud, menuWindow);

        layers.OpenMenuWindow(menuWindow);

        Assert.IsNotNull(popup);
        Assert.IsTrue(layers.IsMenuWindow(popup));
    }

    [TestMethod]
    public void ClosingTheLastAchievementNotification_EndsMenuMode()
    {
        var layers = new UiLayerStack();
        var notificationCenter = CreateNotificationCenter(CreateWindowService(), layers);
        var notificationId = notificationCenter.AddNotification(NotificationCategory.Achievement, "First blood", showImmediately: true, achievement: AchievementDetails());

        notificationCenter.CloseNotification(notificationId);

        Assert.IsFalse(layers.IsMenuModeActive);
    }

    [TestMethod]
    public void NotificationFolder_IsMenuModeExempt()
    {
        var layers = new UiLayerStack();
        CreateNotificationCenter(CreateWindowService(), layers);

        var folder = layers[UiLayer.DynamicHud].OfType<Folder>().Single();

        Assert.IsTrue(layers.IsMenuModeExempt(folder));
        Assert.IsFalse(layers.IsMenuWindow(folder));
    }
    /// <summary>
    /// Regression test: click routing used to check _activeNotifications oldest-first, but
    /// ShowActive stacks each new popup ActiveNotificationStackOffset (10px) further
    /// down-right and Draw renders them in the same order -- so a newer popup is both on top
    /// on screen and last in the list, while an older popup's much larger bounding rectangle
    /// (the diagonal offset is tiny next to a real popup's size) still covers the newer
    /// popup's own buttons. Checking oldest-first meant the older popup claimed clicks meant
    /// for the newer one's close button, making it effectively unclickable whenever an older
    /// popup was still open behind it. ClickDynamicHud (topmost-first, matching production)
    /// is what proves this stays fixed now that NotificationCenter itself doesn't route clicks.
    /// </summary>
    [TestMethod]
    public void ClickingCloseButton_OnNewerOverlappingNotification_ClosesOnlyThatOne()
    {
        var fontService = TestFonts.Shared;
        var capturedPopups = new List<TextWindow>();

        // Replaces the default TextWindow factory just to capture each created
        // instance -- NotificationCenter doesn't expose its windows, and this is the only
        // way to get real Button/ButtonRectangle references (needed to click precisely,
        // since a WrapContent popup's exact size depends on font metrics) without duplicating
        // Window's internal layout math in the test.
        var windowService = TestGameElementPools.Create(fontService, createTextWindow: pool =>
        {
            var window = new TextWindow(TestElementServices.For(pool, fontService));
            capturedPopups.Add(window);
            return window;
        });
        windowService.RegisterFactory<Folder>(() => new Folder(TestElementServices.For(windowService, fontService), new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver)));

        var layers = new UiLayerStack();
        var notificationCenter = CreateNotificationCenter(windowService, layers);

        var firstId = notificationCenter.AddNotification(NotificationCategory.Quest, "First", showImmediately: true);
        var secondId = notificationCenter.AddNotification(NotificationCategory.Quest, "Second", showImmediately: true);

        // Summary count badges (created during Initialize, above) have ShowTitle=false and so
        // never get title buttons -- only the two active popups just created do, letting us
        // pick them out regardless of how many summary badges preceded them in the capture list.
        var activePopups = capturedPopups.Where(popup => popup.TitleButtons.Count > 0).ToList();
        Assert.HasCount(2, activePopups);

        var secondPopup = activePopups[1]; // second AddNotification call -- stacked on top, see ActiveNotificationStackOffset
        var closeButton = secondPopup.TitleButtons[0]; // Close attaches first, see Window.Initialize

        var handled = ClickDynamicHud(layers, closeButton.Rectangle.Center);

        Assert.IsTrue(handled);
        // Already closed by the click above -- CloseNotification returns false for an id no
        // longer in the active list.
        Assert.IsFalse(notificationCenter.CloseNotification(secondId));
        // Untouched -- proves the click reached the newer (topmost) popup, not the one behind it.
        Assert.IsTrue(notificationCenter.CloseNotification(firstId));
    }

    /// <summary>Captures every TextWindow WindowService creates -- the only way to inspect an active popup's own TitleText, since NotificationCenter doesn't expose its windows. Mirrors ClickingCloseButton_OnNewerOverlappingNotification_ClosesOnlyThatOne's technique.</summary>
    private static (ElementPoolService WindowService, List<TextWindow> CapturedPopups) CreateWindowServiceCapturingTextWindows()
    {
        var fontService = TestFonts.Shared;
        var capturedPopups = new List<TextWindow>();
        var windowService = TestGameElementPools.Create(fontService, createTextWindow: pool =>
        {
            var window = new TextWindow(TestElementServices.For(pool, fontService));
            capturedPopups.Add(window);
            return window;
        });
        windowService.RegisterFactory<Folder>(() => new Folder(TestElementServices.For(windowService, fontService), new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver)));
        return (windowService, capturedPopups);
    }

    [TestMethod]
    public void AddNotification_WithCustomTitle_UsesItInsteadOfTheCategoryName()
    {
        var (windowService, capturedPopups) = CreateWindowServiceCapturingTextWindows();
        var notificationCenter = CreateNotificationCenter(windowService, new UiLayerStack());

        notificationCenter.AddNotification(NotificationCategory.Quest, "Explore the dungeon.", showImmediately: true, title: "New Quest");

        var activePopup = capturedPopups.Single(popup => popup.TitleButtons.Count > 0);
        Assert.AreEqual("New Quest", activePopup.TitleText);
    }

    [TestMethod]
    public void AddNotification_WithoutCustomTitle_FallsBackToTheCategoryName()
    {
        var (windowService, capturedPopups) = CreateWindowServiceCapturingTextWindows();
        var notificationCenter = CreateNotificationCenter(windowService, new UiLayerStack());

        notificationCenter.AddNotification(NotificationCategory.Quest, "Explore the dungeon.", showImmediately: true);

        var activePopup = capturedPopups.Single(popup => popup.TitleButtons.Count > 0);
        Assert.AreEqual("Quest", activePopup.TitleText);
    }

    /// <summary>The quest composer's exact call shape: created minimized (showImmediately: false) with a custom title -- the title must survive being queued and only later shown via OpenNextNotification.</summary>
    [TestMethod]
    public void AddNotification_MinimizedWithCustomTitle_ShowsTheTitleWhenLaterOpened()
    {
        var (windowService, capturedPopups) = CreateWindowServiceCapturingTextWindows();
        var notificationCenter = CreateNotificationCenter(windowService, new UiLayerStack());
        notificationCenter.AddNotification(NotificationCategory.Quest, "Explore the dungeon.", showImmediately: false, title: "New Quest");

        notificationCenter.OpenNextNotification(NotificationCategory.Quest);

        var activePopup = capturedPopups.Single(popup => popup.TitleButtons.Count > 0);
        Assert.AreEqual("New Quest", activePopup.TitleText);
    }

    [TestMethod]
    public void PublishingNotificationRequested_ThenUpdate_ProducesSameResultAsDirectAddNotification()
    {
        var eventBus = new EventBus();
        var layers = new UiLayerStack();
        var windowService = CreateWindowService();
        var contextMenuController = new ContextMenuController(new DropdownController(windowService, TestElementServices.RenderFor(windowService)));
        contextMenuController.Dropdowns.Initialize(layers);
        var notificationCenter = new NotificationCenter(windowService, eventBus, layers, contextMenuController);
        notificationCenter.Initialize();

        eventBus.Publish(new NotificationRequestedEvent(NotificationCategory.System, "You have entered the dungeon", ShowImmediately: true));

        // Not dispatched yet -- Publish on a buffered event only enqueues.
        Assert.IsFalse(notificationCenter.HasBlockingNotification);
        Assert.IsFalse(ClickDynamicHud(layers, FirstActiveNotificationTopLeft));

        notificationCenter.Update();

        Assert.IsTrue(notificationCenter.HasBlockingNotification);
        Assert.IsTrue(ClickDynamicHud(layers, FirstActiveNotificationTopLeft));
    }

    /// <summary>
    /// Achievement notifications carry structured fields (AchievementNotificationDetails)
    /// beyond the base Text/Title -- TextWindow only renders one flat string, so
    /// NotificationCenter.ShowActive flattens them into the popup's displayed text. This
    /// confirms every field actually shows up, not just Text/Title.
    /// </summary>
    [TestMethod]
    public void AddNotification_WithAchievementDetails_IncludesEveryFieldInTheDisplayedText()
    {
        var (windowService, capturedPopups) = CreateWindowServiceCapturingTextWindows();
        var notificationCenter = CreateNotificationCenter(windowService, new UiLayerStack());
        var achievement = new AchievementNotificationDetails(
            AchievementId: Guid.NewGuid(),
            RequirementText: "Entered the dungeon without a human companion.",
            LootboxLabel: "Bronze Adventurer Box",
            RewardText: "A shiny bronze box.");

        notificationCenter.AddNotification(
            NotificationCategory.Achievement,
            "Didn't anyone teach you there is safety in numbers?",
            showImmediately: true,
            title: "Loner",
            achievement: achievement);

        var activePopup = capturedPopups.Single(popup => popup.TitleButtons.Count > 0);
        Assert.AreEqual("Loner", activePopup.TitleText);
        StringAssert.Contains(activePopup.OriginalText, "Didn't anyone teach you there is safety in numbers?");
        StringAssert.Contains(activePopup.OriginalText, achievement.RequirementText);
        StringAssert.Contains(activePopup.OriginalText, achievement.LootboxLabel);
        StringAssert.Contains(activePopup.OriginalText, achievement.RewardText);
    }

    [TestMethod]
    [DataRow("Test Class, from floor 2", true)]
    [DataRow(null, false)]
    public void AddNotification_OfAnAchievement_NamesTheClassOnlyWhenItGrantsOne(string? classLabel, bool isShown)
    {
        var (windowService, capturedPopups) = CreateWindowServiceCapturingTextWindows();
        var notificationCenter = CreateNotificationCenter(windowService, new UiLayerStack());

        notificationCenter.AddNotification(
            NotificationCategory.Achievement,
            "Text",
            showImmediately: true,
            title: "Title",
            achievement: new AchievementNotificationDetails(Guid.NewGuid(), "Requirement", LootboxLabel: null, RewardText: "", ClassLabel: classLabel));

        var text = capturedPopups.Single(popup => popup.TitleButtons.Count > 0).OriginalText;
        Assert.AreEqual(isShown, text.Contains("Class: Test Class, from floor 2.\n\nLootbox: None."));
        Assert.AreEqual(isShown, text.Contains("Class:"));
    }

    [TestMethod]
    public void AddNotification_WithAchievementDetailsButNoLootbox_ShowsNoneForLootbox()
    {
        var (windowService, capturedPopups) = CreateWindowServiceCapturingTextWindows();
        var notificationCenter = CreateNotificationCenter(windowService, new UiLayerStack());
        var achievement = new AchievementNotificationDetails(
            AchievementId: Guid.NewGuid(),
            RequirementText: "Entered the dungeon without a human companion.",
            LootboxLabel: null,
            RewardText: "None! Haha. You are so dead.");

        notificationCenter.AddNotification(
            NotificationCategory.Achievement,
            "Didn't anyone teach you there is safety in numbers?",
            showImmediately: true,
            title: "Loner",
            achievement: achievement);

        var activePopup = capturedPopups.Single(popup => popup.TitleButtons.Count > 0);
        StringAssert.Contains(activePopup.OriginalText, "Lootbox: None.");
    }

    private static (NotificationCenter NotificationCenter, List<Guid> DismissedAchievementIds) CreateNotificationCenterRecordingDismissals(ElementPoolService windowService, UiLayerStack layers)
    {
        var eventBus = new EventBus();
        var dismissedAchievementIds = new List<Guid>();
        eventBus.Subscribe<AchievementNotificationDismissedEvent>(dismissed => dismissedAchievementIds.Add(dismissed.AchievementId));
        return (CreateNotificationCenter(windowService, layers, eventBus), dismissedAchievementIds);
    }

    private static AchievementNotificationDetails AchievementDetails() =>
        new(AchievementId: Guid.NewGuid(), RequirementText: "Unlocked it.", LootboxLabel: "Bronze Adventurer Box", RewardText: "A box.");

    [TestMethod]
    public void ClickingCloseButton_OnAnAchievement_PublishesItsDismissal()
    {
        var (windowService, capturedPopups) = CreateWindowServiceCapturingTextWindows();
        var layers = new UiLayerStack();
        var (notificationCenter, dismissedAchievementIds) = CreateNotificationCenterRecordingDismissals(windowService, layers);
        var achievement = AchievementDetails();
        notificationCenter.AddNotification(NotificationCategory.Achievement, "Unlocked", showImmediately: true, achievement: achievement);

        var popup = capturedPopups.Single(window => window.TitleButtons.Count > 0);
        Assert.IsTrue(ClickDynamicHud(layers, popup.TitleButtons[0].Rectangle.Center));

        CollectionAssert.AreEqual(new[] { achievement.AchievementId }, dismissedAchievementIds);
    }

    [TestMethod]
    public void ClosingANotificationWithoutAchievementDetails_PublishesNothing()
    {
        var (notificationCenter, dismissedAchievementIds) = CreateNotificationCenterRecordingDismissals(CreateWindowService(), new UiLayerStack());
        var notificationId = notificationCenter.AddNotification(NotificationCategory.Quest, "Hello", showImmediately: true);

        Assert.IsTrue(notificationCenter.CloseNotification(notificationId));

        Assert.IsEmpty(dismissedAchievementIds);
    }

    [TestMethod]
    public void ClickingMinimizeButton_DoesNotPublishTheDismissal_UntilItIsReopenedAndClosed()
    {
        var (windowService, capturedPopups) = CreateWindowServiceCapturingTextWindows();
        var layers = new UiLayerStack();
        var (notificationCenter, dismissedAchievementIds) = CreateNotificationCenterRecordingDismissals(windowService, layers);
        var achievement = AchievementDetails();
        var notificationId = notificationCenter.AddNotification(NotificationCategory.Achievement, "Unlocked", showImmediately: true, achievement: achievement);

        var popup = capturedPopups.Single(window => window.TitleButtons.Count > 0);
        Assert.HasCount(2, popup.TitleButtons);
        Assert.IsTrue(ClickDynamicHud(layers, popup.TitleButtons[1].Rectangle.Center));

        Assert.IsEmpty(dismissedAchievementIds);
        Assert.IsFalse(notificationCenter.CloseNotification(notificationId));

        notificationCenter.OpenNextNotification(NotificationCategory.Achievement);
        Assert.IsTrue(notificationCenter.CloseNotification(notificationId));

        CollectionAssert.AreEqual(new[] { achievement.AchievementId }, dismissedAchievementIds);
    }

    [TestMethod]
    public void MinimizeAllNotifications_DoesNotPublishDismissals()
    {
        var (notificationCenter, dismissedAchievementIds) = CreateNotificationCenterRecordingDismissals(CreateWindowService(), new UiLayerStack());
        notificationCenter.AddNotification(NotificationCategory.Achievement, "First", showImmediately: true, achievement: AchievementDetails());
        notificationCenter.AddNotification(NotificationCategory.Achievement, "Second", showImmediately: true, achievement: AchievementDetails());

        notificationCenter.MinimizeAllNotifications();

        Assert.IsEmpty(dismissedAchievementIds);
    }

    [TestMethod]
    public void CloseAllNotifications_PublishesADismissalForEveryActiveAchievement()
    {
        var (notificationCenter, dismissedAchievementIds) = CreateNotificationCenterRecordingDismissals(CreateWindowService(), new UiLayerStack());
        var first = AchievementDetails();
        var second = AchievementDetails();
        notificationCenter.AddNotification(NotificationCategory.Achievement, "First", showImmediately: true, achievement: first);
        notificationCenter.AddNotification(NotificationCategory.Achievement, "Second", showImmediately: true, achievement: second);
        notificationCenter.AddNotification(NotificationCategory.Achievement, "Queued", showImmediately: false, achievement: AchievementDetails());

        notificationCenter.CloseAllNotifications();

        CollectionAssert.AreEquivalent(new[] { first.AchievementId, second.AchievementId }, dismissedAchievementIds);
    }

    private static (ElementPoolService WindowService, Func<Folder> GetFolder, List<TextWindow> CapturedTextWindows) CreateWindowServiceCapturingFolderAndTextWindows()
    {
        var fontService = TestFonts.Shared;
        var capturedTextWindows = new List<TextWindow>();
        var windowService = TestGameElementPools.Create(fontService, createTextWindow: pool =>
        {
            var window = new TextWindow(TestElementServices.For(pool, fontService));
            capturedTextWindows.Add(window);
            return window;
        });
        Folder? capturedFolder = null;
        windowService.RegisterFactory<Folder>(() =>
        {
            capturedFolder = new Folder(TestElementServices.For(windowService, fontService), new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver));
            return capturedFolder;
        });
        return (windowService, () => capturedFolder ?? throw new InvalidOperationException("Folder not created yet."), capturedTextWindows);
    }

    private static TextWindow BadgeReading(List<TextWindow> capturedTextWindows, string text) =>
        capturedTextWindows.Single(window => window.OriginalText == text);

    private static readonly TimeSpan HalfAPulse = TimeSpan.FromSeconds(1);

    [TestMethod]
    public void AddNotification_Unread_PulsesTheFolderAndItsCategoryBadgeFiveTimesEveryTwoSeconds()
    {
        var (windowService, getFolder, capturedTextWindows) = CreateWindowServiceCapturingFolderAndTextWindows();
        var notificationCenter = CreateNotificationCenter(windowService, new UiLayerStack());

        notificationCenter.AddNotification(NotificationCategory.Quest, "Hello", showImmediately: false);

        var folder = getFolder();
        var questBadge = BadgeReading(capturedTextWindows, "Quest: 1");
        foreach (var glowing in new Element[] { folder, questBadge })
        {
            Assert.IsTrue(glowing.IsGlowing);
            Assert.AreEqual(TimeSpan.FromSeconds(2), glowing.GlowAnimation.PulsePeriod);
            Assert.AreEqual(0.25f, glowing.GlowAnimation.PulseMinimumStrength);
            Assert.AreEqual(5, glowing.GlowAnimation.PulseCycles);
        }

        Assert.IsFalse(BadgeReading(capturedTextWindows, "Achievement: 0").IsGlowing);
    }

    [TestMethod]
    public void AddNotification_UnreadWhileAlreadyGlowing_RestartsTheFolderAndThatBadgeOnly()
    {
        var (windowService, getFolder, capturedTextWindows) = CreateWindowServiceCapturingFolderAndTextWindows();
        var notificationCenter = CreateNotificationCenter(windowService, new UiLayerStack());
        notificationCenter.AddNotification(NotificationCategory.Quest, "First quest", showImmediately: false);
        notificationCenter.AddNotification(NotificationCategory.Achievement, "First achievement", showImmediately: false);
        var folder = getFolder();
        var questBadge = BadgeReading(capturedTextWindows, "Quest: 1");
        var achievementBadge = BadgeReading(capturedTextWindows, "Achievement: 1");
        foreach (var glowing in new Element[] { folder, questBadge, achievementBadge })
        {
            glowing.StartPendingGlowPulseAt(TimeSpan.Zero);
        }

        notificationCenter.AddNotification(NotificationCategory.Quest, "Second quest", showImmediately: false);

        Assert.AreEqual(1f, folder.GlowStrengthAt(HalfAPulse), 1e-5f);
        Assert.AreEqual(1f, questBadge.GlowStrengthAt(HalfAPulse), 1e-5f);
        Assert.AreEqual(0.25f, achievementBadge.GlowStrengthAt(HalfAPulse), 1e-5f);
    }

    [TestMethod]
    public void OpeningTheLastUnreadNotification_TurnsTheFolderAndBadgeGlowOff()
    {
        var (windowService, getFolder, capturedTextWindows) = CreateWindowServiceCapturingFolderAndTextWindows();
        var notificationCenter = CreateNotificationCenter(windowService, new UiLayerStack());
        notificationCenter.AddNotification(NotificationCategory.Quest, "Hello", showImmediately: false);
        var questBadge = BadgeReading(capturedTextWindows, "Quest: 1");

        notificationCenter.OpenNextNotification(NotificationCategory.Quest);

        Assert.IsFalse(getFolder().IsGlowing);
        Assert.IsFalse(questBadge.IsGlowing);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    public void AddNotification_WithAchievementDetailsButNoRewardText_ShowsNoRewardLine(string rewardText)
    {
        var (windowService, capturedPopups) = CreateWindowServiceCapturingTextWindows();
        var notificationCenter = CreateNotificationCenter(windowService, new UiLayerStack());
        var achievement = new AchievementNotificationDetails(
            AchievementId: Guid.NewGuid(),
            RequirementText: "Activated your first spell.",
            LootboxLabel: "Bronze Adventurer Box",
            RewardText: rewardText);

        notificationCenter.AddNotification(NotificationCategory.Achievement, "You cast your first spell!", showImmediately: true, title: "Wizard", achievement: achievement);

        var activePopup = capturedPopups.Single(popup => popup.TitleButtons.Count > 0);
        StringAssert.Contains(activePopup.OriginalText, "Lootbox: Bronze Adventurer Box.");
        Assert.DoesNotContain("Reward:", activePopup.OriginalText);
    }
}
