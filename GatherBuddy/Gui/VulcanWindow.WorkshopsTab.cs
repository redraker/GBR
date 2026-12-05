using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using GatherBuddy.Crafting;
using GatherBuddy.Plugin;
using GatherBuddy.RebornUI;
using GatherBuddy.Vulcan.Workshops;
using Lumina.Excel.Sheets;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public partial class VulcanWindow
{
    private const string WorkshopAddToListPopupId = "WorkshopAddToExistingListPopup";
    private string _workshopProjectSearch = string.Empty;
    private WorkshopProjectNode? _selectedWorkshopProject;
    private WorkshopScopeNode? _selectedWorkshopScope;
    private int _workshopLoopCount = 1;
    private bool _workshopEphemeral = false;
    private bool _openWorkshopAddToListPopup = false;
    private string _workshopExistingListSearch = string.Empty;
    private string _workshopListName = string.Empty;
    private WorkshopScopeNode? _workshopListNameScope = null;
    private int _workshopListNameLoopCount = 0;

    private void DrawWorkshopsPage()
        => DrawWorkshopsTabContent();

    private void DrawWorkshopsTabContent()
    {
        if (_openWorkshopAddToListPopup)
        {
            M3Dialog.Open(WorkshopAddToListPopupId);
            _openWorkshopAddToListPopup = false;
        }

        var projects = WorkshopDataService.GetProjects();
        EnsureWorkshopSelection(projects);

        var avail = ImGui.GetContentRegionAvail();
        var leftWidth = VulcanUiScaling.Scaled(240f);
        var remainingWidth = Math.Max(0f, avail.X - leftWidth - M3.Space2 * 2f);
        var middleWidth = remainingWidth * 0.38f;

        using (var panel = M3Panel.Begin("##WorkshopProjectsPanel", new Vector2(leftWidth, avail.Y), false, VulcanUiStyle.PanelBackground))
        {
            if (panel)
            {
                DrawWorkshopProjectsPanel(projects);
            }
        }

        ImGui.SameLine(0, M3.Space2);
        using (var panel = M3Panel.Begin("##WorkshopScopesPanel", new Vector2(middleWidth, avail.Y), true, VulcanUiStyle.PanelBackground))
        {
            if (panel)
            {
                DrawWorkshopScopesPanel();
            }
        }

        ImGui.SameLine(0, M3.Space2);
        using (var panel = M3Panel.Begin("##WorkshopDetailsPanel", new Vector2(0, avail.Y), false))
        {
            if (panel)
            {
                DrawWorkshopDetailsPanel();
            }
        }

        DrawWorkshopAddToListPopup();
    }
    private void EnsureWorkshopSelection(IReadOnlyList<WorkshopProjectNode> projects)
    {
        if (_selectedWorkshopProject != null && !ContainsWorkshopProject(projects, _selectedWorkshopProject.SequenceId))
        {
            _selectedWorkshopProject = null;
        }

        _selectedWorkshopProject ??= projects.Count > 0 ? projects[0] : null;

        if (_selectedWorkshopProject == null)
        {
            _selectedWorkshopScope = null;
            return;
        }

        if (_selectedWorkshopScope == null
         || _selectedWorkshopScope.ProjectId != _selectedWorkshopProject.ProjectId
         || !ScopeExists(_selectedWorkshopProject, _selectedWorkshopScope))
        {
            _selectedWorkshopScope = _selectedWorkshopProject;
        }

        if (_workshopLoopCount < 1)
        {
            _workshopLoopCount = 1;
        }
    }

    private static bool ScopeExists(WorkshopProjectNode project, WorkshopScopeNode scope)
        => scope switch
        {
            WorkshopProjectNode projectScope => projectScope.SequenceId == project.SequenceId,
            WorkshopPartNode partScope => project.Parts.Exists(part => part.PartId == partScope.PartId),
            WorkshopPhaseNode phaseScope => project.Parts.Exists(part => part.Phases.Exists(phase => phase.PhaseId == phaseScope.PhaseId)),
            _ => false,
        };

    private static bool ContainsWorkshopProject(IReadOnlyList<WorkshopProjectNode> projects, uint sequenceId)
    {
        for (var i = 0; i < projects.Count; i++)
        {
            if (projects[i].SequenceId == sequenceId)
            {
                return true;
            }
        }

        return false;
    }

    private void DrawWorkshopProjectsPanel(IReadOnlyList<WorkshopProjectNode> projects)
    {
        DrawSearchInputWithInlineClear("##workshopProjectSearch", "프로젝트 검색", ref _workshopProjectSearch, 256);
        var filteredProjects = projects;
        if (!string.IsNullOrWhiteSpace(_workshopProjectSearch))
        {
            var matches = new List<WorkshopProjectNode>();
            foreach (var candidate in projects)
            {
                if (candidate.ProjectName.Contains(_workshopProjectSearch, StringComparison.OrdinalIgnoreCase))
                {
                    matches.Add(candidate);
                }
            }

            filteredProjects = matches;
        }

        M3Text.Draw(filteredProjects.Count == 1 ? "프로젝트 1개" : $"프로젝트 {filteredProjects.Count}개", M3TextStyle.Faint);
        using var list = ImRaii.Child("##WorkshopProjectsList", new Vector2(-1, -1), false);
        if (!list)
        {
            return;
        }

        if (filteredProjects.Count == 0)
        {
            M3Text.Draw("검색 조건에 맞는 공방 프로젝트가 없습니다.", M3TextStyle.Faint, true);
            return;
        }

        var iconSize = VulcanUiScaling.Scaled(28f);
        foreach (var project in filteredProjects)
        {
            if (Ui.IconListRow($"##workshopProject_{project.SequenceId}", project.ProjectIconId, project.ProjectName,
                    _selectedWorkshopProject?.SequenceId == project.SequenceId, iconSize))
            {
                _selectedWorkshopProject = project;
                _selectedWorkshopScope = project;
            }

            M3Tooltip.Hovered($"{project.ProjectName}\\n구성 요소 {project.Parts.Count}개, 단계 {project.PhaseCount}개");
        }
    }

    private void DrawWorkshopScopesPanel()
    {
        if (_selectedWorkshopProject == null)
        {
            M3Text.Draw("공방 프로젝트를 선택해 구성 요소를 살펴보세요.", M3TextStyle.Faint, true);
            return;
        }

        M3Widgets.SectionLabel("프로젝트 범위");
        M3Text.Draw(_selectedWorkshopProject.ProjectName, M3TextStyle.Muted, true);
        ImGui.Dummy(new Vector2(0, M3.Space1));

        var overviewSelected = _selectedWorkshopScope is WorkshopProjectNode selectedProject
            && selectedProject.SequenceId == _selectedWorkshopProject.SequenceId;
        using (var overview = M3Tree.Node($"##workshopOverview_{_selectedWorkshopProject.SequenceId}", "전체 프로젝트", overviewSelected, true,
                   FontAwesomeIcon.Industry, tooltip: "공방 프로젝트 전체를 대상으로 하는 목록에 필요한 모든 항목입니다."))
        {
            if (overview.Clicked)
            {
                _selectedWorkshopScope = _selectedWorkshopProject;
            }
        }

        foreach (var part in _selectedWorkshopProject.Parts)
        {
            var isSelected = _selectedWorkshopScope is WorkshopPartNode selectedPart && selectedPart.PartId == part.PartId;
            using var node = M3Tree.Node($"##workshopPart_{part.PartId}", part.DisplayName, isSelected, part.Phases.Count == 0, FontAwesomeIcon.Cube,
                defaultOpen: true, tooltip: $"단계 {part.Phases.Count}개, 레시피가 있는 납품 아이템 {part.CraftableRequirementCount}개",
                trailing: part.Phases.Count > 0 ? part.Phases.Count.ToString() : null);
            if (node.Clicked || node.DoubleClicked)
            {
                _selectedWorkshopScope = part;
            }

            if (!node.Open)
            {
                continue;
            }

            foreach (var phase in part.Phases)
            {
                var phaseSelected = _selectedWorkshopScope is WorkshopPhaseNode selectedPhase && selectedPhase.PhaseId == phase.PhaseId;
                using var phaseNode = M3Tree.Node($"##workshopPhase_{phase.PhaseId}", $"단계 {phase.PhaseIndex}", phaseSelected, true,
                    tooltip: $"레시피가 있는 납품 아이템 {phase.CraftableRequirementCount}개");
                if (phaseNode.Clicked)
                {
                    _selectedWorkshopScope = phase;
                }
            }
        }
    }

    private static string DescribeUncraftableRequirements(WorkshopScopeNode scope)
    {
        var builder = new StringBuilder("레시피 없음: ");
        var first = true;
        foreach (var requirement in scope.Requirements)
        {
            if (requirement.IsCraftable)
            {
                continue;
            }

            if (!first)
            {
                builder.Append(", ");
            }

            builder.Append(requirement.ItemName).Append(" ×").Append(requirement.RequiredQuantity);
            first = false;
        }

        return builder.ToString();
    }

    private void DrawWorkshopDetailsPanel()
    {
        if (_selectedWorkshopScope == null)
        {
            M3Widgets.EmptyState("##noWorkshopScope", "선택 항목 없음", "프로젝트, 구성 요소 또는 단계를 선택하면 필요한 재료를 확인할 수 있습니다. 생성되는 목록은 Vulcan의 일반 계획 기능을 사용합니다.",
                FontAwesomeIcon.Industry);
            return;
        }

        var scope = _selectedWorkshopScope;
        var scopeLabel = scope.Kind switch
        {
            WorkshopScopeKind.Project => "프로젝트",
            WorkshopScopeKind.Part => "구성 요소",
            WorkshopScopeKind.Phase => "단계",
            _ => "범위",
        };

        using var scroll = ImRaii.Child("##workshopDetailScroll", new Vector2(-1, -1), false);
        if (!scroll)
        {
            return;
        }

        var start = ImGui.GetCursorScreenPos();
        var headerIcon = VulcanUiScaling.Scaled(48f);
        M3Widgets.GameIcon(scope.ProjectIconId, headerIcon);
        ImGui.SameLine(0, M3.Space3);
        using (ImRaii.Group())
        {
            ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, start.Y + (headerIcon - ImGui.GetTextLineHeightWithSpacing() * 2f) * 0.5f));
            using (ImRaii.PushFont(M3.TitleMedium))
            {
                ImGui.TextUnformatted(scope.DisplayName);
            }

            M3Text.Draw(scope.Kind == WorkshopScopeKind.Project ? scopeLabel : $"{scopeLabel} - {scope.ProjectName}", M3TextStyle.Muted);
        }

        ImGui.Dummy(new Vector2(0, M3.Space2));
        using (M3Card.Begin("##workshopSummary", "요약", FontAwesomeIcon.ClipboardList, M3.AccentFor(0)))
        {
            M3Widgets.RowValue("레시피가 있는 납품 아이템", scope.CraftableRequirementCount.ToString(), color: scope.CraftableRequirementCount > 0 ? M3.Scheme.Info : null);
            M3Widgets.RowValue("레시피가 없어 건너뜀", scope.UncraftableRequirementCount.ToString(),
                scope.UncraftableRequirementCount > 0 ? DescribeUncraftableRequirements(scope) : null,
                scope.UncraftableRequirementCount > 0 ? M3.Scheme.Warning : null);
            M3Widgets.RowValue("필요 아이템", scope.TotalRequiredItemCount.ToString());
            M3Widgets.RowValue("제작", scope.TotalCraftsNeeded.ToString(), color: scope.TotalCraftsNeeded > 0 ? M3.Scheme.Success : null);
        }

        using (M3Card.Begin("##workshopMakeList", "제작 목록 만들기", FontAwesomeIcon.ListUl, M3.AccentFor(1)))
        {
            if (M3Widgets.RowNumber("반복 횟수", ref _workshopLoopCount, 1, 1, 999, supporting: "선택 항목을 제작할 횟수입니다."))
            {
                _workshopLoopCount = Math.Max(1, _workshopLoopCount);
            }

            M3Widgets.RowSwitch("임시##workshopEphemeral", ref _workshopEphemeral,
                "제작 완료 후 목록을 삭제합니다. 나중에 목록 편집기에서 변경할 수 있습니다.");

            if (_workshopListNameScope != scope || _workshopListNameLoopCount != _workshopLoopCount)
            {
                _workshopListName = WorkshopDataService.GetDefaultListName(scope, _workshopLoopCount);
                _workshopListNameScope = scope;
                _workshopListNameLoopCount = _workshopLoopCount;
            }

            M3Widgets.TextField("##workshopListName", "목록 이름", ref _workshopListName, ImGui.GetContentRegionAvail().X - M3Card.RightInset, 256);
            ImGui.Dummy(new Vector2(0, M3.Space1));
            if (M3Widgets.Button("##createWorkshopList", "목록 만들기", M3ButtonStyle.Filled, FontAwesomeIcon.Plus,
                    enabled: scope.CraftableRequirementCount > 0,
                    tooltip: scope.CraftableRequirementCount > 0 ? null : "선택한 항목에는 Vulcan 제작 목록에 추가할 수 있는 레시피가 있는 공방 납품 아이템이 없습니다."))
            {
                CreateWorkshopCraftingList(scope, _workshopListName);
            }

            ImGui.SameLine(0, M3.Space2);
            var canAddToExistingList = scope.CraftableRequirementCount > 0 && GatherBuddy.CraftingListManager.Lists.Count > 0;
            if (M3Widgets.Button("##addWorkshopToExistingList", "목록에 추가", M3ButtonStyle.Tonal, FontAwesomeIcon.FolderPlus,
                    enabled: canAddToExistingList,
                    tooltip: canAddToExistingList
                        ? "이 레시피를 제작 목록 중 하나에 추가합니다."
                        : scope.CraftableRequirementCount <= 0
                            ? "선택한 항목에는 추가할 수 있는 레시피가 있는 공방 납품 아이템이 없습니다."
                            : "먼저 제작 목록을 만든 다음 공방 항목을 추가할 수 있습니다."))
            {
                QueueWorkshopAddToListPopup();
            }
        }

        var showRetainer = AllaganTools.Enabled;
        var itemSheet = Dalamud.GameData.GetExcelSheet<Item>();
        DrawIngredientSectionHeader("공방 요구 사항", showRetainer);
        if (scope.Requirements.Count == 0)
        {
            M3Text.Draw("선택한 항목의 공방 요구 사항을 찾을 수 없습니다.", M3TextStyle.Faint);
        }
        else
        {
            foreach (var requirement in scope.Requirements)
            {
                if (itemSheet != null && itemSheet.TryGetRow(requirement.ItemId, out var item))
                {
                    DrawIngredientRow(requirement.ItemId, requirement.RequiredQuantity, item, showRetainer);
                }
            }
        }

        DrawWorkshopRecipeSummary(scope);
    }

    private void DrawWorkshopRecipeSummary(WorkshopScopeNode scope)
    {
        var sortedRequirements = new List<(WorkshopSupplyRequirement Requirement, int Index)>();
        foreach (var requirement in scope.Requirements)
        {
            if (requirement.IsCraftable)
            {
                sortedRequirements.Add((requirement, sortedRequirements.Count));
            }
        }

        sortedRequirements.Sort(static (lhs, rhs) =>
        {
            var order = StringComparer.OrdinalIgnoreCase.Compare(lhs.Requirement.ItemName, rhs.Requirement.ItemName);
            return order != 0 ? order : lhs.Index.CompareTo(rhs.Index);
        });
        var craftableRequirements = sortedRequirements.ConvertAll(static entry => entry.Requirement);
        if (craftableRequirements.Count == 0)
        {
            return;
        }

        ImGui.Dummy(new Vector2(0, M3.Space2));
        M3Widgets.SectionLabel("목록에 추가되는 레시피");
        var iconSize = VulcanUiScaling.Scaled(22f);
        foreach (var requirement in craftableRequirements)
        {
            var craftCount = requirement.CraftsNeeded * Math.Max(1, _workshopLoopCount);
            M3Widgets.GameIcon(requirement.IconId, iconSize);
            ImGui.SameLine(0, M3.Space2);
            Ui.RowText(requirement.ItemName, iconSize);
            ImGui.SameLine(0, M3.Space2);
            Ui.RowText(craftCount == 1 ? "제작 1회" : $"제작 {craftCount}회", iconSize, M3TextStyle.Muted);
        }
    }
    private void CreateWorkshopCraftingList(WorkshopScopeNode scope, string listName)
    {
        var draft = WorkshopDataService.CreateListDraft(scope, _workshopLoopCount);
        if (draft == null)
        {
            GatherBuddy.Log.Warning($"[WorkshopsTab] {scope.Kind} '{scope.DisplayName}'의 공방 초안을 만들지 못했습니다");
            return;
        }

        var resolvedName = string.IsNullOrWhiteSpace(listName) ? draft.Name : listName.Trim();
        var list = GatherBuddy.CraftingListManager.CreateNewList(resolvedName, _workshopEphemeral);
        list.Description = draft.Description;
        list.SkipIfEnough = true;

        foreach (var (recipeId, quantity) in draft.Recipes)
        {
            list.AddRecipe(recipeId, quantity);
        }

        if (!GatherBuddy.CraftingListManager.SaveList(list))
        {
            GatherBuddy.Log.Warning($"[WorkshopsTab] 공방 목록 '{list.Name}'을 저장하지 못했습니다");
            return;
        }

        GatherBuddy.Log.Information(
            $"[WorkshopsTab] {scope.DisplayName}에서 레시피 {draft.Recipes.Count}개가 포함된 공방 제작 목록 '{list.Name}'을 만들었습니다");
        Communicator.Print($"{scope.DisplayName}에서 레시피 {draft.Recipes.Count}개가 포함된 공방 제작 목록 '{list.Name}'을 만들었습니다.");
        OpenCraftingList(list);
        _craftingListsRequestFocus = true;
        _previewList = list;
        _previewFolderPath = null;
    }

    private void QueueWorkshopAddToListPopup()
    {
        _workshopExistingListSearch = string.Empty;
        _openWorkshopAddToListPopup = true;
    }

    private void DrawWorkshopAddToListPopup()
    {
        var scope = _selectedWorkshopScope;
        using var dialog = M3Dialog.Begin(WorkshopAddToListPopupId, "제작 목록에 추가",
            scope == null ? "선택된 공방 항목이 없습니다." : $"{scope.DisplayName}, {scope.Kind switch { WorkshopScopeKind.Project => "프로젝트", WorkshopScopeKind.Part => "구성 요소", WorkshopScopeKind.Phase => "단계", _ => "항목" }}, ×{Math.Max(1, _workshopLoopCount)}",
            FontAwesomeIcon.FolderPlus, 460f);
        if (!dialog.IsOpen)
        {
            return;
        }

        if (scope != null)
        {
            M3Widgets.SearchField("##WorkshopExistingListSearch", "목록 검색", ref _workshopExistingListSearch, ImGui.GetContentRegionAvail().X);
            var filteredLists = new List<CraftingListDefinition>();
            foreach (var candidate in GatherBuddy.CraftingListManager.Lists)
            {
                if (string.IsNullOrWhiteSpace(_workshopExistingListSearch)
                 || candidate.Name.Contains(_workshopExistingListSearch, StringComparison.OrdinalIgnoreCase)
                 || CraftingListManager.FormatFolderPath(candidate.FolderPath).Contains(_workshopExistingListSearch, StringComparison.OrdinalIgnoreCase))
                {
                    filteredLists.Add(candidate);
                }
            }

            filteredLists.Sort(static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));

            using var lists = ImRaii.Child("##WorkshopExistingListScroll", new Vector2(-1, VulcanUiScaling.Scaled(240f)), false);
            if (lists)
            {
                if (filteredLists.Count == 0)
                {
                    M3Text.Draw("검색 조건에 맞는 목록이 없습니다.", M3TextStyle.Faint);
                }

                foreach (var list in filteredLists)
                {
                    var folder = string.IsNullOrEmpty(list.FolderPath) ? null : CraftingListManager.FormatFolderPath(list.FolderPath);
                    if (M3Widgets.MenuItem($"##workshopExistingList_{list.ID}", list.Name, false, FontAwesomeIcon.ClipboardList, shortcut: folder))
                    {
                        AddWorkshopScopeToExistingList(scope, list);
                        ImGui.CloseCurrentPopup();
                    }
                }
            }
        }

        M3Dialog.Actions([new M3DialogAction("취소")]);
    }
    private void AddWorkshopScopeToExistingList(WorkshopScopeNode scope, CraftingListDefinition list)
    {
        var draft = WorkshopDataService.CreateListDraft(scope, _workshopLoopCount);
        if (draft == null)
        {
            GatherBuddy.Log.Warning($"[WorkshopsTab] 기존 목록에 추가할 {scope.Kind} '{scope.DisplayName}'의 공방 초안을 만들지 못했습니다");
            return;
        }

        foreach (var (recipeId, quantity) in draft.Recipes)
        {
            list.AddRecipe(recipeId, quantity);
        }

        list.Description = string.IsNullOrEmpty(list.Description)
            ? draft.Description
            : list.Description + "\n" + draft.Description;

        if (!GatherBuddy.CraftingListManager.SaveList(list))
        {
            GatherBuddy.Log.Warning($"공방 레시피를 기존 목록 '{list.Name}'에 추가하지 못했습니다");
            return;
        }

        RefreshOpenCraftingList(list.ID);
        _previewList = list;
        _previewFolderPath = null;
        GatherBuddy.Log.Information(
            $"[WorkshopsTab] 공방 항목 '{scope.DisplayName}'의 레시피 {draft.Recipes.Count}개를 기존 제작 목록 '{list.Name}'에 추가했습니다");
        Communicator.Print($"공방 항목 '{scope.DisplayName}'의 레시피 {draft.Recipes.Count}개를 제작 목록 '{list.Name}'에 추가했습니다.");
    }
}
