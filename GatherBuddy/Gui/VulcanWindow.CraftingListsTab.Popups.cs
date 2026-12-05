using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using GatherBuddy.Crafting;
using GatherBuddy.RebornUI;
using RebornMaterial;
using System.Numerics;

namespace GatherBuddy.Gui;

public partial class VulcanWindow
{
    private const string 만들기ListDialogId = "새 제작 목록###gbr_create_crafting_list";
    private const string 만들기FolderDialogId = "새 제작 목록 folder###gbr_create_crafting_folder";
    private const string 가져오기ListDialogId = "제작 목록 가져오기###gbr_import_crafting_list";
    private const string EphemeralSupporting = "제작 완료 후 이 목록을 자동으로 삭제합니다. 나중에 목록 편집기에서 끌 수 있습니다.";

    private string _newListName = string.Empty;
    private bool _newListEphemeral = false;
    private string _newListFolderPath = string.Empty;
    private uint? _newListRecipeId = null;
    private string _newListRecipeName = string.Empty;
    private string _newFolderName = string.Empty;
    private string _newFolderParentPath = string.Empty;
    private string _importListText = string.Empty;
    private bool _importListEphemeral = false;
    private string? _importListError = null;

    private void Reset만들기ListPopupState()
    {
        _newListName = string.Empty;
        _newListEphemeral = false;
        _newListFolderPath = string.Empty;
        _newListRecipeId = null;
        _newListRecipeName = string.Empty;
        _open만들기ListPopup = false;
    }

    private void Reset만들기FolderPopupState()
    {
        _newFolderName = string.Empty;
        _newFolderParentPath = string.Empty;
        _open만들기FolderPopup = false;
    }

    private void Draw가져오기ListPopup()
    {
        if (!ImGui.IsPopupOpen(가져오기ListDialogId))
        {
            return;
        }

        using var dialog = M3Dialog.Begin(가져오기ListDialogId, "목록 가져오기", "아래에 Vulcan 목록 내보내기 문자열을 붙여 넣으세요.", FontAwesomeIcon.None,
            520f);
        if (!dialog.IsOpen)
        {
            return;
        }

        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
        }

        var width = ImGui.GetContentRegionAvail().X;
        ImGui.InputTextMultiline("##importListText", ref _importListText, 65536, new Vector2(width, VulcanUiScaling.Scaled(120f)));
        if (_importListError != null)
        {
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            M3Widgets.Banner("##import_list_error", _importListError, M3Severity.Error, FontAwesomeIcon.ExclamationCircle);
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
        M3Widgets.RowSwitch("Ephemeral##importListEphemeral", ref _importListEphemeral, EphemeralSupporting);

        var pressed = M3Dialog.Actions(
        [
            new M3DialogAction("취소"),
            new M3DialogAction("가져오기", M3ButtonStyle.Filled, FontAwesomeIcon.File가져오기, !string.IsNullOrWhiteSpace(_importListText)),
        ], false);
        if (pressed == 0)
        {
            Clear가져오기ListState();
            ImGui.CloseCurrentPopup();
            return;
        }

        if (pressed != 1)
        {
            return;
        }

        var (imported, error) = GatherBuddy.CraftingListManager.가져오기List(_importListText);
        if (imported == null)
        {
            _importListError = error ?? "올바른 목록 내보내기 문자열이 아닙니다.";
            return;
        }

        if (_importListEphemeral)
        {
            imported.Ephemeral = true;
            GatherBuddy.CraftingListManager.SaveList(imported);
        }

        OpenCraftingList(imported);
        _deferEditorDraw = true;
        Clear가져오기ListState();
        ImGui.CloseCurrentPopup();
        M3Snackbar.Show($"가져오기ed {imported.Name}.", severity: M3Severity.Success);
    }

    private void Clear가져오기ListState()
    {
        _importListText = string.Empty;
        _importListEphemeral = false;
        _importListError = null;
    }

    private void Draw만들기ListPopup()
    {
        if (!ImGui.IsPopupOpen(만들기ListDialogId))
        {
            return;
        }

        var supporting = string.IsNullOrEmpty(_newListFolderPath) ? null : $"In {CraftingListManager.FormatFolderPath(_newListFolderPath)}";
        using var dialog = M3Dialog.Begin(만들기ListDialogId, "새 제작 목록", supporting, FontAwesomeIcon.None, 420f);
        if (!dialog.IsOpen)
        {
            return;
        }

        if (_newListRecipeId.HasValue)
        {
            M3Widgets.Pill("##new_list_recipe", $"Starts with {_newListRecipeName}", M3.Scheme.Primary, FontAwesomeIcon.Hammer);
            ImGui.Dummy(new Vector2(0f, M3.Space1));
        }

        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
        }

        var submitted = Ui.TextField("##newListName", "목록 이름", ref _newListName, ImGui.GetContentRegionAvail().X, 256).SubmittedWithEnter;
        if (!string.IsNullOrWhiteSpace(_newListName) && !GatherBuddy.CraftingListManager.IsNameUnique(_newListName))
        {
            M3Text.Draw("같은 이름의 목록이 이미 있습니다. 자동으로 이름이 변경됩니다.", M3TextStyle.Warning, true);
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
        M3Widgets.RowSwitch("Ephemeral##newListEphemeral", ref _newListEphemeral, EphemeralSupporting);

        var can만들기 = !string.IsNullOrWhiteSpace(_newListName);
        var pressed = M3Dialog.Actions(
        [
            new M3DialogAction("취소"),
            new M3DialogAction("만들기", M3ButtonStyle.Filled, FontAwesomeIcon.Check, can만들기),
        ], false);
        if (pressed == 0)
        {
            Reset만들기ListPopupState();
            ImGui.CloseCurrentPopup();
            return;
        }

        if (pressed != 1 && !(submitted && can만들기))
        {
            return;
        }

        var newList = GatherBuddy.CraftingListManager.만들기NewList(_newListName, _newListEphemeral, _newListFolderPath);
        if (_newListRecipeId.HasValue)
        {
            newList.AddRecipe(_newListRecipeId.Value, 1);
            if (!GatherBuddy.CraftingListManager.SaveList(newList))
            {
                GatherBuddy.Log.Warning($"[VulcanWindow] Failed to save list '{newList.Name}' after adding {_newListRecipeName}");
            }
            else
            {
                RaphaelAssessmentService.QueueWarmupForAddedListRecipe(_newListRecipeId.Value, newList);
                GatherBuddy.Log.Information($"[VulcanWindow] 만들기d list '{newList.Name}' and added {_newListRecipeName}");
            }
        }

        OpenCraftingList(newList);
        Reset만들기ListPopupState();
        ImGui.CloseCurrentPopup();
    }

    private void Draw만들기FolderPopup()
    {
        if (!ImGui.IsPopupOpen(만들기FolderDialogId))
        {
            return;
        }

        var supporting = string.IsNullOrEmpty(_newFolderParentPath) ? null : $"Inside {CraftingListManager.FormatFolderPath(_newFolderParentPath)}";
        using var dialog = M3Dialog.Begin(만들기FolderDialogId, "새 폴더", supporting, FontAwesomeIcon.None, 400f);
        if (!dialog.IsOpen)
        {
            return;
        }

        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
        }

        var submitted = Ui.TextField("##newFolderName", "폴더 이름", ref _newFolderName, ImGui.GetContentRegionAvail().X, 256).SubmittedWithEnter;
        var isAvailable = GatherBuddy.CraftingListManager.IsFolderNameAvailable(_newFolderName, _newFolderParentPath);
        if (!string.IsNullOrWhiteSpace(_newFolderName) && !isAvailable)
        {
            M3Text.Draw("폴더 이름s must be unique within the current location and cannot contain / or \\.", M3TextStyle.Error, true);
        }

        var pressed = M3Dialog.Actions(
        [
            new M3DialogAction("취소"),
            new M3DialogAction("만들기", M3ButtonStyle.Filled, FontAwesomeIcon.Check, isAvailable),
        ], false);
        if (pressed == 0)
        {
            Reset만들기FolderPopupState();
            ImGui.CloseCurrentPopup();
            return;
        }

        if ((pressed == 1 || submitted && isAvailable) && GatherBuddy.CraftingListManager.만들기Folder(_newFolderName, _newFolderParentPath))
        {
            Reset만들기FolderPopupState();
            ImGui.CloseCurrentPopup();
        }
    }
}
