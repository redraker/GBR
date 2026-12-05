using Dalamud.Interface;
using GatherBuddy.RebornUI.Settings;
using RebornMaterial;
using System;

namespace GatherBuddy.Gui;

public partial class VulcanWindow
{
    private static readonly string[] CollectibleModeNames = ["1단계(낮음)", "2단계(중간)", "3단계(높음)"];

    private static void DrawStandardSolverPage()
    {
        var config = GatherBuddy.Config.StandardSolverConfig;

        using (M3Card.Begin("standard_solver_tricks", "경험자의 담금질", FontAwesomeIcon.Magic, M3.AccentFor(0)))
        {
            SettingRows.Switch("좋음 상태에서 사용", "상태가 좋음일 때 경험자의 담금질을 사용합니다.",
                config.UseTricksGood, v => config.UseTricksGood = v);
            SettingRows.Switch("최고 상태에서 사용", "상태가 최고일 때 경험자의 담금질을 사용합니다.",
                config.UseTricksExcellent, v => config.UseTricksExcellent = v);
        }

        using (M3Card.Begin("standard_solver_quality", "품질", FontAwesomeIcon.Star, M3.AccentFor(1)))
        {
            SettingRows.Slider("목표 HQ 확률", "일반 제작에서 목표로 할 HQ 확률입니다.",
                config.MaxPercentage, 0, 100, v => config.MaxPercentage = v);
            SettingRows.Switch("품질 기술로 시작(경탄)", "근육 기억으로 작업량을 올리는 대신 경탄으로 품질을 높이며 시작합니다.",
                config.UseQualityStarter, v => config.UseQualityStarter = v);
            SettingRows.Slider("비결정화 최대 중첩", "준비 작업을 사용하기 전에 허용할 비결정화 중첩 수입니다.",
                config.MaxIQPrepTouch, 0, 10, v => config.MaxIQPrepTouch = v);
        }

        using (M3Card.Begin("standard_solver_collectables", "소장품", FontAwesomeIcon.Gem, M3.AccentFor(2)))
        {
            var mode = Math.Clamp(config.SolverCollectibleMode - 1, 0, CollectibleModeNames.Length - 1);
            SettingRows.Combo("소장품 목표", "목표로 할 소장 가치 등급입니다.", mode, CollectibleModeNames,
                i => config.SolverCollectibleMode = i + 1);
        }

        using (M3Card.Begin("standard_solver_specialist", "전문장인", FontAwesomeIcon.Award, M3.AccentFor(0)))
        {
            SettingRows.Switch("전문장인 기술 사용", "사용할 수 있을 때 신중한 관찰과 정신 집중을 사용합니다.",
                config.UseSpecialist, v => config.UseSpecialist = v);
        }

        using (M3Card.Begin("standard_solver_miracle", "재료의 기적", FontAwesomeIcon.Gift, M3.AccentFor(1)))
        {
            SettingRows.Switch("재료의 기적 사용", "제작 중 재료의 기적을 사용합니다.",
                config.UseMaterialMiracle, v => config.UseMaterialMiracle = v);
            if (config.UseMaterialMiracle)
            {
                using var sub = M3SubGroup.Begin();
                SettingRows.Slider("재료의 기적 사용 전 최소 단계 수", "재료의 기적을 사용하기 전에 진행할 제작 단계 수입니다.",
                    config.MinimumStepsBeforeMiracle, 1, 10, v => config.MinimumStepsBeforeMiracle = v);
                SettingRows.Switch("재료의 기적 여러 번 사용 허용", "한 번의 제작에서 여러 번 사용할 수 있도록 합니다.",
                    config.MaterialMiracleMulti, v => config.MaterialMiracleMulti = v);
            }
        }

        if (M3Widgets.RowHoldButton("표준 계산기 설정 초기화", "기본값으로 초기화",
                "이 페이지의 모든 설정을 기본값으로 되돌립니다. 버튼을 길게 눌러 확인하세요.", 0.6f, M3ButtonStyle.Outlined, FontAwesomeIcon.Undo))
        {
            GatherBuddy.Config.StandardSolverConfig = new Vulcan.StandardSolverConfig();
            GatherBuddy.Config.Save();
            M3Snackbar.Show("Reset the Standard Solver settings.");
        }
    }
}
