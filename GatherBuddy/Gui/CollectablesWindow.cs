using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using GatherBuddy.AutoGather.Collectables;
using GatherBuddy.Config;
using GatherBuddy.Helpers;
using GatherBuddy.RebornUI.Settings;
using GatherBuddy.Vulcan.Vendors;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace GatherBuddy.Gui;

public sealed class CollectablesWindow : M3PanelWindow
{
    public const string WindowId = "소장품###GatherBuddy소장품Window";
    private const string SetupGuideDialogId = "소장품 Setup Guide###GatherBuddy소장품SetupGuide";

    private static readonly M3PluginRequirement[] RequiredCollectablePlugins =
    [
        new("인벤토리Tools", "Allagan Tools"),
        new(CollectableTurnInRequirements.AllaganItemSearchInternalName, "Allagan Item Search"),
    ];

    private static readonly M3WindowAction[] CollectablesWindowActions =
    [
        new("##collectables_guide", FontAwesomeIcon.QuestionCircle, "설정 안내"),
        new("##collectables_vulcan", FontAwesomeIcon.Hammer, "Vulcan 열기"),
        new("##collectables_vendor_lists", FontAwesomeIcon.ShoppingCart, "상인 구매 목록 열기"),
    ];

    private static readonly Vector2 DefaultSize = new(760f, 680f);
    private static readonly WindowSizeConstraints DefaultConstraints = new()
    {
        MinimumSize = new Vector2(420f, 320f),
        MaximumSize = new Vector2(5000f, 5000f),
    };

    private bool _openSetupGuide;

    public CollectablesWindow()
        : base(WindowId, "소장품", DefaultSize, DefaultConstraints)
    {
        RespectCloseHotkey = true;
        AllowPinning = false;
        AllowClickthrough = false;
        IsOpen = false;
    }

    public void Open()
        => OpenAndRestore();

    protected override M3WindowAction[] WindowActions
        => CollectablesWindowActions;

    protected override void OnWindowAction(int index)
    {
        switch (index)
        {
            case 0:
                _openSetupGuide = true;
                break;
            case 1:
                GatherBuddy.VulcanWindow?.RestoreWindow();
                break;
            case 2:
                GatherBuddy.VendorBuyListWindow?.Open();
                break;
        }
    }

    protected override (string Text, Vector4? Color) Status
    {
        get
        {
            var manager = GatherBuddy.CollectableManager;
            if (manager == null)
            {
                return (string.Empty, null);
            }

            var text = string.IsNullOrWhiteSpace(manager.StatusText) ? "대기 중" : manager.StatusText;
            return (text, manager.IsRunning ? M3.Scheme.Primary : null);
        }
    }

    protected override void DrawContents()
    {
        var manager = GatherBuddy.CollectableManager;
        var config = GatherBuddy.Config.CollectableConfig;
        var routes = CollectableTurnInRouteResolver.GetAvailableRoutes();
        var selectedRoute = CollectableTurnInRouteResolver.ResolvePreferredRoute(config.PreferredTurnInRoute, routes);
        var vendorBuyListManager = GatherBuddy.VendorBuyListManager;
        var selectedGatheringList = VendorBuyListManager.GetList(config.GatheringPurchaseListId);
        var selectedCraftingList = VendorBuyListManager.GetList(config.CraftingPurchaseListId);

        if (_openSetupGuide)
        {
            _openSetupGuide = false;
            M3Dialog.Open(SetupGuideDialogId);
        }

        DrawTurnInCard(manager, config);
        DrawAutomationCard(manager, config);
        DrawRouteCard(routes, selectedRoute);
        DrawPurchaseCard(config, selectedGatheringList, selectedCraftingList);
        DrawStatusCard(selectedGatheringList, selectedCraftingList);
        DrawSetupGuide();
    }

    private static void DrawTurnInCard(CollectableManager manager, CollectableConfig config)
    {
        using var card = M3Card.Begin("collectables_turn_in", "납품", FontAwesomeIcon.ExchangeAlt, M3.AccentFor(0), M3CardStyle.Filled,
            "자동 채집 및 Vulcan에서 공통으로 사용하는 소장품 납품과 구매 자동화입니다.");

        var turnInsAvailable = CollectableTurnInRequirements.IsAvailable;
        if (!turnInsAvailable)
        {
            M3Widgets.Banner("##collectables_unavailable", CollectableTurnInRequirements.UnavailableHelpText, M3Severity.Warning,
                FontAwesomeIcon.ExclamationTriangle);
            ImGui.Dummy(new Vector2(0f, M3.Space1));
        }

        if (!config.AutoTurnInCollectables && !string.IsNullOrWhiteSpace(config.AutoTurnInHardFailReason))
        {
            M3Widgets.Banner("##collectables_hard_fail",
                $"Auto turnins were disabled after a collectables failure: {config.AutoTurnInHardFailReason}", M3Severity.Error,
                FontAwesomeIcon.ExclamationCircle);
            ImGui.Dummy(new Vector2(0f, M3.Space1));
        }

        var running = manager.IsRunning;
        var buttonLabel = running ? "실행 중지" : "납품 실행";
        var buttonIcon = running ? FontAwesomeIcon.Stop : FontAwesomeIcon.Play;
        var pill = M3Widgets.PluginPillSize(RequiredCollectablePlugins, true);
        var button = new Vector2(M3Widgets.ButtonWidth(buttonIcon, buttonLabel), M3Widgets.ButtonHeight);
        var gap = M3.Space2;
        var controlSize = new Vector2(pill.X + gap + button.X, MathF.Max(pill.Y, button.Y));

        var row = M3SettingRow.Begin(running ? "소장품 납품 진행 중" : "지금 납품",
            running ? "필요하면 여기에서 중지하세요." : "소장품 납품을 즉시 실행합니다.", controlSize);
        var origin = row.ControlPosition;
        ImGui.SetCursorScreenPos(origin + new Vector2(0f, (controlSize.Y - pill.Y) * 0.5f));
        M3Widgets.PluginPill("##collectables_plugins", RequiredCollectablePlugins, true);
        ImGui.SetCursorScreenPos(origin + new Vector2(pill.X + gap, (controlSize.Y - button.Y) * 0.5f));
        if (running)
        {
            if (M3Widgets.Button("##collectables_stop", buttonLabel, M3ButtonStyle.Danger, buttonIcon))
            {
                manager.Stop();
            }
        }
        else if (M3Widgets.Button("##collectables_run", buttonLabel, M3ButtonStyle.Filled, buttonIcon, enabled: turnInsAvailable,
                     tooltip: turnInsAvailable ? null : CollectableTurnInRequirements.UnavailableHelpText) && turnInsAvailable)
        {
            manager.Start(CollectableRunSource.Manual);
        }

        M3SettingRow.End(row);
    }

    private static void DrawAutomationCard(CollectableManager manager, CollectableConfig config)
    {
        using var card = M3Card.Begin("collectables_automation", "자동화", FontAwesomeIcon.Robot, M3.AccentFor(1));

        var turnInsAvailable = CollectableTurnInRequirements.IsAvailable;
        var previousHardFailReason = config.AutoTurnInHardFailReason;
        SettingRows.PluginSwitch("소장품 자동 납품",
            turnInsAvailable ? "Lets Auto-Gather and Vulcan queues run collectable turn-ins automatically." : CollectableTurnInRequirements.UnavailableHelpText,
            config.AutoTurnInCollectables, v =>
            {
                config.AutoTurnInCollectables = v;
                if (!v)
                {
                    return;
                }

                config.AutoTurnInHardFailReason = string.Empty;
                if (!manager.IsRunning && string.Equals(manager.StatusText, previousHardFailReason, StringComparison.Ordinal))
                {
                    manager.ClearStatus();
                }
            }, true, turnInsAvailable || config.AutoTurnInCollectables, RequiredCollectablePlugins);

        SettingRows.Switch("납품 후 상인 구매 목록 실행",
            "Runs the selected buy list after turn-ins, or during scrip-cap recovery if space must be cleared.",
            config.BuyAfterEachCollect, v => config.BuyAfterEachCollect = v);
        SettingRows.Switch("Vulcan 대기열 납품 후 귀환",
            "After a queue is interrupted for collectables, return home before crafting resumes.",
            HomeNavigationHelper.ShouldReturnHomeAfterCollectables(), v => GatherBuddy.Config.AutoGatherConfig.GoHomeWhenIdle = v);
        SettingRows.Switch("인벤토리 가득 참 기준 사용",
            "Turn in when your inventory fills up, instead of after carrying a number of collectables.",
            config.UseInventoryFullThreshold, v => config.UseInventoryFullThreshold = v);

        using var sub = M3SubGroup.Begin();
        if (config.UseInventoryFullThreshold)
        {
            SettingRows.Number("인벤토리 사용 슬롯 기준", "인벤토리 슬롯을 지정한 개수만큼 사용하면 납품합니다.",
                config.InventoryFullThreshold, 1, 140, v => config.InventoryFullThreshold = v, 1, "칸");
        }
        else
        {
            SettingRows.Number("소장품 수량 기준", "소장품을 지정한 수량만큼 보유하면 납품합니다.",
                config.CollectableInventoryThreshold, 1, 140, v => config.CollectableInventoryThreshold = v);
        }
    }

    private static void DrawRouteCard(IReadOnlyList<CollectableTurnInRouteOption> routes, CollectableTurnInRouteOption? selectedRoute)
    {
        using var card = M3Card.Begin("collectables_route", "납품 경로", FontAwesomeIcon.Route, M3.AccentFor(2), M3CardStyle.Filled,
            "Where collectables runs go to turn in.");

        if (routes.Count == 0)
        {
            var status = CollectableTurnInRouteResolver.HasLookupData
                ? VendorNpcLocationCache.IsInitializing
                    ? "소장품 route locations are still loading."
                    : "현재 이용할 수 있는 소장품 납품 경로가 없습니다."
                : "소장품 route data is unavailable.";
            M3Text.Draw(status, M3TextStyle.Muted, true);
            return;
        }

        var index = -1;
        if (selectedRoute != null)
        {
            for (var i = 0; i < routes.Count; ++i)
            {
                if (SameRoute(routes[i], selectedRoute))
                {
                    index = i;
                    break;
                }
            }
        }

        var supporting = selectedRoute != null
            ? $"NPC: {selectedRoute.Vendor.Name} · Territory: {selectedRoute.ZoneName} · Source: {selectedRoute.Location.Source}"
            : "소장품을 납품할 장소를 선택하세요.";
        var previous = index;
        if (M3Widgets.RowCombo("선호 납품 경로", ref index, routes.Count, i => routes[i].DisplayName, supporting, search: routes.Count > 8)
         && index != previous && index >= 0 && index < routes.Count)
        {
            GatherBuddy.Config.CollectableConfig.PreferredTurnInRoute = CollectableTurnInRouteResolver.ToPreference(routes[index]);
            GatherBuddy.Config.Save();
        }
    }

    private static bool SameRoute(CollectableTurnInRouteOption route, CollectableTurnInRouteOption selected)
        => route.ShopId == selected.ShopId
         && route.Vendor.NpcId == selected.Vendor.NpcId
         && route.Location.TerritoryId == selected.Location.TerritoryId
         && route.Location.MapRowId == selected.Location.MapRowId
         && Vector3.DistanceSquared(route.Location.Position, selected.Location.Position) < 0.01f;

    private static void DrawPurchaseCard(CollectableConfig config, VendorBuyListDefinition? selectedGatheringList,
        VendorBuyListDefinition? selectedCraftingList)
    {
        using var card = M3Card.Begin("collectables_purchase", "구매 목록", FontAwesomeIcon.ShoppingCart, M3.AccentFor(0), M3CardStyle.Filled,
            "The vendor buy lists that collectables runs spend scrips on.");

        SettingRows.Number("화폐 비축량", "Keep at least this many of each scrip when buy lists spend scrips.",
            config.ReserveScripAmount, 0, 4000, v => config.ReserveScripAmount = v, 50);

        if (VendorBuyListManager.Lists.Count == 0)
        {
            M3Text.Draw("상인 구매 목록이 없습니다. 상인 구매 목록 창이나 Vulcan의 상인 페이지에서 만드세요.", M3TextStyle.Muted, true);
            return;
        }

        DrawPurchaseList("채집 구매 목록", "For Auto-Gather runs and gathering manual turn-ins.", config.GatheringPurchaseListId,
            id => config.GatheringPurchaseListId = id, selectedGatheringList);
        DrawPurchaseList("제작 구매 목록", "For Vulcan queue runs and crafting manual turn-ins.", config.CraftingPurchaseListId,
            id => config.CraftingPurchaseListId = id, selectedCraftingList);
    }

    private static void DrawPurchaseList(string label, string purpose, Guid selectedListId, Action<Guid> setter,
        VendorBuyListDefinition? selectedList)
    {
        var lists = VendorBuyListManager.GetListsByCreation(false);
        var index = selectedListId == Guid.Empty ? 0 : lists.FindIndex(list => list.Id == selectedListId) + 1;
        var supporting = selectedList != null ? $"{purpose} {GetPurchaseListSummary(selectedList)}." : purpose;
        var previous = index;
        if (M3Widgets.RowCombo($"{label}##{label}", ref index, lists.Count + 1, i => i == 0 ? "선택된 목록 없음" : lists[i - 1].Name, supporting,
                search: lists.Count > 8)
         && index != previous && index >= 0 && index <= lists.Count)
        {
            setter(index == 0 ? Guid.Empty : lists[index - 1].Id);
            GatherBuddy.Config.Save();
        }

        var active = VendorBuyListManager.ActiveList;
        using var sub = M3SubGroup.Begin();
        if (M3Widgets.RowButton($"Use the active vendor list##{label}_active", "활성 목록 사용",
                active != null ? $"The active list is {active.Name}." : "There is no active vendor list.", M3ButtonStyle.Text, FontAwesomeIcon.ArrowLeft,
                active != null && active.Id != selectedListId)
         && active != null)
        {
            setter(active.Id);
            GatherBuddy.Config.Save();
        }
    }

    private static string GetPurchaseListSummary(VendorBuyListDefinition selectedList)
    {
        var pendingCount = VendorBuyListManager.GetPendingEntryCount(selectedList);
        return $"{selectedList.Entries.Count} entry(s) · {pendingCount} pending with current inventory";
    }

    private static void DrawStatusCard(VendorBuyListDefinition? selectedGatheringList, VendorBuyListDefinition? selectedCraftingList)
    {
        using var card = M3Card.Begin("collectables_status", "인벤토리", FontAwesomeIcon.Box, M3.AccentFor(1));

        CollectableInventoryHelper.InitializeAsync();
        if (!CollectableInventoryHelper.IsTurnInItemMetadataReady)
        {
            M3Text.Draw(CollectableInventoryHelper.IsTurnInItemMetadataLoading
                ? "소장품 item data is still loading."
                : "소장품 item data is unavailable.", M3TextStyle.Muted, true);
        }
        else
        {
            var thresholdState = CollectableInventoryHelper.GetThresholdState(GatherBuddy.Config.CollectableConfig);
            M3Widgets.RowValue("소장품 carried", thresholdState.CollectableCount.ToString());
            M3Widgets.RowValue("인벤토리", $"{thresholdState.UsedSlots} / {thresholdState.TotalSlots}");
        }

        if (!GatherBuddy.Config.CollectableConfig.BuyAfterEachCollect)
        {
            return;
        }

        if (selectedGatheringList == null)
        {
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            M3Widgets.Banner("##collectables_no_gathering_list", "Select a gathering purchase list for Auto-Gather and gathering manual turn-ins.",
                M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
        }

        if (selectedCraftingList == null)
        {
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            M3Widgets.Banner("##collectables_no_crafting_list", "Select a crafting purchase list for Vulcan and crafting manual turn-ins.",
                M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
        }
    }

    private static void DrawSetupGuide()
    {
        using var dialog = M3Dialog.Begin(SetupGuideDialogId, "소장품 setup guide",
            "Build the scrip purchase list in Vulcan's Vendors page, then assign it here so collectables runs know what to buy after turn-ins.",
            FontAwesomeIcon.QuestionCircle, 600f);
        if (!dialog.IsOpen)
        {
            return;
        }

        var width = ImGui.GetContentRegionAvail().X;
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
        GuideStep("1. Build the purchase list in Vulcan Vendors",
            "Vulcan 열기, switch to the Vendors page, search for the scrip item you want, set the quantity, then use the + button to add it to the active vendor list. "
          + "Right-click the + button to make a new list or add the item to another list.");
        GuideStep("2. Review the list in Vendor Buy Lists",
            "상인 구매 목록 열기 to rename the list, adjust target quantities, and confirm the vendor route if an item has several NPCs.");
        GuideStep("3. Assign the list in 소장품",
            "Pick a gathering purchase list for Auto-Gather runs and gathering manual turn-ins, and a crafting purchase list for Vulcan queue runs and "
          + "crafting manual turn-ins. '활성 목록 사용' copies the active vendor list into that slot.");
        GuideStep("4. Turn on the purchase behaviour you want",
            "Turn on '납품 후 상인 구매 목록 실행' to let collectables runs spend scrips. 화폐 비축량 keeps a buffer so the list never spends your last scrip. "
          + "Turn on '소장품 자동 납품' to let Auto-Gather and Vulcan queues start turn-ins on their own.");
        ImGui.PopTextWrapPos();

        ImGui.Dummy(new Vector2(0f, M3.Space1));
        M3Widgets.Banner("##collectables_guide_plugins",
            "If turn-ins or purchase automation are unavailable, install or enable Allagan Tools or Allagan Item Search first.", M3Severity.Info,
            FontAwesomeIcon.InfoCircle);

        var pressed = M3Dialog.Actions(
        [
            new M3DialogAction("Vulcan 열기", M3ButtonStyle.Text, FontAwesomeIcon.Hammer),
            new M3DialogAction("상인 구매 목록 열기", M3ButtonStyle.Text, FontAwesomeIcon.ShoppingCart),
            new M3DialogAction("닫기", M3ButtonStyle.Filled),
        ]);
        switch (pressed)
        {
            case 0:
                GatherBuddy.VulcanWindow?.RestoreWindow();
                break;
            case 1:
                GatherBuddy.VendorBuyListWindow?.Open();
                break;
        }
    }

    private static void GuideStep(string title, string description)
    {
        M3Text.Draw(title, M3TextStyle.Title);
        M3Text.Draw(description, M3TextStyle.Muted, true);
        ImGui.Dummy(new Vector2(0f, M3.Space2));
    }
}
