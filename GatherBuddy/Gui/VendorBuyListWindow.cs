using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Windowing;
using GatherBuddy.RebornUI;
using GatherBuddy.Utility;
using GatherBuddy.Vulcan.상인s;
using Lumina.Excel.Sheets;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public sealed partial class 상인BuyListWindow : M3PanelWindow
{
    private sealed record 상인ListNpcOption(상인Npc Npc, 상인Npc위치? 위치, string ZoneName);
    private readonly record struct 상인화폐Requirement(
        uint 화폐아이템Id,
        string 화폐Name,
        ushort IconId,
        ulong AvailableAmount,
        ulong RequiredAmount);

    public const string WindowId = "상인 구매 목록###상인BuyListWindow";
    private const string ListNameDialogId = "상인 구매 목록 Name###상인BuyListNamePopup";
    private const float HoldToConfirmSeconds = 0.6f;

    private static readonly M3PluginRequirement[] Required상인AutomationPlugins =
    [
        new("InventoryTools", "Allagan Tools"),
        new(상인AutomationRequirements.Allagan아이템SearchInternalName, "Allagan 아이템 Search"),
    ];

    private static readonly M3WindowAction[] 상인WindowActions =
    [
        new("##vendor_open_vulcan", FontAwesomeIcon.Store, "아이템을 추가하려면 Vulcan의 상인 페이지 열기"),
        new("##vendor_open_collectables", FontAwesomeIcon.BoxOpen, "소장품 창 열기"),
    ];

    private static readonly Vector2 DefaultSize = new(980f, 600f);
    private static readonly WindowSizeConstraints DefaultConstraints = new()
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

    public 상인BuyListWindow()
        : base(WindowId, "상인 구매 목록s", DefaultSize, DefaultConstraints)
    {
        RespectCloseHotkey = true;
        IsOpen = false;
    }

    public void Open()
        => OpenAndRestore();

    public bool OpenCreateListPopup(uint itemId)
    {
        var manager = GatherBuddy.상인BuyListManager;
        if (manager == null)
        {
            return false;
        }

        var list = manager.CreateList("상인 목록", false);
        if (!manager.TryIncrementTarget(list.Id, itemId, 1, selectList: true, openWindow: false, announce: false))
        {
            GatherBuddy.Log.Warning($"[상인BuyListWindow] Failed to add item {itemId} to newly created vendor list '{list.Name}'.");
            return false;
        }

        Open();
        if (!manager.IsBusy)
        {
            OpenListNamePopup(list.Id, list.Name);
        }

        return true;
    }

    public bool OpenCreateListPopup(IReadOnlyList<상인BuyListManager.상인TargetRequest> requests)
        => OpenCreateListPopup("상인 목록", requests);

    public bool OpenCreateListPopup(string listName, IReadOnlyList<상인BuyListManager.상인TargetRequest> requests)
    {
        var manager = GatherBuddy.상인BuyListManager;
        if (manager == null || requests.Count == 0)
        {
            return false;
        }

        var list = manager.CreateList(listName, false);
        var addedCount = manager.TrySetTargets(list.Id, requests, selectList: true, openWindow: false, announce: false);
        if (addedCount == 0)
        {
            GatherBuddy.Log.Warning(
                $"[상인BuyListWindow] Failed to add {requests.Count:N0} vendor targets to newly created vendor list '{list.Name}'.");
            return false;
        }

        Open();
        if (!manager.IsBusy)
        {
            OpenListNamePopup(list.Id, list.Name);
        }

        return true;
    }

    public bool OpenCreateListPopup(상인ShopEntry entry, 상인Npc vendor, uint targetQuantity)
    {
        var manager = GatherBuddy.상인BuyListManager;
        if (manager == null)
        {
            return false;
        }

        var list = manager.CreateList("상인 목록", false);
        if (!manager.TryAddTarget(list.Id, entry, vendor, targetQuantity, selectList: true, openWindow: false, announce: false))
        {
            GatherBuddy.Log.Warning($"[상인BuyListWindow] Failed to add {entry.아이템Name} to newly created vendor list '{list.Name}'.");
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
        => 상인WindowActions;

    protected override void OnWindowAction(int index)
    {
        switch (index)
        {
            case 0:
                GatherBuddy.VulcanWindow?.OpenTo상인s();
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
            var manager = GatherBuddy.상인BuyListManager;
            if (manager == null)
            {
                return (string.Empty, null);
            }

            if (!string.IsNullOrWhiteSpace(manager.StatusText))
            {
                return (manager.StatusText, manager.IsRunning ? M3.Scheme.Primary : null);
            }

            return (상인BuyListManager.Lists.Count == 1 ? "목록 1개" : $"{상인BuyListManager.Lists.Count} lists", null);
        }
    }

    protected override void DrawContents()
    {
        var manager = GatherBuddy.상인BuyListManager;
        if (manager == null)
        {
            return;
        }

        var activeList = 상인BuyListManager.ActiveList;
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

    private void DrawListSidebar(상인BuyListManager manager, 상인BuyListDefinition activeList)
    {
        var canModifyLists = !manager.IsBusy;
        var width = ImGui.GetContentRegionAvail().X;

        M3Widgets.SectionLabel($"Lists · {상인BuyListManager.Lists.Count}");
        if (M3Widgets.Button("##vendor_new_list", "새 목록", M3ButtonStyle.Tonal, FontAwesomeIcon.Plus, width, canModifyLists,
                canModifyLists ? null : "Wait until the running list finishes."))
        {
            var list = manager.CreateList("상인 목록");
            OpenListNamePopup(list.Id, list.Name);
        }

        if (M3Widgets.Button("##vendor_teamcraft_import", "TeamCraft 가져오기", M3ButtonStyle.Text, FontAwesomeIcon.FileImport, width, canModifyLists,
                canModifyLists ? "TeamCraft 목록의 '상인' 항목을 가져옵니다." : "Wait until the running list finishes."))
        {
            OpenTeamCraftImportWindow(manager);
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
        using var scroll = ImRaii.Child("##vendorBuyListSelectorScroll", new Vector2(-1f, 0f), false);
        if (!scroll)
        {
            return;
        }

        foreach (var list in 상인BuyListManager.GetListsByCreation(false))
        {
            DrawListSidebarEntry(manager, list, activeList.Id == list.Id, canModifyLists);
        }
    }

    private static void DrawListSidebarEntry(상인BuyListManager manager, 상인BuyListDefinition list, bool isSelected, bool canModifyLists)
    {
        var s = M3.Scheme;
        var scale = M3.Scale;
        var pendingCount = 상인BuyListManager.GetPendingEntryCount(list);
        var running = manager.IsRunning && manager.RunningListId == list.Id;
        var summary = $"{list.항목.Count} entry(s)";
        if (pendingCount > 0)
        {
            summary += $" · {pendingCount} pending";
        }

        if (running)
        {
            summary += " · running";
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
        var hovered = canModifyLists && ImGui.Is아이템Hovered();
        var held = canModifyLists && ImGui.Is아이템Active();
        var min = ImGui.Get아이템RectMin();
        var max = ImGui.Get아이템RectMax();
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
        drawList.AddText(min + padding, M3.U32(isSelected ? s.OnSecondaryContainer : s.OnSurface, dim), name);
        using (ImRaii.PushFont(M3.LabelSmall))
        {
            var summaryColor = running ? s.Primary : isSelected ? M3.Alpha(s.OnSecondaryContainer, 0.8f) : s.OnSurfaceVariant;
            drawList.AddText(new Vector2(min.X + padding.X, min.Y + padding.Y + ImGui.GetTextLineHeight() + 2f * scale),
                M3.U32(summaryColor, dim), M3Navigation.Truncate(summary, textWidth));
        }

        if (ImGui.Is아이템Hovered() && name != list.Name)
        {
            M3Tooltip.Show(list.Name);
        }

        if (pressed)
        {
            manager.SetActiveList(list.Id);
        }

        ImGui.Dummy(new Vector2(0f, 2f * scale));
    }

    private void DrawActiveListPanel(상인BuyListManager manager, 상인BuyListDefinition activeList)
    {
        var entries = new List<상인BuyListEntry>(상인BuyListManager.항목);
        var pending = 상인BuyListManager.GetPendingEntryCount();
        var currencyRequirements = Build화폐Requirements(entries, manager);
        var vendorAutomationAvailable = 상인AutomationRequirements.IsAvailable;

        DrawActiveListHeader(manager, activeList, entries.Count, pending);

        if (!vendorAutomationAvailable)
        {
            M3Widgets.Banner("##vendor_automation_unavailable",
                $"{상인AutomationRequirements.UnavailableStatusText} {상인AutomationRequirements.UnavailableHelpText}", M3Severity.Warning,
                FontAwesomeIcon.ExclamationTriangle);
            ImGui.Dummy(new Vector2(0f, M3.Space1));
        }

        DrawRunControls(manager, entries.Count, pending, vendorAutomationAvailable);

        if (entries.Count == 0)
        {
            ImGui.Dummy(new Vector2(0f, M3.Space3));
            if (M3Widgets.EmptyState("##vendor_list_empty", "이 목록은 비어 있습니다",
                    "Add supported vendor items from Vulcan's 상인s page, the Materials window, or a TeamCraft 가져오기.", FontAwesomeIcon.ShoppingCart,
                    "Vulcan 상인 페이지 열기"))
            {
                GatherBuddy.VulcanWindow?.OpenTo상인s();
            }

            return;
        }

        Draw화폐RequirementSummary(currencyRequirements);
        M3Widgets.SectionLabel("항목");
        DrawEntryTable(entries, manager);
    }

    private void DrawActiveListHeader(상인BuyListManager manager, 상인BuyListDefinition activeList, int entryCount, int pending)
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

        var summary = $"{entryCount} entry(s) · {pending} pending";
        var height = MathF.Max(M3Widgets.ButtonHeight, titleHeight + 2f * M3.Scale + ImGui.GetTextLineHeight());
        var drawList = ImGui.GetWindowDrawList();
        var textTop = origin.Y + (height - titleHeight - 2f * M3.Scale - ImGui.GetTextLineHeight()) * 0.5f;
        using (ImRaii.PushFont(M3.TitleLarge))
        {
            drawList.AddText(new Vector2(origin.X, textTop), M3.U32(s.OnSurface), title);
        }

        drawList.AddText(new Vector2(origin.X, textTop + titleHeight + 2f * M3.Scale), M3.U32(s.OnSurfaceVariant), summary);

        var controlsX = origin.X + width - controlsWidth;
        ImGui.SetCursorScreenPos(new Vector2(controlsX, origin.Y + (height - renameSize) * 0.5f));
        if (M3Widgets.IconButton("##vendor_rename_list", FontAwesomeIcon.Pen, "목록 이름 변경", enabled: canModifyLists))
        {
            OpenListNamePopup(activeList.Id, activeList.Name);
        }

        ImGui.SetCursorScreenPos(new Vector2(controlsX + renameSize + gap, origin.Y + (height - M3Widgets.ButtonHeight) * 0.5f));
        var can삭제 = canModifyLists && 상인BuyListManager.Lists.Count > 1;
        if (M3Widgets.HoldButton("##vendor_delete_list", "삭제", HoldToConfirmSeconds, M3ButtonStyle.Danger, FontAwesomeIcon.Trash, deleteWidth, can삭제,
                상인BuyListManager.Lists.Count <= 1 ? "마지막 목록은 삭제할 수 없습니다." : "길게 눌러 이 목록을 삭제합니다."))
        {
            manager.삭제List(activeList.Id);
        }

        ImGui.SetCursorScreenPos(new Vector2(origin.X, origin.Y + height));
        ImGui.Dummy(new Vector2(width, M3.Space2));
    }

    private static void DrawRunControls(상인BuyListManager manager, int entryCount, int pending, bool vendorAutomationAvailable)
    {
        if (!manager.IsRunning)
        {
            var canStart = entryCount > 0 && pending > 0 && !manager.IsBusy && vendorAutomationAvailable;
            var tooltip = !vendorAutomationAvailable ? 상인AutomationRequirements.UnavailableHelpText
                : pending == 0 ? "현재 이 목록에서 구매할 아이템이 없습니다."
                : "활성 상인 목록을 실행합니다.";
            if (M3Widgets.Button("##vendor_start", "목록 시작", M3ButtonStyle.Filled, FontAwesomeIcon.Play, enabled: canStart, tooltip: tooltip)
             && vendorAutomationAvailable)
            {
                manager.Start();
            }
        }
        else if (M3Widgets.Button("##vendor_stop", "중지", M3ButtonStyle.Danger, FontAwesomeIcon.중지))
        {
            manager.중지();
        }

        ImGui.SameLine();
        if (M3Widgets.HoldButton("##vendor_clear", "목록 비우기", HoldToConfirmSeconds, M3ButtonStyle.Outlined, FontAwesomeIcon.Eraser,
                enabled: entryCount > 0 && !manager.IsBusy, tooltip: "길게 눌러 이 목록의 모든 항목을 제거합니다."))
        {
            manager.Clear();
        }

        ImGui.SameLine();
        var pillHeight = M3Widgets.PluginPillSize(Required상인AutomationPlugins, true).Y;
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + MathF.Max(0f, (M3Widgets.ButtonHeight - pillHeight) * 0.5f));
        M3Widgets.PluginPill("##vendor_plugins", Required상인AutomationPlugins, true);
        ImGui.Dummy(new Vector2(0f, M3.Space1));
    }

    private List<상인화폐Requirement> Build화폐Requirements(IReadOnlyList<상인BuyListEntry> entries, 상인BuyListManager manager)
    {
        var requirements = new Dictionary<uint, 상인화폐Requirement>();
        foreach (var entry in entries)
        {
            var remainingQuantity = 상인BuyListManager.GetRemainingQuantity(entry);
            if (remainingQuantity == 0 || entry.가격 == 0)
            {
                continue;
            }

            var currency아이템Id = entry.화폐아이템Id;
            var currencyName = Get화폐Name(currency아이템Id, entry.화폐Name);
            var currencyGroup = 상인ShopResolver.Get화폐Group(entry.ShopType, currency아이템Id);
            var availability = 상인화폐AvailabilityResolver.Resolve(currencyGroup, currency아이템Id, currencyName);
            var iconId = Get화폐IconId(currency아이템Id);
            var requiredAmount = (ulong)remainingQuantity * entry.가격;
            if (requirements.TryGetValue(currency아이템Id, out var existing))
            {
                requirements[currency아이템Id] = existing with
                {
                    RequiredAmount = existing.RequiredAmount + requiredAmount,
                    화폐Name = string.IsNullOrWhiteSpace(existing.화폐Name) ? availability.화폐Name : existing.화폐Name,
                    IconId = existing.IconId != 0 ? existing.IconId : iconId,
                    AvailableAmount = existing.AvailableAmount != 0 ? existing.AvailableAmount : availability.AvailableAmount,
                };
                continue;
            }

            requirements.Add(currency아이템Id, new 상인화폐Requirement(
                currency아이템Id,
                availability.화폐Name,
                iconId,
                availability.AvailableAmount,
                requiredAmount));
        }

        var sortedRequirements = new List<상인화폐Requirement>(requirements.Values);
        sortedRequirements.Sort(static (lhs, rhs) =>
        {
            var order = StringComparer.OrdinalIgnoreCase.Compare(lhs.화폐Name, rhs.화폐Name);
            return order != 0 ? order : lhs.화폐아이템Id.CompareTo(rhs.화폐아이템Id);
        });
        return sortedRequirements;
    }

    private static void Draw화폐RequirementSummary(IReadOnlyList<상인화폐Requirement> requirements)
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
            flow.Next(화폐ChipWidth(requirement));
            Draw화폐Chip(requirement);
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
    }

    private static float 화폐IconSize
        => MathF.Max(18f * M3.Scale, ImGui.GetTextLineHeight());

    private static string 화폐ChipText(상인화폐Requirement requirement)
        => $"{requirement.AvailableAmount:N0} / {requirement.RequiredAmount:N0}";

    private static float 화폐ChipWidth(상인화폐Requirement requirement)
    {
        var scale = M3.Scale;
        var icon = requirement.IconId != 0 ? 화폐IconSize + 6f * scale : 0f;
        return 12f * scale + icon + ImGui.CalcTextSize(화폐ChipText(requirement)).X + 12f * scale;
    }

    private static void Draw화폐Chip(상인화폐Requirement requirement)
    {
        var s = M3.Scheme;
        var scale = M3.Scale;
        var enough = requirement.AvailableAmount >= requirement.RequiredAmount;
        var tone = enough ? M3.Severity(M3Severity.Success) : M3.Severity(M3Severity.Error);
        var iconSize = 화폐IconSize;
        var height = iconSize + 8f * scale;
        var size = new Vector2(화폐ChipWidth(requirement), height);

        ImGui.Dummy(size);
        var min = ImGui.Get아이템RectMin();
        var max = ImGui.Get아이템RectMax();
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

        var text = 화폐ChipText(requirement);
        var textSize = ImGui.CalcTextSize(text);
        drawList.AddText(new Vector2(x, min.Y + (height - textSize.Y) * 0.5f), M3.U32(s.OnSurface), text);

        if (ImGui.Is아이템Hovered())
        {
            M3Tooltip.Show($"{requirement.화폐Name}\n보유: {requirement.AvailableAmount:N0}\n필요: {requirement.RequiredAmount:N0}"
              + (enough ? string.Empty : $"\nShort by {requirement.RequiredAmount - requirement.AvailableAmount:N0}"));
        }
    }

    private void DrawEntryTable(List<상인BuyListEntry> entries, 상인BuyListManager manager)
    {
        const ImGuiTableFlags tableFlags = ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg
                                         | ImGuiTableFlags.SizingStretchProp;
        using var panel = VulcanUiStyle.PushTheme();
        var costWidth = MathF.Ceiling(ImGui.CalcTextSize("가격").X);
        var wantWidth = MathF.Max(MathF.Ceiling(ImGui.CalcTextSize("목표").X), M3Widgets.NumberFieldWidth(true));
        var haveWidth = MathF.Ceiling(ImGui.CalcTextSize("보유").X);
        var needWidth = MathF.Max(MathF.Ceiling(ImGui.CalcTextSize("필요").X), MathF.Ceiling(ImGui.CalcTextSize("비활성").X));
        var currentCounts = new int[entries.Count];
        var remainings = new uint[entries.Count];
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            costWidth = MathF.Max(costWidth, MathF.Ceiling(ImGui.CalcTextSize($"{entry.가격:N0}").X));
            var targetCount = entry.TargetQuantity > int.MaxValue ? int.MaxValue : (int)entry.TargetQuantity;
            wantWidth = MathF.Max(wantWidth, M3Widgets.NumberFieldWidth(targetCount.ToString(CultureInfo.InvariantCulture), true));
            var currentCount = System.Math.Max(0, 상인BuyListManager.GetCurrentInventoryAndArmoryCount(entry.아이템Id));
            currentCounts[i] = currentCount;
            haveWidth = MathF.Max(haveWidth, MathF.Ceiling(ImGui.CalcTextSize($"{currentCount:N0}").X));
            var remaining = 상인BuyListManager.GetRemainingQuantity(entry);
            remainings[i] = remaining;
            if (entry.Enabled && remaining > 0)
            {
                needWidth = MathF.Max(needWidth, MathF.Ceiling(ImGui.CalcTextSize($"{remaining:N0}").X));
            }
        }

        wantWidth = MathF.Ceiling(Ui.ActiveNumberFieldWidth(ref _activeTargetInputId, wantWidth, true));

        if (!ImGui.BeginTable("##vendorBuyListTable", 8, tableFlags, new Vector2(-1, -1)))
        {
            return;
        }

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("아이템", ImGuiTableColumnFlags.WidthStretch, 1.25f);
        ImGui.TableSetupColumn("가격", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("목표", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("보유", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("필요", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn("상인", ImGuiTableColumnFlags.WidthStretch, 0.80f);
        ImGui.TableSetupColumn("위치", ImGuiTableColumnFlags.WidthStretch, 1.00f);
        ImGui.TableSetupColumn("##remove", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight() + VulcanUiScaling.Scaled(8f));
        ImGui.TableHeadersRow();

        var iconSize = VulcanUiScaling.Scaled(20f);
        var iconVec = new Vector2(iconSize, iconSize);
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(entries.Count);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                DrawEntryRow(entries[i], manager, iconVec, iconSize, currentCounts[i], remainings[i], costWidth, wantWidth, haveWidth, needWidth);
            }
        }

        clipper.End();
        clipper.Destroy();

        ImGui.EndTable();
    }

    private void OpenListNamePopup(Guid listId, string currentName)
    {
        _editingListId = listId;
        _listNameInput = currentName;
        _focusListNameInput = true;
        _openListNamePopup = true;
    }

    private void DrawListNameDialog(상인BuyListManager manager)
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

    private void DrawEntryRow(상인BuyListEntry entry, 상인BuyListManager manager, Vector2 iconVec, float iconSize, int currentCount, uint remaining,
        float costWidth, float wantWidth, float haveWidth, float needWidth)
    {
        var s = M3.Scheme;
        var success = M3.Severity(M3Severity.Success);
        상인BuyListManager.TryResolveLiveEntry(entry, out var liveEntry, out var resolved상인, out _);
        var vendorOptions = Build상인Options(liveEntry);
        var selected상인 = GetSelected상인Option(vendorOptions, resolved상인);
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
            ImGui.Image(wrap.Handle, iconVec);
        }
        else
        {
            ImGui.Dummy(iconVec);
        }

        row.Next(rowHeight, VulcanUiScaling.Scaled(4f));
        var nameColor = isActive ? s.Primary : !entry.Enabled ? M3.Alpha(s.OnSurfaceVariant, 0.7f) : s.OnSurface;
        Ui.RowText(entry.아이템Name, rowHeight, nameColor);

        M3Tooltip.Hovered(isActive ? $"{entry.아이템Name}\nBuying this now." : entry.아이템Name);

        ImGui.TableNextColumn();
        Ui.RowTextFixed($"{entry.가격:N0}", costWidth, rowHeight);

        ImGui.TableNextColumn();
        var prevActiveId = ImGuiP.GetActiveID();
        if (M3Widgets.NumberField($"##vendorBuyListTarget_{entry.Id}", ref targetCount, wantWidth, 1, 1, 99999,
                enabled: !(isActive || manager.IsBusy)))
        {
            manager.UpdateTargetQuantity(entry.Id, (uint)System.Math.Max(1, targetCount));
        }

        Ui.TrackActiveInput(ref _activeTargetInputId, prevActiveId);

        ImGui.TableNextColumn();
        Ui.RowTextFixed($"{currentCount:N0}", haveWidth, rowHeight);

        ImGui.TableNextColumn();
        if (!entry.Enabled)
        {
            Ui.RowTextFixed("비활성", needWidth, rowHeight, M3TextStyle.Faint);
        }
        else if (remaining > 0)
        {
            Ui.RowTextFixed($"{remaining:N0}", needWidth, rowHeight, success);
        }
        else
        {
            Ui.RowTextFixed("0", needWidth, rowHeight, M3TextStyle.Faint);
        }

        ImGui.TableNextColumn();
        selected상인 = DrawEntry상인Cell(entry, manager, isActive, vendorOptions, selected상인, rowHeight);

        ImGui.TableNextColumn();
        if (selected상인?.위치 == null)
        {
            Ui.RowText("알 수 없음", rowHeight, M3TextStyle.Faint);
        }
        else
        {
            var here = Dalamud.ClientState.TerritoryType == selected상인.위치.TerritoryId;
            Ui.RowText(selected상인.ZoneName, rowHeight, here ? success : s.OnSurface);
            M3Tooltip.Hovered(here ? $"{selected상인.ZoneName}\nYou are in this zone." : selected상인.ZoneName);
        }

        ImGui.TableNextColumn();
        Ui.CenterInRow(rowHeight, ImGui.GetFrameHeight());
        if (M3Widgets.IconButton($"##vendorBuyListRemove_{entry.Id}", FontAwesomeIcon.Trash, "목록에서 제거", diameter: ImGui.GetFrameHeight(),
                enabled: !isActive && !manager.IsBusy))
        {
            manager.RemoveEntry(entry.Id);
        }
    }

    private List<상인ListNpcOption> Build상인Options(상인ShopEntry? liveEntry)
    {
        var options = new List<상인ListNpcOption>();
        if (liveEntry == null)
        {
            return options;
        }

        var locationCacheReady = 상인Npc위치Cache.IsInitialized;
        var selectableNpcs = 상인DevExclusions.GetSelectableNpcs(liveEntry.Npcs, "building the vendor buy list", liveEntry.아이템Name);
        foreach (var npc in selectableNpcs)
        {
            var location = 상인Npc위치Cache.TryGetFirst위치(npc.NpcId);
            if (locationCacheReady && location == null)
            {
                continue;
            }

            options.Add(new 상인ListNpcOption(
                npc,
                location,
                location != null ? GetZoneName(location) : string.Empty));
        }

        return options;
    }

    private static 상인ListNpcOption? Find상인Option(IReadOnlyList<상인ListNpcOption> vendorOptions, Predicate<상인ListNpcOption> match)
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

    private static bool HasMultiple상인Options(IReadOnlyList<상인ListNpcOption> vendorOptions, 상인ListNpcOption option, bool matchZone)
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

    private static 상인ListNpcOption? GetSelected상인Option(IReadOnlyList<상인ListNpcOption> vendorOptions, 상인Npc? resolved상인)
    {
        if (vendorOptions.Count == 0)
        {
            return null;
        }

        if (resolved상인 != null)
        {
            var selected상인 = Find상인Option(vendorOptions, option => 상인PreferenceHelper.Matches상인(option.Npc, resolved상인))
                ?? Find상인Option(vendorOptions, option => option.Npc.NpcId == resolved상인.NpcId && option.Npc.MenuShopType == resolved상인.MenuShopType && option.Npc.ShopId == resolved상인.ShopId)
                ?? Find상인Option(vendorOptions, option => option.Npc.NpcId == resolved상인.NpcId && option.Npc.MenuShopType == resolved상인.MenuShopType)
                ?? Find상인Option(vendorOptions, option => option.Npc.NpcId == resolved상인.NpcId);
            if (selected상인 != null)
            {
                return selected상인;
            }
        }

        return vendorOptions[0];
    }

    private static 상인ListNpcOption? DrawEntry상인Cell(상인BuyListEntry entry, 상인BuyListManager manager, bool isActive,
        IReadOnlyList<상인ListNpcOption> vendorOptions, 상인ListNpcOption? selected상인, float rowHeight)
    {
        if (vendorOptions.Count == 0)
        {
            Ui.RowText(entry.상인NpcName, rowHeight, M3TextStyle.Faint);
            M3Tooltip.Hovered(entry.상인NpcName);
            return null;
        }

        selected상인 ??= vendorOptions[0];
        if (vendorOptions.Count == 1)
        {
            var label = Get상인NpcDisplayLabel(vendorOptions, selected상인);
            Ui.RowText(label, rowHeight);
            M3Tooltip.Hovered(label);
            return selected상인;
        }

        Ui.CenterInRow(rowHeight, M3Widgets.ComboHeight);
        var selectedLabel = Get상인NpcDisplayLabel(vendorOptions, selected상인);
        var current = selected상인;
        var index = vendorOptions.IndexOf(o => 상인PreferenceHelper.Matches상인(o.Npc, current.Npc));
        if (M3Widgets.Combo($"##vendorBuyList상인_{entry.Id}", ref index, vendorOptions.Count, i => Get상인NpcDisplayLabel(vendorOptions, vendorOptions[i]),
                ImGui.GetContentRegionAvail().X, selectedLabel, enabled: !(isActive || manager.IsBusy),
                tooltip: $"{selectedLabel}\n{vendorOptions.Count} vendors sell this; pick the one to buy from.")
         && index >= 0
         && manager.UpdateEntry상인(entry.Id, vendorOptions[index].Npc))
        {
            selected상인 = vendorOptions[index];
        }

        return selected상인;
    }

    private static string Get상인NpcDisplayLabel(IReadOnlyList<상인ListNpcOption> vendorOptions, 상인ListNpcOption option)
    {
        var duplicateRoute = HasMultiple상인Options(vendorOptions, option, true);
        if (duplicateRoute)
        {
            var routeLabel = Get상인RouteLabel(option.Npc);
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

        var duplicateName = HasMultiple상인Options(vendorOptions, option, false);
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

    private static string Get상인RouteLabel(상인Npc npc)
    {
        var routeParts = new List<string>();
        if (npc.GcRankIndex >= 0)
        {
            routeParts.Add($"Rank {npc.GcRankIndex + 1}");
        }

        if (npc.GcCategoryIndex >= 0)
        {
            routeParts.Add($"Category {npc.GcCategoryIndex + 1}");
        }

        if (npc.InclusionPageIndex >= 0)
        {
            routeParts.Add($"Page {npc.InclusionPageIndex + 1}");
        }

        if (npc.InclusionSubPageIndex > 0)
        {
            routeParts.Add($"Tab {npc.InclusionSubPageIndex}");
        }

        if (routeParts.Count == 0 && npc.SourceShopId != 0)
        {
            routeParts.Add($"Route {npc.SourceShopId}");
        }

        return string.Join(" / ", routeParts);
    }

    private string GetZoneName(상인Npc위치 location)
    {
        if (_zoneNames.TryGetValue(location.TerritoryId, out var zoneName))
        {
            return zoneName;
        }

        var territorySheet = Dalamud.GameData.GetExcelSheet<TerritoryType>();
        if (territorySheet == null || !territorySheet.TryGetRow(location.TerritoryId, out var territory))
        {
            return _zoneNames[location.TerritoryId] = $"Territory {location.TerritoryId}";
        }

        zoneName = territory.PlaceName.RowId != 0
            ? territory.PlaceName.Value.Name.ToString()
            : $"Territory {location.TerritoryId}";
        _zoneNames[location.TerritoryId] = zoneName;
        return zoneName;
    }

    private ushort Get화폐IconId(uint currency아이템Id)
    {
        if (_currencyIconIds.TryGetValue(currency아이템Id, out var iconId))
        {
            return iconId;
        }

        var itemSheet = Dalamud.GameData.GetExcelSheet<아이템>();
        iconId = currency아이템Id != 0 && itemSheet != null && itemSheet.TryGetRow(currency아이템Id, out var item)
            ? (ushort)item.Icon
            : (ushort)0;
        _currencyIconIds[currency아이템Id] = iconId;
        return iconId;
    }

    private string Get화폐Name(uint currency아이템Id, string fallbackName)
    {
        if (!string.IsNullOrWhiteSpace(fallbackName))
        {
            return fallbackName;
        }

        if (_currencyNames.TryGetValue(currency아이템Id, out var currencyName))
        {
            return currencyName;
        }

        var itemSheet = Dalamud.GameData.GetExcelSheet<아이템>();
        currencyName = currency아이템Id != 0 && itemSheet != null && itemSheet.TryGetRow(currency아이템Id, out var item)
            ? item.Name.ExtractText()
            : currency아이템Id == 0
                ? "화폐"
                : $"화폐 {currency아이템Id}";
        _currencyNames[currency아이템Id] = currencyName;
        return currencyName;
    }
}
