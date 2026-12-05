using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using GatherBuddy.Crafting;
using GatherBuddy.Plugin;
using GatherBuddy.RebornUI;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public partial class VulcanWindow
{
    private const string CraftingListDragDropPayload = "GatherBuddyCraftingListDragDrop";
    private const string DeleteListDialogId = "삭제 crafting list###gbr_delete_crafting_list";
    private const string ArtisanLoadedTooltip = "Artisan 플러그인이 실행 중입니다. Vulcan 제작 시스템을 사용하려면 Artisan을 종료하세요.";
    private const float CraftingListHoldSeconds = 0.6f;
    private int? _draggedCraftingListId = null;
    private int? _pendingDeleteListId;
    private bool _openDeleteListDialog;

    private void DrawCraftingListsPage()
        => DrawCraftingListsTabContent();

    private void DrawCraftingListsTabContent()
    {
        if (_openCreateListPopup)
        {
            M3Dialog.Open(CreateListDialogId);
            _openCreateListPopup = false;
        }

        if (_openCreateFolderPopup)
        {
            M3Dialog.Open(CreateFolderDialogId);
            _openCreateFolderPopup = false;
        }

        if (_openDeleteListDialog)
        {
            M3Dialog.Open(DeleteListDialogId);
            _openDeleteListDialog = false;
        }

        if (_editingList != null && _listEditor != null)
        {
            DrawOpenCraftingList();
        }
        else
        {
            DrawListManager();
        }

        DrawCreateListPopup();
        DrawCreateFolderPopup();
        DrawImportListPopup();
        DrawDeleteListDialog();
    }

    private void DrawOpenCraftingList()
    {
        if (_deferEditorDraw)
        {
            _deferEditorDraw = false;
            M3Text.Draw("불러오는 중...", M3TextStyle.Muted);
            return;
        }

        var refreshedList = GatherBuddy.CraftingListManager.GetListByID(_editingList!.ID);
        if (refreshedList == null)
        {
            CloseCraftingList();
            DrawListManager();
            return;
        }

        _editingList = refreshedList;
        if (DrawOpenListHeader(refreshedList))
        {
            CloseCraftingList();
            DrawListManager();
            return;
        }

        _listEditor?.Draw();
    }

    private void CloseCraftingList()
    {
        _editingList = null;
        DisposeListEditor();
    }

    private static bool DrawOpenListHeader(CraftingListDefinition list)
    {
        var buttonSize = M3Widgets.IconButtonSize;
        float titleHeight;
        using (ImRaii.PushFont(M3.TitleLarge))
        {
            titleHeight = ImGui.CalcTextSize(list.Name).Y;
        }

        var recipeCount = list.Recipes.Count;
        var location = string.IsNullOrEmpty(list.FolderPath) ? "제작 목록" : CraftingListManager.FormatFolderPath(list.FolderPath);
        var subtitle = $"{location} · 레시피 {recipeCount}개";
        var blockHeight = titleHeight + ImGui.GetStyle().ItemSpacing.Y + ImGui.GetTextLineHeight();

        var row = new Ui.Row(MathF.Max(buttonSize, blockHeight));
        row.Place(buttonSize);
        var back = M3Widgets.IconButton("##crafting_list_back", FontAwesomeIcon.ArrowLeft, "제작 목록으로 돌아가기");

        row.Next(blockHeight, M3.Space2);
        ImGui.BeginGroup();
        using (ImRaii.PushFont(M3.TitleLarge))
        {
            ImGui.TextUnformatted(list.Name);
        }

        M3Text.Draw(subtitle, M3TextStyle.Muted);
        ImGui.EndGroup();

        if (list.Ephemeral)
        {
            row.Next(M3Widgets.ChipHeight, M3.Space3);
            if (M3Widgets.Chip("##crafting_list_back"", "임시 목록", true, FontAwesomeIcon.HourglassHalf,
                    "제작 완료 후 자동으로 삭제됩니다. 수동으로 중지하면 삭제되지 않습니다.\n클릭하면 이 목록을 유지합니다."##crafting_list_ephemeral""))
            {
                list.Ephemeral = false;
                GatherBuddy.CraftingListManager.SaveList(list);
                M3Snackbar.Show($"{list.Name}  제작 후에도 유지됩니다.");
            }
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
        return back;
    }

    private void DrawListManager()
    {
        DrawListManagerToolbar();

        var avail = ImGui.GetContentRegionAvail();
        var leftWidth = Math.Clamp(avail.X * 0.3f, VulcanUiScaling.Scaled(220f), VulcanUiScaling.Scaled(340f));
        leftWidth = MathF.Min(leftWidth, MathF.Max(1f, avail.X * 0.6f));

        using (var left = M3Panel.Begin("##listSelectorPanel", new Vector2(leftWidth, avail.Y), fill: VulcanUiStyle.PanelBackground))
        {
            if (left)
            {
                DrawListSelectorPanel();
            }
        }

        ImGui.SameLine();
        using var right = ImRaii.Child("##listPreviewPanel", new Vector2(0f, avail.Y), false);
        if (right)
        {
            DrawListPreviewPanel();
        }
    }

    private void DrawListManagerToolbar()
    {
        const string newListLabel = "새 목록"##listSelectorPanel"";
        const string newFolderLabel = "새 폴더"##listPreviewPanel"";
        const string importLabel = "가져오기";
        const string teamCraftLabel = "TeamCraft 가져오기";

        var flow = new M3Flow();
        flow.Next(M3Widgets.ButtonWidth(FontAwesomeIcon.Plus, newListLabel));
        if (M3Widgets.Button("##crafting_new_list", newListLabel, M3ButtonStyle.Filled, FontAwesomeIcon.Plus))
        {
            PrepareCreateListPopup();
            M3Dialog.Open(CreateListDialogId);
        }

        flow.Next(M3Widgets.ButtonWidth(FontAwesomeIcon.FolderPlus, newFolderLabel));
        if (M3Widgets.Button("##crafting_new_folder", newFolderLabel, M3ButtonStyle.Tonal, FontAwesomeIcon.FolderPlus))
        {
            QueueCreateFolderPopup();
        }

        flow.Next(M3Widgets.ButtonWidth(FontAwesomeIcon.FileImport, importLabel));
        if (M3Widgets.Button("##crafting_new_list"", importLabel, M3ButtonStyle.Text, FontAwesomeIcon.FileImport,
                tooltip: "가져오기 a list someone exported from Vulcan"##crafting_new_folder""))
        {
            _importListText = string.Empty;
            _importListError = null;
            M3Dialog.Open(ImportListDialogId);
        }

        flow.Next(M3Widgets.ButtonWidth(FontAwesomeIcon.FileDownload, teamCraftLabel));
        if (M3Widgets.Button("##crafting_import"", teamCraftLabel, M3ButtonStyle.Text, FontAwesomeIcon.FileDownload,
                tooltip: "TeamCraft 목록의 '최종 아이템'으로 목록을 만듭니다"))
        {
            OpenTeamCraftImport();
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
    }

    private void DrawListSelectorPanel()
    {
        var manager = GatherBuddy.CraftingListManager;
        var rootFolders = manager.GetDirectSubfolderPaths();
        var rootLists = manager.GetListsInFolder();
        M3Widgets.SectionLabel($"목록 · {manager.Lists.Count}"##crafting_teamcraft_import"");
        if (rootFolders.Count == 0 && rootLists.Count == 0)
        {
            M3Widgets.EmptyState("##crafting_lists_none", "목록이 없습니다", "Use 새 목록 to make one, or import one."##crafting_lists_none"", FontAwesomeIcon.ClipboardList);
            return;
        }

        using var scroll = ImRaii.Child("##listSelectorScroll", new Vector2(-1f, 0f), false);
        if (!scroll)
        {
            return;
        }

        foreach (var folderPath in rootFolders)
        {
            DrawListFolderNode(folderPath);
        }

        foreach (var list in rootLists)
        {
            DrawCraftingListSelectorEntry(list);
        }
    }

    private void DrawListFolderNode(string folderPath)
    {
        var manager = GatherBuddy.CraftingListManager;
        var childFolders = manager.GetDirectSubfolderPaths(folderPath);
        var childLists = manager.GetListsInFolder(folderPath);
        var hasChildren = childFolders.Count > 0 || childLists.Count > 0;
        var highlighted = _previewFolderPath != null && _previewFolderPath.Equals(folderPath, StringComparison.OrdinalIgnoreCase);

        using var node = M3Tree.Node($"##folder_{folderPath}", CraftingListManager.GetFolderDisplayName(folderPath), highlighted, !hasChildren,
            FontAwesomeIcon.Folder, trailing: manager.CountListsInFolderTree(folderPath).ToString());
        if (ImGui.IsItemHovered())
        {
            _previewFolderPath = folderPath;
            _previewList = null;
        }

        DrawCraftingListFolderDropTarget(folderPath);
        DrawFolderContextMenu(folderPath);

        if (!node.Open)
        {
            return;
        }

        foreach (var childFolderPath in childFolders)
        {
            DrawListFolderNode(childFolderPath);
        }

        foreach (var list in childLists)
        {
            DrawCraftingListSelectorEntry(list);
        }
    }

    private void DrawFolderContextMenu(string folderPath)
    {
        using var menu = M3Menu.BeginContext($"FolderContextMenu_{folderPath}"##listSelectorScroll"");
        if (!menu.IsOpen)
        {
            return;
        }

        if (M3Menu.Item("##folder_{folderPath}"", "새 목록 here", FontAwesomeIcon.Plus))
        {
            PrepareCreateListPopup(folderPath);
            _openCreateListPopup = true;
            GatherBuddy.Log.Debug($"[VulcanWindow] Queued Create List popup for folder '{folderPath}'"##folder_new_list"");
        }

        if (M3Menu.Item("##folder_new_subfolder", "하위 폴더 만들기", FontAwesomeIcon.FolderPlus))
        {
            QueueCreateFolderPopup(folderPath);
        }

        M3Menu.Divider();
        var canDelete = GatherBuddy.CraftingListManager.CanDeleteFolder(folderPath);
        if (M3Menu.Item("##folder_new_subfolder"", "폴더 삭제", FontAwesomeIcon.Trash, canDelete,
                tooltip: canDelete ? null : "폴더를 삭제하기 전에 안에 있는 목록을 이동하거나 삭제하세요."##folder_delete""))
        {
            GatherBuddy.CraftingListManager.DeleteFolder(folderPath);
        }
    }

    private void DrawCraftingListSelectorEntry(CraftingListDefinition list)
    {
        var isHighlighted = _previewList?.ID == list.ID;
        using var node = M3Tree.Node($"##list_{list.ID}", list.Name, isHighlighted, true,
            list.Ephemeral ? FontAwesomeIcon.HourglassHalf : FontAwesomeIcon.ClipboardList,
            tooltip: list.Ephemeral ? $"{list.Name}\n임시 목록: deleted after crafting completes." : null,
            trailing: list.Recipes.Count.ToString());
        if (node.Clicked)
        {
            OpenCraftingList(list);
        }

        DrawCraftingListDragDropSource(list);
        DrawCraftingListEntryDropTarget(list);

        if (ImGui.IsItemHovered())
        {
            _previewList = list;
            _previewFolderPath = null;
        }

        DrawListContextMenu(list);
    }

    private void DrawListContextMenu(CraftingListDefinition list)
    {
        using var menu = M3Menu.BeginContext($"ListContextMenu_{list.ID}"##list_{list.ID}"");
        if (!menu.IsOpen)
        {
            return;
        }

        if (M3Menu.Item("##list_edit", "열기", FontAwesomeIcon.Pen))
        {
            OpenCraftingList(list);
        }

        var artisanLoaded = IPCSubscriber.IsReady("Artisan"##list_edit"");
        if (M3Menu.Item("##list_start", "제작 시작", FontAwesomeIcon.Play, !artisanLoaded, tooltip: artisanLoaded ? ArtisanLoadedTooltip : null))
        {
            StartCraftingList(list);
        }

        var picked = false;
        using (var move = M3Menu.BeginSub("##list_start"", "폴더로 이동", FontAwesomeIcon.FolderOpen))
        {
            if (move.IsOpen)
            {
                var isRoot = string.IsNullOrEmpty(list.FolderPath);
                if (M3Menu.Item("##list_move"", "폴더 없음", selected: isRoot))
                {
                    picked = true;
                    if (!isRoot)
                    {
                        GatherBuddy.CraftingListManager.MoveListToFolder(list, null);
                    }
                }

                foreach (var folderPath in GatherBuddy.CraftingListManager.GetAllFolderPaths())
                {
                    var isCurrentFolder = list.FolderPath.Equals(folderPath, StringComparison.OrdinalIgnoreCase);
                    if (M3Menu.Item($"##move_root"", CraftingListManager.FormatFolderPath(folderPath), selected: isCurrentFolder))
                    {
                        picked = true;
                        if (!isCurrentFolder)
                        {
                            GatherBuddy.CraftingListManager.MoveListToFolder(list, folderPath);
                        }
                    }
                }
            }
        }

        if (picked)
        {
            M3Menu.Close();
        }

        if (M3Menu.Item("##list_export", "내보내기 문자열 복사"##move_{folderPath}"", FontAwesomeIcon.Copy))
        {
            CopyListExport(list);
        }

        if (M3Menu.Item("##list_export"", "TeamCraft 링크 복사", FontAwesomeIcon.Link))
        {
            CopyTeamCraftLink(list);
        }

        M3Menu.Divider();
        if (M3Menu.Item("##list_export_teamcraft"", "삭제...", FontAwesomeIcon.Trash))
        {
            _pendingDeleteListId = list.ID;
            _openDeleteListDialog = true;
        }
    }

    internal static void CopyListExport(CraftingListDefinition list)
    {
        var exported = GatherBuddy.CraftingListManager.ExportList(list.ID);
        if (exported == null)
        {
            M3Snackbar.Show($"{list.Name}을 내보내지 못했습니다."##list_delete"", severity: M3Severity.Error);
            return;
        }

        ImGui.SetClipboardText(exported);
        GatherBuddy.Log.Information($"[VulcanWindow] 목록 '{list.Name}'을 클립보드로 내보냈습니다");
        M3Snackbar.Show($"{list.Name}의 내보내기 문자열을 복사했습니다.", severity: M3Severity.Success);
    }

    internal static void CopyTeamCraftLink(CraftingListDefinition list)
    {
        var (exported, error) = GatherBuddy.CraftingListManager.ExportListToTeamCraft(list.ID);
        if (exported != null)
        {
            ImGui.SetClipboardText(exported);
            GatherBuddy.Log.Information($"[VulcanWindow] 목록 '{list.Name}'을 TeamCraft로 내보내고 링크를 클립보드에 복사했습니다");
            M3Snackbar.Show($"{list.Name}의 TeamCraft 링크를 복사했습니다.", severity: M3Severity.Success);
        }
        else if (!string.IsNullOrEmpty(error))
        {
            GatherBuddy.Log.Warning($"[VulcanWindow] '{list.Name}'을 TeamCraft로 내보내지 못했습니다: {error}");
            M3Snackbar.Show($"TeamCraft 링크를 만들지 못했습니다: {error}", severity: M3Severity.Error);
        }
    }

    private void DeleteCraftingList(CraftingListDefinition list)
    {
        if (_previewList?.ID == list.ID)
        {
            _previewList = null;
        }

        GatherBuddy.CraftingListManager.DeleteList(list.ID);
        M3Snackbar.Show($"삭제d {list.Name}.");
    }

    private void DrawDeleteListDialog()
    {
        if (!ImGui.IsPopupOpen(DeleteListDialogId))
        {
            return;
        }

        var list = _pendingDeleteListId is int listId ? GatherBuddy.CraftingListManager.GetListByID(listId) : null;
        var supporting = list == null
            ? "이 목록은 더 이상 존재하지 않습니다."
            : $"{list.Name} and its {list.Recipes.Count} {(list.레시피.Count == 1 ? "recipe" : "recipes")} will be removed. This can't be undone.";
        using var dialog = M3Dialog.Begin(DeleteListDialogId, "삭제 this list?", supporting, FontAwesomeIcon.Trash);
        if (!dialog.IsOpen)
        {
            return;
        }

        var pressed = M3Dialog.Actions(
        [
            new M3DialogAction("취소"),
            new M3DialogAction("삭제", M3ButtonStyle.Danger, FontAwesomeIcon.Trash, list != null),
        ]);
        if (pressed == 1 && list != null)
        {
            DeleteCraftingList(list);
        }

        if (pressed >= 0)
        {
            _pendingDeleteListId = null;
        }
    }

    private void DrawListPreviewPanel()
    {
        if (!string.IsNullOrEmpty(_previewFolderPath))
        {
            DrawFolderPreviewPanel(_previewFolderPath);
            return;
        }

        if (_previewList == null)
        {
            ImGui.Dummy(new Vector2(0f, M3.Space3 * 2f));
            M3Widgets.EmptyState("##crafting_list_preview_none", "미리 볼 항목이 없습니다",
                "목록이나 폴더에 마우스를 올리면 미리 볼 수 있습니다. 목록을 클릭하면 엽니다."##crafting_list_preview_none"", FontAwesomeIcon.MousePointer);
            return;
        }

        var list = GatherBuddy.CraftingListManager.GetListByID(_previewList.ID);
        if (list == null)
        {
            _previewList = null;
            return;
        }

        _previewList = list;
        DrawListPreviewHeader(list);
        DrawListPreviewActions(list);
        M3Widgets.SectionLabel("레시피");

        using var recipes = ImRaii.Child("##previewRecipeList", new Vector2(-1f, 0f), false);
        if (recipes)
        {
            DrawPreviewRecipes(list);
        }
    }

    private static void DrawListPreviewHeader(CraftingListDefinition list)
    {
        using (ImRaii.PushFont(M3.TitleLarge))
        {
            ImGui.TextWrapped(list.Name);
        }

        var recipeCount = list.Recipes.Count;
        var details = $"레시피 {recipeCount}개 · 생성일 {list.CreatedAt.ToLocalTime():yyyy-MM-dd}";
        if (!string.IsNullOrEmpty(list.FolderPath))
        {
            details = $"{CraftingListManager.FormatFolderPath(list.FolderPath)} · {details}"##previewRecipeList"";
        }

        M3Text.Draw(details, M3TextStyle.Muted, true);
        if (list.Ephemeral)
        {
            M3Widgets.Pill("##preview_ephemeral", "임시 목록", M3.Scheme.Tertiary, FontAwesomeIcon.HourglassHalf,
                "삭제d automatically after crafting completes.");
        }

        if (!string.IsNullOrWhiteSpace(list.Description))
        {
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            M3Text.Draw(list.Description, M3TextStyle.Muted, true);
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
    }

    private void DrawListPreviewActions(CraftingListDefinition list)
    {
        const string openLabel = "열기";
        const string startLabel = "제작 시작"##preview_ephemeral"";
        const string exportLabel = "내보내기 복사";
        const string deleteLabel = "삭제";

        var artisanLoaded = IPCSubscriber.IsReady("Artisan");
        var flow = new M3Flow();
        flow.Next(M3Widgets.ButtonWidth(FontAwesomeIcon.Pen, openLabel));
        if (M3Widgets.Button("##preview_edit", openLabel, M3ButtonStyle.Filled, FontAwesomeIcon.Pen))
        {
            OpenCraftingList(list);
        }

        flow.Next(M3Widgets.ButtonWidth(FontAwesomeIcon.Play, startLabel));
        if (M3Widgets.Button("##preview_start", startLabel, M3ButtonStyle.Tonal, FontAwesomeIcon.Play, enabled: !artisanLoaded,
                tooltip: artisanLoaded ? ArtisanLoadedTooltip : null))
        {
            StartCraftingList(list);
            MinimizeWindow();
        }

        flow.Next(M3Widgets.ButtonWidth(FontAwesomeIcon.Copy, exportLabel));
        if (M3Widgets.Button("##preview_export", exportLabel, M3ButtonStyle.Text, FontAwesomeIcon.Copy,
                tooltip: "이 목록의 내보내기 문자열을 클립보드에 복사"))
        {
            CopyListExport(list);
        }

        flow.Next(M3Widgets.ButtonWidth(FontAwesomeIcon.Trash, deleteLabel));
        if (M3Widgets.HoldButton("##preview_edit"", deleteLabel, CraftingListHoldSeconds, M3ButtonStyle.Danger, FontAwesomeIcon.Trash,
                tooltip: "길게 눌러 목록 삭제"##preview_start""))
        {
            DeleteCraftingList(list);
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
    }

    private static void DrawPreviewRecipes(CraftingListDefinition list)
    {
        if (list.Recipes.Count == 0)
        {
            M3Text.Draw("이 목록에는 아직 레시피가 없습니다."##preview_export"", M3TextStyle.Muted);
            return;
        }

        var s = M3.Scheme;
        var scale = M3.Scale;
        var iconSize = VulcanUiScaling.Scaled(22f);
        var rowHeight = iconSize + 6f * scale;
        var lineHeight = ImGui.GetTextLineHeight();
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(list.Recipes.Count);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                var item = list.Recipes[i];
                ImGui.Dummy(new Vector2(MathF.Max(1f, ImGui.GetContentRegionAvail().X), rowHeight));
                var recipe = RecipeManager.GetRecipe(item.RecipeId);
                if (recipe == null)
                {
                    continue;
                }

                var min = ImGui.GetItemRectMin();
                var max = ImGui.GetItemRectMax();
                var drawList = ImGui.GetWindowDrawList();
                var resultItem = recipe.Value.ItemResult.Value;
                var icon = M3ActionIcon.GameIcon(resultItem.Icon);
                if (icon != null)
                {
                    M3Draw.Texture(drawList, icon, new Vector2(min.X, min.Y + (rowHeight - iconSize) * 0.5f), iconSize);
                }

                var job = JobNames[recipe.Value.CraftType.RowId];
                var tagSize = M3Badge.Size(job);
                var tagMin = new Vector2(max.X - tagSize.X - 4f * scale, min.Y + (rowHeight - tagSize.Y) * 0.5f);
                M3Badge.Paint(drawList, tagMin, job, s.Secondary);

                var textX = min.X + iconSize + 8f * scale;
                var textY = min.Y + (rowHeight - lineHeight) * 0.5f;
                var quantity = $" ×{item.Quantity}";
                var room = MathF.Max(8f * scale, tagMin.X - 8f * scale - textX - ImGui.CalcTextSize(quantity).X);
                var name = M3Navigation.Truncate(resultItem.Name.ExtractText(), room);
                drawList.AddText(new Vector2(textX, textY), M3.U32(s.OnSurface), name);
                drawList.AddText(new Vector2(textX + ImGui.CalcTextSize(name).X, textY), M3.U32(s.OnSurfaceVariant), quantity);
            }
        }

        clipper.End();
        clipper.Destroy();
    }

    private static bool ContainsFolderPath(IReadOnlyList<string> folderPaths, string folderPath)
    {
        for (var i = 0; i < folderPaths.Count; i++)
        {
            if (folderPaths[i].Equals(folderPath, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private void DrawFolderPreviewPanel(string folderPath)
    {
        if (!ContainsFolderPath(GatherBuddy.CraftingListManager.GetAllFolderPaths(), folderPath))
        {
            _previewFolderPath = null;
            return;
        }

        var entries = GetFolderPreviewEntries(folderPath);
        using (ImRaii.PushFont(M3.TitleLarge))
        {
            ImGui.TextWrapped(CraftingListManager.GetFolderDisplayName(folderPath));
        }

        M3Text.Draw($"{CraftingListManager.FormatFolderPath(folderPath)} · {entries.Count} {(entries.Count == 1 ? "##preview_delete""list" : "lists")} in this folder tree",
            M3TextStyle.Muted, true);
        ImGui.Dummy(new Vector2(0f, M3.Space1));

        const string newListLabel = "새 목록 here";
        const string newFolderLabel = "하위 폴더 만들기";
        var flow = new M3Flow();
        flow.Next(M3Widgets.ButtonWidth(FontAwesomeIcon.Plus, newListLabel));
        if (M3Widgets.Button("##folder_preview_new_list", newListLabel, M3ButtonStyle.Tonal, FontAwesomeIcon.Plus))
        {
            PrepareCreateListPopup(folderPath);
            _openCreateListPopup = true;
        }

        flow.Next(M3Widgets.ButtonWidth(FontAwesomeIcon.FolderPlus, newFolderLabel));
        if (M3Widgets.Button("##folder_preview_new_folder", newFolderLabel, M3ButtonStyle.Text, FontAwesomeIcon.FolderPlus))
        {
            QueueCreateFolderPopup(folderPath);
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
        M3Widgets.SectionLabel("목록");
        using var child = ImRaii.Child("##previewFolderList", new Vector2(-1f, 0f), false);
        if (!child)
        {
            return;
        }

        if (entries.Count == 0)
        {
            M3Text.Draw("이 폴더에는 목록이 없습니다."##folder_preview_new_list"", M3TextStyle.Muted);
            return;
        }

        foreach (var (label, list) in entries)
        {
            var recipes = list.Recipes.Count;
            using var node = M3Tree.Node($"##folder_preview_new_folder"", label, leaf: true, icon: FontAwesomeIcon.ClipboardList,
                tooltip: "클릭하여 목록 열기", trailing: $"레시피 {recipes}개"##previewFolderList"");
            if (node.Clicked)
            {
                OpenCraftingList(list);
            }
        }
    }

    private static List<(string Label, CraftingListDefinition List)> GetFolderPreviewEntries(string folderPath, string? labelPrefix = null)
    {
        var entries = new List<(string Label, CraftingListDefinition List)>();
        foreach (var list in GatherBuddy.CraftingListManager.GetListsInFolder(folderPath))
        {
            var label = string.IsNullOrEmpty(labelPrefix)
                ? list.Name
                : $"{labelPrefix} / {list.Name}";
            entries.Add((label, list));
        }

        foreach (var childFolderPath in GatherBuddy.CraftingListManager.GetDirectSubfolderPaths(folderPath))
        {
            var childPrefix = string.IsNullOrEmpty(labelPrefix)
                ? CraftingListManager.GetFolderDisplayName(childFolderPath)
                : $"{labelPrefix} / {CraftingListManager.GetFolderDisplayName(childFolderPath)}"##folder_preview_{list.ID}"";
            entries.AddRange(GetFolderPreviewEntries(childFolderPath, childPrefix));
        }

        return entries;
    }

    private void DrawCraftingListDragDropSource(CraftingListDefinition list)
    {
        using var source = ImRaii.DragDropSource();
        if (!source.Success)
        {
            return;
        }

        _draggedCraftingListId = list.ID;
        ImGui.SetDragDropPayload(CraftingListDragDropPayload, []);
        ImGui.TextUnformatted(list.Name);
    }

    private void DrawCraftingListEntryDropTarget(CraftingListDefinition targetList)
    {
        using var target = ImRaii.DragDropTarget();
        if (!target.Success || !Ui.IsDropping(CraftingListDragDropPayload) || _draggedCraftingListId is not int draggedListId)
        {
            return;
        }

        var draggedList = GatherBuddy.CraftingListManager.GetListByID(draggedListId);
        if (draggedList == null || draggedList.ID == targetList.ID)
        {
            return;
        }

        var itemMidpointY = (ImGui.GetItemRectMin().Y + ImGui.GetItemRectMax().Y) * 0.5f;
        var placeAfter = ImGui.GetMousePos().Y >= itemMidpointY;
        if (!GatherBuddy.CraftingListManager.MoveListRelative(draggedList, targetList, placeAfter))
        {
            return;
        }

        _previewList = GatherBuddy.CraftingListManager.GetListByID(draggedListId);
        _previewFolderPath = null;
    }

    private void DrawCraftingListFolderDropTarget(string folderPath)
    {
        using var target = ImRaii.DragDropTarget();
        if (!target.Success || !Ui.IsDropping(CraftingListDragDropPayload) || _draggedCraftingListId is not int draggedListId)
        {
            return;
        }

        var draggedList = GatherBuddy.CraftingListManager.GetListByID(draggedListId);
        if (draggedList == null)
        {
            return;
        }

        if (!GatherBuddy.CraftingListManager.MoveListToFolderEnd(draggedList, folderPath))
        {
            return;
        }

        _previewFolderPath = folderPath;
        _previewList = null;
    }


}
