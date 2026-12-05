using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using GatherBuddy.Alarms;
using GatherBuddy.RebornUI;
using GatherBuddy.Time;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using Functions = GatherBuddy.Plugin.Functions;

namespace GatherBuddy.Gui;

public partial class Interface : M3ShellWindow, IDisposable
{
    private const string PluginName = "GatherBuddy Reborn";
    private const string DiscordUrl = "https://discord.gg/p54TZMPnC9";

    private const string SectionBrowse = "둘러보기";
    private const string SectionPlan = "계획";
    private const string SectionFishing = "낚시";
    private const string SectionSettings = "설정";
    private const string SectionTools = "도구";

    public const string ItemsPageId = "gatherables";
    public const string FishPageId = "fish";
    public const string AutoGatherPageId = "auto_gather";
    public const string ConfigPresetsPageId = "config_presets";

    private static readonly Vector2 DefaultSize = new(1040f, 720f);
    private static readonly WindowSizeConstraints DefaultConstraints = new()
    {
        MinimumSize = new Vector2(480f, 360f),
        MaximumSize = new Vector2(6000f, 6000f),
    };

    private static readonly M3WindowAction[] MainWindowActions =
    [
        new("##gbr_discord", FontAwesomeIcon.Comments, "디스코드 참여하기"),
        new("##gbr_open_vulcan", FontAwesomeIcon.Hammer, "제작 창 Vulcan 열기"),
        new("##gbr_open_collectables", FontAwesomeIcon.BoxOpen, "채집품 창 열기"),
    ];

    private static GatherBuddy _plugin = null!;
    private TimeStamp _earliestKeyboardToggle = TimeStamp.Epoch;
    private readonly GatherBuddySettings _settings;

    private static List<ExtendedFish>? _extendedFishList;

    public static IReadOnlyList<ExtendedFish> ExtendedFishList
        => _extendedFishList ??= CreateExtendedFishList();

    private static List<ExtendedFish> CreateExtendedFishList()
    {
        var extendedFish = new List<ExtendedFish>();
        foreach (var fish in GatherBuddy.GameData.Fishes.Values)
        {
            if (fish.FishingSpots.Count > 0)
            {
                extendedFish.Add(new ExtendedFish(fish));
            }
        }

        return extendedFish;
    }

    public static ExtendedFish? FindExtendedFish(Classes.Fish fish)
    {
        var extendedFishList = ExtendedFishList;
        for (var i = 0; i < extendedFishList.Count; ++i)
        {
            if (extendedFishList[i].Data == fish)
            {
                return extendedFishList[i];
            }
        }

        return null;
    }

    internal static Sounds[] AlarmSoundIds
        => AlarmCache.SoundIds;

    internal static string[] AlarmSoundNames
        => AlarmCache.SoundIdNames;

    public Interface(GatherBuddy plugin)
        : base($"{PluginName}###GatherBuddyMain", "gbr", PluginName, PluginName, DefaultSize, DefaultConstraints)
    {
        BlocksGameInput = false;
        AllowPinning = false;
        AllowClickthrough = false;
        _plugin = plugin;
        _gatherGroupCache = new GatherGroupCache(_plugin.GatherGroupManager);
        _autoGatherListsCache = new AutoGatherListsCache();
        _gatherWindowCache = new GatherWindowCache();
        _locationTable = new LocationTable();
        _alarmCache = new AlarmCache(_plugin.AlarmManager);
        _recordTable = new RecordTable();
        _settings = new GatherBuddySettings(plugin, this);
        IsOpen = GatherBuddy.Config.OpenOnStart;
        BuildPages();
    }

    private void BuildPages()
    {
        AddPage(new M3Page(ItemsPageId, "채집 아이템", FontAwesomeIcon.Seedling, SectionBrowse,
            "광부와 원예가가 채집할 수 있는 모든 아이템과 채집 장소 및 시간", Panels(DrawItemPage), false,
            tooltip: "곡괭이로 바위를 캐거나 도끼로 나무를 베는 것도 채집입니다. 왜 물어보시죠?"));
        AddPage(new M3Page(FishPageId, "물고기", FontAwesomeIcon.Fish, SectionBrowse,
            "모든 물고기의 미끼, 출현 조건 및 출현 시간", Panels(DrawFishPage), false,
            tooltip: "바다뿐 아니라 공중, 모래, 용암, 어쩐지 우주에도 물고기가 많습니다."));
        AddPage(new M3Page("weather", "날씨", FontAwesomeIcon.CloudSun, SectionBrowse,
            "각 지역의 향후 날씨 예보와 직전 날씨를 확인합니다", Panels(DrawWeatherPage), false,
            tooltip: "네, '어두컴컴함'도 날씨입니다."));
        AddPage(new M3Page("locations", "장소", FontAwesomeIcon.MapMarkedAlt, SectionBrowse,
            "특정 채집 지점에 사용할 에테라이트와 지도 표식 위치를 설정합니다", Panels(DrawLocationsPage), false));

        AddPage(new M3Page(AutoGatherPageId, "자동 채집", FontAwesomeIcon.Robot, SectionPlan,
            "자동 채집으로 수집할 아이템 목록", Panels(DrawAutoGatherPage), false,
            tooltip: "잘 읽으셨습니다! 자동 채집입니다!"));
        AddPage(new M3Page("alarms", "알림", FontAwesomeIcon.Bell, SectionPlan,
            "채집 지점과 물고기의 출현 시점을 알려주는 알림", Panels(DrawAlarmPage), false,
            tooltip: "중요한 약속에 자주 늦으시나요? 나만의 알람을 설정해 보세요."));
        AddPage(new M3Page("gather_groups", "채집 그룹", FontAwesomeIcon.LayerGroup, SectionPlan,
            "시간대별로 다른 아이템을 채집하고 다른 사람과 목록을 공유합니다", Panels(DrawGatherGroupPage), false));
        AddPage(new M3Page("gather_window", "채집 창", FontAwesomeIcon.ListUl, SectionPlan,
            "관심 있는 아이템만 표시하는 작은 창의 프리셋을 관리합니다", Panels(DrawGatherWindowPage), false));

        AddPage(new M3Page("fish_records", "낚시 기록", FontAwesomeIcon.Book, SectionFishing,
            "수집한 낚시 데이터를 확인하고 정리하거나 공유합니다", Panels(DrawRecordPage), false));
        AddPage(new M3Page("fish_stats", "낚시터 통계", FontAwesomeIcon.ChartBar, SectionFishing,
            "낚시터별 낚시 기록 통계를 확인합니다", Panels(DrawStatsPage), false, () => GatherBuddy.Config.EnableFishStats));

        foreach (var page in _settings.Pages)
        {
            AddPage(new M3Page(page.Id, page.Label, page.Icon, SectionSettings, page.Description, page.Draw));
        }

        AddPage(new M3Page(ConfigPresetsPageId, "설정 프리셋", FontAwesomeIcon.SlidersH, SectionSettings,
            "Which actions and consumables auto-gather uses, for which items", DrawConfigPresetsPage, false));

        AddPage(new M3Page("debug", "디버그", FontAwesomeIcon.Bug, SectionTools,
            "문제 해결을 위한 내부 데이터", Panels(DrawDebugPage), false, tool: true,
            tooltip: "이 화면을 볼 만한 이유가 있기를 바랍니다."));
    }

    private static Action Panels(Action draw)
        => VulcanUiStyle.Panels(draw);

    protected override M3WindowAction[] WindowActions
        => MainWindowActions;

    protected override ImGuiWindowFlags ExtraFlags
        => (GatherBuddy.Config.MainWindowLockPosition ? ImGuiWindowFlags.NoMove : ImGuiWindowFlags.None)
          | (GatherBuddy.Config.MainWindowLockResize ? ImGuiWindowFlags.NoResize : ImGuiWindowFlags.None);

    protected override void OnWindowAction(int index)
    {
        switch (index)
        {
            case 0:
                OpenDiscord();
                break;
            case 1:
                if (GatherBuddy.VulcanWindow == null)
                {
                    M3Snackbar.Show("Vulcan 창을 사용할 수 없습니다.", severity: M3Severity.Error);
                }
                else
                {
                    GatherBuddy.VulcanWindow.RestoreWindow();
                }

                break;
            case 2:
                if (GatherBuddy.CollectablesWindow == null)
                {
                    M3Snackbar.Show("채집품 창을 사용할 수 없습니다.", severity: M3Severity.Error);
                }
                else
                {
                    GatherBuddy.CollectablesWindow.Open();
                }

                break;
        }
    }

    private static void OpenDiscord()
    {
        try
        {
            Process.Start(new ProcessStartInfo(DiscordUrl) { UseShellExecute = true });
        }
        catch (Exception e)
        {
            GatherBuddy.Log.Error($"Could not open {DiscordUrl}:\n{e}");
            M3Snackbar.Show("디스코드 링크를 열 수 없습니다.", severity: M3Severity.Error);
        }
    }

    protected override void BeforeDrawShell()
        => SetupValues();

    protected override void OnPageChanged(M3Page page)
        => FlushConfigPresets();

    public override void OnClose()
    {
        FlushConfigPresets();
        base.OnClose();
    }
    public new void Toggle()
    {
        if (IsOpen && IsMinimized)
        {
            Restore();
            BringToFront();
            return;
        }

        IsOpen = !IsOpen;
    }

    public void Open(string pageId)
    {
        ShowPage(pageId);
        OpenAndRestore();
    }

    public void OpenSettings()
        => Open(GatherBuddySettings.AutoGatherPageId);

    public override void PreOpenCheck()
    {
        if (_earliestKeyboardToggle > GatherBuddy.Time.ServerTime || !Functions.CheckKeyState(GatherBuddy.Config.MainInterfaceHotkey, false))
        {
            return;
        }

        _earliestKeyboardToggle = GatherBuddy.Time.ServerTime.AddMilliseconds(500);
        Toggle();
    }

    #region Search

    protected override bool SupportsSearch
        => true;

    protected override string SearchHint
        => "Search settings";

    protected override void OnSearchChanged(string text)
        => _settings.UpdateSearch(text);

    protected override string SearchSubtitle(string text)
        => _settings.ResultCount == 1 ? "1 matching group of settings" : $"{_settings.ResultCount} matching groups of settings";

    protected override void DrawSearchResults(string text)
    {
        if (_settings.DrawSearch(text) is { } page)
        {
            ShowPage(page.Id);
        }
    }

    #endregion

    public void Dispose()
    {
        FlushConfigPresets();
        _headerCache.Dispose();
        _weatherTable.Dispose();
        _itemTable.Dispose();
        _autoGatherListsCache.Dispose();
        GC.SuppressFinalize(this);
    }
}
