using Dalamud.Interface;
using GatherBuddy.알림;
using GatherBuddy.Config;
using GatherBuddy.Gui;
using GatherBuddy.RebornUI.Settings;
using RebornMaterial;
using System;
using GatheringType = GatherBuddy.Enums.GatheringType;

namespace GatherBuddy.RebornUI;

internal sealed partial class GatherBuddySettings
{
    private const string ChatNote = "The message only goes to your own chat log, whatever the channel; nobody else sees it.";

    private static readonly string[] PreferredJobLabels = ["선호 없음", "광부", "원예가"];
    private static readonly GatheringType[] PreferredJobs = [GatheringType.Multiple, GatheringType.광부, GatheringType.원예가];

    private static readonly M3Segment[] AetheryteSegments =
    [
        new("이동 시간 단축", FontAwesomeIcon.Route, "목표 지점과 가까운 에테라이트를 우선합니다."),
        new("순간이동 비용 절약", FontAwesomeIcon.Coins, "순간이동 비용이 저렴한 에테라이트를 우선합니다."),
    ];

    private M3SettingsPage BuildGatheringPage()
        => new(GatheringPageId, "채집 설정", FontAwesomeIcon.MapMarkedAlt, "/gather 명령의 동작, 장비 세트, 알림 및 채팅 메시지를 설정합니다",
            new M3SettingsGroup("gather_command", "채집 명령", FontAwesomeIcon.Terminal, "아이템에 /gather 명령을 사용했을 때의 동작입니다.",
                Custom("선호 직업 no preference miner botanist", DrawPreferredJob),
                Toggle("장비 변경 활성화",
                    "아래 광부, 원예가, 낚시꾼 장비 세트를 사용해 채집 지점에 맞는 직업 장비로 자동 변경합니다.",
                    () => Config.UseGearChange, v => Config.UseGearChange = v),
                Toggle("순간이동 활성화", "선택한 채집 지점으로 자동 순간이동합니다.",
                    () => Config.UseTeleport, v => Config.UseTeleport = v),
                Toggle("위치가 표시된 지도 열기",
                    "Automatically open the map of the node's territory with its gathering location highlighted.",
                    () => Config.UseCoordinates, v => Config.UseCoordinates = v),
                Toggle("지도에 깃발 표식 표시",
                    "Automatically set a red flag marker on the approximate location of the chosen node, without opening the map.",
                    () => Config.UseFlag, v => Config.UseFlag = v),
                Toggle("사용자 지정 지면 표식 배치", "Place the custom waymarks you have set up for certain locations.",
                    () => Config.PlaceCustomWaymarks, v => Config.PlaceCustomWaymarks = v),
                Custom("Prefer cheaper aetherytes prefer less travel time aetheryte preference", DrawAetherytePreference),
                Toggle("가까운 순간이동 건너뛰기",
                    "Skip teleporting if you are in the same map and already closer to the target than the selected aetheryte.",
                    () => Config.SkipTeleportIfClose, v => Config.SkipTeleportIfClose = v),
                Toggle("게임 내 우클릭 메뉴 추가", "Add a 'Gather' entry to in-game right-click menus for gatherable items.",
                    () => Config.AddIngameContextMenus, SetContextMenus, "right-click")),
            new M3SettingsGroup("set_names", "장비 세트", FontAwesomeIcon.Tshirt, "Used by gear change. The name or the number of each gear set.",
                Custom("광부 set name", () => SettingRows.Text("광부 set", "The name of your miner set, or its number.",
                    Config.광부SetName, v => Config.광부SetName = v, "광부", 15)),
                Custom("원예가 set name", () => SettingRows.Text("원예가 set", "The name of your botanist set, or its number.",
                    Config.원예가SetName, v => Config.원예가SetName = v, "원예가", 15)),
                Custom("낚시꾼 세트 이름", () => SettingRows.Text("낚시꾼 세트", "The name of your fisher set, or its number.",
                    Config.FisherSetName, v => Config.FisherSetName = v, "Fisher", 15))),
            new M3SettingsGroup("alarms", "알림", FontAwesomeIcon.Bell, null,
                Toggle("알림 활성화", "Turn all alarms on or off.", () => Config.알림Enabled, Set알림Enabled),
                Toggle("알림 활성화 in duty", "Let alarms trigger while you are bound by a duty.",
                    () => Config.알림InDuty, v => Config.알림InDuty = v),
                Toggle("알림 활성화 only in-game", "Only let alarms trigger while you are logged in to a character.",
                    () => Config.알림OnlyWhenLoggedIn, v => Config.알림OnlyWhenLoggedIn = v),
                Custom("날씨 변경 알림 sound", () => DrawAlarmSound("날씨 변경 알림",
                    "A sound played every 8 Eorzea hours, on regular weather changes.", Config.WeatherAlarm, AlarmManager.SetWeatherAlarm)),
                Custom("에오르제아 시각 변경 알림 sound", () => DrawAlarmSound("에오르제아 시각 변경 알림",
                    "A sound played every time the Eorzea hour changes.", Config.HourAlarm, AlarmManager.SetHourAlarm))),
            new M3SettingsGroup("messages", "채팅 메시지", FontAwesomeIcon.CommentDots, null,
                Custom("일반 메시지 채팅 유형 channel", () => SettingRows.Combo("일반 메시지 채팅 유형",
                    $"The chat type used for GatherBuddy's regular messages. {ChatNote}", Config.ChatTypeMessage, v => Config.ChatTypeMessage = v,
                    search: true)),
                Custom("오류 메시지 채팅 유형 channel", () => SettingRows.Combo("오류 메시지 채팅 유형",
                    $"The chat type used for GatherBuddy's error messages. {ChatNote}", Config.ChatTypeError, v => Config.ChatTypeError = v,
                    search: true)),
                Toggle("지도 위치 출력", "Write a map link to the approximate location of the chosen node to chat.",
                    () => Config.WriteCoordinates, v => Config.WriteCoordinates = v),
                Toggle("채집 시 출현 시간 출력", "Print the uptimes of nodes you /gather to chat, if they are not always up.",
                    () => Config.PrintUptime, v => Config.PrintUptime = v),
                Toggle("클립보드 정보 출력",
                    "Print to chat whenever you copy something to the clipboard. Failures are always printed.",
                    () => Config.PrintClipboardMessages, v => Config.PrintClipboardMessages = v),
                Custom("알림 채팅 형식 Alarm Item Offset DurationString Location", () => SettingRows.FormatText("알림 채팅 형식",
                    "Leave empty for no chat message. {Alarm} is the alarm name in brackets, {Item} the item link, {Offset} the alarm offset in seconds, "
                  + "{DurationString} says how long it will be up or is up for, and {Location} is the map flag link and location name.",
                    Config.AlarmFormat, Configuration.DefaultAlarmFormat, v => Config.AlarmFormat = v)),
                Custom("검색된 채집 아이템 채팅 형식 Input Item", () => SettingRows.FormatText("검색된 채집 아이템 채팅 형식",
                    "Leave empty for no chat message. {Input} is the text you searched for and {Item} the item link.",
                    Config.IdentifiedGatherableFormat, Configuration.DefaultIdentifiedGatherableFormat, v => Config.IdentifiedGatherableFormat = v))));

    private static void DrawPreferredJob()
    {
        var current = Config.PreferredGatheringType;
        var index = Math.Max(0, Array.IndexOf(PreferredJobs, current));
        SettingRows.Combo("선호 직업",
            "For items both miners and botanists can gather, turn /gather into /gathermin or /gatherbtn. The other job is ignored even on later tries.",
            index, PreferredJobLabels, i => Config.PreferredGatheringType = PreferredJobs[i]);
    }

    private static void DrawAetherytePreference()
    {
        var index = Config.AetherytePreference == AetherytePreference.Cost ? 1 : 0;
        if (!M3Widgets.RowSegmented("에테라이트 선호 방식", ref index, AetheryteSegments,
                "When an item isn't timed and has several sources, prefer aetherytes closer to the target or cheaper teleports."))
        {
            return;
        }

        var preference = index == 1 ? AetherytePreference.Cost : AetherytePreference.Distance;
        if (preference == Config.AetherytePreference)
        {
            return;
        }

        Config.AetherytePreference = preference;
        GatherBuddy.UptimeManager.ResetLocations();
        Config.Save();
    }

    private void SetContextMenus(bool enabled)
    {
        Config.AddIngameContextMenus = enabled;
        if (enabled)
        {
            _plugin.ContextMenu.Enable();
        }
        else
        {
            _plugin.ContextMenu.Disable();
        }
    }

    private void Set알림Enabled(bool enabled)
    {
        if (enabled)
        {
            _plugin.AlarmManager.Enable();
        }
        else
        {
            _plugin.AlarmManager.Disable();
        }
    }

    private static void DrawAlarmSound(string label, string supporting, Sounds current, Action<Sounds> setter)
    {
        var sounds = Interface.AlarmSoundIds;
        var index = Array.IndexOf(sounds, current);
        SettingRows.Combo(label, supporting, index, Interface.AlarmSoundNames, i => setter(sounds[i]));
    }
}
