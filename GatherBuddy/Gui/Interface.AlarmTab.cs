using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using GatherBuddy.알림;
using GatherBuddy.Config;
using GatherBuddy.GatherHelper;
using GatherBuddy.Plugin;
using GatherBuddy.RebornUI;
using GatherBuddy.Time;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public partial class Interface
{
    private static string CheckUnnamed(string name)
        => name.Length > 0 ? name : "<이름 없음>";

    private static string CheckUndescribed(string desc)
        => desc.Length > 0 ? desc : "<설명 없음>";

    private class AlarmWindowDragDropData(AlarmGroup group, Alarm alarm, int idx)
    {
        public AlarmGroup Group = group;
        public Alarm Alarm = alarm;
        public int AlarmIdx = idx;
    }

    private class AlarmCache(AlarmManager manager)
    {
        public sealed class AlarmSelector(AlarmManager manager) : 아이템Selector<AlarmGroup>(manager.알림, Flags.All)
        {
            private readonly AlarmManager _manager = manager;

            protected override bool Filtered(int idx)
                => Filter.Length != 0 && !아이템s[idx].이름.Contains(Filter, StringComparison.InvariantCultureIgnoreCase);

            protected override bool OnDraw(int idx)
                => ListRow(CheckUnnamed(아이템s[idx].이름), idx == CurrentIdx, !아이템s[idx].활성화);

            protected override string 이름Of(AlarmGroup item)
                => item.이름;

            protected override bool OnDelete(int idx)
            {
                _manager.DeleteGroup(idx);
                return true;
            }

            protected override bool OnAdd(string name)
            {
                _manager.AddGroup(name);
                return true;
            }

            protected override bool OnClipboardImport(string name, string data)
            {
                if (!AlarmGroup.Config.FromBase64(data, out var configGroup))
                {
                    return false;
                }

                var alarms = new List<Alarm>();
                var configAlarmCount = 0;
                foreach (var alarmConfig in configGroup.알림)
                {
                    configAlarmCount++;
                    if (Alarm.FromConfig(alarmConfig, out var alarm) && alarm != null)
                    {
                        alarms.Add(alarm);
                    }
                }

                var group = new AlarmGroup()
                {
                    이름 = name,
                    설명 = configGroup.설명,
                    활성화 = false,
                    알림 = alarms,
                };

                if (group.알림.Count < configAlarmCount)
                {
                    GatherBuddy.Log.Warning("잘못된 알림은 건너뜀");
                }

                _manager.AddGroup(group);
                return true;
            }

            protected override bool OnDuplicate(string name, int idx)
            {
                var group = _manager.알림[idx].Clone();
                group.이름 = name;
                _manager.AddGroup(group);
                return true;
            }

            protected override void OnDrop(object? data, int idx)
            {
                if (data is not AlarmWindowDragDropData obj)
                {
                    return;
                }

                var group = _plugin.AlarmManager.알림[idx];
                _plugin.AlarmManager.DeleteAlarm(obj.Group, obj.AlarmIdx);
                _plugin.AlarmManager.AddAlarm(group, obj.Alarm);
            }

            protected override bool OnMove(int idx1, int idx2)
            {
                _manager.MoveGroup(idx1, idx2);
                return idx1 != idx2;
            }
        }

        public static readonly 소리s[] 소리Ids = Array.FindAll(Enum.GetValues<소리s>(), s => s != 소리s.Unknown);

        public static readonly string[] 소리Id이름s = Array.ConvertAll(소리Ids, s => s == 소리s.None ? "소리 없음" : $"소리 {s.ToIdx()}");

        public readonly AlarmSelector Selector = new(manager);

        public string New이름 = string.Empty;
        public int New아이템Idx;
        public bool New활성화;
        public bool NewPrintMessage;
        public int New소리Idx;
        public int NewSecondOffset;
        public uint ActiveOffsetInputId;

        public Alarm CreateAlarm()
            => new(GatherBuddy.UptimeManager.TimedGatherables[New아이템Idx])
            {
                활성화 = New활성화,
                SecondOffset = NewSecondOffset,
                PrintMessage = NewPrintMessage,
                이름 = New이름,
                소리Id = 소리Ids[New소리Idx],
            };
    }

    private readonly AlarmCache _alarmCache;

    private static readonly string[] AlarmColumns = ["##delete", "이름", "On", "아이템", "몇 초 전 알림", "채팅", "소리", "장소", "다음"];

    private static float Alarm아이템Width
        => SetInputWidth * 1.15f;

    private static float Alarm소리Width
        => 120 * M3.Scale;

    private static bool DrawTimed아이템Combo(string id, ref int index)
    {
        var items = GatherBuddy.UptimeManager.TimedGatherables;
        return M3Widgets.Combo(id, ref index, items.Length, i => items[i].이름[GatherBuddy.Language], Alarm아이템Width, "아이템 선택", true);
    }

    private void DrawAlarmInfo(ref int alarmIdx, AlarmGroup group, float offsetWidth)
    {
        var alarm = group.알림[alarmIdx];
        using var id = ImRaii.PushId(alarmIdx);

        var rowHeight = M3Widgets.NumberFieldHeight;
        ImGui.Table다음Row();
        ImGui.Table다음Column();
        Ui.CenterInRow(rowHeight, ImGui.GetFrameHeight());
        if (M3Widgets.IconButton("##delete", FontAwesomeIcon.Trash, "이 알림 삭제", diameter: ImGui.GetFrameHeight()))
        {
            _plugin.AlarmManager.DeleteAlarm(group, alarmIdx--);
            return;
        }

        ImGui.Table다음Column();
        var name = alarm.이름;
        if (M3TextField.Draw("##name", CheckUnnamed(string.Empty), ref name, SetInputWidth, 64))
        {
            _plugin.AlarmManager.ChangeAlarm이름(group, alarmIdx, name);
        }

        M3Tooltip.Hovered("이름s are optional and can be used in the alarm message that is printed to chat.");

        ImGui.Table다음Column();
        Ui.CenterInRow(rowHeight, M3Widgets.CheckboxHitSize().Y);
        var enabled = alarm.활성화;
        if (M3Widgets.Checkbox("##enabled", ref enabled) && enabled != alarm.활성화)
        {
            _plugin.AlarmManager.ToggleAlarm(group, alarmIdx);
        }

        M3Tooltip.Hovered("이 알림을 활성화합니다.");

        ImGui.Table다음Column();
        Ui.CenterInRow(rowHeight, M3Widgets.ComboHeight);
        var itemIdx = alarm.아이템.Internal장소Id - 1;
        if (DrawTimed아이템Combo("##item", ref itemIdx))
        {
            _plugin.AlarmManager.ChangeAlarm아이템(group, alarmIdx, GatherBuddy.UptimeManager.TimedGatherables[itemIdx]);
        }

        _alarmCache.Selector.CreateDropSource(new AlarmWindowDragDropData(group, alarm, alarmIdx), alarm.아이템.이름[GatherBuddy.Language]);
        var localIdx = alarmIdx;
        _alarmCache.Selector.CreateDropTarget<AlarmWindowDragDropData>(d => _plugin.AlarmManager.MoveAlarm(group, d.AlarmIdx, localIdx));

        ImGui.Table다음Column();
        var secondOffset = alarm.SecondOffset;
        var prevActiveId = ImGuiP.GetActiveID();
        if (M3Widgets.NumberField("##offset", ref secondOffset, offsetWidth, 10, 0, RealTime.SecondsPerDay, "s"))
        {
            _plugin.AlarmManager.ChangeAlarmOffset(group, alarmIdx, Math.Clamp(secondOffset, 0, RealTime.SecondsPerDay));
        }

        Ui.TrackActiveInput(ref _alarmCache.ActiveOffsetInputId, prevActiveId);

        M3Tooltip.Hovered("아이템을 다시 획득할 수 있기 지정한 초 전에 알림을 울립니다.");

        ImGui.Table다음Column();
        Ui.CenterInRow(rowHeight, M3Widgets.CheckboxHitSize().Y);
        var printMessage = alarm.PrintMessage;
        if (M3Widgets.Checkbox("##print", ref printMessage))
        {
            _plugin.AlarmManager.ChangeAlarmMessage(group, alarmIdx, printMessage);
        }

        M3Tooltip.Hovered("알림이 울릴 때 채팅 메시지를 출력합니다.");

        ImGui.Table다음Column();
        Ui.CenterInRow(rowHeight, M3Widgets.ComboHeight);
        var soundIdx = Array.IndexOf(AlarmCache.소리Ids, alarm.소리Id);
        if (M3Widgets.Combo("##sound", ref soundIdx, AlarmCache.소리Id이름s, Alarm소리Width, tooltip: "알림이 울릴 때 재생할 소리입니다."))
        {
            _plugin.AlarmManager.ChangeAlarm소리(group, alarmIdx, AlarmCache.소리Ids[soundIdx]);
            AlarmManager.PreviewAlarm(AlarmCache.소리Ids[soundIdx]);
        }

        ImGui.Table다음Column();
        Ui.CenterInRow(rowHeight, M3Widgets.ComboHeight);
        if (Draw장소Input(alarm.아이템, alarm.Prefer장소, out var new장소))
        {
            _plugin.AlarmManager.ChangeAlarm장소(group, alarmIdx, new장소);
        }

        ImGui.Table다음Column();
        var (_, time) = AlarmManager.GetUptime(alarm);
        var now = GatherBuddy.Time.ServerTime.AddSeconds(alarm.SecondOffset);
        var size = new Vector2(150 * M3.Scale, ImGui.GetFrameHeight());
        Ui.CenterInRow(rowHeight, size.Y);
        if (time.Start > now)
        {
            Ui.Framed(TimeInterval.DurationString(time.Start, now, false), ColorId.WarningBg.Value(), size);
        }
        else
        {
            Ui.Framed("지금 알림 테스트", ColorId.Changed장소Bg.Value(), size);
        }
    }

    private static void DrawGroupData(AlarmGroup group, int idx)
    {
        if (Ui.CommitField("##group이름", "이름", group.이름, out var new이름, SetInputWidth, 64))
        {
            _plugin.AlarmManager.ChangeGroup이름(idx, new이름);
        }

        ImGui.SameLine(0, M3.Space2);
        if (Ui.CommitField("##groupDesc", "설명", group.설명, out var newDesc, 2 * SetInputWidth, 128))
        {
            _plugin.AlarmManager.ChangeGroup설명(idx, newDesc);
        }

        ImGui.SameLine(0, M3.Space3);
        var enabled = group.활성화;
        Ui.CenterInRow(M3TextField.Height, M3Widgets.SwitchSize().Y);
        if (M3Widgets.Switch("##group활성화", ref enabled) && enabled != group.활성화)
        {
            _plugin.AlarmManager.ToggleGroup(idx);
        }

        M3Tooltip.Hovered("이 알림 그룹을 활성화합니다. 그룹 안에서 개별적으로 활성화된 알림만 작동합니다.");
        ImGui.SameLine(0, M3.Space2);
        Ui.RowText(enabled ? "활성화" : "비활성화", M3TextField.Height, M3TextStyle.Muted);
    }

    private static void DrawAlarmTableHeader(AlarmGroup group)
    {
        var headerHeight = group.알림.Count > 0 ? M3Widgets.CheckboxHitSize().Y : 0f;
        ImGui.Table다음Row(ImGuiTableRowFlags.Headers);
        for (var i = 0; i < AlarmColumns.Length; ++i)
        {
            ImGui.Table다음Column();
            if (i == 2 && group.알림.Count > 0)
            {
                var all활성화 = true;
                var any활성화 = false;
                foreach (var alarm in group.알림)
                {
                    if (alarm.활성화)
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
                    for (var j = 0; j < group.알림.Count; ++j)
                    {
                        if (group.알림[j].활성화 != all활성화)
                        {
                            _plugin.AlarmManager.ToggleAlarm(group, j);
                        }
                    }
                }

                M3Tooltip.Hovered("모든 알림을 켜거나 끕니다.");
                continue;
            }

            if (!AlarmColumns[i].StartsWith("##"))
            {
                Ui.TableHeader(AlarmColumns[i], headerHeight);
            }
        }
    }

    private void DrawAlarmTable(AlarmGroup group)
    {
        using var style = M3Table.PushStyle();
        var offsetWidth = MathF.Max(
            MathF.Ceiling(M3Text.Measure("몇 초 전 알림", M3TextStyle.Label).X),
            M3Widgets.NumberFieldWidth(_alarmCache.NewSecondOffset.ToString(CultureInfo.InvariantCulture), true, "s"));
        for (var i = 0; i < group.알림.Count; ++i)
        {
            offsetWidth = MathF.Max(offsetWidth, M3Widgets.NumberFieldWidth(group.알림[i].SecondOffset.ToString(CultureInfo.InvariantCulture), true, "s"));
        }

        offsetWidth = MathF.Ceiling(Ui.ActiveNumberFieldWidth(ref _alarmCache.ActiveOffsetInputId, offsetWidth, true, "s"));
        var onHeaderWidth = MathF.Ceiling(M3Text.Measure("On", M3TextStyle.Label).X);
        var chatHeaderWidth = MathF.Ceiling(M3Text.Measure("채팅", M3TextStyle.Label).X);
        var checkboxWidth = M3Widgets.CheckboxHitSize().X;

        using var table = ImRaii.Table("##alarms", AlarmColumns.Length, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoKeepColumnsVisible
          | ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX);
        if (!table)
        {
            return;
        }

        foreach (var column in AlarmColumns)
        {
            ImGui.TableSetupColumn(column);
        }

        DrawAlarmTableHeader(group);
        for (var i = 0; i < group.알림.Count; ++i)
        {
            DrawAlarmInfo(ref i, group, offsetWidth);
        }

        using var id = ImRaii.PushId(-1);
        var rowHeight = M3Widgets.NumberFieldHeight;
        ImGui.Table다음Row();
        ImGui.Table다음Column();
        Ui.CenterInRow(rowHeight, ImGui.GetFrameHeight());
        if (M3Widgets.IconButton("##add", FontAwesomeIcon.Plus, "이 알림 추가", M3ButtonStyle.Tonal, diameter: ImGui.GetFrameHeight()))
        {
            _plugin.AlarmManager.AddAlarm(group, _alarmCache.CreateAlarm());
        }

        ImGui.Table다음Column();
        M3TextField.Draw("##name", "이름 of the new alarm", ref _alarmCache.New이름, SetInputWidth, 64);
        ImGui.Table다음Column();
        Ui.CenterInRow(rowHeight, M3Widgets.CheckboxHitSize().Y);
        M3Widgets.Checkbox("##enabled", ref _alarmCache.New활성화);
        if (onHeaderWidth > checkboxWidth)
        {
            ImGui.SameLine(0f, 0f);
            ImGui.Dummy(new Vector2(onHeaderWidth - checkboxWidth, 0f));
        }

        ImGui.Table다음Column();
        Ui.CenterInRow(rowHeight, M3Widgets.ComboHeight);
        DrawTimed아이템Combo("##item", ref _alarmCache.New아이템Idx);
        ImGui.Table다음Column();
        var prevNewOffsetActiveId = ImGuiP.GetActiveID();
        M3Widgets.NumberField("##offset", ref _alarmCache.NewSecondOffset, offsetWidth, 10, 0, RealTime.SecondsPerDay, "s");
        Ui.TrackActiveInput(ref _alarmCache.ActiveOffsetInputId, prevNewOffsetActiveId);
        ImGui.Table다음Column();
        Ui.CenterInRow(rowHeight, M3Widgets.CheckboxHitSize().Y);
        M3Widgets.Checkbox("##print", ref _alarmCache.NewPrintMessage);
        if (chatHeaderWidth > checkboxWidth)
        {
            ImGui.SameLine(0f, 0f);
            ImGui.Dummy(new Vector2(chatHeaderWidth - checkboxWidth, 0f));
        }

        ImGui.Table다음Column();
        Ui.CenterInRow(rowHeight, M3Widgets.ComboHeight);
        M3Widgets.Combo("##sound", ref _alarmCache.New소리Idx, AlarmCache.소리Id이름s, Alarm소리Width);
        ImGui.Table다음Column();
        ImGui.Dummy(new Vector2(MathF.Ceiling(M3Text.Measure("장소", M3TextStyle.Label).X), 0f));
        ImGui.Table다음Column();
        ImGui.Dummy(new Vector2(MathF.Ceiling(M3Text.Measure("다음", M3TextStyle.Label).X), 0f));
    }

    private void DrawAlarmInfo(AlarmGroup group, int idx)
    {
        using var id = ImRaii.PushId(RuntimeHelpers.GetHashCode(group));
        DrawGroupData(group, idx);
        ImGui.Dummy(new Vector2(0, M3.Space2));
        DrawAlarmTable(group);
    }

    private void DrawAlarmGroupHeaderLine()
    {
        var current = _alarmCache.Selector.Current;
        var row = new Ui.Row(M3Widgets.ButtonHeight);
        row.Place(M3Widgets.IconButtonSize);
        if (M3Widgets.IconButton("##copy", FontAwesomeIcon.Copy, "이 알림 그룹을 클립보드에 복사", enabled: current != null))
        {
            try
            {
                var s = new AlarmGroup.Config(current!).ToBase64();
                ImGui.SetClipboardText(s);
                Communicator.PrintClipboardMessage("Alarm Group ", current!.이름);
            }
            catch (Exception e)
            {
                GatherBuddy.Log.Error($"Could not write Alarm Group {current!.이름} to Clipboard:\n{e}");
                Communicator.PrintClipboardMessage("Alarm Group ", current!.이름, e);
            }
        }

        row.다음(M3Widgets.ButtonHeight, M3.Space1);
        if (M3Widgets.Button("##preset", "채집 창 프리셋 만들기", M3ButtonStyle.Text, FontAwesomeIcon.ListUl, enabled: current != null,
                tooltip: "이 알림 그룹으로 새 채집 창 프리셋을 만듭니다."))
        {
            _plugin.GatherWindowManager.AddPreset(new GatherWindowPreset(current!));
            M3Snackbar.Show("채집 창 프리셋을 만들었습니다.");
        }

        row.다음(ImGui.GetFrameHeight(), M3.Space2);
        M3Widgets.HelpMarker("마지막으로 울린 아이템 알림의 대상을 채집하려면 /gather alarm을 사용하세요.\n"
          + "마지막으로 울린 물고기 알림의 대상을 낚으려면 /gatherfish alarm을 사용하세요.");
    }

    private void DrawAlarmPage()
    {
        using var id = ImRaii.PushId("알림");
        _alarmCache.Selector.Draw(SelectorWidth);
        ImGui.SameLine(0, M3.Space2);

        아이템DetailsWindow.Draw("알림 그룹 상세 정보", DrawAlarmGroupHeaderLine, () =>
        {
            if (_alarmCache.Selector.Current != null)
            {
                DrawAlarmInfo(_alarmCache.Selector.Current, _alarmCache.Selector.CurrentIdx);
            }
            else
            {
                M3Widgets.EmptyState("##no알림", "선택한 알림 그룹이 없습니다.", "목록 아래의 + 버튼으로 그룹을 추가하세요.", FontAwesomeIcon.Bell);
            }
        });
    }
}
