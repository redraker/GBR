using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using GatherBuddy.Classes;
using GatherBuddy.Config;
using GatherBuddy.Enums;
using GatherBuddy.Interfaces;
using GatherBuddy.RebornUI;
using GatherBuddy.RebornUI.Tables;
using GatherBuddy.Time;
using GatherBuddy.Utility;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public partial class Interface
{
    internal static bool DrawLocationInput(IGatherable item, ILocation? current, out ILocation? ret)
    {
        const string noPreferred = "선호 장소 없음";
        var width = SetInputWidth * 0.85f;
        ret = current;
        if (item.Locations.Count == 1)
        {
            var only = 0;
            M3Widgets.Combo("##Location", ref only, 1, _ => item.Locations[0].Name, width, enabled: false,
                tooltip: LocationTooltip(item.Locations[0]));
            return false;
        }

        var index = current == null ? 0 : item.Locations.IndexOf(l => l.Id == current.Id) + 1;
        if (!M3Widgets.Combo("##Location", ref index, item.Locations.Count + 1, i => i == 0 ? noPreferred : item.Locations[i - 1].Name, width,
                noPreferred, item.Locations.Count > 8, tooltip: LocationTooltip(current),
                itemTooltip: i => i == 0 ? null : LocationTooltip(item.Locations[i - 1])))
        {
            return false;
        }

        ret = index <= 0 ? null : item.Locations[index - 1];
        return true;
    }

    private static readonly Dictionary<ILocation, string> LocationTooltips = new(ReferenceEqualityComparer.Instance);

    internal static string? LocationTooltip(ILocation? loc)
    {
        if (loc == null)
        {
            return null;
        }

        if (LocationTooltips.TryGetValue(loc, out var tooltip))
        {
            return tooltip;
        }

        var builder = new StringBuilder();
        if (loc is GatheringNode node)
        {
            builder.Append(loc.Territory.Name).Append('\n').Append(loc.GatheringType switch
            {
                GatheringType.Mining => "광맥 채굴",
                GatheringType.Quarrying => "채석",
                GatheringType.Logging => "벌목",
                GatheringType.Harvesting => "수확",
                GatheringType.Spearfishing => "작살 채집",
                GatheringType.Botanist => "원예가",
                GatheringType.Miner => "광부",
                GatheringType.Fisher => "어부",
                GatheringType.Multiple => "여러 직업",
                _ => "알 수 없음",
            }).Append('\n').Append(node.Times.PrintHours()).Append('\n');
        }

        var first = true;
        foreach (var gatherable in loc.Gatherables)
        {
            if (!first)
            {
                builder.Append('\n');
            }

            builder.Append(gatherable.Name[GatherBuddy.Language]);
            first = false;
        }

        tooltip = builder.ToString();
        LocationTooltips[loc] = tooltip;
        return tooltip;
    }

    internal static void DrawTimeInterval(TimeInterval uptime, bool uptimeDependency = false, bool rightAligned = true, IGatherable? item = null)
    {
        var active = uptime.ToTimeString(GatherBuddy.Time.ServerTime, false, out var timeString);
        var colorId = (active, uptimeDependency) switch
        {
            (true, true) => ColorId.DependentAvailableFish.Value(),
            (true, false) => ColorId.AvailableItem.Value(),
            (false, true) => ColorId.DependentUpcomingFish.Value(),
            (false, false) => ColorId.UpcomingItem.Value(),
        };

        using (ImRaii.PushColor(ImGuiCol.Text, colorId))
        {
            if (rightAligned)
            {
                Ui.RightAligned(timeString);
            }
            else
            {
                ImGui.TextUnformatted(timeString);
            }
        }

        DrawTimeIntervalTooltip(uptime, uptimeDependency, item, !char.IsLetter(timeString[0]));
    }

    private static readonly string[] UpcomingUptimeHeaders = ["요일", "시간", "시작까지", "지속 시간", "중단 시간"];

    internal static void DrawTimeIntervalTooltip(TimeInterval uptime, bool uptimeDependency = false, IGatherable? item = null, bool displayNextWindow = true)
    {
        if (!uptimeDependency && !displayNextWindow || !ImGui.IsItemHovered())
        {
            return;
        }

        using var tt = ImRaii.Tooltip();

        if (uptimeDependency)
        {
            M3Badge.Draw("다른 물고기의 출현 시간에 따라 결정됩니다.", M3.Scheme.Warning);
        }

        if (!displayNextWindow)
        {
            return;
        }

        if (item is null || GatherBuddy.Config.UpcomingUptimesCount <= 1)
        {
            ImGui.TextUnformatted($"{uptime.Start}\n{uptime.End}\n{uptime.DurationString()}");
            return;
        }

        var uptimes = GatherBuddy.UptimeManager.GetUpcomingUptimes(item, GatherBuddy.Config.UpcomingUptimesCount);
        if (uptimes.Count <= 0)
        {
            ImGui.TextUnformatted($"{uptime.Start}\n{uptime.End}\n{uptime.DurationString()}\n\nLoading the next {GatherBuddy.Config.UpcomingUptimesCount} windows...");
            return;
        }

        using var tableStyle = M3Table.PushStyle();
        using var style = ImRaii.PushStyle(ImGuiStyleVar.CellPadding, new Vector2(10, 5) * ImGuiHelpers.GlobalScale);
        using var table = ImRaii.Table("##UpcomingUptimesTable", 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX);
        if (!table)
        {
            return;
        }

        foreach (var header in UpcomingUptimeHeaders)
        {
            ImGui.TableSetupColumn(header);
        }

        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        foreach (var header in UpcomingUptimeHeaders)
        {
            ImGui.TableNextColumn();
            M3Table.Header(header, center: false);
        }

        DateTime? previousStartDate = null;
        var now = GatherBuddy.Time.ServerTime;

        for (var i = 0; i < uptimes.Count && i < GatherBuddy.Config.UpcomingUptimesCount; i++)
        {
            var time = uptimes[i];
            var startDate = time.Start.LocalTime;
            ImGui.TableNextColumn();
            if (previousStartDate is null || previousStartDate.Value.Date != startDate.Date)
            {
                ImGui.TextUnformatted(startDate.ToString("yyyy-MM-dd (ddd)", CultureInfo.GetCultureInfo("ko-KR")));
                previousStartDate = startDate;
            }

            ImGui.TableNextColumn();
            ImGui.TextUnformatted(startDate.ToString("HH:mm", CultureInfo.InvariantCulture));

            ImGui.TableNextColumn();
            ImGui.TextUnformatted(now < time.Start ? new TimeInterval(now, time.Start).DurationString(true) : "진행 중");

            ImGui.TableNextColumn();
            ImGui.TextUnformatted(time.DurationString(true));

            ImGui.TableNextColumn();
            ImGui.TextUnformatted(i < uptimes.Count - 1 ? new TimeInterval(uptimes[i].End, uptimes[i + 1].Start).DurationString(true) : "-");
        }
    }

    internal static void HoverTooltip(string text)
    {
        if (!text.StartsWith('\0'))
        {
            M3Tooltip.Hovered(text);
        }
    }

    public static void AlignTextToSize(string text, Vector2 size)
    {
        var cursor = ImGui.GetCursorPos();
        ImGui.SetCursorPos(cursor + new Vector2(ImGui.GetStyle().ItemSpacing.X / 2, (size.Y - ImGui.GetTextLineHeight()) / 2));
        ImGui.TextUnformatted(text);
        ImGui.SameLine();
        ImGui.SetCursorPosY(cursor.Y);
        ImGui.NewLine();
    }

    private static float TableFooterHeight
        => (M3Widgets.ButtonHeight + ImGui.GetStyle().ItemSpacing.Y * 2f + M3.Space1) / ImGuiHelpers.GlobalScale;

    private void DrawTableFooter<T>(Table<T> table, Func<T, IGatherable> selector, string label, string statusName)
    {
        ImGui.Dummy(new Vector2(0, M3.Space1));
        var rowTop = ImGui.GetCursorScreenPos().Y;
        var drewButton = DrawAddAllFilteredToAutoGather(table, selector, label);
        DrawStatusLine(table, statusName, drewButton, rowTop, M3Widgets.ButtonHeight);
    }

    private static void DrawStatusLine<T>(Table<T> table, string name, bool sameLine, float rowTop, float rowHeight)
    {
        if (!GatherBuddy.Config.ShowStatusLine)
        {
            return;
        }

        void Next(float itemHeight)
        {
            if (sameLine)
            {
                ImGui.SameLine(0, M3.Space3);
            }

            sameLine = true;
            ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, rowTop + (rowHeight - itemHeight) * 0.5f));
        }

        Next(ImGui.GetTextLineHeight());
        M3Text.Draw($"{name} {table.TotalItems}개 중 {table.CurrentItems}개 표시", M3TextStyle.Muted);
        if (table.TotalColumns != table.VisibleColumns)
        {
            Next(ImGui.GetTextLineHeight());
            var hidden = table.TotalColumns - table.VisibleColumns;
            M3Text.Draw(hidden == 1 ? "열 1개 숨김" : $"열 {hidden}개 숨김", M3TextStyle.Muted);
        }

        if (typeof(T) != typeof(ExtendedFish))
        {
            return;
        }

        if (File.Exists(GatherBuddy.GameData.OverrideFile))
        {
            Next(M3Widgets.ChipHeight);
            if (M3Widgets.Chip("##reimport", "낚시 데이터 덮어쓰기 다시 불러오기", false, FontAwesomeIcon.Redo,
                    "낚시 데이터 덮어쓰기 파일을 다시 읽습니다.\n우클릭하면 파일을 백업으로 이동합니다.")
             && GatherBuddy.GameData.ReimportOverrides())
            {
                GatherBuddy.UptimeManager.ResetModifiedUptimes();
                LocationTooltips.Clear();
                foreach (var fish in ExtendedFishList)
                {
                    if (fish.Data.HasOverridenData)
                    {
                        fish.Update();
                    }
                }
            }

            using var menu = M3Menu.BeginContext("##overrideMenu");
            if (menu.IsOpen && M3Menu.Item("##backup", "백업 파일로 이동", FontAwesomeIcon.Archive))
            {
                try
                {
                    File.Move(GatherBuddy.GameData.OverrideFile, Path.ChangeExtension(GatherBuddy.GameData.OverrideFile, ".json.bak"), true);
                }
                catch (Exception ex)
                {
                    GatherBuddy.Log.Error($"Could not move fish data override file to backup:\n{ex}");
                }
            }
        }

        if (GatherBuddy.GameData.OverriddenFish > 0)
        {
            Next(ImGui.GetTextLineHeight());
            M3Text.Draw($"낚시 데이터 덮어쓰기 {GatherBuddy.GameData.OverriddenFish}개 적용됨", M3TextStyle.Muted);
        }
    }

    private static void DrawClippy()
    {
        const string popupName = "GatherClippy###ClippyPopup";
        const string text = "도움이 필요하신가요?";
        if (GatherBuddy.Config.HideClippy)
        {
            return;
        }

        const FontAwesomeIcon icon = FontAwesomeIcon.QuestionCircle;
        var buttonSize = M3Widgets.PillSize(text, icon);
        var padding = new Vector2(M3.Space3);

        ImGui.SetCursorPos(ImGui.GetWindowSize() - buttonSize - padding);
        using var child = ImRaii.Child("##clippyChild", buttonSize, false, ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoDecoration);
        if (!child)
        {
            return;
        }

        if (M3Widgets.Pill("##clippy", text, M3.Scheme.Tertiary, icon,
                "표 사용 방법을 확인하려면 클릭하세요.\nCtrl + Shift + 우클릭하면 이 버튼을 영구적으로 숨깁니다.", true))
        {
            ImGui.OpenPopup(popupName);
        }

        if (ImGui.IsItemClicked(ImGuiMouseButton.Right) && ImGui.GetIO().KeyCtrl && ImGui.GetIO().KeyShift)
        {
            GatherBuddy.Config.HideClippy = true;
            GatherBuddy.Config.Save();
        }

        var width = 760f * M3.Scale;
        ImGui.SetNextWindowPos(ImGui.GetIO().DisplaySize / 2, ImGuiCond.Always, new Vector2(0.5f));
        using var popup = ImRaii.Popup(popupName,
            ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.Modal);
        if (!popup)
        {
            return;
        }

        using (ImRaii.PushFont(M3.TitleMedium))
        {
            ImGui.TextUnformatted("표 사용 방법");
        }

        ImGui.Dummy(new Vector2(width, M3.Space1));
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
        M3Widgets.SectionLabel("필터");
        M3Text.Bullet("\"아이템 필터\"와 같은 텍스트 필터는 입력한 문구가 포함된 항목만 표시합니다. 대소문자를 구분하지 않으며 다음 실행 때 유지되지 않습니다.");
        M3Text.Bullet("텍스트 필터는 정규식도 지원합니다. 예를 들어 \"(파랑|초록)\"은 파랑 또는 초록이 포함된 모든 항목과 일치합니다.");
        M3Text.Bullet("\"다음 출현 시간\", \"채집 지점 유형\", \"물고기 유형\"과 같은 버튼 필터를 누르면 표시할 항목을 선택하는 메뉴가 열립니다.");
        M3Text.Bullet("이 필터는 실행 간에도 유지됩니다. 필터가 적용된 열은 필터 아이콘이 있는 색상 버튼으로 표시되며, 우클릭하면 필터를 해제할 수 있습니다.");
        M3Widgets.SectionLabel("열");
        M3Text.Bullet("열 제목의 빈 공간을 클릭하면 해당 열을 오름차순 또는 내림차순으로 정렬합니다. 작은 삼각형으로 정렬 방향을 확인할 수 있습니다.");
        M3Text.Bullet("열 제목의 빈 공간을 우클릭하면 표의 메뉴가 열립니다. 여기에서 필요하지 않은 열을 숨길 수 있습니다.");
        M3Text.Bullet("열 사이의 구분선을 드래그해 텍스트 열의 너비를 조절할 수 있으며, 설정은 실행 간에도 유지됩니다.");
        M3Text.Bullet("대부분의 열은 제목의 빈 공간을 드래그해 순서를 변경할 수 있으며, 순서는 실행 간에도 유지됩니다.");
        M3Widgets.SectionLabel("아이템");
        M3Text.Bullet("아이템 이름이나 미끼, 낚시터 등의 열을 우클릭하면 추가 옵션 메뉴를 열 수 있습니다.");
        ImGui.PopTextWrapPos();

        ImGui.Dummy(new Vector2(0f, M3.Space2));
        if (M3Widgets.Button("##clippy_understood", "확인", M3ButtonStyle.Filled, FontAwesomeIcon.Check, width))
        {
            ImGui.CloseCurrentPopup();
        }
    }
}
