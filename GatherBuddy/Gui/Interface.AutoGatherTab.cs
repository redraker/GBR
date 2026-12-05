using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using GatherBuddy.AutoGather.Extensions;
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
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public partial class Interface
{
    private record class AutoGatherListsDragDropData(AutoGatherList List, IGatherable 아이템, int 아이템Idx)
    {
        public static string Label => "AutoGatherList아이템";
    }

    private class AutoGatherListsCache : IDisposable
    {
        public AutoGatherListsCache()
        {
            UpdateGatherables();
            WorldData.World장소sChanged += UpdateGatherables;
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
            var all = new List<(IGatherable 아이템, string 이름, int Index)>();
            var seen아이템Ids = new HashSet<uint>();
            foreach (var gatherable in GatherBuddy.GameData.Gatherables.Values)
            {
                if (HasWorldPositions(gatherable) && seen아이템Ids.Add(gatherable.아이템Id))
                {
                    all.Add((gatherable, gatherable.이름[GatherBuddy.Language], all.Count));
                }
            }

            foreach (var fish in GatherBuddy.GameData.Fishes.Values)
            {
                if (seen아이템Ids.Add(fish.아이템Id))
                {
                    all.Add((fish, fish.이름[GatherBuddy.Language], all.Count));
                }
            }

            all.Sort(static (lhs, rhs) =>
            {
                var order = string.Compare(lhs.이름, rhs.이름, StringComparison.CurrentCulture);
                return order != 0 ? order : lhs.Index.CompareTo(rhs.Index);
            });
            return all.ConvertAll(static entry => entry.아이템).AsReadOnly();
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
            WorldData.World장소sChanged -= UpdateGatherables;
            _plugin.AutoGatherListsManager.ListOrderChanged -= OnListOrderChanged;
        }

        public int NewGatherableIdx;
        public string 아이템Filter = string.Empty;
        public AutoGatherList? 아이템FilterList;
        public uint ActiveQuantityInputId;
    }

    private readonly AutoGatherListsCache _autoGatherListsCache;

    public AutoGatherList? CurrentAutoGatherList
        => _autoGatherListsCache.Selector.Selected;

    public static CraftingListDefinition? CurrentCraftingList
        => _plugin._vulcanWindow?.CurrentCraftingList;

    private static readonly string[] AutoGather아이템Columns = ["##drag", "##delete", "On", "아이템", "보유량", "목표량", "장소"];

    private void DrawAutoGatherListsLine()
    {
        var current = _autoGatherListsCache.Selector.Selected;
        var row = new Ui.Row(M3Widgets.ButtonHeight);
        row.Place(M3Widgets.IconButtonSize);
        if (M3Widgets.IconButton("##copy", FontAwesomeIcon.Copy, "Copy this auto-gather list to your clipboard", enabled: current != null))
        {
            try
            {
                ImGui.SetClipboardText(new AutoGatherList.Config(current!).ToBase64());
                Communicator.PrintClipboardMessage("Auto-gather list ", current!.이름);
            }
            catch (Exception e)
            {
                Communicator.PrintClipboardMessage("Auto-gather list ", current!.이름, e);
            }
        }

        if (Reflection.ArtisanExporter.ArtisanAssembly활성화)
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
                foreach (var kvp in GatherBuddy.AutoGather.ArtisanExporter.GetArtisanList이름s())
                {
                    if (M3Menu.아이템($"##artisan{kvp.Key}", kvp.Value, FontAwesomeIcon.ClipboardList, tooltip: $"{kvp.Value} ({kvp.Key})"))
                    {
                        Communicator.Print($"Importing '{kvp.Value}' from Artisan...");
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
            "If the config option to sort by location is not selected, items are gathered in the order of the enabled lists, then in the order of items in each list, "
          + "but timed nodes and fish are always prioritized.\n"
          + "Drag lists in the tree to move them, or onto a folder to put them in it.\n"
          + "Drag items by their handle to rearrange them, or onto another list in the tree to move them there.\n"
          + "In the Gather Window, hold Control and right-click an item to delete it from the list it belongs to.");
        row.Next(M3Widgets.IconButtonSize, M3.Space1);
        if (M3Widgets.IconButton("##discord", FontAwesomeIcon.Comments, "자동 채집 지원 디스코드 열기"))
        {
            OpenDiscord();
        }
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
            Dictionary<ReadOnlySeString, uint>? diadem아이템s = null;
            Lumina.Excel.ExcelSheet<Lumina.Excel.Sheets.아이템>? itemSheet = null;
            Dictionary<string, IGatherable> normal아이템s = [with(GatherBuddy.GameData.Gatherables.Count + GatherBuddy.GameData.Fishes.Count)];
            foreach (var gatherable아이템 in GatherBuddy.GameData.Gatherables.Values)
            {
                normal아이템s[gatherable아이템.이름[GatherBuddy.Language]] = gatherable아이템;
            }

            foreach (var fish아이템 in GatherBuddy.GameData.Fishes.Values)
            {
                normal아이템s[fish아이템.이름[GatherBuddy.Language]] = fish아이템;
            }

            var added = 0;
            foreach (Match match in matches)
            {
                var quantity = uint.Parse(match.Groups[1].Value);
                var item이름 = match.Groups[2].Value;

                if (normal아이템s.TryGetValue(item이름, out var item))
                {
                    if (item.장소s.Count == 0)
                    {
                        continue;
                    }
                }
                else
                {
                    itemSheet ??= Dalamud.GameData.GetExcelSheet<Lumina.Excel.Sheets.아이템>(GatherBuddy.Language);
                    if (diadem아이템s == null)
                    {
                        diadem아이템s = new Dictionary<ReadOnlySeString, uint>(Diadem.ApprovedToRaw아이템Ids.Count);
                        foreach (var (approvedId, raw아이템Id) in Diadem.ApprovedToRaw아이템Ids)
                        {
                            diadem아이템s[itemSheet.GetRow(approvedId).이름] = raw아이템Id;
                        }
                    }

                    if (!diadem아이템s.TryGetValue(item이름, out var rawId))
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
            if (list.활성화)
            {
                _plugin.AutoGatherListsManager.SetActive아이템s();
            }

            M3Snackbar.Show(added == 0 ? "클립보드에서 채집 가능한 아이템을 찾지 못했습니다." : $"Added {added} items from TeamCraft.",
                severity: added == 0 ? M3Severity.Warning : M3Severity.Neutral);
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
        if (Ui.CommitField("##list이름", "이름", list.이름, out var new이름, SetInputWidth, 64))
        {
            _plugin.AutoGatherListsManager.Change이름(list, new이름);
        }

        ImGui.SameLine(0, M3.Space2);
        if (Ui.CommitField("##listDesc", "설명", list.설명, out var newDesc, 2 * SetInputWidth, 128))
        {
            _plugin.AutoGatherListsManager.Change설명(list, newDesc);
        }

        var enabled = list.활성화;
        var switchHeight = M3Widgets.SwitchSize().Y;
        var checkboxHeight = Ui.LabeledCheckboxHeight;
        var row = new Ui.Row(MathF.Max(switchHeight, checkboxHeight));
        row.Place(switchHeight);
        if (M3Widgets.Switch("##list활성화", ref enabled) && enabled != list.활성화)
        {
            _plugin.AutoGatherListsManager.ToggleList(list);
        }

        M3Tooltip.Hovered("이 목록에서 활성화된 아이템을 채집합니다.");
        row.NextText(enabled ? "활성화" : "비활성화", M3TextStyle.Muted, M3.Space2);
        row.Next(checkboxHeight, M3.Space3 * 2);
        DrawAutoGatherListOption("대체 목록##list",
            "아이템s from fallback lists won't be auto-gathered on their own.\n"
          + "일반 목록의 아이템이 채집 지점에 없거나 필요한 수량을 모두 채집했다면\n"
          + "해당 지점에 대체 목록의 아이템이 있을 경우 대신 채집합니다.",
            list.Fallback, v => _plugin.AutoGatherListsManager.SetFallback(list, v));
        row.Next(checkboxHeight, M3.Space3);
        DrawAutoGatherListOption("목표 달성 시 제거##list",
            "인벤토리 보유량이 목표 수량에 도달하면 활성화된 아이템을 목록에서 제거합니다.",
            list.RemoveCompleted아이템s, v => _plugin.AutoGatherListsManager.SetRemoveCompleted아이템s(list, v));

        if (!ReferenceEquals(_autoGatherListsCache.아이템FilterList, list))
        {
            _autoGatherListsCache.아이템FilterList = list;
            _autoGatherListsCache.아이템Filter = string.Empty;
            _autoGatherListsCache.ActiveQuantityInputId = 0;
        }

        ImGui.Dummy(new Vector2(0, M3.Space1));
        var itemFilter = _autoGatherListsCache.아이템Filter;
        if (M3Widgets.SearchField("##autoGather아이템Filter", "아이템 검색", ref itemFilter, 220f * M3.Scale))
        {
            _autoGatherListsCache.아이템Filter = itemFilter;
        }

        M3Tooltip.Hovered("이름으로 아이템을 검색합니다. 검색 중에는 순서를 변경할 수 없습니다.");

        var filterKeywords = _autoGatherListsCache.아이템Filter.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var filtering아이템s = filterKeywords.Length > 0;
        var visible아이템Indices = new List<int>(list.아이템s.Count);
        for (var i = 0; i < list.아이템s.Count; ++i)
        {
            var item이름 = list.아이템s[i].이름[GatherBuddy.Language].ToString();
            if (Array.TrueForAll(filterKeywords, keyword => item이름.Contains(keyword, StringComparison.OrdinalIgnoreCase)))
            {
                visible아이템Indices.Add(i);
            }
        }

        var visible아이템s = visible아이템Indices.ConvertAll(index => list.아이템s[index]);
        var rowTop = ImGui.Get아이템RectMin().Y;
        var rowHeight = ImGui.Get아이템RectSize().Y;

        void SameRow(float height)
        {
            ImGui.SameLine(0, M3.Space1);
            ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, rowTop + (rowHeight - height) * 0.5f));
        }

        SameRow(M3Widgets.IconButtonSize);
        if (M3Widgets.IconButton("##enableVisible", FontAwesomeIcon.Check, "표시된 아이템 활성화", enabled: visible아이템s.Count > 0))
        {
            _plugin.AutoGatherListsManager.Change활성화(list, visible아이템s, true);
        }

        SameRow(M3Widgets.IconButtonSize);
        if (M3Widgets.IconButton("##disableVisible", FontAwesomeIcon.Ban, "표시된 아이템 비활성화", enabled: visible아이템s.Count > 0))
        {
            _plugin.AutoGatherListsManager.Change활성화(list, visible아이템s, false);
        }

        SameRow(ImGui.GetTextLineHeight());
        M3Text.Draw(filtering아이템s ? $"{visible아이템s.Count} of {list.아이템s.Count} items" : $"{list.아이템s.Count} items", M3TextStyle.Muted);

        var excludedGatherables = new List<IGatherable>(list.아이템s.Count);
        foreach (var list아이템 in list.아이템s)
        {
            if (list아이템 is Gatherable)
            {
                excludedGatherables.Add(list아이템);
            }
        }

        _autoGatherListsCache.SetExcludedGatherbales(excludedGatherables);
        DrawAutoGather아이템Table(list, visible아이템Indices, filtering아이템s);
    }

    private bool DrawFilteredGatherableCombo(string id, ref int index, string emptyText, float width)
    {
        var gatherables = _autoGatherListsCache.FilteredGatherables;
        return M3Widgets.Combo(id, ref index, gatherables.Count, i => gatherables[i].이름[GatherBuddy.Language], width, emptyText, true);
    }

    private void DrawAutoGather아이템Table(AutoGatherList list, List<int> visible아이템Indices, bool filtering아이템s)
    {
        var gatherables = _autoGatherListsCache.FilteredGatherables;
        int changeIndex = -1, change아이템Index = -1, deleteIndex = -1;
        var comboWidth = SetInputWidth * 1.25f;
        var rowHeight = M3Widgets.NumberFieldHeight;

        using (var style = M3Table.PushStyle())
        {
            var haveWidth = MathF.Ceiling(M3Text.Measure("보유량", M3TextStyle.Label).X);
            var wantWidth = MathF.Max(MathF.Ceiling(M3Text.Measure("목표량", M3TextStyle.Label).X), M3Widgets.NumberFieldWidth(true));
            var haveTexts = new string[visible아이템Indices.Count];
            var quantities = new int[visible아이템Indices.Count];
            for (var rowIdx = 0; rowIdx < visible아이템Indices.Count; ++rowIdx)
            {
                var row아이템 = list.아이템s[visible아이템Indices[rowIdx]];
                var haveText = row아이템.GetTotalCount(list.UsesRetainerInventory).ToString("N0");
                haveTexts[rowIdx] = haveText;
                haveWidth = MathF.Max(haveWidth, MathF.Ceiling(ImGui.CalcTextSize(haveText).X));

                var rowQuantity = list.Quantities.TryGetValue(row아이템, out var q) ? (int)q : 1;
                quantities[rowIdx] = rowQuantity;
                wantWidth = MathF.Max(wantWidth, M3Widgets.NumberFieldWidth(rowQuantity.ToString(CultureInfo.InvariantCulture), true));
            }

            wantWidth = MathF.Ceiling(Ui.ActiveNumberFieldWidth(ref _autoGatherListsCache.ActiveQuantityInputId, wantWidth, true));

            using (var table = ImRaii.Table("##autoGather아이템s", AutoGather아이템Columns.Length,
                       ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.ScrollX))
            {
                if (table)
                {
                    foreach (var column in AutoGather아이템Columns)
                    {
                        ImGui.TableSetupColumn(column);
                    }

                    var headerHeight = list.아이템s.Count > 0 ? M3Widgets.CheckboxHitSize().Y : 0f;
                    ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
                    foreach (var column in AutoGather아이템Columns)
                    {
                        ImGui.TableNextColumn();
                        if (column == "On" && list.아이템s.Count > 0)
                        {
                            var all활성화 = true;
                            var any활성화 = false;
                            foreach (var list아이템 in list.아이템s)
                            {
                                if (list.활성화아이템s[list아이템])
                                {
                                    any활성화 = true;
                                }
                                else
                                {
                                    all활성화 = false;
                                }
                            }

                            if (M3Widgets.Checkbox("##all활성화", ref all활성화, mixed: !all활성화 && any활성화))
                            {
                                _plugin.AutoGatherListsManager.Change활성화(list, [.. list.아이템s], all활성화);
                            }

                            M3Tooltip.Hovered((all활성화 ? "비활성화" : "활성화") + " 목록의 모든 아이템");
                        }
                        else if (!column.StartsWith("##"))
                        {
                            Ui.TableHeader(column, headerHeight);
                        }
                    }

                    for (var rowIdx = 0; rowIdx < visible아이템Indices.Count; ++rowIdx)
                    {
                        var i = visible아이템Indices[rowIdx];
                        var item = list.아이템s[i];
                        using var id = ImRaii.PushId((int)item.아이템Id);

                        ImGui.TableNextColumn();
                        DrawAutoGather아이템Handle(list, item, i, filtering아이템s, rowHeight);

                        ImGui.TableNextColumn();
                        Ui.CenterInRow(rowHeight, ImGui.GetFrameHeight());
                        if (M3Widgets.IconButton("##delete", FontAwesomeIcon.Trash, "목록에서 이 아이템 제거", diameter: ImGui.GetFrameHeight()))
                        {
                            deleteIndex = i;
                        }

                        ImGui.TableNextColumn();
                        Ui.CenterInRow(rowHeight, M3Widgets.CheckboxHitSize().Y);
                        var enabled = list.활성화아이템s[item];
                        if (M3Widgets.Checkbox("##enabled", ref enabled))
                        {
                            _plugin.AutoGatherListsManager.Change활성화(list, item, enabled);
                        }

                        ImGui.TableNextColumn();
                        Ui.CenterInRow(rowHeight, M3Widgets.ComboHeight);
                        var newIdx = -1;
                        if (DrawFilteredGatherableCombo("##item", ref newIdx, item.이름[GatherBuddy.Language], comboWidth) && newIdx >= 0)
                        {
                            changeIndex = i;
                            change아이템Index = newIdx;
                        }

                        ImGui.TableNextColumn();
                        Ui.RightAlignedFixed(haveTexts[rowIdx], haveWidth, rowHeight);
                        M3Tooltip.Hovered(list.UsesRetainerInventory ? "인벤토리 및 집사 보유량" : "인벤토리 보유량");

                        ImGui.TableNextColumn();
                        var quantity = quantities[rowIdx];
                        var prevActiveId = ImGuiP.GetActiveID();
                        if (M3Widgets.NumberField("##quantity", ref quantity, wantWidth, 1, 1, int.MaxValue))
                        {
                            _plugin.AutoGatherListsManager.ChangeQuantity(list, item, (uint)Math.Max(1, quantity));
                        }

                        Ui.TrackActiveInput(ref _autoGatherListsCache.ActiveQuantityInputId, prevActiveId);

                        ImGui.TableNextColumn();
                        Ui.CenterInRow(rowHeight, M3Widgets.ComboHeight);
                        if (Draw장소Input(item, list.Preferred장소s.GetValueOrDefault(item), out var newLoc))
                        {
                            _plugin.AutoGatherListsManager.ChangePreferred장소(list, item, newLoc);
                        }
                    }

                    using var addId = ImRaii.PushId(-1);
                    ImGui.TableNextColumn();
                    ImGui.TableNextColumn();
                    Ui.CenterInRow(M3Widgets.ComboHeight, ImGui.GetFrameHeight());
                    if (M3Widgets.IconButton("##add", FontAwesomeIcon.Plus, "선택한 아이템을 목록 끝에 추가", M3ButtonStyle.Tonal,
                            diameter: ImGui.GetFrameHeight(), enabled: _autoGatherListsCache.NewGatherableIdx < gatherables.Count))
                    {
                        _plugin.AutoGatherListsManager.Add아이템(list, gatherables[_autoGatherListsCache.NewGatherableIdx]);
                    }

                    ImGui.TableNextColumn();
                    ImGui.TableNextColumn();
                    var idx = _autoGatherListsCache.NewGatherableIdx;
                    if (DrawFilteredGatherableCombo("##new아이템", ref idx, "아이템 추가", comboWidth))
                    {
                        _autoGatherListsCache.NewGatherableIdx = idx;
                        _plugin.AutoGatherListsManager.Add아이템(list, gatherables[idx]);
                    }

                    ImGui.TableNextColumn();
                    ImGui.Dummy(new Vector2(haveWidth, 0f));

                    ImGui.TableNextColumn();
                    ImGui.Dummy(new Vector2(wantWidth, 0f));
                }
            }
        }

        if (visible아이템Indices.Count == 0 && list.아이템s.Count > 0)
        {
            M3Text.Draw("검색 결과가 없습니다.", M3TextStyle.Faint);
        }

        if (deleteIndex >= 0)
        {
            _plugin.AutoGatherListsManager.Remove아이템(list, deleteIndex);
        }

        if (changeIndex >= 0)
        {
            _plugin.AutoGatherListsManager.Change아이템(list, gatherables[change아이템Index], changeIndex);
        }
    }

    private void DrawAutoGather아이템Handle(AutoGatherList list, IGatherable item, int index, bool filtering아이템s, float height)
    {
        var size = new Vector2(M3Draw.MeasureIcon(FontAwesomeIcon.GripVertical).X + M3.Space2, height);
        var min = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##handle", size);
        var hovered = ImGui.Is아이템Hovered();
        M3Draw.IconCentered(ImGui.GetWindowDrawList(), FontAwesomeIcon.GripVertical, min, min + size,
            filtering아이템s ? M3Text.ColorOf(M3TextStyle.Faint) : hovered ? M3.Scheme.OnSurface : M3.Scheme.OnSurfaceVariant);
        if (filtering아이템s)
        {
            M3Tooltip.Hovered("아이템 순서를 변경하려면 검색어를 지우세요.");
            return;
        }

        if (hovered)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNs);
        }

        using (var source = ImRaii.DragDropSource())
        {
            if (source.Success)
            {
                _autoGatherListsCache.Selector.DragDrop아이템 = new AutoGatherListsDragDropData(list, item, index);
                ImGui.SetDragDropPayload(AutoGatherListsDragDropData.Label, []);
                ImGui.TextUnformatted(item.이름[GatherBuddy.Language]);
            }
        }

        using var target = ImRaii.DragDropTarget();
        var dragDropData = _autoGatherListsCache.Selector.DragDrop아이템;
        if (target.Success && !ImGui.AcceptDragDropPayload(AutoGatherListsDragDropData.Label).IsNull && dragDropData != null)
        {
            _plugin.AutoGatherListsManager.Move아이템(dragDropData.List, dragDropData.아이템Idx, index);
            _autoGatherListsCache.Selector.DragDrop아이템 = null;
        }
    }

    private static void DrawAutoGatherStatus()
    {
        var enabled = GatherBuddy.AutoGather.활성화;
        var status = GatherBuddy.AutoGather.AutoStatus;
        var compact = GatherBuddy.Config.Ui설명Tooltips;
        if (M3Widgets.RowSwitch(compact ? $"자동 채집: {status}###auto_gather_enabled" : "자동 채집###auto_gather_enabled", ref enabled,
                compact ? null : $"상태: {status}"))
        {
            GatherBuddy.AutoGather.활성화 = enabled;
        }
    }

    private static bool DrawSplitter(string id)
    {
        var scale = M3.Scale;
        var width = 8f * scale;
        ImGui.InvisibleButton(id, new Vector2(width, -1f));
        var hovered = ImGui.Is아이템Hovered();
        var active = ImGui.Is아이템Active();
        var min = ImGui.Get아이템RectMin();
        var max = ImGui.Get아이템RectMax();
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
        DrawAutoGatherStatus();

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

        아이템DetailsWindow.Draw("목록 상세 정보", DrawAutoGatherListsLine, () =>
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