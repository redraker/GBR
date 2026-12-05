using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using GatherBuddy.Crafting;
using GatherBuddy.RebornUI;
using GatherBuddy.Vulcan;
using Lumina.Excel.Sheets;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public partial class VulcanWindow
{
    private string _solutionsSearch = string.Empty;
    private string? _selectedSolutionKey = null;
    private List<CachedRaphaelSolution> _solutionsList = [];
    private DateTime _solutionsLastRefresh = DateTime.MinValue;
    private readonly Dictionary<uint, (string Name, uint IconId)> _solutionItemCache = [];

    private void DrawSolutionsPage()
    {
        if ((DateTime.UtcNow - _solutionsLastRefresh).TotalSeconds > 0.5)
        {
            _solutionsList = GatherBuddy.RaphaelSolveCoordinator.GetAllCachedSolutions();
            _solutionsList.Sort(static (a, b) =>
            {
                var order = b.GeneratedAt.CompareTo(a.GeneratedAt);
                return order != 0 ? order : string.CompareOrdinal(a.Key, b.Key);
            });
            _solutionsLastRefresh = DateTime.UtcNow;
        }

        var coordinator = GatherBuddy.RaphaelSolveCoordinator;
        var raphaelConfig = GatherBuddy.Config.RaphaelSolverConfig;

        M3Widgets.SearchField("##solutionsSearch", "아이템 검색", ref _solutionsSearch, VulcanUiScaling.Scaled(240f));
        var rowTop = ImGui.GetItemRectMin().Y;
        var rowHeight = ImGui.GetItemRectSize().Y;

        void SameRow(float height, float gap)
        {
            ImGui.SameLine(0, gap);
            ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, rowTop + (rowHeight - height) * 0.5f));
        }

        SameRow(M3Widgets.ButtonHeight, M3.Space2);
        if (M3Widgets.Button("##stopQueue", "대기열 중지", M3ButtonStyle.Tonal, FontAwesomeIcon.Stop, enabled: coordinator.PendingSolves > 0,
                tooltip: "대기 중이거나 진행 중인 Raphael 계산을 취소합니다. 완료되어 캐시된 결과는 유지됩니다."))
        {
            coordinator.CancelAllPendingSolves();
        }

        SameRow(M3Widgets.ButtonHeight, M3.Space2);
        if (M3Widgets.Button("##clearAll", "모두 지우기", M3ButtonStyle.Text, FontAwesomeIcon.Trash, enabled: _solutionsList.Count > 0,
                tooltip: "캐시된 모든 계산 결과를 삭제합니다."))
        {
            coordinator.Clear();
            _selectedSolutionKey = null;
            _solutionsList.Clear();
        }

        SameRow(Ui.LabeledCheckboxHeight, M3.Space2);
        var autoClear = raphaelConfig.AutoClearSolutionCache;
        if (M3Widgets.LabeledCheckbox("대기열 시작 시 지우기", ref autoClear,
                tooltip: "새 제작 대기열이 시작될 때마다 캐시된 계산 결과를 지웁니다.\\n능력치가 바뀌지 않았다면 대기열 간에 계산 결과를 재사용하도록 이 옵션을 끄세요."))
        {
            raphaelConfig.AutoClearSolutionCache = autoClear;
            GatherBuddy.Config.Save();
        }

        SameRow(ImGui.GetFrameHeight(), M3.Space2);
        M3Badge.Draw($"진행 중 {coordinator.ActiveSolves}개", coordinator.ActiveSolves > 0 ? M3.Scheme.Success : M3.Scheme.Outline, "현재 계산 중인 항목");
        SameRow(ImGui.GetFrameHeight(), M3.Space1);
        M3Badge.Draw($"대기 중 {coordinator.PendingSolves}개", coordinator.PendingSolves > 0 ? M3.Scheme.Warning : M3.Scheme.Outline, "대기열에서 기다리는 항목");

        ImGui.Dummy(new Vector2(0, M3.Space2));

        var filtered = _solutionsList;
        if (!string.IsNullOrWhiteSpace(_solutionsSearch))
        {
            filtered = [];
            foreach (var solution in _solutionsList)
            {
                if (GetSolutionItemName(solution.Request.RecipeId).Contains(_solutionsSearch, StringComparison.OrdinalIgnoreCase))
                {
                    filtered.Add(solution);
                }
            }
        }

        if (filtered.Count == 0)
        {
            M3Widgets.EmptyState("##noSolutions", _solutionsList.Count == 0 ? "캐시된 계산 결과가 없습니다" : "일치하는 항목이 없습니다",
                _solutionsList.Count == 0
                    ? "Raphael 계산기로 제작 대기열을 시작하면 계산 결과가 생성됩니다."
                    : "검색 조건에 맞는 계산 결과가 없습니다.", FontAwesomeIcon.Lightbulb);
            return;
        }

        var avail = ImGui.GetContentRegionAvail();
        var leftWidth = VulcanUiScaling.Scaled(300f);
        using (var left = M3Panel.Begin("##solLeftPanel", new Vector2(leftWidth, avail.Y), fill: VulcanUiStyle.PanelBackground))
        {
            if (left)
            {
                DrawSolutionsList(filtered);
            }
        }

        ImGui.SameLine(0, M3.Space2);
        using var right = M3Panel.Begin("##solRightPanel", new Vector2(0f, avail.Y));
        if (right)
        {
            DrawSolutionDetail();
        }
    }

    private void DrawSolutionsList(List<CachedRaphaelSolution> solutions)
    {
        var iconSize = VulcanUiScaling.Scaled(28f);
        Ui.ClippedDraw(solutions, solution =>
        {
            var (name, iconId) = GetSolutionItemInfo(solution.Request.RecipeId);
            var req = solution.Request;
            if (Ui.IconListRow($"##sol_{solution.Key}", iconId, name, _selectedSolutionKey == solution.Key, iconSize))
            {
                _selectedSolutionKey = solution.Key;
            }

            M3Tooltip.Hovered($"{name}\\n레벨 {req.Level}, 작업 숙련도/가공 숙련도/CP {req.Craftsmanship}/{req.Control}/{req.CP}, 기술 {solution.ActionIds.Count}개");
        }, iconSize + M3.Space2 + ImGui.GetStyle().ItemSpacing.Y);
    }
    private void DrawSolutionDetail()
    {
        if (_selectedSolutionKey == null)
        {
            M3Widgets.EmptyState("##noSolution", "선택된 계산 결과가 없습니다", "왼쪽에서 계산 결과를 선택하면 기술 순서를 확인할 수 있습니다.", FontAwesomeIcon.Lightbulb);
            return;
        }

        var solution = _solutionsList.Find(s => s.Key == _selectedSolutionKey);
        if (solution == null)
        {
            _selectedSolutionKey = null;
            return;
        }

        var req = solution.Request;
        var (name, iconId) = GetSolutionItemInfo(req.RecipeId);
        var largeIconSize = VulcanUiScaling.Scaled(48f);
        var start = ImGui.GetCursorScreenPos();
        if (iconId > 0)
        {
            M3Widgets.GameIcon(iconId, largeIconSize);
            ImGui.SameLine(0, M3.Space3);
        }

        using (ImRaii.Group())
        {
            ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, start.Y + (largeIconSize - ImGui.GetTextLineHeightWithSpacing() * 2f) * 0.5f));
            using (ImRaii.PushFont(M3.TitleMedium))
            {
                ImGui.TextUnformatted(name);
            }

            M3Text.Draw($"레시피 {req.RecipeId}, 계산 시각 {solution.GeneratedAt.ToLocalTime():yyyy-MM-dd HH:mm}", M3TextStyle.Muted);
        }

        ImGui.Dummy(new Vector2(0, M3.Space2));
        using (M3Card.Begin("##solveParameters", "계산 조건", FontAwesomeIcon.SlidersH, M3.AccentFor(0)))
        {
            M3Widgets.RowValue("레벨", req.Level.ToString());
            M3Widgets.RowValue("작업 숙련도", req.Craftsmanship.ToString());
            M3Widgets.RowValue("가공 숙련도", req.Control.ToString());
            M3Widgets.RowValue("CP", req.CP.ToString());
            M3Widgets.RowValue("능숙한 땜질", req.Manipulation ? "예" : "아니요");
            M3Widgets.RowValue("전문장인", req.Specialist ? "예" : "아니요");
            M3Widgets.RowValue("초기 품질", req.InitialQuality.ToString());
        }

        M3Widgets.SectionLabel($"기술 ({solution.ActionIds.Count})");
        var actionIconSize = VulcanUiScaling.Scaled(24f);
        using var actions = ImRaii.Child("##solActions", new Vector2(-1, ImGui.GetContentRegionAvail().Y), false);
        for (var i = 0; i < solution.ActionIds.Count; i++)
        {
            var actionId = solution.ActionIds[i];
            var skillIconId = GetSkillIconId(actionId);
            if (skillIconId > 0)
            {
                M3Widgets.GameIcon(skillIconId, actionIconSize);
            }
            else
            {
                ImGui.Dummy(new Vector2(actionIconSize));
            }

            ImGui.SameLine(0, M3.Space2);
            Ui.RowText($"{i + 1}.", actionIconSize, M3TextStyle.Faint);
            ImGui.SameLine(0, M3.Space1);
            Ui.RowText(((VulcanSkill)actionId).ToString(), actionIconSize);
        }
    }
    private (string Name, uint IconId) GetSolutionItemInfo(uint recipeId)
    {
        if (_solutionItemCache.TryGetValue(recipeId, out var cached))
        {
            return cached;
        }

        try
        {
            var recipe = RecipeManager.GetRecipe(recipeId);
            if (recipe.HasValue)
            {
                var itemSheet = Dalamud.GameData.GetExcelSheet<Item>();
                if (itemSheet != null && itemSheet.TryGetRow(recipe.Value.ItemResult.RowId, out var item))
                {
                    var info = (item.Name.ExtractText(), (uint)item.Icon);
                    _solutionItemCache[recipeId] = info;
                    return info;
                }
            }
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Debug($"[SolutionsTab] 레시피 {recipeId}의 아이템 정보를 가져오지 못했습니다: {ex.Message}");
        }

        var fallback = ($"레시피 {recipeId}", 0u);
        _solutionItemCache[recipeId] = fallback;
        return fallback;
    }

    private string GetSolutionItemName(uint recipeId)
        => GetSolutionItemInfo(recipeId).Name;
}
