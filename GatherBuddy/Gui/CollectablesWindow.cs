using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using GatherBuddy.AutoGather.Collectables;
using GatherBuddy.AutoGather.Collectables.Data;
using GatherBuddy.Config;
using GatherBuddy.Config.Settings;
using GatherBuddy.RebornUI.Settings;
using GatherBuddy.Vulcan.Vendors;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace GatherBuddy.Gui;

public sealed class CollectablesWindow : M3PanelWindow
{
    public const string WindowId = "소장품###GatherBuddyCollectablesWindow";
    private const string SetupGuideDialogId = "소장품 설정 안내###GatherBuddyCollectablesSetupGuide";

    private static readonly M3PluginRequirement[] RequiredCollectablePlugins =
    [
        new("InventoryTools", "Allagan Tools"),
        new(CollectableTurnInRequirements.AllaganItemSearchInternalName, "Allagan Item Search"),
    ];

    private static readonly M3WindowAction[] CollectablesWindowActions =
    [
        new("##collectables_guide", FontAwesomeIcon.QuestionCircle, "설정 안내"),
        new("##collectables_vulcan", FontAwesomeIcon.Hammer, "Vulcan 열기"),
        new("##collectables_vendor_lists", FontAwesomeIcon.ShoppingCart, "상인 구매 목록 열기"),
    ];

    private static readonly Vector2 DefaultSize = new(760f, 680f);
    private new static readonly WindowSizeConstraints DefaultConstraints = new()
    {
        MinimumSize = new Vector2(420f, 320f),
        MaximumSize = new Vector2(5000f, 5000f),
    };

    private bool _openSetupGuide;

    public CollectablesWindow()
        : base(WindowId, "소장품", DefaultSize, DefaultConstraints)
    {
        RespectCloseHotkey = true;
        AllowPinning = true;
        AllowClickthrough = true;
        IsOpen = false;
    }

    protected override string Title
        => "소장품";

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
                $"소장품 납품 중 오류가 발생해 자동 납품을 비활성화했습니다: {config.AutoTurnInHardFailReason}", M3Severity.Error,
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
        SettingRows.PluginSwitch(AutoTurnInSetting, true, turnInsAvailable || config.AutoTurnInCollectables,
            description: turnInsAvailable ? null : CollectableTurnInRequirements.UnavailableHelpText);
        SettingRows.Switch(BuyAfterCollectSetting);
        SettingRows.Switch(GoHomeWhenIdleSetting, "Vulcan 대기열 납품 후 귀환",
            "소장품 납품으로 대기열이 중단된 경우 제작을 재개하기 전에 귀환합니다.");
        SettingRows.Switch(UseInventoryFullSetting);

        using var sub = M3SubGroup.Begin();
        SettingRows.Number(config.UseInventoryFullThreshold ? InventoryFullSetting : CollectableThresholdSetting);
    }

    private static ConfigSetting<bool> AutoTurnInSetting
        => field ??= ConfigSchema.Get(() => GatherBuddy.Config.CollectableConfig.AutoTurnInCollectables);

    private static ConfigSetting<bool> BuyAfterCollectSetting
        => field ??= ConfigSchema.Get(() => GatherBuddy.Config.CollectableConfig.BuyAfterEachCollect);

    private static ConfigSetting<bool> GoHomeWhenIdleSetting
        => field ??= ConfigSchema.Get(() => GatherBuddy.Config.AutoGatherConfig.GoHomeWhenIdle);

    private static ConfigSetting<bool> UseInventoryFullSetting
        => field ??= ConfigSchema.Get(() => GatherBuddy.Config.CollectableConfig.UseInventoryFullThreshold);

    private static ConfigSetting<int> InventoryFullSetting
        => field ??= ConfigSchema.Get(() => GatherBuddy.Config.CollectableConfig.InventoryFullThreshold);

    private static ConfigSetting<int> CollectableThresholdSetting
        => field ??= ConfigSchema.Get(() => GatherBuddy.Config.CollectableConfig.CollectableInventoryThreshold);

    private static ConfigSetting<int> ReserveScripsSetting
        => field ??= ConfigSchema.Get(() => GatherBuddy.Config.CollectableConfig.ReserveScripAmount);

    private static ConfigSetting<CollectableTurnInRoute?> RouteSetting
        => field ??= ConfigSchema.Get(() => GatherBuddy.Config.CollectableConfig.PreferredTurnInRoute);

    private static void DrawRouteCard(IReadOnlyList<CollectableTurnInRouteOption> routes, CollectableTurnInRouteOption? selectedRoute)
    {
        using var card = M3Card.Begin("collectables_route", "납품 경로", FontAwesomeIcon.Route, M3.AccentFor(2), M3CardStyle.Filled,
            "소장품 납품을 진행할 장소입니다.");

        if (routes.Count == 0)
        {
            var status = CollectableTurnInRouteResolver.HasLookupData
                ? VendorNpcLocationCache.IsInitializing
                    ? "소장품 납품 장소를 불러오는 중입니다."
                    : "현재 이용할 수 있는 소장품 납품 경로가 없습니다."
                : "소장품 납품 경로 데이터를 사용할 수 없습니다.";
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
            ? $"NPC: {selectedRoute.Vendor.Name} · 지역: {selectedRoute.ZoneName} · 출처: {selectedRoute.Location.Source}"
            : "소장품을 납품할 장소를 선택하세요.";
        SettingRows.Row(RouteSetting, (Routes: routes, Index: index), static (ConfigSetting<CollectableTurnInRoute?> _,
            (IReadOnlyList<CollectableTurnInRouteOption> Routes, int Index) state, string label, string? description, bool enabled,
            ref CollectableTurnInRoute? value) =>
        {
            var routes = state.Routes;
            var index = state.Index;
            if (!M3Widgets.RowCombo(label, ref index, routes.Count, i => routes[i].DisplayName, description, search: routes.Count > 8, enabled: enabled)
             || index == state.Index || index < 0 || index >= routes.Count)
            {
                return false;
            }

            value = CollectableTurnInRouteResolver.ToPreference(routes[index]);
            return true;
        }, description: supporting);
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
            "소장품 납품 중 화폐를 사용해 구매할 상인 목록입니다.");

        SettingRows.Number(ReserveScripsSetting);

        if (VendorBuyListManager.Lists.Count == 0)
        {
            M3Text.Draw("상인 구매 목록이 없습니다. 상인 구매 목록 창이나 Vulcan의 상인 페이지에서 만드세요.", M3TextStyle.Muted, true);
            return;
        }

        DrawPurchaseList("채집 구매 목록", "자동 채집 및 채집 수동 납품에 사용합니다.", config.GatheringPurchaseListId,
            id => config.GatheringPurchaseListId = id, selectedGatheringList);
        DrawPurchaseList("제작 구매 목록", "Vulcan 대기열 및 제작 수동 납품에 사용합니다.", config.CraftingPurchaseListId,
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
        if (M3Widgets.RowButton($"활성 상인 목록 사용##{label}_active", "활성 목록 사용",
                active != null ? $"활성 목록: {active.Name}" : "활성화된 상인 목록이 없습니다.", M3ButtonStyle.Text, FontAwesomeIcon.ArrowLeft,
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
        return $"항목 {selectedList.Entries.Count}개 · 현재 인벤토리 기준 대기 {pendingCount}개";
    }

    private static void DrawStatusCard(VendorBuyListDefinition? selectedGatheringList, VendorBuyListDefinition? selectedCraftingList)
    {
        using var card = M3Card.Begin("collectables_status", "인벤토리", FontAwesomeIcon.Box, M3.AccentFor(1));

        CollectableInventoryHelper.InitializeAsync();
        if (!CollectableInventoryHelper.IsTurnInItemMetadataReady)
        {
            M3Text.Draw(CollectableInventoryHelper.IsTurnInItemMetadataLoading
                ? "소장품 아이템 데이터를 불러오는 중입니다."
                : "소장품 아이템 데이터를 사용할 수 없습니다.", M3TextStyle.Muted, true);
        }
        else
        {
            var thresholdState = CollectableInventoryHelper.GetThresholdState(GatherBuddy.Config.CollectableConfig);
            M3Widgets.RowValue("보유 소장품", thresholdState.CollectableCount.ToString());
            M3Widgets.RowValue("인벤토리", $"{thresholdState.UsedSlots} / {thresholdState.TotalSlots}");
        }

        if (!GatherBuddy.Config.CollectableConfig.BuyAfterEachCollect)
        {
            return;
        }

        if (selectedGatheringList == null)
        {
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            M3Widgets.Banner("##collectables_no_gathering_list", "자동 채집 및 채집 수동 납품에 사용할 채집 구매 목록을 선택하세요.",
                M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
        }

        if (selectedCraftingList == null)
        {
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            M3Widgets.Banner("##collectables_no_crafting_list", "Vulcan 및 제작 수동 납품에 사용할 제작 구매 목록을 선택하세요.",
                M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
        }
    }

    private static void DrawSetupGuide()
    {
        using var dialog = M3Dialog.Begin(SetupGuideDialogId, "소장품 설정 안내",
            "Vulcan의 상인 페이지에서 화폐 구매 목록을 만든 다음 여기에 지정하세요. 소장품 납품 후 구매할 항목을 결정하는 데 사용됩니다.",
            FontAwesomeIcon.QuestionCircle, 600f);
        if (!dialog.IsOpen)
        {
            return;
        }

        var width = ImGui.GetContentRegionAvail().X;
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
        GuideStep("1. Vulcan의 상인 페이지에서 구매 목록 만들기",
            "Vulcan을 열고 상인 페이지로 이동한 다음 원하는 화폐 아이템을 검색하고 수량을 설정한 뒤 + 버튼으로 활성 상인 목록에 추가하세요. "
          + "+ 버튼을 우클릭해 새 목록을 만들거나 아이템을 다른 목록에 추가하세요.");
        GuideStep("2. 상인 구매 목록에서 목록 확인",
            "상인 구매 목록을 열어 목록 이름과 목표 수량을 변경하고, 여러 NPC가 판매하는 아이템은 구매할 상인 경로를 확인하세요.");
        GuideStep("3. 소장품 창에서 목록 지정",
            "자동 채집 및 채집 수동 납품에 사용할 채집 구매 목록과 Vulcan 대기열 및 "
          + "제작 수동 납품에 사용할 제작 구매 목록을 선택하세요. '활성 목록 사용'을 누르면 활성 상인 목록이 해당 항목에 복사됩니다.");
        GuideStep("4. 원하는 구매 동작 활성화",
            "'납품 후 상인 구매 목록 실행'을 켜면 소장품 납품 과정에서 화폐를 사용합니다. 화폐 비축량을 설정하면 마지막 화폐까지 모두 사용하지 않도록 여유분을 남깁니다. "
          + "'소장품 자동 납품'을 켜면 자동 채집 및 Vulcan 대기열에서 납품을 자동으로 시작합니다.");
        ImGui.PopTextWrapPos();

        ImGui.Dummy(new Vector2(0f, M3.Space1));
        M3Widgets.Banner("##collectables_guide_plugins",
            "납품 또는 구매 자동화를 사용할 수 없다면 먼저 Allagan Tools 또는 Allagan Item Search를 설치하고 활성화하세요.", M3Severity.Info,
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
