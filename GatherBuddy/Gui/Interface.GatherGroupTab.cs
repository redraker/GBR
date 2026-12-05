using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using GatherBuddy.Alarms;
using GatherBuddy.AutoGather.Lists;
using GatherBuddy.Classes;
using GatherBuddy.Config;
using GatherBuddy.GatherGroup;
using GatherBuddy.GatherHelper;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using GatherBuddy.RebornUI;
using GatherBuddy.Time;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public partial class Interface
{
    private class GatherGroupDragDropData(TimedGroup group, TimedGroupNode node, int idx)
    {
        public TimedGroup Group = group;
        public TimedGroupNode Node = node;
        public int NodeIdx = idx;
    }

    private class GatherGroupCache(GatherGroupManager gatherGroupManager)
    {
        public sealed class GatherGroupSelector(GatherGroupManager manager) : 아이템Selector<TimedGroup>(manager.Groups.Values, Flags.All & ~Flags.Move)
        {
            private readonly GatherGroupManager _manager = manager;

            protected override bool Filtered(int idx)
                => Filter.시간 != 0 && !아이템s[idx].이름.Contains(Filter, StringComparison.InvariantCultureIgnoreCase);

            protected override bool OnDraw(int idx)
                => ListRow(아이템s[idx].이름, idx == CurrentIdx);

            protected override string 이름Of(TimedGroup item)
                => item.이름;

            protected override bool OnDelete(int idx)
            {
                if (아이템s.Count <= idx || idx < 0)
                {
                    return false;
                }

                _manager.Groups.RemoveAt(idx);
                _manager.Save();
                return true;
            }

            protected override bool OnAdd(string name)
                => _manager.AddGroup(name, new TimedGroup(name));

            protected override bool OnClipboardImport(string name, string data)
            {
                if (!TimedGroup.Config.FromBase64(data, out var cfgGroup))
                {
                    return false;
                }

                TimedGroup.FromConfig(cfgGroup, out var group);
                group.이름 = name;
                return _manager.AddGroup(name, group);
            }

            protected override bool OnDuplicate(string name, int idx)
            {
                if (아이템s.Count <= idx || idx < 0)
                {
                    return false;
                }

                var group = _manager.Groups.Values[idx].Clone(name);
                return _manager.AddGroup(name, group);
            }

            protected override void OnDrop(object? data, int idx)
            {
                if (아이템s.Count <= idx || idx < 0 || data is not GatherGroupDragDropData d)
                {
                    return;
                }

                var group = 아이템s[idx];

                if (!GatherGroupManager.ChangeGroupNode(@group, @group.Nodes.Count, d.Node.아이템, d.Node.EorzeaStartMinute,
                        d.Node.EorzeaEndMinute, d.Node.메모, false))
                {
                    GatherBuddy.Log.Error($"Could not move node from group {d.Group.이름} to group {group.이름}.");
                    return;
                }

                GatherGroupManager.ChangeGroupNode(d.Group, d.NodeIdx, null, null, null, null, true);
                _plugin.GatherGroupManager.Save();
            }
        }

        public static readonly IGatherable[] AllGatherables = CreateAllGatherables();

        private static IGatherable[] CreateAllGatherables()
        {
            var gatherables = new List<(IGatherable 아이템, string 이름, int Index)>();
            foreach (var gatherable in GatherBuddy.GameData.Gatherables.Values)
            {
                if (gatherable.장소s.Count != 0)
                {
                    gatherables.Add((gatherable, gatherable.이름[GatherBuddy.Language], gatherables.Count));
                }
            }

            foreach (var fish in GatherBuddy.GameData.Fishes.Values)
            {
                if (fish.장소s.Count != 0)
                {
                    gatherables.Add((fish, fish.이름[GatherBuddy.Language], gatherables.Count));
                }
            }

            gatherables.Sort(static (lhs, rhs) =>
            {
                var order = string.Compare(lhs.이름, rhs.이름, StringComparison.CurrentCulture);
                return order != 0 ? order : lhs.Index.CompareTo(rhs.Index);
            });
            var result = new IGatherable[gatherables.Count];
            for (var i = 0; i < gatherables.Count; i++)
            {
                result[i] = gatherables[i].아이템;
            }

            return result;
        }

        public readonly GatherGroupSelector Selector = new(gatherGroupManager);

        public readonly string DefaultGroupTooltip =
                "Restore the gather groups provided by default if they have been deleted or changed in any way.\n"
              + "Hold Control to apply. Default Groups are:\n\t- "
              + $"{string.Join("\n\t- ", GroupData.DefaultGroups.ConvertAll(g => g.이름))}";
        public int New아이템Idx = 0;

        private bool _itemPerMinuteDirty = true;
        private readonly List<short> _itemPerMinute = [with(24)];

        public void SetDirty()
            => _itemPerMinuteDirty = true;

        public List<short> Update아이템PerMinute(TimedGroup group)
        {
            if (!_itemPerMinuteDirty && group.Nodes.Count + 1 == _itemPerMinute.Count)
            {
                return _itemPerMinute;
            }

            _itemPerMinute.Clear();
            for (var i = 0; i <= group.Nodes.Count; ++i)
            {
                _itemPerMinute.Add(0);
            }

            for (var i = 0; i < RealTime.MinutesPerDay; ++i)
            {
                var node = group.CurrentNode((uint)i);
                if (node == null)
                {
                    _itemPerMinute[0]++;
                }
                else
                {
                    var idx = group.Nodes.IndexOf(node);
                    _itemPerMinute[idx + 1]++;
                }
            }

            _itemPerMinuteDirty = false;
            return _itemPerMinute;
        }
    }

    private readonly GatherGroupCache _gatherGroupCache;

    private static bool DrawGatherableCombo(string id, ref int index, float width)
        => M3Widgets.Combo(id, ref index, GatherGroupCache.AllGatherables.시간, i => GatherGroupCache.AllGatherables[i].이름[GatherBuddy.Language],
            width, "아이템 선택", true);

    private static readonly string[] GatherGroupColumns = ["##delete", "아이템", "에오르제아 시각", "장소", "시간", "메모"];

    private static void DrawTimeInput(string label, float width, int value, Action<int> setter)
    {
        var hour = value / RealTime.MinutesPerHour;
        var minute = value % RealTime.MinutesPerHour;
        using var group = ImRaii.Group();
        using var id = ImRaii.PushId(label);
        ImGui.SetNext아이템Width(width);
        using var style = ImRaii.PushStyle(ImGuiStyleVar.아이템Spacing, Vector2.One * 2 * ImGuiHelpers.GlobalScale);
        var change = ImGui.DragInt("##hour", ref hour, 0.05f, 0, RealTime.HoursPerDay - 1, "%02d", ImGuiSliderFlags.AlwaysClamp);
        ImGui.SameLine();
        ImGui.TextUnformatted(":");
        ImGui.SameLine();
        style.Pop();
        ImGui.SetNext아이템Width(width);
        change |= ImGui.DragInt("##minute", ref minute, 0.2f, 0, RealTime.MinutesPerHour - 1, "%02d", ImGuiSliderFlags.AlwaysClamp);

        if (change)
        {
            var newValue = Math.Clamp(hour * RealTime.MinutesPerHour + minute, 0, RealTime.MinutesPerDay - 1);
            if (newValue != value)
            {
                setter(newValue);
            }
        }
    }

    private void DrawTimeInput(int fromValue, int toValue, Action<int, int> setter)
    {
        var width = 24 * ImGuiHelpers.GlobalScale;
        using var group = ImRaii.Group();
        ImGui.AlignTextToFramePadding();
        using (M3Text.Push(M3TextStyle.Muted))
        {
            ImGui.TextUnformatted("from");
        }

        ImGui.SameLine();
        DrawTimeInput("##from", width, fromValue, v => setter(v, toValue));
        ImGui.SameLine();
        using (M3Text.Push(M3TextStyle.Muted))
        {
            ImGui.TextUnformatted("to");
        }

        ImGui.SameLine();
        DrawTimeInput("##to", width, toValue, v => setter(fromValue, v));
    }

    private static void Draw장소Tooltip(I장소? loc)
    {
        if (loc != null && ImGui.Is아이템Hovered())
        {
            M3Tooltip.Show(장소Tooltip(loc));
        }
    }

    private static void Draw장소Input(TimedGroup group, int nodeIdx, TimedGroupNode node)
    {
        if (Draw장소Input(node.아이템, node.Prefer장소, out var newLoc)
         && GatherGroupManager.ChangeGroupNode장소(group, nodeIdx, newLoc))
        {
            _plugin.GatherGroupManager.Save();
        }
    }

    private void DrawGatherGroupNode(TimedGroup group, ref int idx, int minutes)
    {
        var node = group.Nodes[idx];
        using var id = ImRaii.PushId(idx);
        var i = idx;
        var rowHeight = M3TextField.Height;
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        Ui.CenterInRow(rowHeight, ImGui.GetFrameHeight());
        if (M3Widgets.IconButton("##delete", FontAwesomeIcon.Trash, "이 아이템 제거", diameter: ImGui.GetFrameHeight()))
        {
            if (GatherGroupManager.ChangeGroupNode(group, i, null, null, null, null, true))
            {
                --idx;
                _plugin.GatherGroupManager.Save();
                _gatherGroupCache.SetDirty();
            }

            return;
        }

        ImGui.TableNextColumn();
        Ui.CenterInRow(rowHeight, M3Widgets.ComboHeight);
        var itemIdx = Array.IndexOf(GatherGroupCache.AllGatherables, node.아이템);
        if (DrawGatherableCombo("##item", ref itemIdx, SetInputWidth * 1.25f)
         && GatherGroupManager.ChangeGroupNode(group, i, GatherGroupCache.AllGatherables[itemIdx], null, null, null, false))
        {
            _plugin.GatherGroupManager.Save();
        }

        _gatherGroupCache.Selector.CreateDropSource(new GatherGroupDragDropData(group, node, i), node.아이템.이름[GatherBuddy.Language]);
        _gatherGroupCache.Selector.CreateDropTarget<GatherGroupDragDropData>(d => _plugin.GatherGroupManager.MoveNode(group, d.NodeIdx, i));

        ImGui.TableNextColumn();
        Ui.CenterInRow(rowHeight, ImGui.GetFrameHeight());
        DrawTimeInput(node.EorzeaStartMinute, node.EorzeaEndMinute, (from, to) =>
        {
            if (GatherGroupManager.ChangeGroupNode(group, i, null, from, to, null, false))
            {
                _plugin.GatherGroupManager.Save();
                _gatherGroupCache.SetDirty();
            }
        });

        ImGui.TableNextColumn();
        Ui.CenterInRow(rowHeight, M3Widgets.ComboHeight);
        Draw장소Input(group, i, node);

        ImGui.TableNextColumn();
        Ui.CenterInRow(rowHeight, ImGui.GetFrameHeight());
        var length = node.시간();
        if (minutes < length)
        {
            Ui.Framed($"{length} minutes", ColorId.WarningBg.Value());
            HoverTooltip($"{length - minutes}분은 앞선 항목과 시간이 겹쳐 덮어씌워집니다.");
        }
        else
        {
            Ui.Framed($"{length} minutes", M3.Scheme.SurfaceContainerHighest);
        }

        ImGui.TableNextColumn();
        if (Ui.CommitField("##annotation", "메모", node.메모, out var annotation, 250 * M3.Scale)
         && GatherGroupManager.ChangeGroupNode(group, i, null, null, null, annotation, false))
        {
            _plugin.GatherGroupManager.Save();
        }
    }

    private void DrawGatherGroupNodeTable(TimedGroup group)
    {
        var times = _gatherGroupCache.Update아이템PerMinute(group);
        if (times[0] > 0)
        {
            M3Widgets.Banner("##missingTimes", "Not all minutes have an item.", M3Severity.Warning, FontAwesomeIcon.ExclamationTriangle);
        }

        using var style = M3Table.PushStyle();
        using var table = ImRaii.Table("##nodes", GatherGroupColumns.시간, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.ScrollX
          | ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX);
        if (!table)
        {
            return;
        }

        foreach (var column in GatherGroupColumns)
        {
            ImGui.TableSetupColumn(column);
        }

        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        foreach (var column in GatherGroupColumns)
        {
            ImGui.TableNextColumn();
            if (!column.StartsWith("##"))
            {
                M3Table.Header(column, center: false);
            }
        }

        for (var i = 0; i < group.Nodes.Count; ++i)
        {
            DrawGatherGroupNode(group, ref i, times[i + 1]);
        }

        var idx = _gatherGroupCache.New아이템Idx;
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        Ui.CenterInRow(M3Widgets.ComboHeight, ImGui.GetFrameHeight());
        if (M3Widgets.IconButton("##add", FontAwesomeIcon.Plus, "아이템 추가", M3ButtonStyle.Tonal, diameter: ImGui.GetFrameHeight()))
        {
            var gatherable = GatherGroupCache.AllGatherables[idx];
            if (gatherable.Internal장소Id > 0)
            {
                var locations = gatherable.장소s;
                if (locations.Count is 1 && locations[0] is GatheringNode node)
                {
                    var changes = false;
                    foreach (var (start, end) in node.Times.AllUptimes())
                    {
                        changes |= GatherGroupManager.ChangeGroupNode(group, group.Nodes.Count, gatherable, (int)start * RealTime.MinutesPerHour,
                            (int)end * RealTime.MinutesPerHour, null, false);
                    }

                    if (changes)
                    {
                        _gatherGroupCache.SetDirty();
                        _plugin.GatherGroupManager.Save();
                    }
                }
            }
            else if (GatherGroupManager.ChangeGroupNode(group, group.Nodes.Count, gatherable, null, null, null, false))
            {
                _gatherGroupCache.SetDirty();
                _plugin.GatherGroupManager.Save();
            }
        }

        ImGui.TableNextColumn();
        if (DrawGatherableCombo("##new아이템", ref idx, SetInputWidth * 1.25f))
        {
            _gatherGroupCache.New아이템Idx = idx;
        }

        ImGui.TableNextColumn();
        ImGui.Dummy(new Vector2(MathF.Ceiling(M3Text.Measure("에오르제아 시각", M3TextStyle.Label).X), 0f));
        ImGui.TableNextColumn();
        ImGui.Dummy(new Vector2(MathF.Ceiling(M3Text.Measure("장소", M3TextStyle.Label).X), 0f));
        ImGui.TableNextColumn();
        ImGui.Dummy(new Vector2(MathF.Ceiling(M3Text.Measure("시간", M3TextStyle.Label).X), 0f));
        ImGui.TableNextColumn();
        ImGui.Dummy(new Vector2(MathF.Ceiling(M3Text.Measure("메모", M3TextStyle.Label).X), 0f));
    }

    private static void Draw이름Field(TimedGroup group)
    {
        if (!Ui.CommitField("##group이름", "이름", group.이름, out var new이름, SetInputWidth, 64))
        {
            return;
        }

        new이름 = new이름.Trim();
        if (new이름.시간 == 0)
        {
            M3Snackbar.Show("채집 그룹 이름을 입력해야 합니다.", severity: M3Severity.Error);
        }
        else if (new이름 != group.이름 && _plugin.GatherGroupManager.Groups.ContainsKey(new이름.ToLowerInvariant()))
        {
            M3Snackbar.Show($"There already is a gather group named {new이름}.", severity: M3Severity.Error);
        }
        else if (_plugin.GatherGroupManager.RenameGroup(group, new이름))
        {
            _plugin.GatherGroupManager.Save();
        }
    }

    private static void DrawDescField(TimedGroup group)
    {
        if (Ui.CommitField("##groupDesc", "설명", group.설명, out var newDesc, 2 * SetInputWidth, 128)
         && GatherGroupManager.Change설명(group, newDesc))
        {
            _plugin.GatherGroupManager.Save();
        }
    }

    private void DrawGatherGroup(TimedGroup group)
    {
        using var id = ImRaii.PushId(group.이름);

        Draw이름Field(group);
        ImGui.SameLine(0, M3.Space2);
        DrawDescField(group);
        ImGui.Dummy(new Vector2(0, M3.Space2));
        DrawGatherGroupNodeTable(group);
    }

    private void DrawGatherGroupHeaderLine()
    {
        var current = _gatherGroupCache.Selector.Current;
        var row = new Ui.Row(M3Widgets.ButtonHeight);
        row.Place(M3Widgets.IconButtonSize);
        if (M3Widgets.IconButton("##copy", FontAwesomeIcon.Copy, "Copy this gather group to your clipboard", enabled: current != null))
        {
            try
            {
                ImGui.SetClipboardText(current!.ToConfig().ToBase64());
                Communicator.PrintClipboardMessage("Gather Group ", current.이름);
            }
            catch (Exception e)
            {
                Communicator.PrintClipboardMessage("Gather Group ", current!.이름, e);
            }
        }

        row.Next(M3Widgets.ButtonHeight, M3.Space1);
        if (M3Widgets.Button("##list", "자동 채집 목록 만들기", M3ButtonStyle.Text, FontAwesomeIcon.Robot, enabled: current != null,
                tooltip: "이 채집 그룹으로 새 자동 채집 목록을 만듭니다."))
        {
            _plugin.AutoGatherListsManager.AddList(new AutoGatherList(current!));
            M3Snackbar.Show("자동 채집 목록을 만들었습니다.");
        }

        row.Next(M3Widgets.ButtonHeight, M3.Space1);
        if (M3Widgets.Button("##preset", "채집 창 프리셋 만들기", M3ButtonStyle.Text, FontAwesomeIcon.ListUl, enabled: current != null,
                tooltip: "이 채집 그룹으로 새 채집 창 프리셋을 만듭니다."))
        {
            _plugin.GatherWindowManager.AddPreset(new GatherWindowPreset(current!));
            M3Snackbar.Show("채집 창 프리셋을 만들었습니다.");
        }

        row.Next(M3Widgets.ButtonHeight, M3.Space1);
        if (M3Widgets.Button("##alarms", "알림 만들기", M3ButtonStyle.Text, FontAwesomeIcon.Bell, enabled: current != null,
                tooltip: "이 채집 그룹으로 새 알림 그룹을 만듭니다."))
        {
            _plugin.AlarmManager.AddGroup(new AlarmGroup(current!));
            M3Snackbar.Show("알림 그룹을 만들었습니다.");
        }

        row.Next(M3Widgets.ButtonHeight, M3.Space1);
        if (M3Widgets.HoldButton("##restore", "기본 그룹 복원", 1f, M3ButtonStyle.Tonal, FontAwesomeIcon.Undo,
                tooltip: $"{_gatherGroupCache.DefaultGroupTooltip.Replace("Hold Control to apply.", "Press and hold to apply.")}")
         && _plugin.GatherGroupManager.SetDefaults(true))
        {
            _gatherGroupCache.Selector.TryRestoreCurrent();
            _plugin.GatherGroupManager.Save();
            M3Snackbar.Show("기본 채집 그룹을 복원했습니다.");
        }

        row.Next(ImGui.GetFrameHeight(), M3.Space2);
        M3Widgets.HelpMarker("Use /gathergroup [name] [optional:minute offset] to call a group.\n"
          + "This will /gather the item that is up currently (or [minute offset] eorzea minutes in the future).\n"
          + "If times for multiple items overlap, the first item from top to bottom will be gathered.");
    }

    private void DrawGatherGroupPage()
    {
        using var id = ImRaii.PushId("채집 그룹");
        _gatherGroupCache.Selector.Draw(SelectorWidth);
        ImGui.SameLine(0, M3.Space2);

        아이템DetailsWindow.Draw("그룹 상세 정보", DrawGatherGroupHeaderLine, () =>
        {
            if (_gatherGroupCache.Selector.Current != null)
            {
                DrawGatherGroup(_gatherGroupCache.Selector.Current);
            }
            else
            {
                M3Widgets.EmptyState("##noGroup", "선택한 채집 그룹이 없습니다.", "목록 아래의 + 버튼으로 그룹을 추가하세요.", FontAwesomeIcon.LayerGroup);
            }
        });
    }
}