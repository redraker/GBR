using Dalamud.Interface;
using GatherBuddy.AutoGather;
using GatherBuddy.Classes;
using GatherBuddy.RebornUI.Settings;
using Lumina.Excel.Sheets;
using RebornMaterial;
using System;
using System.Collections.Generic;

namespace GatherBuddy.RebornUI;

internal sealed partial class GatherBuddySettings
{
    private static readonly M3PluginRequirement Lifestream = new("Lifestream");
    private static readonly M3PluginRequirement AllaganTools = new("InventoryTools", "Allagan Tools");
    private static readonly M3PluginRequirement AutoHook = new("AutoHook");
    private static readonly M3PluginRequirement AutoRetainer = new("AutoRetainer");

    private List<(uint Id, string Name)> _mounts = [];
    private DateTime _mountsRefreshed = DateTime.MinValue;

    private Fish[]? _presetFish;
    private string[] _presetFishNames = [];
    private int _presetFishIndex = -1;
    private string _presetName = string.Empty;

    private M3SettingsPage BuildAutoGatherPage()
        => new(AutoGatherPageId, "자동 채집 설정", FontAwesomeIcon.Robot, "자동 채집의 이동, 채집, 낚시 및 장비 관리 방식을 설정합니다",
            new M3SettingsGroup("general", "일반", FontAwesomeIcon.Leaf, null,
                Custom("탈것 선택", DrawMountSelector),
                Float("탈것 탑승 거리", "채집 지점으로 이동하기 위해 탈것에 탑승할 거리입니다.",
                    () => AutoCfg.MountUpDistance, v => AutoCfg.MountUpDistance = v, 0.1f, 100f, 0.5f, unit: "y"),
                Float("착지 거리",
                    "The fixed distance from the node at which you will try to land. Used when random landing positions are disabled, "
                  + "or when no collected data is available. Low values make it harder to dismount; high values may produce odd paths. "
                  + "Reasonable values are between 4 and 8 yalms.",
                    () => AutoCfg.LandingDistance, v => AutoCfg.LandingDistance = v, 0f, 50f, 0.5f, unit: "y"),
                Toggle("탈것 탑승 중 이동", "탈것을 호출하는 동안 다음 채집 지점으로 경로 탐색을 시작합니다.",
                    () => AutoCfg.MoveWhileMounting, v => AutoCfg.MoveWhileMounting = v),
                Custom("채집 완료 시 소리 재생 honk playback volume", () =>
                {
                    SettingRows.Switch("채집 완료 시 소리 재생",
                        "목록의 목표를 모두 달성해 자동 채집이 종료될 때 소리를 재생합니다.",
                        AutoCfg.HonkMode, v => AutoCfg.HonkMode = v);
                    if (!AutoCfg.HonkMode)
                    {
                        return;
                    }

                    using var sub = M3SubGroup.Begin();
                    SettingRows.Slider("재생 음량", null, AutoCfg.SoundPlaybackVolume, 0, 100, v => AutoCfg.SoundPlaybackVolume = v);
                }),
                PluginToggle("집사 인벤토리 확인", "인벤토리 수량 계산 시 Allagan Tools로 집사 인벤토리를 확인합니다.",
                    () => AutoCfg.CheckRetainers, v => AutoCfg.CheckRetainers = v, AllaganTools),
                Toggle("다음 시간제 아이템으로 순간이동",
                    "Teleport to an upcoming timed node or fishing spot and wait at the aetheryte when there is nothing else to gather. "
                  + "This option has priority over going home when idle.",
                    () => AutoCfg.TeleportToNextNode, v => AutoCfg.TeleportToNextNode = v),
                PluginToggle("채집 완료 후 귀환", "채집이 끝나면 '/li auto' 명령을 사용해 귀환합니다.",
                    () => AutoCfg.GoHomeWhenDone, v => AutoCfg.GoHomeWhenDone = v, Lifestream),
                PluginToggle("대기 중 귀환", "시간제 채집 지점을 기다릴 때 '/li auto' 명령을 사용해 귀환합니다.",
                    () => AutoCfg.GoHomeWhenIdle, v => AutoCfg.GoHomeWhenIdle = v, Lifestream),
                Toggle("대지의 은혜 재사용 대기시간 중이 아닐 때 크리스탈 채집",
                    "대지의 은혜를 사용할 수 있으면 현재 목표 아이템과 관계없이 일반 채집 지점에서 임의의 크리스탈을 채집합니다.",
                    () => AutoCfg.UseGivingLandOnCooldown, v => AutoCfg.UseGivingLandOnCooldown = v),
                Toggle("대체 아이템에 기술 사용", "Use skills when gathering items from fallback presets.",
                    () => AutoCfg.UseSkillsForFallbackItems, v => AutoCfg.UseSkillsForFallbackItems = v),
                Toggle("필요한 아이템이 없는 채집 지점 포기",
                    "필요한 수량을 모두 채집했거나 채집 지점에 필요한 아이템이 없다면 채집을 중단하고 해당 지점을 포기합니다.",
                    () => AutoCfg.AbandonNodes, v => AutoCfg.AbandonNodes = v),
                Toggle("지도 아이템 항상 채집", "채집 지점에 지도가 있으면 GBR이 항상 먼저 채집합니다.",
                    () => AutoCfg.AlwaysGatherMaps, v => AutoCfg.AlwaysGatherMaps = v)),
            new M3SettingsGroup("fishing", "낚시", FontAwesomeIcon.Fish, null,
                PluginToggle("AutoHook 전역 프리셋 사용",
                    "Clear AutoHook's selected custom preset and let AutoHook use its built-in Global Preset for rod fishing. "
                  + "This takes precedence over both GBR-generated presets and fish ID AutoHook presets. Spearfishing still uses GBR-generated AutoGig presets.",
                    () => AutoCfg.UseAutoHookGlobalPreset, v => AutoCfg.UseAutoHookGlobalPreset = v, AutoHook),
                PluginToggle("기존 AutoHook 프리셋 사용",
                    "Use your own AutoHook presets instead of GBR-generated ones. Name your preset using the fish's item ID (for example '46188' for Goldentail); "
                  + "find fish IDs by hovering over fish in the Fish page. Ignored when the AutoHook global preset is in use. "
                  + "Your presets are never deleted; only GBR-generated presets are cleaned up.",
                    () => AutoCfg.UseExistingAutoHookPresets, v => AutoCfg.UseExistingAutoHookPresets = v, AutoHook),
                IntSlider("낚시터 최대 체류 시간(분)", "The maximum number of minutes you will fish at a fishing spot.",
                    () => AutoCfg.MaxFishingSpotMinutes, v => AutoCfg.MaxFishingSpotMinutes = v, 1, 40),
                Toggle("낚시 데이터 수집 참여",
                    "Whenever you catch a fish, the data for that fish is uploaded to a remote server, to make a usable auto-fishing feature possible. "
                  + "No personal information about you or your character is collected, only data relevant to the caught fish. You can opt out again at any time.",
                    () => AutoCfg.FishDataCollection, v => AutoCfg.FishDataCollection = v, "share"),
                Toggle("소장품 자동 처리", "Auto accept or decline collectable fish based on minimum collectability.",
                    () => AutoCfg.AutoCollectablesFishing, v => AutoCfg.AutoCollectablesFishing = v),
                Toggle("낚시 버프 중 수리 연기",
                    "Prevents GBR from stopping fishing for repairs while you have active fishing buffs, like Patience, Surface Slap, Identical Cast or Prize Catch.",
                    () => AutoCfg.DeferRepairDuringFishingBuffs, v => AutoCfg.DeferRepairDuringFishingBuffs = v),
                Toggle("낚시 버프 중 정령의 분해 연기",
                    "Prevents GBR from stopping fishing for aetherial reduction while you have active fishing buffs.",
                    () => AutoCfg.DeferReductionDuringFishingBuffs, v => AutoCfg.DeferReductionDuringFishingBuffs = v),
                Toggle("낚시 버프 중 마테리아 추출 연기",
                    "Prevents GBR from stopping fishing for materia extraction while you have active fishing buffs.",
                    () => AutoCfg.DeferMateriaExtractionDuringFishingBuffs, v => AutoCfg.DeferMateriaExtractionDuringFishingBuffs = v),
                PluginToggle("AutoHook 프리셋에서 입질 타이머 사용", "Enable bite timer windows in generated AutoHook presets.",
                    () => AutoCfg.UseHookTimers, v => AutoCfg.UseHookTimers = v, AutoHook),
                Custom("프리셋 수동 생성기 AutoHook preset generate fish", DrawManualPresetGenerator)),
            new M3SettingsGroup("advanced", "고급", FontAwesomeIcon.Wrench, null,
                Custom("필요 시 장비 수리 repair threshold durability", () =>
                {
                    SettingRows.Switch("필요 시 장비 수리", "Repair gear when it is almost broken.",
                        AutoCfg.DoRepair, v => AutoCfg.DoRepair = v);
                    if (!AutoCfg.DoRepair)
                    {
                        return;
                    }

                    using var sub = M3SubGroup.Begin();
                    SettingRows.Slider("수리 기준", "장비를 수리할 내구도 비율입니다.",
                        AutoCfg.RepairThreshold, 1, 100, v => AutoCfg.RepairThreshold = v);
                }),
                Toggle("마테리아 추출 활성화", "정신력 결속도가 100%인 아이템에서 자동으로 마테리아를 추출합니다.",
                    () => AutoCfg.DoMaterialize, v => AutoCfg.DoMaterialize = v),
                Custom("정령의 분해 활성화 always reduce all items", () =>
                {
                    SettingRows.Switch("정령의 분해 활성화",
                        "대기 중이거나 인벤토리 빈 슬롯이 20개 미만으로 줄어들면 자동으로 정령의 분해를 실행합니다.",
                        AutoCfg.DoReduce, v => AutoCfg.DoReduce = v);
                    if (!AutoCfg.DoReduce)
                    {
                        return;
                    }

                    using var sub = M3SubGroup.Begin();
                    SettingRows.Switch("모든 아이템 항상 분해",
                        "When free inventory slots drop below 20 while gathering, emergency reduction is performed for all items at once "
                      + "instead of only one item type.",
                        AutoCfg.AlwaysReduceAllItems, v => AutoCfg.AlwaysReduceAllItems = v);
                }),
                Custom("AutoRetainer 다중 모드 대기 threshold 초 delay timed nodes", () =>
                {
                    SettingRows.PluginSwitch("AutoRetainer 다중 모드 대기",
                        "AutoRetainer가 다중 모드에서 처리할 집사가 있으면 GBR을 자동으로 일시 정지합니다.",
                        AutoCfg.AutoRetainerMultiMode, v => AutoCfg.AutoRetainerMultiMode = v, AutoRetainer);
                    if (!AutoCfg.AutoRetainerMultiMode)
                    {
                        return;
                    }

                    using var sub = M3SubGroup.Begin();
                    SettingRows.Number("AutoRetainer 대기 기준",
                        "How many 초 before a retainer venture completes GBR should pause and wait for multi-mode.",
                        AutoCfg.AutoRetainerMultiModeThreshold, 0, 3600, v => AutoCfg.AutoRetainerMultiModeThreshold = v, 10, "s");
                    SettingRows.Switch("시간제 채집 지점 이후 집사 처리",
                        "Wait to process retainers until after active and upcoming timed nodes are gathered.",
                        AutoCfg.AutoRetainerDelayForTimedNodes, v => AutoCfg.AutoRetainerDelayForTimedNodes = v);
                }),
                Toggle("디아뎀 자동 에테르 대포",
                    "Automatically target and fire the aethercannon at nearby enemies when the gauge is ready (200 or more). "
                  + "Only fires while not pathing, with a 2 second cooldown between uses.",
                    () => AutoCfg.DiademAutoAetherCannon, v => AutoCfg.DiademAutoAetherCannon = v),
                Toggle("디아뎀 윈드마이어 점프",
                    "일반 이동보다 거리를 크게 단축할 수 있을 때 디아뎀의 섬 사이를 이동하기 위해 윈드마이어를 사용합니다.",
                    () => AutoCfg.DiademWindmireJumps, v => AutoCfg.DiademWindmireJumps = v),
                Toggle("구름 낀 채집 지점 초기화를 위해 디아뎀 재입장",
                    "구름 낀 채집 지점에서 움브랄 아이템을 채집한 후 인스턴스에 다시 입장해 지점을 재출현시킵니다.",
                    () => AutoCfg.DiademFarmCloudedNodes, v => AutoCfg.DiademFarmCloudedNodes = v),
                Custom("아이템 정렬 방식 location none", () => SettingRows.Combo("아이템 정렬 방식",
                    "내부적으로 아이템을 정렬할 방식을 설정합니다.", AutoCfg.SortingMethod, v => AutoCfg.SortingMethod = v)),
                Custom("Lifestream 명령어 auto", () => SettingRows.Text("Lifestream 명령어",
                    "대기 중이거나 채집 완료 시 사용할 명령어입니다. '/li'는 포함하지 마세요. GBR은 입력값을 검증하지 않으므로 변경에 주의하세요.",
                    AutoCfg.LifestreamCommand, v => AutoCfg.LifestreamCommand = string.IsNullOrEmpty(v) ? "auto" : v, "auto", 100)),
                Float("경로 막힘 감지 초기화 시간", "The time in 초 before the navigation system resets if you are stuck.",
                    () => AutoCfg.NavResetCooldown, v => AutoCfg.NavResetCooldown = v, 0.1f, 10f, 0.1f, unit: "s"),
                Float("경로 막힘 판단 시간", "The time in 초 before the navigation system considers you stuck.",
                    () => AutoCfg.NavResetThreshold, v => AutoCfg.NavResetThreshold = v, 0.1f, 10f, 0.1f, unit: "s"),
                Int("시간제 채집 지점 사전 감지", "How many 초 before a node is actually up GBR should consider it up.",
                    () => AutoCfg.TimedNodePrecog, v => AutoCfg.TimedNodePrecog = v, 0, 600, 5, "s", "초"),
                Int("실행 지연", "각 행동의 실행을 지정한 시간만큼 지연합니다.",
                    () => (int)AutoCfg.ExecutionDelay, v => AutoCfg.ExecutionDelay = (uint)Math.Clamp(v, 0, 10000), 0, 10000, 50, "ms", "milli초"),
                Toggle("채집 창 상호작용 활성화",
                    "아이템을 자동으로 채집합니다. 이동 전용 모드에서는 끄세요. 비활성화 상태는 지원되지 않습니다.",
                    () => AutoCfg.DoGathering, v => AutoCfg.DoGathering = v, "nav only mode"),
                Toggle("지도 표식 이동 비활성화", "지도 표식을 사용해 이동할지 설정합니다(시간제 채집 지점만 해당).",
                    () => AutoCfg.DisableFlagPathing, v => AutoCfg.DisableFlagPathing = v, "flag"),
                Toggle("vnavmesh 경로 탐색 사용", "vnavmesh 경로 탐색 사용 to move your character automatically.",
                    () => AutoCfg.UseNavigation, v => AutoCfg.UseNavigation = v),
                Toggle("걷기 강제", "걷기 강제 to nodes instead of using mounts.",
                    () => AutoCfg.ForceWalking, v => AutoCfg.ForceWalking = v),
                Toggle("무작위 착지 위치 비활성화",
                    "GBR collects the positions where players were seen gathering and lands at one of them at random. "
                  + "Turn this on to use the fixed landing distance instead.",
                    () => AutoCfg.DisableRandomLandingPositions, v => AutoCfg.DisableRandomLandingPositions = v, "offsets")));

    private unsafe void RefreshMounts()
    {
        var current = AutoCfg.AutoGatherMountId;
        if (_mounts.Count > 0 && (DateTime.UtcNow - _mountsRefreshed).TotalSeconds < 5 && _mounts.Exists(m => m.Id == current))
        {
            return;
        }

        _mountsRefreshed = DateTime.UtcNow;
        var sheet = Dalamud.GameData.GetExcelSheet<Mount>();
        var playerState = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState.Instance();
        var mounts = new List<(uint Id, string Name)>();
        foreach (var mount in sheet)
        {
            if (mount.RowId == 0)
            {
                continue;
            }

            var name = mount.Singular.ToString();
            if (name.Length == 0)
            {
                continue;
            }

            var unlocked = playerState != null && playerState->IsMountUnlocked(mount.RowId);
            if (unlocked || mount.RowId == current)
            {
                mounts.Add((mount.RowId, name.ToProperCase()));
            }
        }

        mounts.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCulture));
        mounts.Insert(0, (0, "탈것 무작위 선택"));
        _mounts = mounts;
    }

    private void DrawMountSelector()
    {
        RefreshMounts();
        var current = AutoCfg.AutoGatherMountId;
        var index = Math.Max(0, _mounts.FindIndex(m => m.Id == current));
        if (M3Widgets.RowCombo("탈것", ref index, _mounts.Count, i => _mounts[i].Name, "The mount auto-gather summons.", search: true)
         && index >= 0 && index < _mounts.Count && _mounts[index].Id != current)
        {
            AutoCfg.AutoGatherMountId = _mounts[index].Id;
            Config.Save();
        }
    }

    private void DrawManualPresetGenerator()
    {
        M3Widgets.SectionLabel("프리셋 수동 생성기");
        if (_presetFish == null)
        {
            var fishes = new List<Fish>();
            foreach (var candidate in GatherBuddy.GameData.Fishes.Values)
            {
                if (!candidate.IsSpearFish)
                {
                    fishes.Add(candidate);
                }
            }

            fishes.Sort(static (a, b) =>
            {
                var order = string.Compare(a.Name[GatherBuddy.Language], b.Name[GatherBuddy.Language], StringComparison.CurrentCulture);
                return order != 0 ? order : a.ItemId.CompareTo(b.ItemId);
            });
            _presetFish = [.. fishes];
            _presetFishNames = Array.ConvertAll(_presetFish, f => f.Name[GatherBuddy.Language]);
        }

        var index = _presetFishIndex;
        if (M3Widgets.RowCombo("대상 물고기##preset_fish", ref index, _presetFishNames, "이 물고기의 AutoHook 프리셋을 생성합니다.", search: true)
         && index >= 0 && index < _presetFish.Length && index != _presetFishIndex)
        {
            _presetFishIndex = index;
            _presetName = _presetFish[index].ItemId.ToString();
        }

        if (_presetFishIndex < 0 || _presetFishIndex >= _presetFish.Length)
        {
            return;
        }

        var fish = _presetFish[_presetFishIndex];
        M3Widgets.RowText("프리셋 이름##preset_name", ref _presetName, fish.ItemId.ToString(),
            "The preset name should match the fish's item ID for GBR to use it automatically.", 64);
        if (M3Widgets.RowButton("프리셋 생성##preset_generate", "프리셋 생성", null, M3ButtonStyle.Filled, FontAwesomeIcon.Magic))
        {
            GenerateManualPreset(fish, _presetName);
        }
    }

    private void GenerateManualPreset(Fish fish, string presetName)
    {
        if (string.IsNullOrWhiteSpace(presetName))
        {
            presetName = fish.ItemId.ToString();
        }

        var name = fish.Name[GatherBuddy.Language];
        if (!AutoHookIntegration.AutoHookService.ExportPresetToAutoHook(presetName, [fish], _interface.MatchConfigPreset(fish)))
        {
            Dalamud.Chat.PrintError($"[GatherBuddy] Failed to generate preset for {name}");
            M3Snackbar.Show($"Couldn't generate a preset for {name}.", severity: M3Severity.Error);
            return;
        }

        if (HasOnlyRodPredators(fish))
        {
            Dalamud.Chat.Print($"[GatherBuddy] Generated 2 presets for {name}: '{presetName}_Predators' and '{presetName}_Target'");
            M3Snackbar.Show($"Generated '{presetName}_Predators' and '{presetName}_Target' for {name}.", severity: M3Severity.Success);
        }
        else
        {
            Dalamud.Chat.Print($"[GatherBuddy] Generated preset '{presetName}' for {name}");
            M3Snackbar.Show($"Generated '{presetName}' for {name}.", severity: M3Severity.Success);
        }
    }

    private static bool HasOnlyRodPredators(Fish fish)
    {
        if (fish.Predators.Length == 0)
        {
            return false;
        }

        foreach (var (predator, _) in fish.Predators)
        {
            if (predator.IsSpearFish)
            {
                return false;
            }
        }

        return true;
    }
}
