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
                    "Scales buttons, switches, fields and the other controls.",
                    Config.UiElementScale, 0.75f, 2f, "%.2fx", v => Config.UiElementScale = MathF.Round(v, 2), 0.05f)),
                Custom("간격 padding scale", () => SettingRows.Slider("간격", "Scales the space around and between things, without resizing them.",
                    Config.UiPaddingScale, 0.5f, 2f, "%.2fx", v => Config.UiPaddingScale = MathF.Round(v, 2), 0.05f)),
                Custom("애니메이션 길이 motion", () => SettingRows.Slider("애니메이션 길이",
                    "How long animations take, such as folding a window or opening a card. 0% turns them off.",
                    Config.UiMotionScale * 100f, 0f, 200f, "%.0f%%", v => Config.UiMotionScale = MathF.Round(v) / 100f, 5f)),
                Toggle("간결한 레이아웃", "Tighter padding and shorter rows, so more fits on screen.",
                    () => Config.UiCompactLayout, v => Config.UiCompactLayout = v, "density dense tight"),
                Toggle("설명 항상 표시", "Show each setting's description under its name. Turn it off to show descriptions on hover instead.",
                    () => Config.UiInlineDescriptions, v => Config.UiInlineDescriptions = v, "tooltips supporting text"),
                Toggle("아이콘만 표시하는 사이드바", "Turn the sidebar into a narrow strip of icons. Hover an icon to see its name.",
                    () => Config.UiIconSidebar, v => Config.UiIconSidebar = v, "navigation narrow collapse strip"),
                Custom("크기 초기화", DrawResetSizes)),
            new M3SettingsGroup("main_window", "메인 창", FontAwesomeIcon.WindowMaximize, null,
                Toggle("시작 시 열기", "게임을 시작할 때 GatherBuddy 창을 표시합니다.",
                    () => Config.OpenOnStart, v => Config.OpenOnStart = v, "open config ui on start"),
                Toggle("Esc 키로 메인 창 닫기", "Pressing Escape while the main window is focused closes it.",
                    () => Config.CloseOnEscape, v => Config.CloseOnEscape = v),
                Toggle("창 위치 고정", "Stop the main window from being moved.",
                    () => Config.MainWindowLockPosition, v => Config.MainWindowLockPosition = v, "lock config ui movement"),
                Toggle("창 크기 고정", "Stop the main window from being resized.",
                    () => Config.MainWindowLockResize, v => Config.MainWindowLockResize = v, "lock config ui size"),
                Custom("메인 인터페이스 열기 단축키", () => SettingRows.Hotkey("Hotkey to open the main window",
                    "Opens or closes the main GatherBuddy window.", Config.MainInterfaceHotkey, v => Config.MainInterfaceHotkey = v)),
                Toggle("날씨 페이지에 이름 표시", "Write the weather names in the weather table, instead of only the icons with names on hover.",
                    () => Config.ShowWeatherNames, v => Config.ShowWeatherNames = v, "weather tab"),
                Toggle("상태 표시줄 표시", "Show a status line below the gatherables and fish tables.",
                    () => Config.ShowStatusLine, v => Config.ShowStatusLine = v),
                Toggle("GatherClippy 버튼 숨기기", "Permanently hide the GatherClippy button on the Gatherables and Fish pages.",
                    () => Config.HideClippy, v => Config.HideClippy = v),
                Int("Upcoming windows uptime count", "How many gathering windows the upcoming uptimes tooltip lists.",
                    () => Config.UpcomingUptimesCount, v => Config.UpcomingUptimesCount = (ushort)v, 1, 100)),
            new M3SettingsGroup("fish_timer", "낚시 타이머", FontAwesomeIcon.Stopwatch, null,
                Toggle("낚시 기록 보관", "Store fish records on your computer. The fish timer needs these for bite timings.",
                    () => Config.StoreFishRecords, v => Config.StoreFishRecords = v),
                Toggle("기록에 현지 시각 사용", "Show timestamps on the Fish Records page in local time instead of Unix time.",
                    () => Config.UseUnixTimeFishRecords, v => Config.UseUnixTimeFishRecords = v),
                Toggle("낚시 타이머 표시", "Show the fish timer window while fishing.",
                    () => Config.ShowFishTimer, v => Config.ShowFishTimer = v),
                Toggle("낚시 타이머 편집 허용", "Let the fish timer window be moved and resized.",
                    () => Config.FishTimerEdit, v => Config.FishTimerEdit = v),
                Toggle("낚시 타이머 클릭 통과 활성화", "Let clicks go through the fish timer, which also turns off its context menus.",
                    () => Config.FishTimerClickthrough, v => Config.FishTimerClickthrough = v),
                Toggle("낚시 타이머에서 미획득 물고기 숨기기",
                    "Hide fish that have never been recorded with your current combination of snagging and bait.",
                    () => Config.HideUncaughtFish, v => Config.HideUncaughtFish = v),
                Toggle("낚시 타이머에서 출현 불가 물고기 숨기기",
                    "Hide fish with known requirements you don't meet, like Fisher's Intuition or snagging.",
                    () => Config.HideUnavailableFish, v => Config.HideUnavailableFish = v),
                Toggle("낚시 타이머에 출현 시간 표시", "Show the uptimes of restricted fish in the fish timer window.",
                    () => Config.ShowFishTimerUptimes, v => Config.ShowFishTimerUptimes = v),
                Custom("낚시 타이머 bite time scale seconds", DrawBiteTimeScale),
                Custom("낚시 타이머 interval separators", () => SettingRows.Slider("낚시 타이머 interval separators",
                    "How many interval lines, with their seconds, the timer shows. 0 turns them off.",
                    Config.ShowSecondIntervals, 0, 16, v => Config.ShowSecondIntervals = (byte)v)),
                Custom("낚시 타이머 interval rounding digits", () => SettingRows.Slider("낚시 타이머 interval rounding",
                    "Round the interval seconds to this many digits after the decimal point. 0 shows whole numbers.",
                    Config.SecondIntervalsRounding, 0, 3, v => Config.SecondIntervalsRounding = v)),
                Toggle("획득 알림 팝업 숨기기", "Don't show the popup with your caught fish and its size, amount and quality.",
                    () => Config.HideFishSizePopup, v => Config.HideFishSizePopup = v),
                Toggle("소장품 안내 표시", "Show whether a fish is collectable in the fish timer window.",
                    () => Config.ShowCollectableHints, v => Config.ShowCollectableHints = v),
                Toggle("다중 갈고리 안내 표시", "Show whether a fish can be double or triple hooked in Cosmic Exploration and Ocean Fishing.",
                    () => Config.ShowMultiHookHints, v => Config.ShowMultiHookHints = v)),
            new M3SettingsGroup("fish_stats", "낚시 통계", FontAwesomeIcon.ChartBar, null,
                Toggle("낚시 통계 활성화", "Adds a page that collects and reports fish stats from your local records. Currently in testing.",
                    () => Config.EnableFishStats, v => Config.EnableFishStats = v),
                Toggle("Copy time stats when reporting", "Add the minimum and maximum times when copying a report.",
                    () => Config.EnableReportTime, v => Config.EnableReportTime = v),
                Toggle("Copy size stats when reporting", "Add the minimum and maximum sizes when copying a report.",
                    () => Config.EnableReportSize, v => Config.EnableReportSize = v),
                Toggle("Copy multi hook stats when reporting", "Add stats about multi-hook yields when copying a report.",
                    () => Config.EnableReportMulti, v => Config.EnableReportMulti = v),
                Toggle("그래프 활성화", "Visualise the report data when viewing a fishing spot. Very experimental.",
                    () => Config.EnableFishStatsGraphs, v => Config.EnableFishStatsGraphs = v)),
            new M3SettingsGroup("gather_window", "채집 창", FontAwesomeIcon.ListUl, "The small window with your pinned items and their uptimes.",
                Toggle("채집 창 표시", "Show a small window with pinned gatherables and their uptimes.",
                    () => Config.ShowGatherWindow, v => Config.ShowGatherWindow = v),
                Toggle("Anchor gather window to bottom left", "The window grows and shrinks from the top instead of the bottom.",
                    () => Config.GatherWindowBottomAnchor, v => Config.GatherWindowBottomAnchor = v),
                Toggle("채집 창 표시 timers", "Show the uptimes of the items in the gather window.",
                    () => Config.ShowGatherWindowTimers, v => Config.ShowGatherWindowTimers = v),
                Toggle("채집 창에 활성 알림 표시",
                    "Also show active alarms as a last preset in the gather window, following the window's usual rules.",
                    () => Config.ShowGatherWindowAlarms, SetGatherWindowAlarms),
                Toggle("출현 시간순으로 채집 창 정렬", "Sort the items in the gather window by their uptimes.",
                    () => Config.SortGatherWindowByUptime, v => Config.SortGatherWindowByUptime = v),
                Toggle("현재 획득 가능한 아이템만 표시", "Only show the items from your gather window setup that are available right now.",
                    () => Config.ShowGatherWindowOnlyAvailable, v => Config.ShowGatherWindowOnlyAvailable = v),
                Toggle("목표 달성 아이템 숨기기", "Hide items you already have the required amount of in your inventory.",
                    () => Config.HideGatherWindowCompletedItems, v => Config.HideGatherWindowCompletedItems = v),
                Toggle("임무 중 채집 창 숨기기", "Hide the gather window while you are bound by any duty.",
                    () => Config.HideGatherWindowInDuty, v => Config.HideGatherWindowInDuty = v),
                Custom("Only show gather window if holding key hotkey to hold", () =>
                {
                    SettingRows.Switch("키를 누르는 동안에만 채집 창 표시", "The gather window only shows while you hold the key below.",
                        Config.OnlyShowGatherWindowHoldingKey, v => Config.OnlyShowGatherWindowHoldingKey = v);
                    if (!Config.OnlyShowGatherWindowHoldingKey)
                    {
                        return;
                    }

                    using var sub = M3SubGroup.Begin();
                    SettingRows.HoldKey("누르고 있을 키", "Hold this key to keep the gather window visible. Click, then press it; Alt, Ctrl and Shift work on their own.",
                        Config.GatherWindowHoldKey, Configuration.ValidKeys, v => Config.GatherWindowHoldKey = v);
                }),
                Toggle("채집 창 위치 고정", "Stop the gather window from being dragged around.",
                    () => Config.LockGatherWindow, v => Config.LockGatherWindow = v),
                Custom("채집 창 열기 단축키", () => SettingRows.Hotkey("Hotkey to open the gather window",
                    "Opens or closes the gather window.", Config.GatherWindowHotkey, v => Config.GatherWindowHotkey = v)),
                Custom("우클릭으로 아이템 삭제 시 보조 키", () => SettingRows.Modifier("우클릭으로 아이템 삭제 시 보조 키",
                    "Hold this while right-clicking an item in the gather window to remove it.",
                    Config.GatherWindowDeleteModifier, v => Config.GatherWindowDeleteModifier = v))),
            new M3SettingsGroup("spearfishing", "작살 채집", FontAwesomeIcon.Water, null,
                Toggle("작살 채집 도우미 표시", "Show the spearfishing helper while spearfishing.",
                    () => Config.ShowSpearfishHelper, v => Config.ShowSpearfishHelper = v),
                Toggle("물고기 이름 오버레이 표시", "Show the names of identified fish in the spearfishing window.",
                    () => Config.ShowSpearfishNames, v => Config.ShowSpearfishNames = v),
                Toggle("오버레이에 물고기 속도 표시", "Show the speed of fish in the spearfishing window, next to their names.",
                    () => Config.ShowSpearfishSpeed, v => Config.ShowSpearfishSpeed = v),
                Toggle("출현 가능한 물고기 목록 표시", "List the fish available at your current spearfishing spot beside the spearfishing window.",
                    () => Config.ShowAvailableSpearfish, v => Config.ShowAvailableSpearfish = v),
                Toggle("속도와 크기를 텍스트로 표시", "Show the speed and size of available fish as text instead of icons.",
                    () => Config.ShowSpearfishListIconsAsText, v => Config.ShowSpearfishListIconsAsText = v),
                Toggle("중앙선 표시", "Show a straight line up from the center of the gig in the spearfishing window.",
                    () => Config.ShowSpearfishCenterLine, v => Config.ShowSpearfishCenterLine = v),
                Custom("물고기 이름 고정 위치 표시 fish name position percentage", () =>
                {
                    SettingRows.Switch("물고기 이름 고정 위치 표시",
                        "Show the names of identified fish at a fixed height instead of on the moving fish.",
                        Config.FixNamesOnPosition, v => Config.FixNamesOnPosition = v);
                    if (!Config.FixNamesOnPosition)
                    {
                        return;
                    }

                    using var sub = M3SubGroup.Begin();
                    SettingRows.Slider("물고기 이름 위치", "How far up the spearfishing window the names sit.",
                        Config.FixNamesPercentage, 0, 100, v => Config.FixNamesPercentage = (byte)v);
                })),
            new M3SettingsGroup("colors", "색상", FontAwesomeIcon.PaintBrush, "색상 used in tables, the gather window and chat messages.",
                Custom($"색상 colors {string.Join(' ', Array.ConvertAll(ColorIds, c => c.Data().Name))}", Draw색상),
                Custom("Names in chat commands in chat arguments in chat alarm message in chat palette", DrawChat색상)));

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

    private static void Draw색상()
    {
        for (var i = 0; i < ColorIds.Length; ++i)
        {
            var color = ColorIds[i];
            var (defaultColor, _, description) = color.Data();
            var current = Config.색상.TryGetValue(color, out var value) ? value : defaultColor;
            SettingRows.Color(ColorLabels[i], description, current, defaultColor, c => Config.색상[color] = c);
        }
    }

    private static void DrawChat색상()
    {
        M3Widgets.SectionLabel("Chat colors");
        DrawPaletteColor("Names in chat", Config.SeColorNames, Configuration.DefaultSeColorNames, i => Config.SeColorNames = i);
        DrawPaletteColor("Commands in chat", Config.SeColorCommands, Configuration.DefaultSeColorCommands, i => Config.SeColorCommands = i);
        DrawPaletteColor("Arguments in chat", Config.SeColorArguments, Configuration.DefaultSeColorArguments, i => Config.SeColorArguments = i);
        DrawPaletteColor("Alarm message in chat", Config.SeColorAlarm, Configuration.DefaultSeColorAlarm, i => Config.SeColorAlarm = i);
    }

    private static void DrawPaletteColor(string label, int current, int defaultIndex, Action<int> setter)
    {
        var colors = Configuration.Foreground색상;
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
