using Dalamud.Interface;
using GatherBuddy.Config.Settings;
using GatherBuddy.RebornUI.Settings;
using GatherBuddy.Vulcan;
using RebornMaterial;

namespace GatherBuddy.Gui;

public partial class VulcanWindow
{
    private static readonly string[] CollectibleModeNames = ["1단계(낮음)", "2단계(중간)", "3단계(높음)"];

    private static readonly int[] CollectibleModes = [1, 2, 3];

    private static StandardSolverConfig Solver
        => GatherBuddy.Config.StandardSolverConfig;

    private static ConfigSetting<int> CollectibleModeSetting
        => field ??= ConfigSchema.Get(() => Solver.SolverCollectibleMode);

    private static ConfigSetting<bool> UseTricksGoodSetting
        => field ??= ConfigSchema.Get(() => Solver.UseTricksGood);

    private static ConfigSetting<bool> UseTricksExcellentSetting
        => field ??= ConfigSchema.Get(() => Solver.UseTricksExcellent);

    private static ConfigSetting<int> MaxPercentageSetting
        => field ??= ConfigSchema.Get(() => Solver.MaxPercentage);

    private static ConfigSetting<bool> UseQualityStarterSetting
        => field ??= ConfigSchema.Get(() => Solver.UseQualityStarter);

    private static ConfigSetting<int> MaxIQPrepTouchSetting
        => field ??= ConfigSchema.Get(() => Solver.MaxIQPrepTouch);

    private static ConfigSetting<bool> UseSpecialistSetting
        => field ??= ConfigSchema.Get(() => Solver.UseSpecialist);

    private static ConfigSetting<bool> UseMaterialMiracleSetting
        => field ??= ConfigSchema.Get(() => Solver.UseMaterialMiracle);

    private static ConfigSetting<int> MinimumStepsBeforeMiracleSetting
        => field ??= ConfigSchema.Get(() => Solver.MinimumStepsBeforeMiracle);

    private static ConfigSetting<bool> MaterialMiracleMultiSetting
        => field ??= ConfigSchema.Get(() => Solver.MaterialMiracleMulti);

    private static void DrawStandardSolverPage()
    {
        using (M3Card.Begin("standard_solver_tricks", "경험자의 담금질", FontAwesomeIcon.Magic, M3.AccentFor(0)))
        {
            SettingRows.Switch(UseTricksGoodSetting);
            SettingRows.Switch(UseTricksExcellentSetting);
        }

        using (M3Card.Begin("standard_solver_quality", "품질", FontAwesomeIcon.Star, M3.AccentFor(1)))
        {
            SettingRows.Slider(MaxPercentageSetting);
            SettingRows.Switch(UseQualityStarterSetting);
            SettingRows.Slider(MaxIQPrepTouchSetting);
        }

        using (M3Card.Begin("standard_solver_collectables", "소장품", FontAwesomeIcon.Gem, M3.AccentFor(2)))
        {
            SettingRows.Choice(CollectibleModeSetting, CollectibleModes, CollectibleModeNames);
        }

        using (M3Card.Begin("standard_solver_specialist", "전문장인", FontAwesomeIcon.Award, M3.AccentFor(0)))
        {
            SettingRows.Switch(UseSpecialistSetting);
        }

        using (M3Card.Begin("standard_solver_miracle", "재료의 기적", FontAwesomeIcon.Gift, M3.AccentFor(1)))
        {
            SettingRows.Switch(UseMaterialMiracleSetting);
            using var sub = M3SubGroup.Begin();
            SettingRows.Slider(MinimumStepsBeforeMiracleSetting);
            SettingRows.Switch(MaterialMiracleMultiSetting);
        }

        if (M3Widgets.RowHoldButton("표준 계산기 설정 초기화", "기본값으로 초기화",
                "이 페이지의 모든 설정을 기본값으로 되돌립니다. 버튼을 길게 눌러 확인하세요.", 0.6f, M3ButtonStyle.Outlined, FontAwesomeIcon.Undo))
        {
            var store = GatherBuddy.ConfigStore;
            var node = UseTricksGoodSetting.Node;
            foreach (var setting in node.Settings)
            {
                store.Reset(setting);
            }

            M3Snackbar.Show("표준 계산기 설정을 초기화했습니다.");
        }
    }
}
