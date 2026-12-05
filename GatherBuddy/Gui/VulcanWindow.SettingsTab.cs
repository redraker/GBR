using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using GatherBuddy.Crafting;
using GatherBuddy.RebornUI.Settings;
using RebornMaterial;
using System;
using System.Numerics;

namespace GatherBuddy.Gui;

public partial class VulcanWindow
{
    private static readonly string[] SolverModeNames = ["Raphael 전용", "표준 계산기", "진행도 우선"];

    private static readonly string[] SolverModeTooltips =
    [
        "Raphael 계산기가 생성한 고정 제작 순서입니다.\n일관되고 최적화된 결과를 제공합니다.",
        "Artisan을 기반으로 한 동적 계산기입니다.\n제작 상태에 반응하며 유연하게 작동합니다.",
        "품질 관련 기술 없이 제작을 완료합니다.\n가장 빠르지만 품질은 올리지 않습니다.",
    ];

    private static readonly VulcanSolverMode[] SolverModes = [VulcanSolverMode.PureRaphael, VulcanSolverMode.StandardSolver, VulcanSolverMode.ProgressOnly];

    private void DrawSettingsPage()
    {
        using (M3Card.Begin("vulcan_settings_crafting", "제작", FontAwesomeIcon.Hammer, M3.AccentFor(0)))
        {
            DrawSolverMode();
            SettingRows.Slider("기술 사용 간격", "제작 기술 사이의 대기 시간(밀리초)입니다. 0은 즉시, 1000은 최대 지연입니다.",
                GatherBuddy.Config.VulcanExecutionDelayMs, 0, 1000, v => GatherBuddy.Config.VulcanExecutionDelayMs = v);
            SettingRows.Switch("우클릭 메뉴 항목",
                "Show Vulcan entries (Open in Vulcan, Add to 제작 List, Add to Vendor Buy List) in the in-game right-click menu.",
                GatherBuddy.Config.VulcanContextMenuEntries, v => GatherBuddy.Config.VulcanContextMenuEntries = v);
            SettingRows.Switch("레시피 검색 결과 툴팁 표시", "레시피 페이지에서 결과 아이템에 마우스를 올리면 게임의 아이템 툴팁을 표시합니다.",
                GatherBuddy.Config.ShowRecipeBrowserTooltips, v => GatherBuddy.Config.ShowRecipeBrowserTooltips = v);
            SettingRows.Hotkey("레시피 창 단축키", "Vulcan을 레시피 페이지로 바로 엽니다.",
                GatherBuddy.Config.VulcanRecipesTabHotkey, v => GatherBuddy.Config.VulcanRecipesTabHotkey = v);
        }

        using (M3Card.Begin("vulcan_settings_repair", "수리", FontAwesomeIcon.Wrench, M3.AccentFor(1)))
        {
            DrawVulcanRepairConfig();
        }

        using (M3Card.Begin("vulcan_settings_between", "제작 사이", FontAwesomeIcon.Gem, M3.AccentFor(2)))
        {
            var materia = GatherBuddy.Config.VulcanMateriaConfig;
            SettingRows.Switch("마테리아 추출 활성화", "제작 사이에 정신력 결속도가 100%인 장비에서 마테리아를 추출합니다.",
                materia.Enabled, v => materia.Enabled = v);

            var retainerBell = GatherBuddy.Config.VulcanRetainerBellConfig;
            SettingRows.Switch("집사 호출 종 자동 이동", "집사 보충을 시작할 때 가장 가까운 집사 호출 종으로 이동합니다.",
                retainerBell.AutoNavigateToRetainerBell, v => retainerBell.AutoNavigateToRetainerBell = v);
        }

        using (M3Card.Begin("vulcan_settings_raphael", "Raphael 계산기", FontAwesomeIcon.Brain, M3.AccentFor(3)))
        {
            DrawRaphaelConfig();
        }
    }

    private static void DrawSolverMode()
    {
        var raphaelConfig = GatherBuddy.Config.RaphaelSolverConfig;
        var index = Math.Max(0, Array.IndexOf(SolverModes, raphaelConfig.SolverMode));
        var width = MathF.Max(M3Widgets.ComboWidthFor(SolverModeNames[1]), 160f * M3.Scale);
        var row = M3SettingRow.Begin("계산기 모드", "Vulcan이 사용할 제작 기술을 결정하는 방식입니다.", new Vector2(width, M3Widgets.ComboHeight));
        ImGui.SetCursorScreenPos(row.ControlPosition);
        var changed = M3Widgets.Combo("##vulcan_solver_mode", ref index, SolverModeNames.Length, i => SolverModeNames[i], width,
            itemTooltip: i => SolverModeTooltips[i]);
        M3SettingRow.End(row);

        if (!changed || index < 0 || index >= SolverModes.Length || SolverModes[index] == raphaelConfig.SolverMode)
        {
            return;
        }

        raphaelConfig.SolverMode = SolverModes[index];
        GatherBuddy.Config.Save();
        CraftingGameInterop.ReloadSolvers();
    }

    private static void DrawVulcanRepairConfig()
    {
        var config = GatherBuddy.Config.VulcanRepairConfig;
        SettingRows.Switch("자동 수리 활성화", "수리 your gear between crafts when needed.", config.Enabled, v => config.Enabled = v);
        SettingRows.Slider("수리 threshold", "수리 when the lowest gear condition drops below this percentage.",
            config.RepairThreshold, 0, 99, v => config.RepairThreshold = v);
        SettingRows.Switch("NPC 수리 우선", "NPC 수리 상인이 있고 길이 충분하면 NPC에게 수리합니다. 그렇지 않으면 직접 수리합니다.",
            config.PrioritizeNPCRepair, v => config.PrioritizeNPCRepair = v);

        if (!config.PrioritizeNPCRepair)
        {
            return;
        }

        using var sub = M3SubGroup.Begin();
        var npcs = RepairNPCHelper.RepairNPCs;
        var current = config.PreferredRepairNPC;
        var index = 0;
        if (current != null)
        {
            var found = npcs.FindIndex(n => n.DataId == current.DataId);
            index = found >= 0 ? found + 1 : 0;
        }

        var supporting = npcs.Count == 0
            ? "수리 NPC 목록을 불러오는 중입니다."
            : "The mender to travel to when repairs are needed. 현재 지역의 NPC uses any mender nearby.";
        if (!M3Widgets.RowCombo("선호 수리 NPC", ref index, npcs.Count + 1,
                i => i == 0 ? "현재 지역의 NPC" : $"{npcs[i - 1].Name} - {GetTerritoryName(npcs[i - 1].TerritoryType)}",
                supporting, search: true))
        {
            return;
        }

        if (index <= 0 || index > npcs.Count)
        {
            config.PreferredRepairNPC = null;
            config.PreferredRepairNPCDataId = 0;
        }
        else
        {
            var npc = npcs[index - 1];
            config.PreferredRepairNPC = npc;
            config.PreferredRepairNPCDataId = npc.DataId;
        }

        GatherBuddy.Config.Save();
    }

    private static void DrawRaphaelConfig()
    {
        var coordinator = GatherBuddy.RaphaelSolveCoordinator;
        var raphaelConfig = GatherBuddy.Config.RaphaelSolverConfig;

        SettingRows.Number("최대 동시 계산 수", "Raphael 계산을 동시에 실행할 수 있는 최대 개수입니다.",
            raphaelConfig.MaxConcurrentRaphaelProcesses, 1, 1000, v => raphaelConfig.MaxConcurrentRaphaelProcesses = v);
        SettingRows.Number("계산 제한 시간",
            "Raphael 계산 1회당 제한 시간(분)입니다. 이 시간을 초과하면 실패로 처리하고 해당 제작을 건너뜁니다.",
            raphaelConfig.RaphaelTimeoutMinutes, 1, 60, v => raphaelConfig.RaphaelTimeoutMinutes = v, 1, "분");
        SettingRows.Number("캐시 최대 보관 기간", "플러그인 실행 시 이 기간보다 오래된 계산 결과를 삭제합니다.",
            raphaelConfig.SolutionCacheMaxAgeDays, 1, 365, v => raphaelConfig.SolutionCacheMaxAgeDays = v, 1, "일");

        if (SettingRows.Switch("진행도 기술 후반 사용",
                "제작 순서 마지막에만 작업 기술을 사용합니다. 달성 가능한 품질이 낮아질 수 있으므로 최고 품질을 원한다면 끄세요."
              + "이 설정을 변경하면 계산 결과 캐시가 삭제됩니다.",
                raphaelConfig.RaphaelBackloadProgress, v => raphaelConfig.RaphaelBackloadProgress = v))
        {
            coordinator.Clear();
        }

        if (SettingRows.Switch("전문장인 기술 허용",
                "기본값은 꺼짐입니다. 끄면 전문장인이더라도 Raphael은 일반 제작 순서를 생성합니다."
              + "이 설정을 변경하면 계산 결과 캐시가 삭제됩니다.",
                raphaelConfig.RaphaelAllowSpecialistActions, v => raphaelConfig.RaphaelAllowSpecialistActions = v))
        {
            coordinator.Clear();
        }

        M3Widgets.SectionLabel("상태");
        var muted = M3.Scheme.OnSurfaceVariant;
        M3Widgets.RowValue("진행 중인 계산", $"{coordinator.ActiveSolves} / {raphaelConfig.MaxConcurrentRaphaelProcesses}", null,
            coordinator.ActiveSolves > 0 ? M3.Severity(M3Severity.Success) : muted);
        M3Widgets.RowValue("대기 중인 계산", coordinator.PendingSolves.ToString(), null,
            coordinator.PendingSolves > 0 ? M3.Severity(M3Severity.Warning) : muted);
        M3Widgets.RowValue("캐시된 계산 결과", coordinator.CachedSolutionCount.ToString(), null,
            coordinator.CachedSolutionCount > 0 ? M3.Severity(M3Severity.Success) : muted);

        if (M3Widgets.RowButton("계산 결과 캐시를 삭제합니다.", "캐시 삭제", "저장된 모든 Raphael 계산 결과를 삭제합니다.", M3ButtonStyle.Outlined,
                FontAwesomeIcon.Trash))
        {
            coordinator.Clear();
            M3Snackbar.Show("Raphael 계산 결과 캐시를 삭제했습니다.");
        }
    }
}
