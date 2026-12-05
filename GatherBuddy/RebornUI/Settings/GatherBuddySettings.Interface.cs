using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using GatherBuddy.Config;
using GatherBuddy.RebornUI.Settings;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;
using FishRecord = GatherBuddy.FishTimer.FishRecord;

namespace GatherBuddy.RebornUI;

internal sealed partial class GatherBuddySettings
{
    private M3SettingsPage BuildInterfacePage()
        => new(InterfacePageId, "인터페이스 설정", FontAwesomeIcon.Palette, "테마, 창, 오버레이 및 색상을 설정합니다",
            new M3SettingsGroup("theme", "테마", FontAwesomeIcon.Palette, "모든 GatherBuddy Reborn 및 Vulcan 창에 적용됩니다.",
                Custom("Accent color color theme scheme", DrawAccentColor),
                Custom("글자 크기 scale font", () => SettingRows.Slider("글자 크기", "Dalamud 자체 글꼴 크기에 추가로 적용되는 글자 크기 배율입니다.",
                    Config.UiTextScale, 0.75f, 2f, "%.2fx", v => Config.UiTextScale = MathF.Round(v, 2), 0.05f)),
                Custom("컨트롤 크기 element scale buttons switches", () => SettingRows.Slider("컨트롤 크기",
                    "버튼, 스위치, 입력란 및 기타 컨트롤의 크기를 조정합니다.",
                    Config.UiElementScale, 0.75f, 2f, "%.2fx", v => Config.UiElementScale = MathF.Round(v, 2), 0.05f)),
                Custom("간격 padding scale", () => SettingRows.Slider("간격", "요소의 크기는 바꾸지 않고 주변 및 요소 사이의 간격을 조정합니다.",
                    Config.UiPaddingScale, 0.5f, 2f, "%.2fx", v => Config.UiPaddingScale = MathF.Round(v, 2), 0.05f)),
                Custom("애니메이션 길이 motion", () => SettingRows.Slider("애니메이션 길이",
                    "창 접기나 카드 열기 등의 애니메이션 시간을 조정합니다. 0%로 설정하면 애니메이션을 끕니다.",
                    Config.UiMotionScale * 100f, 0f, 200f, "%.0f%%", v => Config.UiMotionScale = MathF.Round(v) / 100f, 5f)),
                Toggle("간결한 레이아웃", "여백과 행 높이를 줄여 한 화면에 더 많은 내용을 표시합니다.",
                    () => Config.UiCompactLayout, v => Config.UiCompactLayout = v, "density dense tight"),
                Toggle("설명 항상 표시", "각 설정의 설명을 이름 아래에 표시합니다. 끄면 마우스를 올렸을 때 설명이 표시됩니다.",
                    () => Config.UiInlineDescriptions, v => Config.UiInlineDescriptions = v, "tooltips supporting text"),
                Toggle("아이콘만 표시하는 사이드바", "사이드바를 아이콘만 있는 좁은 영역으로 바꿉니다. 아이콘에 마우스를 올리면 이름이 표시됩니다.",
                    () => Config.UiIconSidebar, v => Config.UiIconSidebar = v, "navigation narrow collapse strip"),
                Custom("크기 초기화", DrawResetSizes)),
            new M3SettingsGroup("main_window", "메인 창", FontAwesomeIcon.WindowMaximize, null,
                Toggle("시작 시 열기", "게임을 시작할 때 GatherBuddy 창을 표시합니다.",
                    () => Config.OpenOnStart, v => Config.OpenOnStart = v, "open config ui on start"),
                Toggle("Esc 키로 메인 창 닫기", "Pressing Escape while the main window is focused closes it.",
                    () => Config.CloseOnEscape, v => Config.CloseOnEscape = v),
                Toggle("창 위치 고정", "메인 창을 이동할 수 없도록 고정합니다.",
                    () => Config.MainWindowLockPosition, v => Config.MainWindowLockPosition = v, "lock config ui movement"),
                Toggle("창 크기 고정", "메인 창의 크기를 변경할 수 없도록 고정합니다.",
                    () => Config.MainWindowLockResize, v => Config.MainWindowLockResize = v, "lock config ui size"),
                Custom("메인 인터페이스 열기 단축키", () => SettingRows.Hotkey("Hotkey to open the main window",
                    "GatherBuddy 메인 창을 열거나 닫습니다.", Config.MainInterfaceHotkey, v => Config.MainInterfaceHotkey = v)),
                Toggle("날씨 페이지에 이름 표시", "마우스를 올렸을 때만 이름을 표시하는 대신 날씨 표에 날씨 이름을 표시합니다.",
                    () => Config.ShowWeatherNames, v => Config.ShowWeatherNames = v, "weather tab"),
                Toggle("상태 표시줄 표시", "채집 아이템 및 물고기 표 아래에 상태 표시줄을 표시합니다.",
                    () => Config.ShowStatusLine, v => Config.ShowStatusLine = v),
                Toggle("GatherClippy 버튼 숨기기", "채집 아이템 및 물고기 페이지에서 GatherClippy 버튼을 영구적으로 숨깁니다.",
                    () => Config.HideClippy, v => Config.HideClippy = v),
                Int("Upcoming windows uptime count", "How many gathering windows the upcoming uptimes tooltip lists.",
                    () => Config.UpcomingUptimesCount, v => Config.UpcomingUptimesCount = (ushort)v, 1, 100)),
            new M3SettingsGroup("fish_timer", "낚시 타이머", FontAwesomeIcon.Stopwatch, null,
                Toggle("낚시 기록 보관", "낚시 기록을 컴퓨터에 저장합니다. 낚시 타이머가 입질 시간을 계산하는 데 사용합니다.",
                    () => Config.StoreFishRecords, v => Config.StoreFishRecords = v),
                Toggle("기록에 현지 시각 사용", "낚시 기록 페이지의 시각을 Unix 시간이 아닌 현지 시각으로 표시합니다.",
                    () => Config.UseUnixTimeFishRecords, v => Config.UseUnixTimeFishRecords = v),
                Toggle("낚시 타이머 표시", "낚시 중 낚시 타이머 창을 표시합니다.",
                    () => Config.ShowFishTimer, v => Config.ShowFishTimer = v),
                Toggle("낚시 타이머 편집 허용", "낚시 타이머 창을 이동하고 크기를 변경할 수 있도록 합니다.",
                    () => Config.FishTimerEdit, v => Config.FishTimerEdit = v),
                Toggle("낚시 타이머 클릭 통과 활성화", "낚시 타이머 창이 클릭을 통과하도록 합니다. 이 경우 우클릭 메뉴도 비활성화됩니다.",
                    () => Config.FishTimerClickthrough, v => Config.FishTimerClickthrough = v),
                Toggle("낚시 타이머에서 미획득 물고기 숨기기",
                    "현재 갈고리 낚기 및 미끼 조합으로 기록된 적이 없는 물고기를 숨깁니다.",
                    () => Config.HideUncaughtFish, v => Config.HideUncaughtFish = v),
                Toggle("낚시 타이머에서 출현 불가 물고기 숨기기",
                    "낚시꾼의 직감이나 갈고리 낚기 등 현재 충족하지 못한 조건이 있는 물고기를 숨깁니다.",
                    () => Config.HideUnavailableFish, v => Config.HideUnavailableFish = v),
                Toggle("낚시 타이머에 출현 시간 표시", "낚시 타이머 창에 출현 조건이 있는 물고기의 출현 시간을 표시합니다.",
                    () => Config.ShowFishTimerUptimes, v => Config.ShowFishTimerUptimes = v),
                Custom("낚시 타이머 bite time scale seconds", DrawBiteTimeScale),
                Custom("낚시 타이머 interval separators", () => SettingRows.Slider("낚시 타이머 interval separators",
                    "How many interval lines, with their seconds, the timer shows. 0 turns them off.",
                    Config.ShowSecondIntervals, 0, 16, v => Config.ShowSecondIntervals = (byte)v)),
                Custom("낚시 타이머 interval rounding digits", () => SettingRows.Slider("낚시 타이머 interval rounding",
                    "Round the interval seconds to this many digits after the decimal point. 0 shows whole numbers.",
                    Config.SecondIntervalsRounding, 0, 3, v => Config.SecondIntervalsRounding = v)),
                Toggle("획득 알림 팝업 숨기기", "낚은 물고기의 크기, 수량 및 품질을 표시하는 팝업을 숨깁니다.",
                    () => Config.HideFishSizePopup, v => Config.HideFishSizePopup = v),
                Toggle("소장품 안내 표시", "낚시 타이머 창에 물고기의 소장품 여부를 표시합니다.",
                    () => Config.ShowCollectableHints, v => Config.ShowCollectableHints = v),
                Toggle("다중 갈고리 안내 표시", "코스믹 익스플로레이션 및 먼바다 낚시에서 물고기를 이중 또는 삼중 갈고리 낚기로 낚을 수 있는지 표시합니다.",
                    () => Config.ShowMultiHookHints, v => Config.ShowMultiHookHints = v)),
            new M3SettingsGroup("fish_stats", "낚시 통계", FontAwesomeIcon.ChartBar, null,
                Toggle("낚시 통계 활성화", "로컬 낚시 기록을 수집하고 통계를 표시하는 페이지를 추가합니다. 현재 시험 중입니다.",
                    () => Config.EnableFishStats, v => Config.EnableFishStats = v),
                Toggle("Copy time stats when reporting", "Add the minimum and maximum times when copying a report.",
                    () => Config.EnableReportTime, v => Config.EnableReportTime = v),
                Toggle("Copy size stats when reporting", "Add the minimum and maximum sizes when copying a report.",
                    () => Config.EnableReportSize, v => Config.EnableReportSize = v),
                Toggle("Copy multi hook stats when reporting", "Add stats about multi-hook yields when copying a report.",
                    () => Config.EnableReportMulti, v => Config.EnableReportMulti = v),
                Toggle("그래프 활성화", "낚시터를 볼 때 보고서 데이터를 그래프로 표시합니다. 실험적인 기능입니다.",
                    () => Config.EnableFishStatsGraphs, v => Config.EnableFishStatsGraphs = v)),
            new M3SettingsGroup("gather_window", "채집 창", FontAwesomeIcon.ListUl, "고정한 아이템과 출현 시간을 표시하는 작은 창입니다.",
                Toggle("채집 창 표시", "고정한 채집 아이템과 출현 시간을 작은 창에 표시합니다.",
                    () => Config.ShowGatherWindow, v => Config.ShowGatherWindow = v),
                Toggle("Anchor gather window to bottom left", "창이 아래쪽이 아닌 위쪽을 기준으로 확장 및 축소됩니다.",
                    () => Config.GatherWindowBottomAnchor, v => Config.GatherWindowBottomAnchor = v),
                Toggle("채집 창 표시 timers", "채집 창에 아이템의 출현 시간을 표시합니다.",
                    () => Config.ShowGatherWindowTimers, v => Config.ShowGatherWindowTimers = v),
                Toggle("채집 창에 활성 알림 표시",
                    "채집 창의 일반 규칙에 따라 활성 알림을 마지막 프리셋으로 표시합니다.",
                    () => Config.ShowGatherWindowAlarms, SetGatherWindowAlarms),
                Toggle("출현 시간순으로 채집 창 정렬", "채집 창의 아이템을 출현 시간순으로 정렬합니다.",
                    () => Config.SortGatherWindowByUptime, v => Config.SortGatherWindowByUptime = v),
                Toggle("현재 획득 가능한 아이템만 표시", "현재 획득할 수 있는 채집 창 설정 아이템만 표시합니다.",
                    () => Config.ShowGatherWindowOnlyAvailable, v => Config.ShowGatherWindowOnlyAvailable = v),
                Toggle("목표 달성 아이템 숨기기", "인벤토리 보유량이 목표 수량에 도달한 아이템을 숨깁니다.",
                    () => Config.HideGatherWindowCompletedItems, v => Config.HideGatherWindowCompletedItems = v),
                Toggle("임무 중 채집 창 숨기기", "임무 중 채집 창을 숨깁니다.",
                    () => Config.HideGatherWindowInDuty, v => Config.HideGatherWindowInDuty = v),
                Custom("Only show gather window if holding key hotkey to hold", () =>
                {
                    SettingRows.Switch("키를 누르는 동안에만 채집 창 표시", "아래 키를 누르고 있는 동안에만 채집 창을 표시합니다.",
                        Config.OnlyShowGatherWindowHoldingKey, v => Config.OnlyShowGatherWindowHoldingKey = v);
                    if (!Config.OnlyShowGatherWindowHoldingKey)
                    {
                        return;
                    }

                    using var sub = M3SubGroup.Begin();
                    SettingRows.HoldKey("누르고 있을 키", "채집 창을 표시하려면 이 키를 누르고 있으세요. 클릭한 다음 키를 누르세요. Alt, Ctrl, Shift 키도 단독으로 사용할 수 있습니다.",
                        Config.GatherWindowHoldKey, Configuration.ValidKeys, v => Config.GatherWindowHoldKey = v);
                }),
                Toggle("채집 창 위치 고정", "채집 창을 드래그할 수 없도록 고정합니다.",
                    () => Config.LockGatherWindow, v => Config.LockGatherWindow = v),
                Custom("채집 창 열기 단축키", () => SettingRows.Hotkey("Hotkey to open the gather window",
                    "채집 창을 열거나 닫습니다.", Config.GatherWindowHotkey, v => Config.GatherWindowHotkey = v)),
                Custom("우클릭으로 아이템 삭제 시 보조 키", () => SettingRows.Modifier("우클릭으로 아이템 삭제 시 보조 키",
                    "채집 창의 아이템을 우클릭할 때 이 키를 누르고 있으면 해당 아이템을 제거합니다.",
                    Config.GatherWindowDeleteModifier, v => Config.GatherWindowDeleteModifier = v))),
            new M3SettingsGroup("spearfishing", "작살 채집", FontAwesomeIcon.Water, null,
                Toggle("작살 채집 도우미 표시", "작살 채집 중 도우미를 표시합니다.",
                    () => Config.ShowSpearfishHelper, v => Config.ShowSpearfishHelper = v),
                Toggle("물고기 이름 오버레이 표시", "작살 채집 창에 식별된 물고기의 이름을 표시합니다.",
                    () => Config.ShowSpearfishNames, v => Config.ShowSpearfishNames = v),
                Toggle("오버레이에 물고기 속도 표시", "작살 채집 창에서 물고기 이름 옆에 속도를 표시합니다.",
                    () => Config.ShowSpearfishSpeed, v => Config.ShowSpearfishSpeed = v),
                Toggle("출현 가능한 물고기 목록 표시", "현재 작살 채집 지점에서 출현 가능한 물고기 목록을 작살 채집 창 옆에 표시합니다.",
                    () => Config.ShowAvailableSpearfish, v => Config.ShowAvailableSpearfish = v),
                Toggle("속도와 크기를 텍스트로 표시", "출현 가능한 물고기의 속도와 크기를 아이콘 대신 텍스트로 표시합니다.",
                    () => Config.ShowSpearfishListIconsAsText, v => Config.ShowSpearfishListIconsAsText = v),
                Toggle("중앙선 표시", "작살 채집 창의 작살 중앙에서 위로 뻗는 직선을 표시합니다.",
                    () => Config.ShowSpearfishCenterLine, v => Config.ShowSpearfishCenterLine = v),
                Custom("물고기 이름 고정 위치 표시 fish name position percentage", () =>
                {
                    SettingRows.Switch("물고기 이름 고정 위치 표시",
                        "움직이는 물고기 위가 아닌 고정된 높이에 식별된 물고기의 이름을 표시합니다.",
                        Config.FixNamesOnPosition, v => Config.FixNamesOnPosition = v);
                    if (!Config.FixNamesOnPosition)
                    {
                        return;
                    }

                    using var sub = M3SubGroup.Begin();
                    SettingRows.Slider("물고기 이름 위치", "작살 채집 창에서 물고기 이름을 표시할 높이입니다.",
                        Config.FixNamesPercentage, 0, 100, v => Config.FixNamesPercentage = (byte)v);
                })),
            new M3SettingsGroup("colors", "색상", FontAwesomeIcon.PaintBrush, "색상 used in tables, the gather window and chat messages.",
                Custom($"색상 colors {string.Join(' ', Array.ConvertAll(ColorIds, c => c.Data().Name))}", DrawColors),
                Custom("Names in chat commands in chat arguments in chat alarm message in chat palette", DrawChatColors)));

    private static void DrawAccentColor()
    {
        var accent = Config.UiAccentColor;
        if (M3Widgets.RowColorChoices("Accent color", ref accent, MaterialUI.AccentPresets,
                "The whole color scheme is built from this one color. Pick a preset, or the last swatch for your own color."))
        {
            Config.UiAccentColor = accent with { W = 1f };
            Config.Save();
        }
    }

    private static void DrawResetSizes()
    {
        var isDefault = Config.UiTextScale == 1f && Config.UiElementScale == 1f && Config.UiPaddingScale == 1f && Config.UiMotionScale == 1f;
        if (!M3Widgets.Button("##theme_reset_sizes", "크기 초기화", M3ButtonStyle.Text, FontAwesomeIcon.Undo, enabled: !isDefault))
        {
            return;
        }

        Config.UiTextScale = 1f;
        Config.UiElementScale = 1f;
        Config.UiPaddingScale = 1f;
        Config.UiMotionScale = 1f;
        Config.Save();
    }

    private static void DrawBiteTimeScale()
    {
        var seconds = Config.FishTimerScale / 1000f;
        SettingRows.Number("낚시 타이머 bite time scale",
            "The fish timer's bite times are scaled to this. Bites longer than this don't show their progress bar and bite windows. "
          + "Keep it as high as your longest bite window and otherwise as low as possible; about 40 seconds is usually enough.",
            seconds, FishRecord.MinBiteTime * 2 / 1000f, FishRecord.MaxBiteTime / 1000f,
            v => Config.FishTimerScale = (ushort)Math.Clamp((int)(v * 1000f + 0.9f), FishRecord.MinBiteTime * 2, FishRecord.MaxBiteTime),
            0.5f, "%.1f", "s");
    }

    private void SetGatherWindowAlarms(bool enabled)
    {
        Config.ShowGatherWindowAlarms = enabled;
        _plugin.GatherWindowManager.SetShowGatherWindowAlarms(enabled);
    }

    private static readonly ColorId[] ColorIds = Enum.GetValues<ColorId>();

    private static readonly string[] ColorLabels = Array.ConvertAll(ColorIds, c => $"{c.Data().Name}##color_{c}");

    private static void DrawColors()
    {
        for (var i = 0; i < ColorIds.Length; ++i)
        {
            var color = ColorIds[i];
            var (defaultColor, _, description) = color.Data();
            var current = Config.Colors.TryGetValue(color, out var value) ? value : defaultColor;
            SettingRows.Color(ColorLabels[i], description, current, defaultColor, c => Config.Colors[color] = c);
        }
    }

    private static void DrawChatColors()
    {
        M3Widgets.SectionLabel("Chat colors");
        DrawPaletteColor("Names in chat", Config.SeColorNames, Configuration.DefaultSeColorNames, i => Config.SeColorNames = i);
        DrawPaletteColor("Commands in chat", Config.SeColorCommands, Configuration.DefaultSeColorCommands, i => Config.SeColorCommands = i);
        DrawPaletteColor("Arguments in chat", Config.SeColorArguments, Configuration.DefaultSeColorArguments, i => Config.SeColorArguments = i);
        DrawPaletteColor("Alarm message in chat", Config.SeColorAlarm, Configuration.DefaultSeColorAlarm, i => Config.SeColorAlarm = i);
    }

    private static void DrawPaletteColor(string label, int current, int defaultIndex, Action<int> setter)
    {
        var colors = Configuration.ForegroundColors;
        var scale = M3.Scale;
        var swatch = M3Widgets.ColorSwatchSize;
        var resetSize = 32f * scale;
        var canReset = current != defaultIndex && colors.ContainsKey(defaultIndex);
        var controlSize = new Vector2(swatch + (canReset ? M3.Space1 + resetSize : 0f), MathF.Max(swatch, resetSize));

        var row = M3SettingRow.Begin(label, "Click the swatch to pick a colour, right-click it to clear.", controlSize);
        var origin = row.ControlPosition;
        var popupId = $"##palette_{label}";

        ImGui.SetCursorScreenPos(origin + new Vector2(0f, (controlSize.Y - swatch) * 0.5f));
        var hasColor = colors.TryGetValue(current, out var packed);
        if (ImGui.InvisibleButton($"##swatch_{label}", new Vector2(swatch)))
        {
            ImGui.OpenPopup(popupId);
        }

        var hovered = ImGui.IsItemHovered();
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var drawList = ImGui.GetWindowDrawList();
        var s = M3.Scheme;
        if (hasColor)
        {
            drawList.AddRectFilled(min, max, packed, M3.ShapeSmall);
        }
        else
        {
            drawList.AddRectFilled(min, max, M3.U32(s.SurfaceContainerHighest), M3.ShapeSmall);
            drawList.AddLine(new Vector2(min.X + 4f * scale, max.Y - 4f * scale), new Vector2(max.X - 4f * scale, min.Y + 4f * scale),
                M3.U32(s.Error, 0.8f), 1.5f * scale);
        }

        drawList.AddRect(min, max, M3.U32(hovered ? s.OnSurface : s.Outline, hovered ? 0.9f : 0.6f), M3.ShapeSmall, ImDrawFlags.None, 1f * scale);
        if (hovered)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            M3Tooltip.Show(hasColor ? $"Color {current}" : "No color");
        }

        if (ImGui.IsItemClicked(ImGuiMouseButton.Right) && current != -1)
        {
            setter(-1);
            Config.Save();
        }

        if (canReset)
        {
            ImGui.SetCursorScreenPos(origin + new Vector2(swatch + M3.Space1, (controlSize.Y - resetSize) * 0.5f));
            if (M3Widgets.IconButton($"##palette_reset_{label}", FontAwesomeIcon.Undo, "Reset to default", diameter: resetSize))
            {
                setter(defaultIndex);
                Config.Save();
            }
        }

        M3SettingRow.End(row);
        DrawPalettePopup(popupId, colors, current, setter);
    }

    private static void DrawPalettePopup(string popupId, IDictionary<int, uint> colors, int current, Action<int> setter)
    {
        if (!ImGui.BeginPopup(popupId))
        {
            return;
        }

        var scale = M3.Scale;
        var box = 22f * scale;
        var gap = 4f * scale;
        const int perLine = 10;
        var counter = 0;
        foreach (var (index, value) in colors)
        {
            if (counter++ % perLine != 0)
            {
                ImGui.SameLine(0f, gap);
            }

            if (ImGui.InvisibleButton($"##palette_entry_{index}", new Vector2(box)))
            {
                setter(index);
                Config.Save();
                ImGui.CloseCurrentPopup();
            }

            var min = ImGui.GetItemRectMin();
            var max = ImGui.GetItemRectMax();
            var drawList = ImGui.GetWindowDrawList();
            drawList.AddRectFilled(min, max, value, M3.ShapeExtraSmall);
            if (index == current)
            {
                drawList.AddRect(min - new Vector2(2f * scale), max + new Vector2(2f * scale), M3.U32(M3.Scheme.Primary), M3.ShapeExtraSmall,
                    ImDrawFlags.None, 2f * scale);
            }

            if (ImGui.IsItemHovered())
            {
                M3Tooltip.Show($"Color {index}");
            }
        }

        ImGui.EndPopup();
    }
}
