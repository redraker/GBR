using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using GatherBuddy.AutoGather;
using GatherBuddy.AutoGather.Helpers;
using GatherBuddy.AutoGather.Lists;
using GatherBuddy.Classes;
using GatherBuddy.Crafting;
using GatherBuddy.CustomInfo;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using GatherBuddy.RebornUI;
using Lumina.Text.ReadOnly;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public partial class Interface
{
    private sealed class AutoGatherListsCache : IDisposable
    {
        public AutoGatherListsCache()
        {
            UpdateGatherables();
            WorldData.WorldLocationsChanged += UpdateGatherables;
            _plugin.AutoGatherListsManager.ListOrderChanged += OnListOrderChanged;
        }

        private void OnListOrderChanged()
        {
            AutoGatherListSelector.RefreshView();
        }

        public readonly AutoGatherListSelector Selector = new();

        public ReadOnlyCollection<IGatherable> AllGatherables { get; private set; }
        public ReadOnlyCollection<IGatherable> FilteredGatherables { get; private set; }
        private HashSet<IGatherable> ExcludedGatherables = [];

        public void SetExcludedGatherbales(IEnumerable<IGatherable> exclude)
        {
            var excludeSet = new HashSet<IGatherable>(exclude);
            if (!ExcludedGatherables.SetEquals(excludeSet))
            {
                var newGatherables = new List<IGatherable>(AllGatherables.Count);
                foreach (var gatherable in AllGatherables)
                {
                    if (!excludeSet.Contains(gatherable))
                    {
                        newGatherables.Add(gatherable);
                    }
                }

                UpdateGatherables(newGatherables.AsReadOnly(), excludeSet);
            }
        }

        private static ReadOnlyCollection<IGatherable> GenAllGatherables()
        {
            var all = new List<(IGatherable Item, string Name, int Index)>();
            var seenItemIds = new HashSet<uint>();
            foreach (var gatherable in GatherBuddy.GameData.Gatherables.Values)
            {
                if (HasWorldPositions(gatherable) && seenItemIds.Add(gatherable.ItemId))
                {
                    all.Add((gatherable, gatherable.Name[GatherBuddy.Language], all.Count));
                }
            }

            foreach (var fish in GatherBuddy.GameData.Fishes.Values)
            {
                if (seenItemIds.Add(fish.ItemId))
                {
                    all.Add((fish, fish.Name[GatherBuddy.Language], all.Count));
                }
            }

            all.Sort(static (lhs, rhs) =>
            {
                var order = string.Compare(lhs.Name, rhs.Name, StringComparison.CurrentCulture);
                return order != 0 ? order : lhs.Index.CompareTo(rhs.Index);
            });
            return all.ConvertAll(static entry => entry.Item).AsReadOnly();
        }

        private static bool HasWorldPositions(Gatherable gatherable)
        {
            foreach (var node in gatherable.NodeList)
            {
                foreach (var positions in node.WorldPositions.Values)
                {
                    if (positions.Count > 0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }


        [MemberNotNull(nameof(FilteredGatherables)), MemberNotNull(nameof(AllGatherables))]
        private void UpdateGatherables()
            => UpdateGatherables(AllGatherables = GenAllGatherables(), []);

        [MemberNotNull(nameof(FilteredGatherables))]
        private void UpdateGatherables(ReadOnlyCollection<IGatherable> newGatherables, HashSet<IGatherable> newExcluded)
        {
            while (NewGatherableIdx > 0)
            {
                var item = FilteredGatherables![NewGatherableIdx];
                var idx = newGatherables.IndexOf(item);
                if (idx < 0)
                {
                    NewGatherableIdx--;
                }
                else
                {
                    NewGatherableIdx = idx;
                    break;
                }
            }

            FilteredGatherables = newGatherables;
            ExcludedGatherables = newExcluded;
        }

        public void Dispose()
        {
            WorldData.WorldLocationsChanged -= UpdateGatherables;
            _plugin.AutoGatherListsManager.ListOrderChanged -= OnListOrderChanged;
        }

        public int NewGatherableIdx;
        public string ItemFilter = string.Empty;
        public AutoGatherList? ItemFilterList;
        public AutoGatherList? ExcludedList;
        public readonly List<IGatherable> ExcludedListSnapshot = [];

        public bool ExcludedListMatches(AutoGatherList list)
        {
            if (!ReferenceEquals(ExcludedList, list) || ExcludedListSnapshot.Count != list.Items.Count)
            {
                return false;
            }

            for (var i = 0; i < ExcludedListSnapshot.Count; ++i)
            {
                if (!ReferenceEquals(ExcludedListSnapshot[i], list.Items[i]))
                {
                    return false;
                }
            }

            return true;
        }
    }

    private readonly AutoGatherListsCache _autoGatherListsCache;

    public AutoGatherList? CurrentAutoGatherList
        => _autoGatherListsCache.Selector.Selected;

    public void SelectAutoGatherList(AutoGatherList? list)
        => _autoGatherListsCache.Selector.Select(list);

    public static CraftingListDefinition? CurrentCraftingList
        => _plugin._vulcanWindow?.CurrentCraftingList;

    private static readonly M3Segment[] AutoGatherSortSegments =
    [
        new("Default", FontAwesomeIcon.ListOl, "Show all items in list order. Drag items by their handle to rearrange."),
        new("Sort by region", FontAwesomeIcon.MapMarkedAlt, "Group items into collapsible region/zone sections."),
        new("Sort by Uptime", FontAwesomeIcon.Clock, "Sort items by upcoming and active node uptimes."),
    ];

    private void DrawAutoGatherListsLine()
    {
        var current = _autoGatherListsCache.Selector.Selected;
        var row = new Ui.Row(M3Widgets.ButtonHeight);
        row.Place(M3Widgets.IconButtonSize);
        if (M3Widgets.IconButton("##copy", FontAwesomeIcon.Copy, "이 자동 채집 목록을 클립보드에 복사", enabled: current != null))
        {
            try
            {
                ImGui.SetClipboardText(new AutoGatherList.Config(current!).ToBase64());
                Communicator.PrintClipboardMessage("자동 채집 목록 ", current!.Name);
            }
            catch (Exception e)
            {
                Communicator.PrintClipboardMessage("자동 채집 목록 ", current!.Name, e);
            }
        }

        if (Reflection.ArtisanExporter.ArtisanAssemblyEnabled)
        {
            row.Next(M3Widgets.ButtonHeight, M3.Space1);
            if (M3Widgets.Button("##artisan", "Artisan에서 가져오기", M3ButtonStyle.Text, FontAwesomeIcon.FileImport,
                    tooltip: "Artisan 목록 중 하나를 새 자동 채집 목록으로 가져옵니다."))
            {
                M3Menu.Open("##artisanImport");
            }

            using var menu = M3Menu.Begin("##artisanImport");
            if (menu.IsOpen)
            {
                M3Menu.Heading("Artisan 목록 가져오기");
                foreach (var kvp in GatherBuddy.AutoGather.ArtisanExporter.GetArtisanListNames())
                {
                    if (M3Menu.Item($"##artisan{kvp.Key}", kvp.Value, FontAwesomeIcon.ClipboardList, tooltip: $"{kvp.Value} ({kvp.Key})"))
                    {
                        Communicator.Print($"Artisan에서 '{kvp.Value}' 가져오는 중...");
                        GatherBuddy.AutoGather.ArtisanExporter.StartArtisanImport(kvp);
                    }
                }
            }
        }

        row.Next(M3Widgets.ButtonHeight, M3.Space1);
        if (M3Widgets.Button("##teamcraft", "TeamCraft에서 가져오기", M3ButtonStyle.Text, FontAwesomeIcon.Paste, enabled: current != null,
                tooltip: "클립보드에 복사한 TeamCraft 목록의 아이템을 이 목록에 추가합니다."))
        {
            ImportTeamCraftList(current!);
        }

        row.Next(ImGui.GetFrameHeight(), M3.Space2);
        M3Widgets.HelpMarker(
            "장소별 정렬 옵션을 선택하지 않으면 활성화된 목록의 순서와 각 목록 안의 아이템 순서대로 채집합니다. "
          + "단, 시간 제한 채집 지점과 물고기는 항상 우선 채집합니다.\n"
          + "트리에서 목록을 드래그해 순서를 바꾸거나 폴더 위에 놓아 폴더에 넣으세요.\n"
          + "아이템의 핸들을 드래그해 순서를 바꾸거나 트리의 다른 목록에 놓아 이동하세요.\n"
          + "채집 창에서 Ctrl 키를 누른 채 아이템을 우클릭하면 해당 아이템이 속한 목록에서 삭제됩니다.");
        row.Next(M3Widgets.IconButtonSize, M3.Space1);
        if (M3Widgets.IconButton("##discord", FontAwesomeIcon.Comments, "자동 채집 지원 디스코드 열기"))
        {
            OpenDiscord();
        }

        GatherBuddy.VulcanGatherPanel?.DrawQuickSettingsButton();
    }

    private static void ImportTeamCraftList(AutoGatherList list)
    {
        string clipboardText;
        try
        {
            clipboardText = ImGui.GetClipboardText() ?? string.Empty;
        }
        catch
        {
            clipboardText = string.Empty;
        }

        if (string.IsNullOrEmpty(clipboardText))
        {
            M3Snackbar.Show("클립보드가 비어 있습니다.", severity: M3Severity.Error);
            return;
        }

        try
        {
            var matches = Regex.Matches(clipboardText, @"\b(\d+)x\s(.+)\b");
            Dictionary<ReadOnlySeString, uint>? diademItems = null;
            Lumina.Excel.ExcelSheet<Lumina.Excel.Sheets.Item>? itemSheet = null;
            Dictionary<string, IGatherable> normalItems = [with(GatherBuddy.GameData.Gatherables.Count + GatherBuddy.GameData.Fishes.Count)];
            foreach (var gatherableItem in GatherBuddy.GameData.Gatherables.Values)
            {
                normalItems[gatherableItem.Name[GatherBuddy.Language]] = gatherableItem;
            }

            foreach (var fishItem in GatherBuddy.GameData.Fishes.Values)
            {
                normalItems[fishItem.Name[GatherBuddy.Language]] = fishItem;
            }

            var added = 0;
            foreach (Match match in matches)
            {
                var quantity = uint.Parse(match.Groups[1].Value);
                var itemName = match.Groups[2].Value;

                if (normalItems.TryGetValue(itemName, out var item))
                {
                    if (item.Locations.Count == 0)
                    {
                        continue;
                    }
                }
                else
                {
                    itemSheet ??= Dalamud.GameData.GetExcelSheet<Lumina.Excel.Sheets.Item>(GatherBuddy.Language);
                    if (diademItems == null)
                    {
                        diademItems = new Dictionary<ReadOnlySeString, uint>(Diadem.ApprovedToRawItemIds.Count);
                        foreach (var (approvedId, rawItemId) in Diadem.ApprovedToRawItemIds)
                        {
                            diademItems[itemSheet.GetRow(approvedId).Name] = rawItemId;
                        }
                    }

                    if (!diademItems.TryGetValue(itemName, out var rawId))
                    {
                        continue;
                    }

                    if (GatherBuddy.GameData.Gatherables.TryGetValue(rawId, out var gatherable))
                    {
                        item = gatherable;
                    }
                    else if (GatherBuddy.GameData.Fishes.TryGetValue(rawId, out var fish))
                    {
                        item = fish;
                    }
                    else
                    {
                        continue;
                    }
                }

                if (!list.Add(item, quantity))
                {
                    list.SetQuantity(item, quantity + list.Quantities[item]);
                }

                ++added;
            }

            _plugin.AutoGatherListsManager.Save();
            if (list.Enabled)
            {
                _plugin.AutoGatherListsManager.SetActiveItems();
            }

            M3Snackbar.Show(added == 0 ? "클립보드에서 채집 가능한 아이템을 찾지 못했습니다." : $"TeamCraft에서 아이템 {added}개를 추가했습니다.",
                severity: added == 0 ? M3Severity.Warning : M3Severity.Neutral);
            if (added > 0)
            {
                GatherBuddy.VulcanGatherPanel?.InvalidateCache();
            }
        }
        catch (Exception e)
        {
            Communicator.PrintClipboardMessage("자동 채집 목록을 가져오는 중 오류가 발생했습니다.", e.ToString());
        }
    }

    private static void DrawAutoGatherListOption(string label, string tooltip, bool current, Action<bool> setter)
    {
        var value = current;
        if (M3Widgets.LabeledCheckbox(label, ref value, tooltip: tooltip) && value != current)
        {
            setter(value);
        }
    }

    private void DrawAutoGatherList(AutoGatherList list)
    {
        using var listId = ImRaii.PushId(RuntimeHelpers.GetHashCode(list));
        if (Ui.CommitField("##listName", "이름", list.Name, out var newName, SetInputWidth, 64))
        {
            _plugin.AutoGatherListsManager.ChangeName(list, newName);
        }

        ImGui.SameLine(0, M3.Space2);
        if (Ui.CommitField("##listDesc", "설명", list.Description, out var newDesc, 2 * SetInputWidth, 128))
        {
            _plugin.AutoGatherListsManager.ChangeDescription(list, newDesc);
        }

        var enabled = list.Enabled;
        var switchHeight = M3Widgets.SwitchSize().Y;
        var checkboxHeight = Ui.LabeledCheckboxHeight;
        var row = new Ui.Row(MathF.Max(switchHeight, checkboxHeight));
        row.Place(switchHeight);
        if (M3Widgets.Switch("##listEnabled", ref enabled) && enabled != list.Enabled)
        {
            _plugin.AutoGatherListsManager.ToggleList(list);
        }

        M3Tooltip.Hovered("이 목록에서 활성화된 아이템을 채집합니다.");
        row.NextText(enabled ? "활성화" : "비활성화", M3TextStyle.Muted, M3.Space2);
        row.Next(checkboxHeight, M3.Space3 * 2);
        DrawAutoGatherListOption("대체 목록##list",
            "대체 목록의 아이템은 단독으로 자동 채집되지 않습니다.\n"
          + "일반 목록의 아이템이 채집 지점에 없거나 필요한 수량을 모두 채집했다면\n"
          + "해당 지점에 대체 목록의 아이템이 있을 경우 대신 채집합니다.",
            list.Fallback, v => _plugin.AutoGatherListsManager.SetFallback(list, v));
        row.Next(checkboxHeight, M3.Space3);
        DrawAutoGatherListOption("목표 달성 시 제거##list",
            "인벤토리 보유량이 목표 수량에 도달하면 활성화된 아이템을 목록에서 제거합니다.",
            list.RemoveCompletedItems, v => _plugin.AutoGatherListsManager.SetRemoveCompletedItems(list, v));

        ImGui.Dummy(new Vector2(0, M3.Space1));
        GatherBuddy.VulcanGatherPanel?.DrawRequirementsStrip(list.Items);

        if (!ReferenceEquals(_autoGatherListsCache.ItemFilterList, list))
        {
            _autoGatherListsCache.ItemFilterList = list;
            _autoGatherListsCache.ItemFilter = string.Empty;
        }

        ImGui.Dummy(new Vector2(0, M3.Space1));
        var itemFilter = _autoGatherListsCache.ItemFilter;
        if (M3Widgets.SearchField("##autoGatherItemFilter", "아이템 검색", ref itemFilter, 220f * M3.Scale))
        {
            _autoGatherListsCache.ItemFilter = itemFilter;
        }

        M3Tooltip.Hovered("이름으로 아이템을 검색합니다. 검색 중에는 순서를 변경할 수 없습니다.");

        var filteringItems = !string.IsNullOrWhiteSpace(_autoGatherListsCache.ItemFilter);
        var visibleItemIndices = new List<int>(list.Items.Count);
        if (!filteringItems)
        {
            for (var i = 0; i < list.Items.Count; ++i)
            {
                visibleItemIndices.Add(i);
            }
        }
        else
        {
            var filterKeywords = _autoGatherListsCache.ItemFilter.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            for (var i = 0; i < list.Items.Count; ++i)
            {
                var itemName = list.Items[i].Name[GatherBuddy.Language].ToString();
                if (Array.TrueForAll(filterKeywords, keyword => itemName.Contains(keyword, StringComparison.OrdinalIgnoreCase)))
                {
                    visibleItemIndices.Add(i);
                }
            }
        }

        var rowTop = ImGui.GetItemRectMin().Y;
        var rowHeight = ImGui.GetItemRectSize().Y;

        void SameRow(float height)
        {
            ImGui.SameLine(0, M3.Space1);
            ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, rowTop + (rowHeight - height) * 0.5f));
        }

        SameRow(M3Widgets.IconButtonSize);
        if (M3Widgets.IconButton("##enableVisible", FontAwesomeIcon.Check, "표시된 아이템 활성화", enabled: visibleItemIndices.Count > 0))
        {
            var visibleItems = visibleItemIndices.ConvertAll(index => list.Items[index]);
            _plugin.AutoGatherListsManager.ChangeEnabled(list, visibleItems, true);
            GatherBuddy.VulcanGatherPanel?.InvalidateCache();
        }

        SameRow(M3Widgets.IconButtonSize);
        if (M3Widgets.IconButton("##disableVisible", FontAwesomeIcon.Ban, "표시된 아이템 비활성화", enabled: visibleItemIndices.Count > 0))
        {
            var visibleItems = visibleItemIndices.ConvertAll(index => list.Items[index]);
            _plugin.AutoGatherListsManager.ChangeEnabled(list, visibleItems, false);
            GatherBuddy.VulcanGatherPanel?.InvalidateCache();
        }

        SameRow(ImGui.GetTextLineHeight());
        M3Text.Draw(filteringItems ? $"아이템 {list.Items.Count}개 중 {visibleItemIndices.Count}개 표시됨" : $"아이템 {list.Items.Count}개", M3TextStyle.Muted);

        if (!_autoGatherListsCache.ExcludedListMatches(list))
        {
            var excludedGatherables = new List<IGatherable>(list.Items.Count);
            foreach (var listItem in list.Items)
            {
                if (listItem is Gatherable)
                {
                    excludedGatherables.Add(listItem);
                }
            }

            _autoGatherListsCache.SetExcludedGatherbales(excludedGatherables);
            _autoGatherListsCache.ExcludedList = list;
            _autoGatherListsCache.ExcludedListSnapshot.Clear();
            _autoGatherListsCache.ExcludedListSnapshot.AddRange(list.Items);
        }

        var gatherables = _autoGatherListsCache.FilteredGatherables;
        var addRow = new Ui.Row(M3Widgets.ComboHeight);
        addRow.Place(ImGui.GetFrameHeight());
        if (M3Widgets.IconButton("##add", FontAwesomeIcon.Plus, "Add the chosen item at the end of the list", M3ButtonStyle.Tonal,
                diameter: ImGui.GetFrameHeight(), enabled: _autoGatherListsCache.NewGatherableIdx < gatherables.Count))
        {
            _plugin.AutoGatherListsManager.AddItem(list, gatherables[_autoGatherListsCache.NewGatherableIdx]);
            GatherBuddy.VulcanGatherPanel?.InvalidateCache();
        }

        addRow.Next(M3Widgets.ComboHeight, M3.Space1);
        var idx = _autoGatherListsCache.NewGatherableIdx;
        if (DrawFilteredGatherableCombo("##newItem", ref idx, "Add an item", SetInputWidth * 1.25f))
        {
            _autoGatherListsCache.NewGatherableIdx = idx;
            _plugin.AutoGatherListsManager.AddItem(list, gatherables[idx]);
            GatherBuddy.VulcanGatherPanel?.InvalidateCache();
        }

        var sortMode = (int)GatherBuddy.Config.AutoGatherConfig.AutoGatherListSort;
        var segWidth = M3Widgets.SegmentedWidth(AutoGatherSortSegments);
        addRow.Next(M3Widgets.SegmentedHeight, M3.Space2);
        var pickedSort = M3Widgets.SegmentedButtons("##agSortMode", AutoGatherSortSegments, sortMode, segWidth);
        if (pickedSort >= 0 && pickedSort != sortMode)
        {
            GatherBuddy.Config.AutoGatherConfig.AutoGatherListSort = (AutoGatherConfig.AutoGatherListSortMode)pickedSort;
            GatherBuddy.Config.Save();
            GatherBuddy.VulcanGatherPanel?.InvalidateCache();
        }

        ImGui.Dummy(new Vector2(0, M3.Space1));
        GatherBuddy.VulcanGatherPanel?.DrawDetailedItemTable(list, visibleItemIndices, _autoGatherListsCache.ItemFilter, filteringItems,
            _autoGatherListsCache.FilteredGatherables);
    }

    private bool DrawFilteredGatherableCombo(string id, ref int index, string emptyText, float width)
    {
        var gatherables = _autoGatherListsCache.FilteredGatherables;
        return M3Widgets.Combo(id, ref index, gatherables.Count, i => gatherables[i].Name[GatherBuddy.Language], width, emptyText, true);
    }

    private static bool DrawSplitter(string id)
    {
        var scale = M3.Scale;
        var width = 8f * scale;
        ImGui.InvisibleButton(id, new Vector2(width, -1f));
        var hovered = ImGui.IsItemHovered();
        var active = ImGui.IsItemActive();
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var x = MathF.Round((min.X + max.X) * 0.5f);
        var s = M3.Scheme;
        ImGui.GetWindowDrawList().AddLine(new Vector2(x, min.Y + 4f * scale), new Vector2(x, max.Y - 4f * scale),
            M3.U32(active || hovered ? s.Primary : s.OutlineVariant, active ? 1f : hovered ? 0.8f : 0.55f), (active || hovered ? 2f : 1f) * scale);
        if (hovered || active)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
        }

        return active;
    }

    private void DrawAutoGatherPage()
    {
        using var id = ImRaii.PushId("AutoGatherLists");
        GatherBuddy.VulcanGatherPanel?.DrawAutoGatherControls();

        var selectorWidth = AutoGatherListSelector.SelectorWidth;
        using (var child = ImRaii.Child("AutoGatherListSelector", new Vector2(selectorWidth, -1), false))
        {
            if (child)
            {
                _autoGatherListsCache.Selector.Draw();
            }
        }

        ImGui.SameLine(0f, 0f);
        if (DrawSplitter("##splitter"))
        {
            var delta = ImGui.GetIO().MouseDelta.X;
            selectorWidth += delta;
            selectorWidth = Math.Clamp(selectorWidth, 150f * Scale, ImGui.GetWindowWidth() * 0.5f);
            AutoGatherListSelector.SelectorWidth = selectorWidth;
        }

        ImGui.SameLine(0f, 0f);

        ItemDetailsWindow.Draw("목록 상세 정보", DrawAutoGatherListsLine, () =>
        {
            if (_autoGatherListsCache.Selector.Selected != null)
            {
                DrawAutoGatherList(_autoGatherListsCache.Selector.Selected);
            }
            else
            {
                M3Widgets.EmptyState("##noList", "선택된 목록이 없습니다.", "왼쪽에서 목록을 선택하거나 새 목록을 만드세요.", FontAwesomeIcon.Robot);
            }
        });
    }
}