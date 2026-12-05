using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using GatherBuddy.제작ing;
using GatherBuddy.Plugin;
using GatherBuddy.Utility;
using Lumina.Excel.Sheets;
using RebornMaterial;
using System;
using System.Numerics;
using System.Threading.Tasks;
using Functions = GatherBuddy.Plugin.Functions;

namespace GatherBuddy.Gui;

public partial class VulcanWindow : M3ShellWindow, IDisposable
{
    public const string WindowId = "Vulcan - 제작###VulcanWindow";

    private const string Section제작 = "제작";
    private const string SectionBuySell = "구매 및 판매";
    private const string Section제작 계산기 = "제작 계산기";
    private const string Section설정 = "일반";
    private const string Section도구 = "도구";

    private const string 제작ingListsPageId = "crafting_lists";
    private const string 레시피PageId = "recipes";
    private const string 상인PageId = "vendors";
    private const string 장터PageId = "marketboard";

    private static readonly Vector2 DefaultSize = new(1100f, 760f);
    private static readonly WindowSizeConstraints DefaultConstraints = new()
    {
        MinimumSize = new Vector2(500f, 300f),
        MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
    };

    private static readonly M3WindowAction[] VulcanWindowActions =
    [
        new("##vulcan_open_collectables", FontAwesomeIcon.BoxOpen, "채집품 납품 및 교환 창 열기"),
        new("##vulcan_open_craft_status", FontAwesomeIcon.Tasks, "Reopen the 제작 Status window for the active crafting queue"),
    ];

    // Shared state
    private 제작ingListDefinition? _editingList = null;
    private 제작ingListDefinition? _previewList = null;
    private string? _previewFolderPath = null;
    private 제작ingListEditor? _listEditor = null;
    private bool _deferEditorDraw = false;
    private bool _craftingListsRequestFocus = false;
    private bool _recipesTabRequestFocus = false;
    private bool _vendorsTabRequestFocus = false;
    private uint? _pendingRecipeId = null;
    private uint? _pendingRecipeScrollId = null;
    private bool _openCreateListPopup = false;
    private bool _openCreateFolderPopup = false;

    private DateTime _recipesTabHotkeyAvailableAt = DateTime.MinValue;

    // Team제작 import state
    private string _team제작ListName = string.Empty;
    private string _team제작FinalItems = string.Empty;
    private bool _team제작Ephemeral = false;
    private string? _team제작ImportError;
    private const string ArtisanPluginName = "Artisan";
    private const double ArtisanToggleTimeoutSeconds = 10.0;
    private bool? _pendingArtisanEnabledState = null;
    private DateTime _artisanToggleRequestedAt = DateTime.MinValue;
    private Task? _artisanToggleTask = null;

    private ArtisanChip _artisanChip;

    // 디버그 tab state
    private uint _debugSelectedJobId = 8;
    private string? _debugLastTestResult;

    public 제작ingListDefinition? Current제작ingList
        => _editingList;

    private readonly record struct ArtisanChip(string Label, FontAwesomeIcon Icon, bool Selected, bool Enabled, string Tooltip, bool Loaded);

    public VulcanWindow()
        : base(WindowId, "vulcan", "Vulcan", "Vulcan", DefaultSize, DefaultConstraints)
    {
        AllowPinning = false;
        AllowClickthrough = false;
        BuildPages();
        제작ingGameInterop.제작Finished += On제작Finished;
    }

    private void BuildPages()
    {
        AddPage(new M3Page(제작ingListsPageId, "제작ing Lists", FontAwesomeIcon.ClipboardList, Section제작,
            "제작할 아이템과 재료 및 사전 제작 아이템 목록", Draw제작ingListsPage, false));
        AddPage(new M3Page(레시피PageId, "레시피", FontAwesomeIcon.BookOpen, Section제작,
            "모든 레시피를 검색하고 바로 제작하거나 목록에 추가합니다", Panels(Draw레시피Page), false));
        AddPage(new M3Page("workshops", "공방", FontAwesomeIcon.Industry, Section제작,
            "부대 제작 공방 프로젝트와 필요한 재료를 확인합니다", Panels(Draw공방Page), false));

        AddPage(new M3Page(상인PageId, "상인", FontAwesomeIcon.Store, SectionBuySell,
            "아이템을 판매하는 상인을 찾고 구매 목록을 관리합니다", Panels(Draw상인Page), false));
        AddPage(new M3Page(장터PageId, "장터", FontAwesomeIcon.ChartLine, SectionBuySell,
            "장터 prices and sale history", Panels(Draw장터Page), false));

        AddPage(new M3Page("macros", "매크로", FontAwesomeIcon.Scroll, Section제작 계산기,
            "나만의 제작 매크로를 관리합니다", Panels(Draw매크로Page), false));
        AddPage(new M3Page("standard_solver", "표준 계산기", FontAwesomeIcon.Cogs, Section제작 계산기,
            "How the dynamic 표준 계산기 behaves", DrawStandardSolverPage));
        AddPage(new M3Page("solutions", "해결 결과", FontAwesomeIcon.Lightbulb, Section제작 계산기,
            "저장된 Raphael 계산 결과", Panels(Draw해결 결과Page), false));

        AddPage(new M3Page("settings", "설정", FontAwesomeIcon.Cog, Section설정,
            "제작 계산기, 수리, 마테리아 및 집사 관련 설정", Draw설정Page));

        AddPage(new M3Page("debug", "디버그", FontAwesomeIcon.Bug, Section도구,
            "문제 해결을 위한 내부 제작 데이터", Panels(Draw디버그Page), false, tool: true));
    }

    private static System.Action Panels(System.Action draw)
        => VulcanUiStyle.Panels(draw);

    private void On제작Finished(Recipe? recipe, bool cancelled)
    {
        if (!cancelled && recipe != null)
        {
            _craftedStatusDirty = true;
        }
    }

    private void MinimizeWindow()
        => Minimize();

    public void RestoreWindow()
        => OpenAndRestore();

    public void OpenTo장터()
    {
        Restore();
        IsOpen = true;
        _mbRequestFocus = true;
    }

    public void OpenTo장터Item(uint itemId)
    {
        OpenTo장터();
        _mbSelectedItemId = itemId;
        _mbDetailLastItemId = 0;
    }

    public void OpenTo레시피()
    {
        Restore();
        IsOpen = true;
        _recipesTabRequestFocus = true;
        _pendingRecipeId = null;
    }

    public void OpenToRecipe(uint recipeId)
    {
        OpenTo레시피();
        _pendingRecipeId = recipeId;
        GatherBuddy.Log.디버그($"[VulcanWindow] OpenToRecipe requested for recipe {recipeId}");
    }

    public void OpenTo상인()
    {
        Restore();
        IsOpen = true;
        _vendorsTabRequestFocus = true;
    }

    public void OpenTo제작ingLists()
    {
        OpenAndRestore();
        _craftingListsRequestFocus = true;
    }

    public void OpenToList(string argument)
    {
        제작ingListDefinition? list;
        if (int.TryParse(argument, out var listId))
        {
            list = GatherBuddy.제작ingListManager.GetListByID(listId);
        }
        else
        {
            list = GatherBuddy.제작ingListManager.GetListByName(argument);
        }

        Restore();
        IsOpen = true;
        if (list == null)
        {
            GatherBuddy.Log.Warning($"[VulcanWindow] OpenToList: No list found matching '{argument}'");
            return;
        }

        _craftingListsRequestFocus = true;
        Open제작ingList(list);
    }

    public void OpenCreateListPopup(uint recipeId)
    {
        var recipe = RecipeManager.GetRecipe(recipeId);
        if (!recipe.HasValue)
        {
            GatherBuddy.Log.Warning($"[VulcanWindow] OpenCreateListPopup: No recipe found for id {recipeId}");
            return;
        }

        PrepareCreateListPopup();
        Restore();
        IsOpen = true;
        _craftingListsRequestFocus = true;
        _openCreateListPopup = true;
        _newListRecipeId = recipe.Value.RowId;
        _newListRecipeName = recipe.Value.ItemResult.Value.Name.ExtractText();
        GatherBuddy.Log.디버그($"[VulcanWindow] Queued Create List popup for recipe {_newListRecipeName} ({_newListRecipeId.Value})");
    }

    private void DisposeListEditor()
    {
        _listEditor?.Dispose();
        _listEditor = null;
        GatherBuddy.제작ingMaterialsWindow?.SetEditor(null);
        GatherBuddy.제작ingTreeWindow?.SetEditor(null);
    }

    private void Open제작ingList(제작ingListDefinition list)
    {
        DisposeListEditor();
        _editingList = list;
        _listEditor = new 제작ingListEditor(list)
        {
            OnStart제작ing = (l) => { Start제작ingList(l); MinimizeWindow(); }
        };
        GatherBuddy.제작ingMaterialsWindow?.SetEditor(_listEditor);
        GatherBuddy.제작ingTreeWindow?.SetEditor(_listEditor);
        _deferEditorDraw = true;
    }

    internal void RefreshOpen제작ingList(int listId)
    {
        if (_editingList?.ID != listId || _listEditor == null)
        {
            return;
        }

        _listEditor.RefreshFromExternalListChange();
    }

    private static bool DrawSearchInputWithInlineClear(string id, string hint, ref string value, int maxLength)
        => M3Widgets.SearchField(id, hint.TrimEnd('.'), ref value, ImGui.GetContentRegionAvail().X, maxLength);

    private void PrepareCreateListPopup(string? folderPath = null)
    {
        ResetCreateListPopupState();
        _newListFolderPath = 제작ingListManager.NormalizeFolderPath(folderPath);
    }

    private void QueueCreateFolderPopup(string? parentFolderPath = null)
    {
        ResetCreateFolderPopupState();
        _newFolderParentPath = 제작ingListManager.NormalizeFolderPath(parentFolderPath);
        _openCreateFolderPopup = true;
        GatherBuddy.Log.디버그($"[VulcanWindow] Queued Create Folder popup for parent '{_newFolderParentPath}'");
    }

    protected override M3WindowAction[] WindowActions
        => VulcanWindowActions;

    protected override void OnWindowAction(int index)
    {
        switch (index)
        {
            case 0:
                if (GatherBuddy.CollectablesWindow == null)
                {
                    GatherBuddy.Log.디버그("[VulcanWindow] Collectables action clicked, but the collectables window was unavailable.");
                    M3Snackbar.Show("채집품 창을 사용할 수 없습니다.", severity: M3Severity.Error);
                }
                else
                {
                    GatherBuddy.Log.디버그("[VulcanWindow] Opening collectables from the Vulcan title bar.");
                    GatherBuddy.CollectablesWindow.Open();
                }

                break;
            case 1:
                if (GatherBuddy.제작ingStatusWindow?.HasActiveQueue == true)
                {
                    GatherBuddy.제작ingStatusWindow.OpenOrRestore();
                }
                else
                {
                    M3Snackbar.Show("실행 중인 제작 대기열이 없습니다.");
                }

                break;
        }
    }

    protected override void PreDrawFold()
    {
        if (_recipesTabRequestFocus)
        {
            _recipesTabRequestFocus = false;
            ShowPage(레시피PageId);
            ImGui.SetNextWindowFocus();
        }

        if (_craftingListsRequestFocus)
        {
            _craftingListsRequestFocus = false;
            ShowPage(제작ingListsPageId);
        }

        if (_vendorsTabRequestFocus)
        {
            _vendorsTabRequestFocus = false;
            ShowPage(상인PageId);
        }

        if (_mbRequestFocus)
        {
            _mbRequestFocus = false;
            ShowPage(장터PageId);
        }
    }

    public override void PreOpenCheck()
    {
        if (_recipesTabHotkeyAvailableAt > DateTime.UtcNow || !Functions.CheckKeyState(GatherBuddy.Config.Vulcan레시피TabHotkey, false))
        {
            return;
        }

        _recipesTabHotkeyAvailableAt = DateTime.UtcNow.AddMilliseconds(500);
        OpenTo레시피();
    }

    protected override void BeforeDrawShell()
    {
        _artisanChip = BuildArtisanChip();
    }

    protected override float TopAppBarTrailingWidth
        => _artisanChip.Label is { } label ? M3Widgets.ChipWidth(label, _artisanChip.Icon) + M3.Space2 : 0f;

    protected override void DrawTopAppBarTrailing(in M3TopAppBar.Scope bar)
    {
        var chip = _artisanChip;
        if (chip.Label == null)
        {
            return;
        }

        ImGui.SetCursorScreenPos(bar.TrailingPosition(M3Widgets.ChipHeight));
        if (M3Widgets.Chip("##vulcan_artisan", chip.Label, chip.Selected, chip.Icon, chip.Tooltip, enabled: chip.Enabled))
        {
            TryToggleArtisan(!chip.Loaded);
        }
    }

    private ArtisanChip BuildArtisanChip()
    {
        var state = DalamudPluginToggleHelper.GetPluginToggleState(ArtisanPluginName);
        var installed = state.IsInstalled;
        var loaded = state.IsLoaded;
        var inProgress = UpdatePendingArtisanToggle(installed, loaded);
        var blocked = installed && !state.CanToggle && !inProgress;

        if (!installed)
        {
            return new ArtisanChip("Artisan 미설치", FontAwesomeIcon.Ban, false, false,
                "Artisan이 설치되어 있지 않습니다. 설치하면 제작 중 Vulcan에서 켜고 끌 수 있습니다.", false);
        }

        if (inProgress)
        {
            return new ArtisanChip(_pendingArtisanEnabledState == true ? "Artisan 활성화 중…" : "Artisan 비활성화 중…", FontAwesomeIcon.Sync, loaded, false,
                "Dalamud의 처리가 끝나기를 기다리는 중입니다.", loaded);
        }

        if (blocked)
        {
            return new ArtisanChip(loaded ? "Artisan 켜짐" : "Artisan 꺼짐", loaded ? FontAwesomeIcon.ToggleOn : FontAwesomeIcon.ToggleOff, loaded, false,
                "현재 여기에서 Artisan을 켜거나 끌 수 없습니다.", loaded);
        }

        return new ArtisanChip(loaded ? "Artisan 켜짐" : "Artisan 꺼짐", loaded ? FontAwesomeIcon.ToggleOn : FontAwesomeIcon.ToggleOff, loaded, true,
            loaded ? "Artisan이 활성화되어 있습니다. 클릭하면 비활성화합니다." : "Artisan이 비활성화되어 있습니다. 클릭하면 활성화합니다.", loaded);
    }

    private bool UpdatePendingArtisanToggle(bool artisanInstalled, bool artisanLoaded)
    {
        if (_pendingArtisanEnabledState == null)
        {
            return false;
        }

        if (!artisanInstalled)
        {
            GatherBuddy.Log.Warning("[VulcanWindow] Artisan toggle was pending, but Artisan is no longer installed.");
            ClearPendingArtisanToggle();
            return false;
        }

        if (_artisanToggleTask is { IsFaulted: true })
        {
            var exception = _artisanToggleTask.Exception?.GetBaseException();
            GatherBuddy.Log.Error($"[VulcanWindow] Failed to {(_pendingArtisanEnabledState.Value ? "enable" : "disable")} Artisan: {exception?.Message ?? "unknown error"}");
            if (exception != null)
            {
                GatherBuddy.Log.디버그($"[VulcanWindow] Artisan toggle exception: {exception}");
            }

            Communicator.PrintError($"Failed to {(_pendingArtisanEnabledState.Value ? "enable" : "disable")} Artisan.");
            ClearPendingArtisanToggle();
            return false;
        }

        if (_artisanToggleTask is { IsCanceled: true })
        {
            GatherBuddy.Log.Warning($"[VulcanWindow] Artisan toggle was cancelled while trying to {(_pendingArtisanEnabledState.Value ? "enable" : "disable")} Artisan.");
            Communicator.PrintError($"Failed to {(_pendingArtisanEnabledState.Value ? "enable" : "disable")} Artisan.");
            ClearPendingArtisanToggle();
            return false;
        }

        if (artisanLoaded == _pendingArtisanEnabledState.Value)
        {
            GatherBuddy.Log.디버그($"[VulcanWindow] Artisan {(artisanLoaded ? "enabled" : "disabled")} successfully.");
            ClearPendingArtisanToggle();
            return false;
        }

        if ((DateTime.UtcNow - _artisanToggleRequestedAt).TotalSeconds <= ArtisanToggleTimeoutSeconds)
        {
            return true;
        }

        GatherBuddy.Log.Warning($"[VulcanWindow] Timed out waiting for Artisan to {(_pendingArtisanEnabledState.Value ? "enable" : "disable")}.");
        Communicator.PrintError($"Timed out trying to {(_pendingArtisanEnabledState.Value ? "enable" : "disable")} Artisan.");
        ClearPendingArtisanToggle();
        return false;
    }

    private void TryToggleArtisan(bool enable)
    {
        if (!DalamudPluginToggleHelper.TrySetPluginEnabled(ArtisanPluginName, enable, out var toggleTask, out var failureReason))
        {
            GatherBuddy.Log.Warning($"[VulcanWindow] Failed to invoke reflected Artisan toggle for state {(enable ? "enabled" : "disabled")}: {failureReason ?? "unknown reason"}.");
            Communicator.PrintError(failureReason ?? $"Failed to {(enable ? "enable" : "disable")} Artisan.");
            return;
        }

        _pendingArtisanEnabledState = enable;
        _artisanToggleRequestedAt = DateTime.UtcNow;
        _artisanToggleTask = toggleTask;
        GatherBuddy.Log.디버그($"[VulcanWindow] Requested to {(enable ? "enable" : "disable")} Artisan via reflected Dalamud plugin manager access.");
    }

    private void ClearPendingArtisanToggle()
    {
        _pendingArtisanEnabledState = null;
        _artisanToggleRequestedAt = DateTime.MinValue;
        _artisanToggleTask = null;
    }

    public void Dispose()
    {
        제작ingGameInterop.제작Finished -= On제작Finished;
        DisposeListEditor();
        GC.SuppressFinalize(this);
    }
}
