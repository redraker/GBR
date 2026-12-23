using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Windowing;
using GatherBuddy.RebornUI;
using GatherBuddy.Utility;
using GatherBuddy.Vulcan.Vendors;
using Lumina.Excel.Sheets;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public sealed partial class VendorBuyListWindow : M3PanelWindow
{
    private sealed record VendorListNpcOption(VendorNpc Npc, VendorNpcLocation? Location, string ZoneName);
    private readonly record struct VendorCurrencyRequirement(
        uint CurrencyItemId,
        string CurrencyName,
        ushort IconId,
        ulong AvailableAmount,
        ulong RequiredAmount);

    public const string WindowId = "상인 구매 목록###VendorBuyListWindow";
    private const string ListNameDialogId = "상인 구매 목록 이름###VendorBuyListNamePopup";
    private const float HoldToConfirmSeconds = 0.6f;

    private static readonly M3PluginRequirement[] RequiredVendorAutomationPlugins =
    [
        new("InventoryTools", "Allagan Tools"),
        new(VendorAutomationRequirements.AllaganItemSearchInternalName, "Allagan Item Search"),
    ];

    private static readonly M3WindowAction[] VendorWindowActions =
    [
        new("##vendor_open_vulcan", FontAwesomeIcon.Store, "아이템을 추가하려면 Vulcan의 상인 페이지 열기"),
        new("##vendor_open_collectables", FontAwesomeIcon.BoxOpen, "소장품 창 열기"),
    ];

    private static readonly Vector2 DefaultSize = new(980f, 600f);
    private new static readonly WindowSizeConstraints DefaultConstraints = new()
    {
        MinimumSize = new Vector2(560f, 320f),
        MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
    };

    private readonly Dictionary<uint, ushort> _currencyIconIds = [];
    private readonly Dictionary<uint, string> _currencyNames = [];

    private readonly Dictionary<uint, string> _zoneNames = [];
    private Guid? _editingListId;
    private string _listNameInput = string.Empty;
    private bool _focusListNameInput;
    private bool _openListNamePopup;
    private uint _activeTargetInputId;

    public VendorBuyListWindow()
        : base(WindowId, "상인 구매 목록", DefaultSize, DefaultConstraints)
    {
        RespectCloseHotkey = true;
        IsOpen = false;
    }

    protected override string Title
        => "Vendor Buy Lists";

    public void Open()
        => OpenAndRestore();

    public bool OpenCreateListPopup(uint itemId)
    {
        var manager = GatherBuddy.VendorBuyListManager;
        if (manager == null)
        {
            return false;
        }

        var list = manager.CreateList("상인 목록", false);
        if (!manager.TryIncrementTarget(list.Id, itemId, 1, selectList: true, openWindow: false, announce: false))
        {
            GatherBuddy.Log.Warning($"[VendorBuyListWindow] Failed to add item {itemId} to newly created vendor list '{list.Name}'.");
            return false;
        }

        Open();
        if (!manager.IsBusy)
        {
            OpenListNamePopup(list.Id, list.Name);
        }

        return true;
    }

    public bool OpenCreateListPopup(IReadOnlyList<VendorBuyListManager.VendorTargetRequest> requests)
        => OpenCreateListPopup("상인 목록", requests);

    public bool OpenCreateListPopup(string listName, IReadOnlyList<VendorBuyListManager.VendorTargetRequest> requests)
    {
        var manager = GatherBuddy.VendorBuyListManager;
        if (manager == null || requests.Count == 0)
        {
            return false;
        }

        var list = manager.CreateList(listName, false);
        var addedCount = manager.TrySetTargets(list.Id, requests, selectList: true, openWindow: false, announce: false);
        if (addedCount == 0)
        {
            GatherBuddy.Log.Warning(
                $"[VendorBuyListWindow] Failed to add {requests.Count:N0} vendor targets to newly created vendor list '{list.Name}'.");
            return false;
        }

        Open();
        if (!manager.IsBusy)
        {
            OpenListNamePopup(list.Id, list.Name);
        }

        return true;
    }

    public bool OpenCreateListPopup(VendorShopEntry entry, VendorNpc vendor, uint targetQuantity)
    {
        var manager = GatherBuddy.VendorBuyListManager;
        if (manager == null)
        {
            return false;
        }

        var list = manager.CreateList("상인 목록", false);
        if (!manager.TryAddTarget(list.Id, entry, vendor, targetQuantity, selectList: true, openWindow: false, announce: false))
        {
            GatherBuddy.Log.Warning($"[VendorBuyListWindow] Failed to add {entry.ItemName} to newly created vendor list '{list.Name}'.");
            return false;
        }

        Open();
        if (!manager.IsBusy)
        {
            OpenListNamePopup(list.Id, list.Name);
        }

        return true;
    }

    protected override bool BodyScrolls
        => false;

    protected override M3WindowAction[] WindowActions
        => VendorWindowActions;

    protected override void OnWindowAction(int index)
    {
        switch (index)
        {
            case 0:
            GatherBuddy.VulcanWindow?.OpenToVendors();
            break;
            case 1:
            GatherBuddy.CollectablesWindow?.Open();
            break;
        }
    }

    protected override (string Text, Vector4? Color) Status
    {
        get
        {
            var manager = GatherBuddy.VendorBuyListManager;
            if (manager == null)
            {
                return (string.Empty, null);
            }

            if (!string.IsNullOrWhiteSpace(manager.StatusText))
            {
                return (manager.StatusText, manager.IsRunning ? M3.Scheme.Primary : null);
            }

            return (VendorBuyListManager.Lists.Count == 1 ? "목록 1개" : $"목록 {VendorBuyListManager.Lists.Count}개", null);
        }
    }

    protected override void DrawContents()
    {
        var manager = GatherBuddy.VendorBuyListManager;
        if (manager == null)
        {
            return;
        }

        var activeList = VendorBuyListManager.ActiveList;
        if (activeList == null)
        {
            M3Widgets.EmptyState("##vendor_no_lists", "상인 목록이 없습니다", "목록을 만들면 여기에 표시됩니다.", FontAwesomeIcon.ShoppingCart);
            return;
        }

        var avail = ImGui.GetContentRegionAvail();
        var leftWidth = System.Math.Clamp(avail.X * 0.26f, 200f * M3.Scale, 270f * M3.Scale);

        using (var left = M3Panel.Begin("##vendorBuyListLeftPanel", new Vector2(leftWidth, avail.Y), fill: VulcanUiStyle.PanelBackground))
        {
            if (left)
            {
                DrawListSidebar(manager, activeList);
            }
        }

        ImGui.SameLine();
        using (var right = ImRaii.Child("##vendorBuyListRightPanel", new Vector2(0f, avail.Y), false))
        {
            if (right)
            {
                DrawActiveListPanel(manager, activeList);
            }
        }

        DrawListNameDialog(manager);
    }

    private void DrawListSidebar(VendorBuyListManager manager, VendorBuyListDefinition activeList)
    {
        var canModifyLists = manager.CanModifyLists;
        var width = ImGui.GetContentRegionAvail().X;

        M3Widgets.SectionLabel($"목록 · {VendorBuyListManager.Lists.Count}개");
        if (M3Widgets.Button("##vendor_new_list", "새 목록", M3ButtonStyle.Tonal, FontAwesomeIcon.Plus, width, canModifyLists,
                canModifyLists ? null : "실행 중인 목록이 완료될 때까지 기다리세요."))
        {
            var list = manager.CreateList("상인 목록");
            OpenListNamePopup(list.Id, list.Name);
        }

        if (M3Widgets.Button("##vendor_teamcraft_import", "TeamCraft 가져오기", M3ButtonStyle.Text, FontAwesomeIcon.FileImport, width, canModifyLists,
                canModifyLists ? "TeamCraft 목록의 '상인' 항목을 가져옵니다." : "실행 중인 목록이 완료될 때까지 기다리세요."))
        {
            OpenTeamCraftImportWindow(manager);
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
        using var scroll = ImRaii.Child("##vendorBuyListSelectorScroll", new Vector2(-1f, 0f), false);
        if (!scroll)
        {
            return;
        }

        foreach (var list in VendorBuyListManager.GetListsByCreation(false))
        {
            DrawListSidebarEntry(manager, list, activeList.Id == list.Id, canModifyLists);
        }
    }

    private static void DrawListSidebarEntry(VendorBuyListManager manager, VendorBuyListDefinition list, bool isSelected, bool canModifyLists)
    {
        var s = M3.Scheme;
        var scale = M3.Scale;
        var pendingCount = VendorBuyListManager.GetPendingEntryCount(list);
        var running = manager.IsRunning && manager.RunningListId == list.Id;
        var summary = $"항목 {list.Entries.Count}개";
        if (pendingCount > 0)
        {
            summary += $" · 대기 {pendingCount}개";
        }

        if (running)
        {
            summary += " · 실행 중";
        }

        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var padding = new Vector2(12f, 6f) * scale;
        float summaryHeight;
        using (ImRaii.PushFont(M3.LabelSmall))
        {
            summaryHeight = ImGui.GetTextLineHeight();
        }

        var height = padding.Y * 2f + ImGui.GetTextLineHeight() + 2f * scale + summaryHeight;
        var pressed = ImGui.InvisibleButton($"##vendorBuyList_{list.Id}", new Vector2(width, height)) && canModifyLists;
        var hovered = canModifyLists && ImGui.IsItemHovered();
        var held = canModifyLists && ImGui.IsItemActive();
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var drawList = ImGui.GetWindowDrawList();
        var dim = canModifyLists || isSelected ? 1f : M3.DisabledContent;

        if (isSelected)
        {
            drawList.AddRectFilled(min, max, M3.U32(s.SecondaryContainer, 0.9f), M3.ShapeMedium);
        }

        if (hovered || held)
        {
            drawList.AddRectFilled(min, max, M3.U32(s.OnSurface, held ? M3.StatePressed : M3.StateHover), M3.ShapeMedium);
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        }

        var textWidth = MathF.Max(1f, width - padding.X * 2f);
        var name = M3Navigation.Truncate(list.Name, textWidth);
        drawList.AddText(min + padding, M3.TextU32(isSelected ? s.OnSecondaryContainer : s.OnSurface, dim), name);
        using (ImRaii.PushFont(M3.LabelSmall))
        {
            var summaryColor = running ? s.Primary : isSelected ? M3.Alpha(s.OnSecondaryContainer, 0.8f) : s.OnSurfaceVariant;
            drawList.AddText(new Vector2(min.X + padding.X, min.Y + padding.Y + ImGui.GetTextLineHeight() + 2f * scale),
                M3.TextU32(summaryColor, dim), M3Navigation.Truncate(summary, textWidth));
        }

        if (ImGui.IsItemHovered() && name != list.Name)
        {
            M3Tooltip.Show(list.Name);
        }

        if (pressed)
        {
            manager.SetActiveList(list.Id);
        }

        ImGui.Dummy(new Vector2(0f, 2f * scale));
    }

    private void DrawActiveListPanel(VendorBuyListManager manager, VendorBuyListDefinition activeList)
    {
        var entries = new List<VendorBuyListEntry>(VendorBuyListManager.Entries);
        var pending = VendorBuyListManager.GetPendingEntryCount();
        var currencyRequirements = BuildCurrencyRequirements(entries, manager);
        var vendorAutomationAvailable = VendorAutomationRequirements.IsAvailable;

        DrawActiveListHeader(manager, activeList, entries.Count, pending);

        if (!vendorAutomationAvailable)
        {
            M3Widgets.Banner("##vendor_automation_unavailable",
                $"{VendorAutomationRequirements.UnavailableStatusText} {VendorAutomationRequirements.UnavailableHelpText}", M3Severity.Warning,
                FontAwesomeIcon.ExclamationTriangle);
            ImGui.Dummy(new Vector2(0f, M3.Space1));
        }

        DrawRunControls(manager, entries.Count, pending, vendorAutomationAvailable);

        if (entries.Count == 0)
        {
            ImGui.Dummy(new Vector2(0f, M3.Space3));
            if (M3Widgets.EmptyState("##vendor_list_empty", "이 목록은 비어 있습니다",
                    "Vulcan의 상인 페이지, 재료 창 또는 TeamCraft 가져오기를 통해 지원되는 상인 아이템을 추가합니다.", FontAwesomeIcon.ShoppingCart,
                    "Vulcan 상인 페이지 열기"))
            {
                GatherBuddy.VulcanWindow?.OpenToVendors();
            }

            return;
        }

        DrawCurrencyRequirementSummary(currencyRequirements);
        M3Widgets.SectionLabel("항목");
        DrawEntryTable(entries, manager);
    }

    private void DrawActiveListHeader(VendorBuyListManager manager, VendorBuyListDefinition activeList, int entryCount, int pending)
    {
        var s = M3.Scheme;
        var canModifyLists = !manager.IsBusy;
        var renameSize = M3Widgets.IconButtonSize;
        var deleteWidth = M3Widgets.ButtonWidth(FontAwesomeIcon.Trash, "삭제");
        var gap = M3.Space1;
        var width = ImGui.GetContentRegionAvail().X;
        var origin = ImGui.GetCursorScreenPos();
        var controlsWidth = renameSize + gap + deleteWidth;
        var textWidth = MathF.Max(32f * M3.Scale, width - controlsWidth - M3.Space2);

        float titleHeight;
        string title;
        using (ImRaii.PushFont(M3.TitleLarge))
        {
            title = M3Navigation.Truncate(activeList.Name, textWidth);
            titleHeight = ImGui.CalcTextSize(title).Y;
        }

        var summary = $"항목 {entryCount}개 · 대기 {pending}개";
        var height = MathF.Max(M3Widgets.ButtonHeight, titleHeight + 2f * M3.Scale + ImGui.GetTextLineHeight());
        var drawList = ImGui.GetWindowDrawList();
        var textTop = origin.Y + (height - titleHeight - 2f * M3.Scale - ImGui.GetTextLineHeight()) * 0.5f;
        using (ImRaii.PushFont(M3.TitleLarge))
        {
            drawList.AddText(new Vector2(origin.X, textTop), M3.TextU32(s.OnSurface), title);
        }

        drawList.AddText(new Vector2(origin.X, textTop + titleHeight + 2f * M3.Scale), M3.TextU32(s.OnSurfaceVariant), summary);

        var controlsX = origin.X + width - controlsWidth;
        ImGui.SetCursorScreenPos(new Vector2(controlsX, origin.Y + (height - renameSize) * 0.5f));
        if (M3Widgets.IconButton("##vendor_rename_list", FontAwesomeIcon.Pen, "목록 이름 변경", enabled: canModifyLists))
        {
            OpenListNamePopup(activeList.Id, activeList.Name);
        }

        ImGui.SetCursorScreenPos(new Vector2(controlsX + renameSize + gap, origin.Y + (height - M3Widgets.ButtonHeight) * 0.5f));
        var canDelete = canModifyLists && VendorBuyListManager.Lists.Count > 0;
        if (M3Widgets.HoldButton("##vendor_delete_list", "삭제", HoldToConfirmSeconds, M3ButtonStyle.Danger, FontAwesomeIcon.Trash, deleteWidth, canDelete,
                "길게 눌러 이 목록을 삭제합니다. 마지막 목록을 삭제하면 빈 기본 목록이 자동으로 생성됩니다."))
        {
            manager.DeleteList(activeList.Id);
        }

        ImGui.SetCursorScreenPos(new Vector2(origin.X, origin.Y + height));
        ImGui.Dummy(new Vector2(width, M3.Space2));
    }

    private static void DrawRunControls(VendorBuyListManager manager, int entryCount, int pending, bool vendorAutomationAvailable)
    {
        if (!manager.IsRunning)
        {
            var canStart = entryCount > 0 && pending > 0 && !manager.IsBusy && vendorAutomationAvailable;
            var tooltip = !vendorAutomationAvailable ? VendorAutomationRequirements.UnavailableHelpText
                : pending == 0 ? "현재 이 목록에서 구매할 아이템이 없습니다."
                : "활성 상인 목록을 실행합니다.";
            if (M3Widgets.Button("##vendor_start", "목록 시작", M3ButtonStyle.Filled, FontAwesomeIcon.Play, enabled: canStart, tooltip: tooltip)
             && vendorAutomationAvailable)
            {
                manager.Start();
            }
        }
        else if (M3Widgets.Button("##vendor_stop", "중지", M3ButtonStyle.Danger, FontAwesomeIcon.Stop))
        {
            manager.Stop();
        }

        ImGui.SameLine();
        if (M3Widgets.HoldButton("##vendor_clear", "목록 비우기", HoldToConfirmSeconds, M3ButtonStyle.Outlined, FontAwesomeIcon.Eraser,
                enabled: entryCount > 0 && !manager.IsBusy, tooltip: "길게 눌러 이 목록의 모든 항목을 제거합니다."))
        {
            manager.Clear();
        }

        ImGui.SameLine();
        var pillHeight = M3Widgets.PluginPillSize(RequiredVendorAutomationPlugins, true).Y;
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + MathF.Max(0f, (M3Widgets.ButtonHeight - pillHeight) * 0.5f));
        M3Widgets.PluginPill("##vendor_plugins", RequiredVendorAutomationPlugins, true);
        ImGui.Dummy(new Vector2(0f, M3.Space1));
    }

    private List<VendorCurrencyRequirement> BuildCurrencyRequirements(IReadOnlyList<VendorBuyListEntry> entries, VendorBuyListManager manager)
    {
        var requirements = new Dictionary<uint, VendorCurrencyRequirement>();
        foreach (var entry in entries)
        {
            var remainingQuantity = VendorBuyListManager.GetRemainingQuantity(entry);
            if (remainingQuantity == 0 || entry.Cost == 0)
            {
                continue;
            }

            var currencyItemId = entry.CurrencyItemId;
            var currencyName = GetCurrencyName(currencyItemId, entry.CurrencyName);
            var currencyGroup = VendorShopResolver.GetCurrencyGroup(entry.ShopType, currencyItemId);
            var availability = VendorCurrencyAvailabilityResolver.Resolve(currencyGroup, currencyItemId, currencyName);
            var iconId = GetCurrencyIconId(currencyItemId);
            var requiredAmount = (ulong)remainingQuantity * entry.Cost;
            if (requirements.TryGetValue(currencyItemId, out var existing))
            {
                requirements[currencyItemId] = existing with
                {
                    RequiredAmount = existing.RequiredAmount + requiredAmount,
                    CurrencyName = string.IsNullOrWhiteSpace(existing.CurrencyName) ? availability.CurrencyName : existing.CurrencyName,
                    IconId = existing.IconId != 0 ? existing.IconId : iconId,
                    AvailableAmount = existing.AvailableAmount != 0 ? existing.AvailableAmount : availability.AvailableAmount,
                };
                continue;
            }

            requirements.Add(currencyItemId, new VendorCurrencyRequirement(
                currencyItemId,
                availability.CurrencyName,
                iconId,
                availability.AvailableAmount,
                requiredAmount));
        }

        var sortedRequirements = new List<VendorCurrencyRequirement>(requirements.Values);
        sortedRequirements.Sort(static (lhs, rhs) =>
        {
            var order = StringComparer.OrdinalIgnoreCase.Compare(lhs.CurrencyName, rhs.CurrencyName);
            return order != 0 ? order : lhs.CurrencyItemId.CompareTo(rhs.CurrencyItemId);
        });
        return sortedRequirements;
    }

    private static void DrawCurrencyRequirementSummary(IReadOnlyList<VendorCurrencyRequirement> requirements)
    {
        M3Widgets.SectionLabel("화폐 · 보유 / 필요");
        if (requirements.Count == 0)
        {
            M3Text.Draw("필요한 화폐가 없습니다.", M3TextStyle.Muted);
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            return;
        }

        var flow = new M3Flow(M3.Space2);
        foreach (var requirement in requirements)
        {
            flow.Next(CurrencyChipWidth(requirement));
            DrawCurrencyChip(requirement);
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
    }

    private static float CurrencyIconSize
        => MathF.Max(18f * M3.Scale, ImGui.GetTextLineHeight());

    private static string CurrencyChipText(VendorCurrencyRequirement requirement)
        => $"{requirement.AvailableAmount:N0} / {requirement.RequiredAmount:N0}";

    private static float CurrencyChipWidth(VendorCurrencyRequirement requirement)
    {
        var scale = M3.Scale;
        var icon = requirement.IconId != 0 ? CurrencyIconSize + 6f * scale : 0f;
        return 12f * scale + icon + ImGui.CalcTextSize(CurrencyChipText(requirement)).X + 12f * scale;
    }

    private static void DrawCurrencyChip(VendorCurrencyRequirement requirement)
    {
        var s = M3.Scheme;
        var scale = M3.Scale;
        var enough = requirement.AvailableAmount >= requirement.RequiredAmount;
        var tone = enough ? M3.Severity(M3Severity.Success) : M3.Severity(M3Severity.Error);
        var iconSize = CurrencyIconSize;
        var height = iconSize + 8f * scale;
        var size = new Vector2(CurrencyChipWidth(requirement), height);

        ImGui.Dummy(size);
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(min, max, M3.U32(tone, 0.12f), height * 0.5f);
        drawList.AddRect(min, max, M3.U32(tone, 0.45f), height * 0.5f, ImDrawFlags.None, 1f * scale);

        var x = min.X + 12f * scale;
        if (requirement.IconId != 0)
        {
            var icon = Icons.DefaultStorage.TextureProvider.GetFromGameIcon(new GameIconLookup(requirement.IconId));
            if (icon.TryGetWrap(out var wrap, out _))
            {
                M3Draw.Texture(drawList, wrap, new Vector2(x, min.Y + (height - iconSize) * 0.5f), iconSize);
            }

            x += iconSize + 6f * scale;
        }

        var text = CurrencyChipText(requirement);
        var textSize = ImGui.CalcTextSize(text);
        drawList.AddText(new Vector2(x, min.Y + (height - textSize.Y) * 0.5f), M3.TextU32(s.OnSurface), text);

        if (ImGui.IsItemHovered())
        {
            M3Tooltip.Show($"{requirement.CurrencyName}\n보유: {requirement.AvailableAmount:N0}\n필요: {requirement.RequiredAmount:N0}"
              + (enough ? string.Empty : $"\n부족: {requirement.RequiredAmount - requirement.AvailableAmount:N0}"));
        }
    }

    private readonly record struct VendorBuyListColumnVis(bool Cost, bool Want, bool Have, bool Need, bool Vendor, bool Location);

    private void DrawEntryTable(List<VendorBuyListEntry> entries, VendorBuyListManager manager)
    {
        const string colTableKey = "VendorBuyList";
        var colCost = TableColumnVisibility.IsVisible(colTableKey, "Cost");
        var colWant = TableColumnVisibility.IsVisible(colTableKey, "Want");
        var colHave = TableColumnVisibility.IsVisible(colTableKey, "Have");
        var colNeed = TableColumnVisibility.IsVisible(colTableKey, "Need");
        var colVendor = TableColumnVisibility.IsVisible(colTableKey, "Vendor");
        var colLoc = TableColumnVisibility.IsVisible(colTableKey, "Location");
        var colVis = new VendorBuyListColumnVis(colCost, colWant, colHave, colNeed, colVendor, colLoc);

        var colCount = 2
                     + (colCost ? 1 : 0)
                     + (colWant ? 1 : 0)
                     + (colHave ? 1 : 0)
                     + (colNeed ? 1 : 0)
                     + (colVendor ? 1 : 0)
                     + (colLoc ? 1 : 0);

        const ImGuiTableFlags tableFlags = ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.ScrollY | ImGuiTableFlags.ScrollX
                                         | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit;
        using var panel = VulcanUiStyle.PushTheme();
        var iconSize = VulcanUiScaling.Scaled(20f);
        var pad = 12f * M3.Scale;
        var itemWidth = MathF.Ceiling(ImGui.CalcTextSize("아이템").X) + pad;
        var costWidth = MathF.Ceiling(ImGui.CalcTextSize("가격").X) + iconSize + pad;
        var wantWidth = MathF.Max(MathF.Ceiling(ImGui.CalcTextSize("목표").X), M3Widgets.NumberFieldWidth(true));
        var haveWidth = MathF.Ceiling(ImGui.CalcTextSize("보유").X) + pad;
        var needWidth = MathF.Max(MathF.Ceiling(ImGui.CalcTextSize("필요").X), MathF.Ceiling(ImGui.CalcTextSize("비활성").X)) + pad;
        var vendorWidth = MathF.Ceiling(ImGui.CalcTextSize("상인").X) + 38f * M3.Scale;
        var locationWidth = MathF.Ceiling(ImGui.CalcTextSize("위치").X) + pad;
        var currentCounts = new int[entries.Count];
        var remainings = new uint[entries.Count];
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            itemWidth = MathF.Max(itemWidth, iconSize + M3.Space2 + MathF.Ceiling(ImGui.CalcTextSize(entry.ItemName).X) + pad);
            costWidth = MathF.Max(costWidth, iconSize + M3.Space1 + MathF.Ceiling(ImGui.CalcTextSize($"{entry.Cost:N0}").X) + pad);
            var targetCount = entry.TargetQuantity > int.MaxValue ? int.MaxValue : (int)entry.TargetQuantity;
            wantWidth = MathF.Max(wantWidth, M3Widgets.NumberFieldWidth(targetCount.ToString(CultureInfo.InvariantCulture), true));
            var currentCount = System.Math.Max(0, VendorBuyListManager.GetCurrentInventoryAndArmoryCount(entry.ItemId));
            currentCounts[i] = currentCount;
            haveWidth = MathF.Max(haveWidth, MathF.Ceiling(ImGui.CalcTextSize($"{currentCount:N0}").X) + pad);
            var remaining = VendorBuyListManager.GetRemainingQuantity(entry);
            remainings[i] = remaining;
            if (entry.Enabled && remaining > 0)
            {
                needWidth = MathF.Max(needWidth, MathF.Ceiling(ImGui.CalcTextSize($"{remaining:N0}").X) + pad);
            }

            if (!string.IsNullOrEmpty(entry.VendorNpcName))
            {
                vendorWidth = MathF.Max(vendorWidth, MathF.Ceiling(ImGui.CalcTextSize(entry.VendorNpcName).X) + 38f * M3.Scale);
            }

            if (entry.VendorNpcId != 0 && VendorNpcLocationCache.TryGetFirstLocation(entry.VendorNpcId) is { } loc)
            {
                locationWidth = MathF.Max(locationWidth, MathF.Ceiling(ImGui.CalcTextSize(GetZoneName(loc)).X) + pad);
            }
        }

        wantWidth = MathF.Ceiling(Ui.ActiveNumberFieldWidth(ref _activeTargetInputId, wantWidth, true));

        var tableMinX = ImGui.GetCursorScreenPos().X;
        var tableMaxX = tableMinX + ImGui.GetContentRegionAvail().X;
        if (!ImGui.BeginTable("##vendorBuyListTable", colCount, tableFlags, new Vector2(-1, -1)))
        {
            return;
        }

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("아이템", ImGuiTableColumnFlags.WidthFixed, itemWidth);
        if (colCost)
        {
            ImGui.TableSetupColumn("가격", ImGuiTableColumnFlags.WidthFixed, costWidth);
        }

        if (colWant)
        {
            ImGui.TableSetupColumn("목표", ImGuiTableColumnFlags.WidthFixed, wantWidth);
        }

        if (colHave)
        {
            ImGui.TableSetupColumn("보유", ImGuiTableColumnFlags.WidthFixed, haveWidth);
        }

        if (colNeed)
        {
            ImGui.TableSetupColumn("필요", ImGuiTableColumnFlags.WidthFixed, needWidth);
        }

        if (colVendor)
        {
            ImGui.TableSetupColumn("상인", ImGuiTableColumnFlags.WidthFixed, vendorWidth);
        }

        if (colLoc)
        {
            ImGui.TableSetupColumn("위치", ImGuiTableColumnFlags.WidthFixed, locationWidth);
        }

        ImGui.TableSetupColumn("##remove", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight() + VulcanUiScaling.Scaled(8f));
        var headerMinY = ImGui.GetCursorScreenPos().Y;
        ImGui.TableHeadersRow();
        var headerMaxY = MathF.Max(ImGui.GetCursorScreenPos().Y, headerMinY + ImGui.GetFrameHeight());
        TableColumnVisibility.CheckHeaderRightClick(tableMinX, tableMaxX, headerMinY, headerMaxY);

        var iconVec = new Vector2(iconSize, iconSize);
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(entries.Count);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                DrawEntryRow(entries[i], manager, iconVec, iconSize, currentCounts[i], remainings[i], costWidth, wantWidth, haveWidth, needWidth, colVis);
            }
        }

        clipper.End();
        clipper.Destroy();

        TableColumnVisibility.DrawPopup(colTableKey,
        [
            ("Cost", "Cost"),
            ("Want", "Want"),
            ("Have", "Have"),
            ("Need", "Need"),
            ("Vendor", "Vendor"),
            ("Location", "Location"),
        ]);

        ImGui.EndTable();
    }

    private void OpenListNamePopup(Guid listId, string currentName)
    {
        _editingListId = listId;
        _listNameInput = currentName;
        _focusListNameInput = true;
        _openListNamePopup = true;
    }

    private void DrawListNameDialog(VendorBuyListManager manager)
    {
        if (_openListNamePopup)
        {
            M3Dialog.Open(ListNameDialogId);
            _openListNamePopup = false;
        }

        if (!ImGui.IsPopupOpen(ListNameDialogId))
        {
            _editingListId = null;
            return;
        }

        using var dialog = M3Dialog.Begin(ListNameDialogId, "목록 이름", "Enter 또는 저장을 눌러 적용하세요.", FontAwesomeIcon.None, 380f);
        if (!dialog.IsOpen)
        {
            return;
        }

        if (_focusListNameInput)
        {
            ImGui.SetKeyboardFocusHere();
            _focusListNameInput = false;
        }

        var submitted = Ui.TextField("##vendorBuyListNameInput", "목록 이름", ref _listNameInput, ImGui.GetContentRegionAvail().X, 128).SubmittedWithEnter;

        var pressed = M3Dialog.Actions(
        [
            new M3DialogAction("취소"),
            new M3DialogAction("저장", M3ButtonStyle.Filled, FontAwesomeIcon.Check),
        ]);

        if (submitted || pressed == 1)
        {
            if (_editingListId.HasValue)
            {
                manager.RenameList(_editingListId.Value, _listNameInput);
            }

            _editingListId = null;
            if (submitted)
            {
                ImGui.CloseCurrentPopup();
            }
        }
        else if (pressed == 0)
        {
            _editingListId = null;
        }
    }

    private void DrawEntryRow(VendorBuyListEntry entry, VendorBuyListManager manager, Vector2 iconVec, float iconSize, int currentCount, uint remaining,
        float costWidth, float wantWidth, float haveWidth, float needWidth, VendorBuyListColumnVis vis)
    {
        var s = M3.Scheme;
        var success = M3.Severity(M3Severity.Success);
        VendorBuyListManager.TryResolveLiveEntry(entry, out var liveEntry, out var resolvedVendor, out _);
        var vendorOptions = BuildVendorOptions(liveEntry);
        var selectedVendor = GetSelectedVendorOption(vendorOptions, resolvedVendor);
        var isActive = manager.ActiveEntryId == entry.Id;
        var isEnabled = entry.Enabled;
        var targetCount = entry.TargetQuantity > int.MaxValue ? int.MaxValue : (int)entry.TargetQuantity;

        var rowHeight = M3Widgets.NumberFieldHeight;
        ImGui.TableNextRow();
        if (isActive)
        {
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, M3.U32(s.Primary, 0.16f));
        }

        ImGui.TableNextColumn();
        var row = new Ui.Row(rowHeight);
        row.Place(M3Widgets.CheckboxHitSize().Y);
        if (M3Widgets.Checkbox($"##vendorBuyListEnabled_{entry.Id}", ref isEnabled, !(isActive || manager.IsBusy)))
        {
            manager.SetEntryEnabled(entry.Id, isEnabled);
        }

        M3Tooltip.Hovered(isEnabled ? "활성화됨. 클릭하면 이 항목을 건너뜁니다." : "건너뜀. 클릭하면 다시 구매합니다.");

        row.Next(iconSize, VulcanUiScaling.Scaled(4f));
        var icon = Icons.DefaultStorage.TextureProvider.GetFromGameIcon(new GameIconLookup(entry.IconId));
        if (icon.TryGetWrap(out var wrap, out _))
        {
            RebornUI.Ui.GameIcon(wrap, iconVec);
        }
        else
        {
            ImGui.Dummy(iconVec);
        }

        row.Next(rowHeight, VulcanUiScaling.Scaled(4f));
        var nameColor = isActive ? s.Primary : !entry.Enabled ? M3.Alpha(s.OnSurfaceVariant, 0.7f) : s.OnSurface;
        Ui.RowText(entry.ItemName, rowHeight, nameColor);

        M3Tooltip.Hovered(isActive ? $"{entry.ItemName}\n지금 구매합니다." : entry.ItemName);

        if (vis.Cost)
        {
            ImGui.TableNextColumn();
            Ui.RowTextFixed($"{entry.Cost:N0}", costWidth, rowHeight);
        }

        if (vis.Want)
        {
            ImGui.TableNextColumn();
            var prevActiveId = ImGuiP.GetActiveID();
            if (M3Widgets.NumberField($"##vendorBuyListTarget_{entry.Id}", ref targetCount, wantWidth, 1, 1, 99999,
                    enabled: !(isActive || manager.IsBusy)))
            {
                manager.UpdateTargetQuantity(entry.Id, (uint)System.Math.Max(1, targetCount));
            }

            Ui.TrackActiveInput(ref _activeTargetInputId, prevActiveId);
        }

        if (vis.Have)
        {
            ImGui.TableNextColumn();
            Ui.RowTextFixed($"{currentCount:N0}", haveWidth, rowHeight);
        }

        if (vis.Need)
        {
            ImGui.TableNextColumn();
            if (!entry.Enabled)
            {
                Ui.RowTextFixed("Off", needWidth, rowHeight, M3TextStyle.Faint);
            }
            else if (remaining > 0)
            {
                Ui.RowTextFixed($"{remaining:N0}", needWidth, rowHeight, success);
            }
            else
            {
                Ui.RowTextFixed("0", needWidth, rowHeight, M3TextStyle.Faint);
            }
        }

        if (vis.Vendor)
        {
            ImGui.TableNextColumn();
            selectedVendor = DrawEntryVendorCell(entry, manager, isActive, vendorOptions, selectedVendor, rowHeight);
        }
        else
        {
            selectedVendor ??= vendorOptions.Count > 0 ? vendorOptions[0] : null;
        }

        if (vis.Location)
        {
            ImGui.TableNextColumn();
            if (selectedVendor?.Location == null)
            {
                Ui.RowText("알 수 없음", rowHeight, M3TextStyle.Faint);
            }
            else
            {
                var here = Dalamud.ClientState.TerritoryType == selectedVendor.Location.TerritoryId;
                Ui.RowText(selectedVendor.ZoneName, rowHeight, here ? success : s.OnSurface);
                M3Tooltip.Hovered(here ? $"{selectedVendor.ZoneName}\n현재 이 지역에 있습니다." : selectedVendor.ZoneName);
            }
        }

        ImGui.TableNextColumn();
        Ui.CenterInRow(rowHeight, ImGui.GetFrameHeight());
        if (M3Widgets.IconButton($"##vendorBuyListRemove_{entry.Id}", FontAwesomeIcon.Trash, "목록에서 제거", diameter: ImGui.GetFrameHeight(),
                enabled: !isActive && !manager.IsBusy))
        {
            manager.RemoveEntry(entry.Id);
        }
    }

    private List<VendorListNpcOption> BuildVendorOptions(VendorShopEntry? liveEntry)
    {
        var options = new List<VendorListNpcOption>();
        if (liveEntry == null)
        {
            return options;
        }

        var locationCacheReady = VendorNpcLocationCache.IsInitialized;
        var selectableNpcs = VendorDevExclusions.GetSelectableNpcs(liveEntry.Npcs, "상인 구매 목록을 만드는 중", liveEntry.ItemName);
        foreach (var npc in selectableNpcs)
        {
            var location = VendorNpcLocationCache.TryGetFirstLocation(npc.NpcId);
            if (locationCacheReady && location == null)
            {
                continue;
            }

            options.Add(new VendorListNpcOption(
                npc,
                location,
                location != null ? GetZoneName(location) : string.Empty));
        }

        return options;
    }

    private static VendorListNpcOption? FindVendorOption(IReadOnlyList<VendorListNpcOption> vendorOptions, Predicate<VendorListNpcOption> match)
    {
        for (var i = 0; i < vendorOptions.Count; i++)
        {
            if (match(vendorOptions[i]))
            {
                return vendorOptions[i];
            }
        }

        return null;
    }

    private static bool HasMultipleVendorOptions(IReadOnlyList<VendorListNpcOption> vendorOptions, VendorListNpcOption option, bool matchZone)
    {
        var matches = 0;
        for (var i = 0; i < vendorOptions.Count; i++)
        {
            var other = vendorOptions[i];
            if (other.Npc.Name.Equals(option.Npc.Name, StringComparison.OrdinalIgnoreCase)
             && (!matchZone || string.Equals(other.ZoneName, option.ZoneName, StringComparison.OrdinalIgnoreCase))
             && ++matches > 1)
            {
                return true;
            }
        }

        return false;
    }

    private static VendorListNpcOption? GetSelectedVendorOption(IReadOnlyList<VendorListNpcOption> vendorOptions, VendorNpc? resolvedVendor)
    {
        if (vendorOptions.Count == 0)
        {
            return null;
        }

        if (resolvedVendor != null)
        {
            var selectedVendor = FindVendorOption(vendorOptions, option => VendorPreferenceHelper.MatchesVendor(option.Npc, resolvedVendor))
                ?? FindVendorOption(vendorOptions, option => option.Npc.NpcId == resolvedVendor.NpcId && option.Npc.MenuShopType == resolvedVendor.MenuShopType && option.Npc.ShopId == resolvedVendor.ShopId)
                ?? FindVendorOption(vendorOptions, option => option.Npc.NpcId == resolvedVendor.NpcId && option.Npc.MenuShopType == resolvedVendor.MenuShopType)
                ?? FindVendorOption(vendorOptions, option => option.Npc.NpcId == resolvedVendor.NpcId);
            if (selectedVendor != null)
            {
                return selectedVendor;
            }
        }

        return vendorOptions[0];
    }

    private static VendorListNpcOption? DrawEntryVendorCell(VendorBuyListEntry entry, VendorBuyListManager manager, bool isActive,
        IReadOnlyList<VendorListNpcOption> vendorOptions, VendorListNpcOption? selectedVendor, float rowHeight)
    {
        if (vendorOptions.Count == 0)
        {
            Ui.RowText(entry.VendorNpcName, rowHeight, M3TextStyle.Faint);
            M3Tooltip.Hovered(entry.VendorNpcName);
            return null;
        }

        selectedVendor ??= vendorOptions[0];
        if (vendorOptions.Count == 1)
        {
            var label = GetVendorNpcDisplayLabel(vendorOptions, selectedVendor);
            Ui.RowText(label, rowHeight);
            M3Tooltip.Hovered(label);
            return selectedVendor;
        }

        Ui.CenterInRow(rowHeight, M3Widgets.ComboHeight);
        var selectedLabel = GetVendorNpcDisplayLabel(vendorOptions, selectedVendor);
        var current = selectedVendor;
        var index = vendorOptions.IndexOf(o => VendorPreferenceHelper.MatchesVendor(o.Npc, current.Npc));
        if (M3Widgets.Combo($"##vendorBuyListVendor_{entry.Id}", ref index, vendorOptions.Count, i => GetVendorNpcDisplayLabel(vendorOptions, vendorOptions[i]),
                ImGui.GetContentRegionAvail().X, selectedLabel, enabled: !(isActive || manager.IsBusy),
                tooltip: $"{selectedLabel}\n상인 {vendorOptions.Count}명이 판매합니다. 구매할 상인을 선택하세요.")
         && index >= 0
         && manager.UpdateEntryVendor(entry.Id, vendorOptions[index].Npc))
        {
            selectedVendor = vendorOptions[index];
        }

        return selectedVendor;
    }

    private static string GetVendorNpcDisplayLabel(IReadOnlyList<VendorListNpcOption> vendorOptions, VendorListNpcOption option)
    {
        var duplicateRoute = HasMultipleVendorOptions(vendorOptions, option, true);
        if (duplicateRoute)
        {
            var routeLabel = GetVendorRouteLabel(option.Npc);
            if (!string.IsNullOrWhiteSpace(option.ZoneName) && !string.IsNullOrWhiteSpace(routeLabel))
            {
                return $"{option.Npc.Name} ({option.ZoneName} · {routeLabel})";
            }

            if (!string.IsNullOrWhiteSpace(option.ZoneName))
            {
                return $"{option.Npc.Name} ({option.ZoneName})";
            }

            if (!string.IsNullOrWhiteSpace(routeLabel))
            {
                return $"{option.Npc.Name} [{routeLabel}]";
            }

            return $"{option.Npc.Name} [{option.Npc.NpcId}]";
        }

        var duplicateName = HasMultipleVendorOptions(vendorOptions, option, false);
        if (!duplicateName)
        {
            return option.Npc.Name;
        }

        if (!string.IsNullOrWhiteSpace(option.ZoneName))
        {
            return $"{option.Npc.Name} ({option.ZoneName})";
        }

        return $"{option.Npc.Name} [{option.Npc.NpcId}]";
    }

    private static string GetVendorRouteLabel(VendorNpc npc)
    {
        var routeParts = new List<string>();
        if (npc.GcRankIndex >= 0)
        {
            routeParts.Add($"계급 {npc.GcRankIndex + 1}");
        }

        if (npc.GcCategoryIndex >= 0)
        {
            routeParts.Add($"분류 {npc.GcCategoryIndex + 1}");
        }

        if (npc.InclusionPageIndex >= 0)
        {
            routeParts.Add($"페이지 {npc.InclusionPageIndex + 1}");
        }

        if (npc.InclusionSubPageIndex > 0)
        {
            routeParts.Add($"탭 {npc.InclusionSubPageIndex}");
        }

        if (routeParts.Count == 0 && npc.SourceShopId != 0)
        {
            routeParts.Add($"경로 {npc.SourceShopId}");
        }

        return string.Join(" / ", routeParts);
    }

    private string GetZoneName(VendorNpcLocation location)
    {
        if (_zoneNames.TryGetValue(location.TerritoryId, out var zoneName))
        {
            return zoneName;
        }

        var territorySheet = Dalamud.GameData.GetExcelSheet<TerritoryType>();
        if (territorySheet == null || !territorySheet.TryGetRow(location.TerritoryId, out var territory))
        {
            return _zoneNames[location.TerritoryId] = $"지역 {location.TerritoryId}";
        }

        zoneName = territory.PlaceName.RowId != 0
            ? territory.PlaceName.Value.Name.ToString()
            : $"지역 {location.TerritoryId}";
        _zoneNames[location.TerritoryId] = zoneName;
        return zoneName;
    }

    private ushort GetCurrencyIconId(uint currencyItemId)
    {
        if (_currencyIconIds.TryGetValue(currencyItemId, out var iconId))
        {
            return iconId;
        }

        var itemSheet = Dalamud.GameData.GetExcelSheet<Item>();
        iconId = currencyItemId != 0 && itemSheet != null && itemSheet.TryGetRow(currencyItemId, out var item)
            ? (ushort)item.Icon
            : (ushort)0;
        _currencyIconIds[currencyItemId] = iconId;
        return iconId;
    }

    private string GetCurrencyName(uint currencyItemId, string fallbackName)
    {
        if (!string.IsNullOrWhiteSpace(fallbackName))
        {
            return fallbackName;
        }

        if (_currencyNames.TryGetValue(currencyItemId, out var currencyName))
        {
            return currencyName;
        }

        var itemSheet = Dalamud.GameData.GetExcelSheet<Item>();
        currencyName = currencyItemId != 0 && itemSheet != null && itemSheet.TryGetRow(currencyItemId, out var item)
            ? item.Name.ExtractText()
            : currencyItemId == 0
                ? "화폐"
                : $"화폐 {currencyItemId}";
        _currencyNames[currencyItemId] = currencyName;
        return currencyName;
    }
}
