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
    private string _workshop프로젝트Search = string.Empty;
    private Workshop프로젝트Node? _selectedWorkshop프로젝트;
    private Workshop범위Node? _selectedWorkshop범위;
    private int _workshopLoopCount = 1;
    private bool _workshopEphemeral = false;
    private bool _openWorkshopAddToListPopup = false;
    private string _workshopExistingListSearch = string.Empty;
    private string _workshopListName = string.Empty;
    private Workshop범위Node? _workshopListName범위 = null;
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

        var projects = WorkshopDataService.Get프로젝트s();
        EnsureWorkshopSelection(projects);

        var avail = ImGui.GetContentRegionAvail();
        var leftWidth = VulcanUiScaling.Scaled(240f);
        var remainingWidth = Math.Max(0f, avail.X - leftWidth - M3.Space2 * 2f);
        var middleWidth = remainingWidth * 0.38f;

        using (var panel = M3Panel.Begin("##Workshop프로젝트sPanel", new Vector2(leftWidth, avail.Y), false, VulcanUiStyle.PanelBackground))
        {
            if (panel)
            {
                DrawWorkshop프로젝트sPanel(projects);
            }
        }

        ImGui.SameLine(0, M3.Space2);
        using (var panel = M3Panel.Begin("##Workshop범위sPanel", new Vector2(middleWidth, avail.Y), true, VulcanUiStyle.PanelBackground))
        {
            if (panel)
            {
                DrawWorkshop범위sPanel();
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
    private void EnsureWorkshopSelection(IReadOnlyList<Workshop프로젝트Node> projects)
    {
        if (_selectedWorkshop프로젝트 != null && !ContainsWorkshop프로젝트(projects, _selectedWorkshop프로젝트.SequenceId))
        {
            _selectedWorkshop프로젝트 = null;
        }

        _selectedWorkshop프로젝트 ??= projects.Count > 0 ? projects[0] : null;

        if (_selectedWorkshop프로젝트 == null)
        {
            _selectedWorkshop범위 = null;
            return;
        }

        if (_selectedWorkshop범위 == null
         || _selectedWorkshop범위.프로젝트Id != _selectedWorkshop프로젝트.프로젝트Id
         || !범위Exists(_selectedWorkshop프로젝트, _selectedWorkshop범위))
        {
            _selectedWorkshop범위 = _selectedWorkshop프로젝트;
        }

        if (_workshopLoopCount < 1)
        {
            _workshopLoopCount = 1;
        }
    }

    private static bool 범위Exists(Workshop프로젝트Node project, Workshop범위Node scope)
        => scope switch
        {
            Workshop프로젝트Node project범위 => project범위.SequenceId == project.SequenceId,
            Workshop구성 요소Node part범위 => project.구성 요소s.Exists(part => part.구성 요소Id == part범위.구성 요소Id),
            Workshop단계Node phase범위 => project.구성 요소s.Exists(part => part.단계s.Exists(phase => phase.단계Id == phase범위.단계Id)),
            _ => false,
        };

    private static bool ContainsWorkshop프로젝트(IReadOnlyList<Workshop프로젝트Node> projects, uint sequenceId)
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

    private void DrawWorkshop프로젝트sPanel(IReadOnlyList<Workshop프로젝트Node> projects)
    {
        DrawSearchInputWithInlineClear("##workshop프로젝트Search", "프로젝트 검색", ref _workshop프로젝트Search, 256);
        var filtered프로젝트s = projects;
        if (!string.IsNullOrWhiteSpace(_workshop프로젝트Search))
        {
            var matches = new List<Workshop프로젝트Node>();
            foreach (var candidate in projects)
            {
                if (candidate.프로젝트Name.Contains(_workshop프로젝트Search, StringComparison.OrdinalIgnoreCase))
                {
                    matches.Add(candidate);
                }
            }

            filtered프로젝트s = matches;
        }

        M3Text.Draw(filtered프로젝트s.Count == 1 ? "프로젝트 1개" : $"{filtered프로젝트s.Count} projects", M3TextStyle.Faint);
        using var list = ImRaii.Child("##Workshop프로젝트sList", new Vector2(-1, -1), false);
        if (!list)
        {
            return;
        }

        if (filtered프로젝트s.Count == 0)
        {
            M3Text.Draw("검색 조건에 맞는 공방 프로젝트가 없습니다.", M3TextStyle.Faint, true);
            return;
        }

        var iconSize = VulcanUiScaling.Scaled(28f);
        foreach (var project in filtered프로젝트s)
        {
            if (Ui.IconListRow($"##workshop프로젝트_{project.SequenceId}", project.프로젝트IconId, project.프로젝트Name,
                    _selectedWorkshop프로젝트?.SequenceId == project.SequenceId, iconSize))
            {
                _selectedWorkshop프로젝트 = project;
                _selectedWorkshop범위 = project;
            }

            M3Tooltip.Hovered($"{project.프로젝트Name}\n{project.구성 요소s.Count} parts, {project.단계Count} phases");
        }
    }

    private void DrawWorkshop범위sPanel()
    {
        if (_selectedWorkshop프로젝트 == null)
        {
            M3Text.Draw("공방 프로젝트를 선택해 구성 요소를 확인하세요.", M3TextStyle.Faint, true);
            return;
        }

        M3Widgets.SectionLabel("프로젝트 범위");
        M3Text.Draw(_selectedWorkshop프로젝트.프로젝트Name, M3TextStyle.Muted, true);
        ImGui.Dummy(new Vector2(0, M3.Space1));

        var overviewSelected = _selectedWorkshop범위 is Workshop프로젝트Node selected프로젝트
            && selected프로젝트.SequenceId == _selectedWorkshop프로젝트.SequenceId;
        using (var overview = M3Tree.Node($"##workshopOverview_{_selectedWorkshop프로젝트.SequenceId}", "전체 프로젝트", overviewSelected, true,
                   FontAwesomeIcon.Industry, tooltip: "공방 프로젝트 전체에 필요한 재료를 목록으로 만듭니다."))
        {
            if (overview.Clicked)
            {
                _selectedWorkshop범위 = _selectedWorkshop프로젝트;
            }
        }

        foreach (var part in _selectedWorkshop프로젝트.구성 요소s)
        {
            var isSelected = _selectedWorkshop범위 is Workshop구성 요소Node selected구성 요소 && selected구성 요소.구성 요소Id == part.구성 요소Id;
            using var node = M3Tree.Node($"##workshop구성 요소_{part.구성 요소Id}", part.DisplayName, isSelected, part.단계s.Count == 0, FontAwesomeIcon.Cube,
                defaultOpen: true, tooltip: $"{part.단계s.Count} phases, {part.CraftableRequirementCount} supply items with recipes",
                trailing: part.단계s.Count > 0 ? part.단계s.Count.ToString() : null);
            if (node.Clicked || node.DoubleClicked)
            {
                _selectedWorkshop범위 = part;
            }

            if (!node.Open)
            {
                continue;
            }

            foreach (var phase in part.단계s)
            {
                var phaseSelected = _selectedWorkshop범위 is Workshop단계Node selected단계 && selected단계.단계Id == phase.단계Id;
                using var phaseNode = M3Tree.Node($"##workshop단계_{phase.단계Id}", $"단계 {phase.단계Index}", phaseSelected, true,
                    tooltip: $"{phase.CraftableRequirementCount} supply items with recipes");
                if (phaseNode.Clicked)
                {
                    _selectedWorkshop범위 = phase;
                }
            }
        }
    }

    private static string DescribeUncraftableRequirements(Workshop범위Node scope)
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
        if (_selectedWorkshop범위 == null)
        {
            M3Widgets.EmptyState("##noWorkshop범위", "선택된 항목 없음", "프로젝트, 구성 요소 또는 단계를 선택하면 필요한 재료를 확인할 수 있습니다. 생성되는 목록은 Vulcan의 일반 계획 기능을 사용합니다.",
                FontAwesomeIcon.Industry);
            return;
        }

        var scope = _selectedWorkshop범위;
        var scopeLabel = scope.Kind switch
        {
            Workshop범위Kind.프로젝트 => "프로젝트",
            Workshop범위Kind.구성 요소 => "구성 요소",
            Workshop범위Kind.단계 => "단계",
            _ => "범위",
        };

        using var scroll = ImRaii.Child("##workshopDetailScroll", new Vector2(-1, -1), false);
        if (!scroll)
        {
            return;
        }

        var start = ImGui.GetCursorScreenPos();
        var headerIcon = VulcanUiScaling.Scaled(48f);
        M3Widgets.GameIcon(scope.프로젝트IconId, headerIcon);
        ImGui.SameLine(0, M3.Space3);
        using (ImRaii.Group())
        {
            ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, start.Y + (headerIcon - ImGui.GetTextLineHeightWithSpacing() * 2f) * 0.5f));
            using (ImRaii.PushFont(M3.TitleMedium))
            {
                ImGui.TextUnformatted(scope.DisplayName);
            }

            M3Text.Draw(scope.Kind == Workshop범위Kind.프로젝트 ? scopeLabel : $"{scopeLabel} of {scope.프로젝트Name}", M3TextStyle.Muted);
        }

        ImGui.Dummy(new Vector2(0, M3.Space2));
        using (M3Card.Begin("##workshop요약", "요약", FontAwesomeIcon.ClipboardList, M3.AccentFor(0)))
        {
            M3Widgets.RowValue("레시피가 있는 납품 아이템", scope.CraftableRequirementCount.ToString(), color: scope.CraftableRequirementCount > 0 ? M3.Scheme.Info : null);
            M3Widgets.RowValue("레시피가 없어 제외됨", scope.UncraftableRequirementCount.ToString(),
                scope.UncraftableRequirementCount > 0 ? DescribeUncraftableRequirements(scope) : null,
                scope.UncraftableRequirementCount > 0 ? M3.Scheme.Warning : null);
            M3Widgets.RowValue("필요 아이템", scope.TotalRequiredItemCount.ToString());
            M3Widgets.RowValue("제작 횟수", scope.Total제작 횟수Needed.ToString(), color: scope.Total제작 횟수Needed > 0 ? M3.Scheme.Success : null);
        }

        using (M3Card.Begin("##workshopMakeList", "제작 목록 만들기", FontAwesomeIcon.ListUl, M3.AccentFor(1)))
        {
            if (M3Widgets.RowNumber("횟수", ref _workshopLoopCount, 1, 1, 999, supporting: "선택한 항목을 제작할 횟수입니다."))
            {
                _workshopLoopCount = Math.Max(1, _workshopLoopCount);
            }

            M3Widgets.RowSwitch("Ephemeral##workshopEphemeral", ref _workshopEphemeral,
                "제작 완료 후 목록을 삭제합니다. 나중에 목록 편집기에서 변경할 수 있습니다.");

            if (_workshopListName범위 != scope || _workshopListNameLoopCount != _workshopLoopCount)
            {
                _workshopListName = WorkshopDataService.GetDefaultListName(scope, _workshopLoopCount);
                _workshopListName범위 = scope;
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
                        ? "이 레시피를 기존 제작 목록에 추가합니다."
                        : scope.CraftableRequirementCount <= 0
                            ? "This selection has no workshop supplies with recipes to add."
                            : "먼저 제작 목록을 만드세요. 그런 다음 공방 선택 항목을 추가할 수 있습니다."))
            {
                QueueWorkshopAddToListPopup();
            }
        }

        var showRetainer = AllaganTools.Enabled;
        var itemSheet = Dalamud.GameData.GetExcelSheet<Item>();
        DrawIngredientSectionHeader("공방 요구 사항", showRetainer);
        if (scope.Requirements.Count == 0)
        {
            M3Text.Draw("선택한 항목에 대한 공방 요구 사항을 찾지 못했습니다.", M3TextStyle.Faint);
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

        DrawWorkshopRecipe요약(scope);
    }

    private void DrawWorkshopRecipe요약(Workshop범위Node scope)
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
            var craftCount = requirement.제작 횟수Needed * Math.Max(1, _workshopLoopCount);
            M3Widgets.GameIcon(requirement.IconId, iconSize);
            ImGui.SameLine(0, M3.Space2);
            Ui.RowText(requirement.ItemName, iconSize);
            ImGui.SameLine(0, M3.Space2);
            Ui.RowText(craftCount == 1 ? "1회 제작" : $"{craftCount} crafts", iconSize, M3TextStyle.Muted);
        }
    }
    private void CreateWorkshopCraftingList(Workshop범위Node scope, string listName)
    {
        var draft = WorkshopDataService.CreateListDraft(scope, _workshopLoopCount);
        if (draft == null)
        {
            GatherBuddy.Log.Warning($"[WorkshopsTab] Failed to create workshop draft for {scope.Kind} '{scope.DisplayName}'");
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
            GatherBuddy.Log.Warning($"[WorkshopsTab] Failed to save workshop list '{list.Name}'");
            return;
        }

        GatherBuddy.Log.Information(
            $"[WorkshopsTab] Created workshop list '{list.Name}' from {scope.Kind} '{scope.DisplayName}' with {draft.Recipes.Count} recipe(s)");
        Communicator.Print($"Created workshop list '{list.Name}' with {draft.Recipes.Count} recipe(s).");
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
        var scope = _selectedWorkshop범위;
        using var dialog = M3Dialog.Begin(WorkshopAddToListPopupId, "제작 목록에 추가",
            scope == null ? "선택된 공방 항목이 없습니다." : $"{scope.DisplayName}, {scope.Kind.ToString().ToLowerInvariant()}, ×{Math.Max(1, _workshopLoopCount)}",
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
                    M3Text.Draw("검색 결과가 없습니다.", M3TextStyle.Faint);
                }

                foreach (var list in filteredLists)
                {
                    var folder = string.IsNullOrEmpty(list.FolderPath) ? null : CraftingListManager.FormatFolderPath(list.FolderPath);
                    if (M3Widgets.MenuItem($"##workshopExistingList_{list.ID}", list.Name, false, FontAwesomeIcon.ClipboardList, shortcut: folder))
                    {
                        AddWorkshop범위ToExistingList(scope, list);
                        ImGui.CloseCurrentPopup();
                    }
                }
            }
        }

        M3Dialog.Actions([new M3DialogAction("취소")]);
    }
    private void AddWorkshop범위ToExistingList(Workshop범위Node scope, CraftingListDefinition list)
    {
        var draft = WorkshopDataService.CreateListDraft(scope, _workshopLoopCount);
        if (draft == null)
        {
            GatherBuddy.Log.Warning($"[WorkshopsTab] Failed to create workshop draft for existing list append from {scope.Kind} '{scope.DisplayName}'");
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
            GatherBuddy.Log.Warning($"[WorkshopsTab] Failed to append workshop recipes to existing list '{list.Name}'");
            return;
        }

        RefreshOpenCraftingList(list.ID);
        _previewList = list;
        _previewFolderPath = null;
        GatherBuddy.Log.Information(
            $"[WorkshopsTab] Added {draft.Recipes.Count} workshop recipe(s) from {scope.Kind} '{scope.DisplayName}' to existing list '{list.Name}'");
        Communicator.Print($"Added {draft.Recipes.Count} recipe(s) from '{scope.DisplayName}' to '{list.Name}'.");
    }
}
