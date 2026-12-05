using Dalamud.Interface;
using GatherBuddy.RebornUI.Settings;
using RebornMaterial;
using System;

namespace GatherBuddy.Gui;

public partial class VulcanWindow
{
    private static readonly string[] CollectibleModeNames = ["1단계(가장 낮음)", "2단계(중간)", "3단계(가장 높음)"];

    private static void DrawStandardSolverPage()
    {
        var config = GatherBuddy.Config.StandardSolverConfig;

        using (M3Card.Begin("standard_solver_tricks", "경험자의 담금질", FontAwesomeIcon.Magic, M3.AccentFor(0)))
        {
            SettingRows.Switch("좋음 상태에서 사용", "Use 경험자의 담금질 when the condition is Good.",
                config.UseTricksGood, v => config.UseTricksGood = v);
            SettingRows.Switch("최고 상태에서 사용", "Use 경험자의 담금질 when the condition is Excellent.",
                config.UseTricksExcellent, v => config.UseTricksExcellent = v);
        }

        using (M3Card.Begin("standard_solver_quality", "품질", FontAwesomeIcon.Star, M3.AccentFor(1)))
        {
            SettingRows.Slider("목표 HQ 확률", "일반 제작에서 목표로 하는 HQ 확률입니다.",
                config.MaxPercentage, 0, 100, v => config.MaxPercentage = v);
            SettingRows.Switch("품질 시작 기술 사용(진가)", "작업량을 위한 근검절약 대신 품질을 위해 진가로 시작합니다.",
                config.Use품질Starter, v => config.Use품질Starter = v);
            SettingRows.Slider("밑작업 전 최대 정신 집중 중첩", "밑작업을 사용하기 전에 쌓을 정신 집중 중첩의 최대치입니다.",
                config.MaxIQPrepTouch, 0, 10, v => config.MaxIQPrepTouch = v);
        }

        using (M3Card.Begin("standard_solver_collectables", "소장품", FontAwesomeIcon.Gem, M3.AccentFor(2)))
        {
            var mode = Math.Clamp(config.SolverCollectibleMode - 1, 0, CollectibleModeNames.Length - 1);
            SettingRows.Combo("소장품 목표", "목표로 할 소장 가치 단계입니다.", mode, CollectibleModeNames,
                i => config.SolverCollectibleMode = i + 1);
        }

        using (M3Card.Begin("standard_solver_specialist", "전문장인", FontAwesomeIcon.Award, M3.AccentFor(0)))
        {
            SettingRows.Switch("전문장인 기술 사용", "사용할 수 있을 때 신중한 관찰과 진심을 사용합니다.",
                config.Use전문장인, v => config.Use전문장인 = v);
        }

        using (M3Card.Begin("standard_solver_miracle", "재료의 기적", FontAwesomeIcon.Gift, M3.AccentFor(1)))
        {
            SettingRows.Switch("Use 재료의 기적", "Use 재료의 기적 during crafts.",
                config.UseMaterialMiracle, v => config.UseMaterialMiracle = v);
            if (config.UseMaterialMiracle)
            {
                using var sub = M3SubGroup.Begin();
                SettingRows.Slider("Minimum steps before 재료의 기적", "재료의 기적을 사용하기 전 진행할 제작 단계 수입니다.",
                    config.MinimumStepsBeforeMiracle, 1, 10, v => config.MinimumStepsBeforeMiracle = v);
                SettingRows.Switch("Allow more than one 재료의 기적", "한 번의 제작에서 여러 차례 사용할 수 있도록 합니다.",
                    config.MaterialMiracleMulti, v => config.MaterialMiracleMulti = v);
            }
        }

        if (M3Widgets.RowHoldButton("표준 계산기 설정 초기화", "기본값으로 초기화",
                "이 페이지의 모든 설정을 기본값으로 되돌립니다. 버튼을 길게 눌러 확인하세요.", 0.6f, M3ButtonStyle.Outlined, FontAwesomeIcon.Undo))
        {
            GatherBuddy.Config.StandardSolverConfig = new Vulcan.StandardSolverConfig();
            GatherBuddy.Config.Save();
            M3Snackbar.Show("표준 계산기 설정 초기화.");
        }
    }
}
