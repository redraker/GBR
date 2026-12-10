using Dalamud.Interface;
using GatherBuddy.Alarms;
using GatherBuddy.Config;
using GatherBuddy.Gui;
using GatherBuddy.RebornUI.Settings;
using RebornMaterial;
using System;
using GatheringType = GatherBuddy.Enums.GatheringType;

namespace GatherBuddy.RebornUI;

internal sealed partial class GatherBuddySettings
{
    private const string ChatNote = "이 메시지는 채널과 관계없이 자신의 채팅 로그에만 표시되며 다른 사람에게는 보이지 않습니다.";

    private static readonly string[] PreferredJobLabels = ["선호 없음", "광부", "원예가"];
    private static readonly GatheringType[] PreferredJobs = [GatheringType.Multiple, GatheringType.Miner, GatheringType.Botanist];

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
                    "채집 위치가 강조 표시된 해당 지역 지도를 자동으로 엽니다.",
                    () => Config.UseCoordinates, v => Config.UseCoordinates = v),
                Toggle("지도에 깃발 표식 표시",
                    "지도를 열지 않고 선택한 채집 지점의 대략적인 위치에 빨간 깃발 표식을 자동으로 설정합니다.",
                    () => Config.UseFlag, v => Config.UseFlag = v),
                Toggle("사용자 지정 지면 표식 배치", "특정 장소에 설정한 사용자 지정 지면 표식을 배치합니다.",
                    () => Config.PlaceCustomWaymarks, v => Config.PlaceCustomWaymarks = v),
                Custom("저렴한 에테라이트 우선 / 이동 시간 단축 에테라이트 우선", DrawAetherytePreference),
                Toggle("가까운 순간이동 건너뛰기",
                    "같은 맵에 있고 선택한 에테라이트보다 목표 지점에 더 가까우면 순간이동을 건너뜁니다.",
                    () => Config.SkipTeleportIfClose, v => Config.SkipTeleportIfClose = v),
                Toggle("Add in-game context menus", "Add a 'Gather' entry to in-game right-click menus for gatherable items.",
                    () => Config.AddIngameContextMenus, SetContextMenus, "마우스 오른쪽 클릭"),
                Toggle("Add Vulcan overlay to GC supply window",
                    "Adds a button to the Grand Company supply window that creates a crafting list from its items.",
                    () => Config.EnableGcSupplyOverlay, SetGcSupplyOverlay, "grand company supply provisioning")),
            new M3SettingsGroup("set_names", "장비 세트", FontAwesomeIcon.Tshirt, "장비 변경에 사용됩니다. 각 장비 세트의 이름 또는 번호를 입력합니다.",
                Custom("Miner set name", () => SettingRows.Text("Miner set", "The name of your miner set, or its number.",
                    Config.MinerSetName, v => Config.MinerSetName = v, "광부", 15)),
                Custom("Botanist set name", () => SettingRows.Text("Botanist set", "The name of your botanist set, or its number.",
                    Config.BotanistSetName, v => Config.BotanistSetName = v, "원예가", 15)),
                Custom("Fisher set name", () => SettingRows.Text("Fisher set", "The name of your fisher set, or its number.",
                    Config.FisherSetName, v => Config.FisherSetName = v, "낚시꾼", 15))),
            new M3SettingsGroup("alarms", "알림", FontAwesomeIcon.Bell, null,
                Toggle("알림 활성화", "모든 알림을 켜거나 끕니다.", () => Config.AlarmsEnabled, SetAlarmsEnabled),
                Toggle("Enable alarms in duty", "Let alarms trigger while you are bound by a duty.",
                    () => Config.AlarmsInDuty, v => Config.AlarmsInDuty = v),
                Toggle("게임 접속 중에만 알림 활성화", "캐릭터에 접속해 있을 때만 알림이 울리도록 합니다.",
                    () => Config.AlarmsOnlyWhenLoggedIn, v => Config.AlarmsOnlyWhenLoggedIn = v),
                Custom("날씨 변경 알림 sound", () => DrawAlarmSound("날씨 변경 알림",
                    "일반적인 날씨 변경 시 에오르제아 시간 8시간마다 재생되는 소리입니다.", Config.WeatherAlarm, AlarmManager.SetWeatherAlarm)),
                Custom("에오르제아 시각 변경 알림 sound", () => DrawAlarmSound("에오르제아 시각 변경 알림",
                    "에오르제아 시각이 변경될 때마다 재생되는 소리입니다.", Config.HourAlarm, AlarmManager.SetHourAlarm))),
            new M3SettingsGroup("messages", "채팅 메시지", FontAwesomeIcon.CommentDots, null,
                Custom("일반 메시지 채팅 유형 channel", () => SettingRows.Combo("일반 메시지 채팅 유형",
                    $"GatherBuddy의 일반 메시지에 사용할 채팅 유형입니다. {ChatNote}", Config.ChatTypeMessage, v => Config.ChatTypeMessage = v,
                    search: true)),
                Custom("오류 메시지 채팅 유형 channel", () => SettingRows.Combo("오류 메시지 채팅 유형",
                    $"GatherBuddy의 오류 메시지에 사용할 채팅 유형입니다. {ChatNote}", Config.ChatTypeError, v => Config.ChatTypeError = v,
                    search: true)),
                Toggle("지도 위치 출력", "선택한 채집 지점의 대략적인 위치를 채팅에 지도 링크로 출력합니다.",
                    () => Config.WriteCoordinates, v => Config.WriteCoordinates = v),
                Toggle("채집 시 출현 시간 출력", "항상 출현하는 지점이 아니라면 /gather로 선택한 채집 지점의 출현 시간을 채팅에 출력합니다.",
                    () => Config.PrintUptime, v => Config.PrintUptime = v),
                Toggle("클립보드 정보 출력",
                    "클립보드에 항목을 복사할 때마다 채팅에 출력합니다. 실패 메시지는 항상 출력됩니다.",
                    () => Config.PrintClipboardMessages, v => Config.PrintClipboardMessages = v),
                Custom("알림 채팅 형식 Alarm Item Offset DurationString Location", () => SettingRows.FormatText("알림 채팅 형식",
                    "채팅 메시지를 표시하지 않으려면 비워 두세요. {Alarm}은 대괄호로 표시되는 알림 이름, {Item}은 아이템 링크, {Offset}은 알림 오프셋(초), "
                  + "{DurationString}은 출현 예정 또는 출현 중인 시간, {Location}은 지도 표식 링크와 장소 이름입니다.",
                    Config.AlarmFormat, Configuration.DefaultAlarmFormat, v => Config.AlarmFormat = v)),
                Custom("검색된 채집 아이템 채팅 형식 Input Item", () => SettingRows.FormatText("검색된 채집 아이템 채팅 형식",
                    "채팅 메시지를 표시하지 않으려면 비워 두세요. {Input}은 검색한 텍스트, {Item}은 아이템 링크입니다.",
                    Config.IdentifiedGatherableFormat, Configuration.DefaultIdentifiedGatherableFormat, v => Config.IdentifiedGatherableFormat = v))));

    private static void DrawPreferredJob()
    {
        var current = Config.PreferredGatheringType;
        var index = Math.Max(0, Array.IndexOf(PreferredJobs, current));
        SettingRows.Combo("선호 직업",
            "광부와 원예가 모두 채집할 수 있는 아이템은 /gather를 /gathermin 또는 /gatherbtn으로 변경합니다. 이후 다시 시도하더라도 다른 직업은 무시됩니다.",
            index, PreferredJobLabels, i => Config.PreferredGatheringType = PreferredJobs[i]);
    }

    private static void DrawAetherytePreference()
    {
        var index = Config.AetherytePreference == AetherytePreference.Cost ? 1 : 0;
        if (!M3Widgets.RowSegmented("에테라이트 선호 방식", ref index, AetheryteSegments,
                "시간제 아이템이 아니고 채집 장소가 여러 곳이면 목표 지점과 가까운 에테라이트 또는 순간이동 비용이 저렴한 곳을 우선합니다."))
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

    private static void SetGcSupplyOverlay(bool enabled)
    {
        Config.EnableGcSupplyOverlay = enabled;
        GatherBuddy.GcSupplyOverlay?.SetEnabled(enabled);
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

    private void SetAlarmsEnabled(bool enabled)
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
