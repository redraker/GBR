using Dalamud.Bindings.ImGui;
using Dalamud.Game.Inventory;
using Dalamud.Game.Inventory.InventoryEventArgTypes;
using Dalamud.Interface;
using GatherBuddy.Crafting;
using GatherBuddy.Plugin;
using GatherBuddy.RebornUI;
using GatherBuddy.Vulcan;
using Lumina.Excel.Sheets;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public class Crafting목록Editor
{
    private sealed class QueueCacheSnapshot
    {
        public string Hash { get; init; } = string.Empty;
        public 목록<Crafting목록Item> SortedQueue { get; init; } = [];
    }

    private sealed class MaterialCacheSnapshot
    {
        public string Hash { get; init; } = string.Empty;
        public Dictionary<uint, int> 재료 { get; init; } = [];
        public Dictionary<uint, int> Precraft재료 { get; init; } = [];
        public Dictionary<uint, IngredientQualityDemand> IngredientDemands { get; init; } = [];
        public Dictionary<uint, IngredientQualityDemand> CraftMaterialDemands { get; init; } = [];
        public Dictionary<uint, int> Display재료 { get; init; } = [];
        public Dictionary<uint, int> DisplayPrecraft재료 { get; init; } = [];
        public Dictionary<uint, IngredientQualityDemand> DisplayIngredientDemands { get; init; } = [];
        public Dictionary<uint, IngredientQualityDemand> DisplayCraftMaterialDemands { get; init; } = [];
    }
    private readonly Crafting목록Definition _list;
    private int _searchQuantity = 1;
    private uint _activeSearchQuantityInputId;
    private uint _activeRecipeQuantityInputId;
    private Recipe? _selectedRecipe = null;
    private readonly Dictionary<uint, string> _recipeLabels = [];
    private readonly Dictionary<uint, string> _recipeNames = [];
    private readonly Dictionary<uint, string> _recipeDetails = [];
    private bool _recipesLoaded;
    private string? _appliedRecipeFilter;
    private float _queueIndexWidth;
    private readonly 목록<Recipe> _all레시피 = [];
    private readonly 목록<Recipe> _keywordFiltered레시피 = [];
    private string _lastComboFilter = string.Empty;

    private QueueCacheSnapshot? _queueCache = null;
    private int _queueGenerationVersion = 0;
    private int _selectedQueueIndex = -1;
    private bool _show사전 제작 = true;

    private MaterialCacheSnapshot? _materialCache = null;

    private Task? _queueGenerationTask = null;
    private 취소lationTokenSource? _queue취소lationSource = null;
    private volatile bool _isGeneratingQueue = false;

    private Task? _materialsGenerationTask = null;
    private 취소lationTokenSource? _materials취소lationSource = null;
    private volatile bool _isGenerating재료 = false;
    private int _materialGenerationVersion = 0;

    private readonly Dictionary<uint, (int NQ, int HQ)> _cachedInventorySplitCounts = [];
    private readonly Dictionary<uint, DateTime> _inventoryRefreshTimes = [];
    private RetainerItemSnapshot _cachedRetainerSnapshot = RetainerItemSnapshot.Empty;
    private uint[] _cachedRetainerSnapshotItemIds = [];
    private DateTime _cachedRetainerSnapshotAt = DateTime.MinValue;
    private readonly HashSet<uint> _watchedInventoryItemIds = [];
    private readonly HashSet<uint> _watchedOriginalResultItemIds = [];
    private readonly HashSet<uint> _watchedPrecraftResultItemIds = [];
    private readonly Lock _inventoryChangeLock = new();
    private DateTime _lastGraphAffectingInventoryChange = DateTime.MinValue;
    private string _watchedInventoryHash = string.Empty;
    private bool _pendingQueueRefreshFromInventory;
    private bool _pending재료RefreshFromInventory;
    private const double InventoryRefreshIntervalSeconds = 0.5;
    private const double RetainerSnapshotRetryIntervalSeconds = 1.0;
    private const double InventoryChangeDebounceSeconds = 0.2;

    private readonly RecipeCraft설정Popup _craft설정Popup = new();
    private readonly Crafting목록ConsumablesPopup _consumablesPopup = new();

    private readonly HashSet<int> _selectedRecipeIndices = [];
    private int _lastClickedRecipeIndex = -1;
    private int _lastRaphaelActiveSolves = -1;
    private int _lastRaphaelPendingSolves = -1;
    private int _lastRaphaelCachedSolutions = -1;
    private sealed class QueueDisplayRow
    {
        public int QueueIndex { get; init; }
        public int Quantity { get; init; }
        public bool IsOriginalRecipe { get; init; }
        public Recipe Recipe { get; init; }
        public string ItemName { get; init; } = string.Empty;
        public string IndexText { get; init; } = string.Empty;
        public string QuantityText { get; init; } = string.Empty;
        public bool EffectiveQuickSynth { get; init; }
        public bool ForceQuickSynth { get; init; }
        public bool ForcePreferNQ { get; init; }
        public MacroValidationResult? Validation { get; init; }
        public RaphaelAssessment? RaphaelAssessment { get; init; }
    }

    private sealed class RecipeDisplayRow
    {
        public int 목록Index { get; init; }
        public Recipe Recipe { get; init; }
        public string ItemName { get; init; } = string.Empty;
        public bool EffectiveQuickSynth { get; init; }
        public bool ForcePreferNQ { get; init; }
        public bool HasCustom설정 { get; init; }
        public bool HasIngredientPreferences { get; init; }
        public MacroValidationResult? Validation { get; init; }
        public RaphaelAssessment? RaphaelAssessment { get; init; }
    }

    private 목록<QueueDisplayRow>? _cachedQueueDisplayRows = null;
    private 목록<QueueDisplayRow>? _cachedOriginalQueueDisplayRows = null;
    private string _cachedQueueDisplayRowsHash = string.Empty;
    private bool _cachedQueueDisplayRowsValid = false;
    private 목록<RecipeDisplayRow>? _cachedRecipeDisplayRows = null;
    private bool _cachedRecipeDisplayRowsValid = false;
    private (int HardFails, int Warnings) _cachedValidationIssueCounts;
    private string _cachedValidationIssueCountsHash = string.Empty;
    private bool _cachedValidationIssueCountsValid = false;

    private string _editingName = string.Empty;
    private string _editingDescription = string.Empty;
    private bool _nameConflict = false;
    private bool _editingDescActive = false;
    private bool _focusDescNext = false;
    private long _materialCacheVersion;

    internal bool HasCached재료 => GetMaterialCache() != null;
    internal bool HasCachedDisplay재료 => GetMaterialCache() != null;
    internal bool IsGenerating재료 => _isGenerating재료;
    internal string 목록Name => GetPlanning목록().Name;
    internal bool 건너뛰기IfEnough활성화d => GetPlanning목록().건너뛰기IfEnough;
    internal bool RetainerRestock활성화d => GetPlanning목록().RetainerRestock;
    internal Crafting목록Definition Planning목록 => GetPlanning목록();
    internal long MaterialCacheVersion => Interlocked.Read(ref _materialCacheVersion);

    public Action<Crafting목록Definition>? OnStartCrafting { get; set; }

    public Crafting목록Editor(Crafting목록Definition list)
    {
        _list = list;
        _editingName = list.Name;
        _editingDescription = list.Description;
        _craft설정Popup.OnSaved = HandleEditor설정Saved;
        _consumablesPopup.OnSaved = HandleEditor설정Saved;
        RefreshInventoryCounts();
        Dalamud.GameInventory.InventoryChanged += OnInventoryChanged;
        TriggerQueueRegeneration();
    }

    private CraftingExecutionPlan? GetActiveExecutionPlan()
        => CraftingGatherBridge.GetActiveExecutionPlan(_list.ID);

    private Crafting목록Definition GetPlanning목록()
        => GetActiveExecutionPlan()?.PlanningSnapshot ?? _list;

    private Crafting목록Definition CreatePlanningSnapshot()
        => GetPlanning목록().CreateRetainerPlanningSnapshot();

    private QueueCacheSnapshot? GetQueueCache()
        => Volatile.Read(ref _queueCache);

    private MaterialCacheSnapshot? GetMaterialCache()
        => Volatile.Read(ref _materialCache);

    private void PublishQueueCache(QueueCacheSnapshot snapshot)
        => Volatile.Write(ref _queueCache, snapshot);

    private bool TryPublishQueueCache(QueueCacheSnapshot snapshot, int generation, 취소lationToken token)
    {
        if (token.Is취소lationRequested || generation != Volatile.Read(ref _queueGenerationVersion))
        {
            GatherBuddy.Log.Debug($"[Crafting목록Editor] Discarded stale queue cache for list '{_list.Name}'");
            return false;
        }

        PublishQueueCache(snapshot);
        return true;
    }

    private void InvalidateQueueCache()
    {
        Volatile.Write(ref _queueCache, null);
        Interlocked.Increment(ref _queueGenerationVersion);
    }

    private void PublishMaterialCache(MaterialCacheSnapshot snapshot)
        => Volatile.Write(ref _materialCache, snapshot);

    private bool TryPublishMaterialCache(MaterialCacheSnapshot snapshot, int generation, 취소lationToken token)
    {
        if (token.Is취소lationRequested || generation != Volatile.Read(ref _materialGenerationVersion))
        {
            GatherBuddy.Log.Debug($"[Crafting목록Editor] Discarded stale material cache for list '{_list.Name}'");
            return false;
        }

        PublishMaterialCache(snapshot);
        return true;
    }

    private bool TryCacheActiveExecutionPlan(string hash)
    {
        var activeExecutionPlan = GetActiveExecutionPlan();
        if (activeExecutionPlan == null)
        {
            return false;
        }

        var queueCache = GetQueueCache();
        if (queueCache == null || queueCache.Hash != hash)
        {
            PublishQueueCache(BuildQueueCacheSnapshot(activeExecutionPlan.ResolvedPlan, hash));
        }

        var materialCache = GetMaterialCache();
        if (materialCache == null || materialCache.Hash != hash)
        {
            PublishMaterialCache(BuildMaterialCacheSnapshot(activeExecutionPlan.ResolvedPlan, activeExecutionPlan.PlanningSnapshot, hash));
        }

        return true;
    }

    public void Dispose()
    {
        _craft설정Popup.Close();
        _consumablesPopup.Close();
        Dalamud.GameInventory.InventoryChanged -= OnInventoryChanged;
        _queue취소lationSource?.취소();
        _queue취소lationSource?.Dispose();
        _materials취소lationSource?.취소();
        _materials취소lationSource?.Dispose();
    }

    public void RefreshInventoryCounts()
    {
        _cachedInventorySplitCounts.Clear();
        _inventoryRefreshTimes.Clear();
        InvalidateRetainerSnapshot();
    }

    internal void RefreshFromExternal목록Change()
    {
        GatherBuddy.Log.Debug($"[Crafting목록Editor] Refreshing cached queue/materials for externally modified list '{_list.Name}'");
        _selectedRecipeIndices.Clear();
        _lastClickedRecipeIndex = -1;
        InvalidateQueueCache();
        InvalidateMaterialCaches();
        InvalidatePresentationCaches();
        TriggerQueueRegeneration();
        Trigger재료Regeneration();
        if (!_editingDescActive)
        {
            _editingDescription = _list.Description;
        }
    }

    private void HandleEditor설정Saved()
    {
        GatherBuddy.Log.Debug($"[Crafting목록Editor] Refreshing presentation caches after settings change for list '{_list.Name}'");
        InvalidatePresentationCaches();
        InvalidateQueueCache();
        InvalidateMaterialCaches();
        TriggerQueueRegeneration();
        Trigger재료Regeneration();
    }
    private void InvalidateQueuePresentationCaches()
    {
        _cachedQueueDisplayRows = null;
        _cachedOriginalQueueDisplayRows = null;
        _cachedQueueDisplayRowsHash = string.Empty;
        _cachedQueueDisplayRowsValid = false;
        _cachedValidationIssueCounts = default;
        _cachedValidationIssueCountsHash = string.Empty;
        _cachedValidationIssueCountsValid = false;
    }

    private void InvalidatePresentationCaches()
    {
        InvalidateQueuePresentationCaches();
        _cachedRecipeDisplayRows = null;
        _cachedRecipeDisplayRowsValid = false;
    }
    public void Draw()
    {
        ProcessPendingInventoryChanges();
        RefreshRaphaelAssessmentCaches();
        var avail = ImGui.GetContentRegionAvail();
        var leftPaneWidth = MathF.Floor(avail.X * 0.4f);

        using (var left = M3Panel.Begin("LeftPane", new Vector2(leftPaneWidth, avail.Y), false, VulcanUiStyle.PanelBackground))
        {
            if (left)
            {
                DrawQueuePane();
            }
        }

        ImGui.SameLine();
        using var right = ImRaii.Child("RightPane", new Vector2(0f, avail.Y), false);
        if (right)
        {
            DrawDetailsPane();
        }
    }

    private void RefreshRaphaelAssessmentCaches()
    {
        var activeSolves = GatherBuddy.RaphaelSolveCoordinator.ActiveSolves;
        var pendingSolves = GatherBuddy.RaphaelSolveCoordinator.PendingSolves;
        var cachedSolutions = GatherBuddy.RaphaelSolveCoordinator.CachedSolutionCount;
        if (activeSolves == _lastRaphaelActiveSolves
         && pendingSolves == _lastRaphaelPendingSolves
         && cachedSolutions == _lastRaphaelCachedSolutions)
        {
            return;
        }

        _lastRaphaelActiveSolves = activeSolves;
        _lastRaphaelPendingSolves = pendingSolves;
        _lastRaphaelCachedSolutions = cachedSolutions;
        InvalidatePresentationCaches();
    }

    private void OnInventoryChanged(IReadOnlyCollection<InventoryEventArgs> events)
    {
        EnsureWatchedInventoryItems();
        var changedItemIds = new HashSet<uint>();
        var planning목록 = GetPlanning목록();

        var graphAffected = false;
        foreach (var inventoryEvent in events)
        {
            foreach (var itemId in GetAffectedTrackedInventoryItemIds(inventoryEvent))
            {
                if (itemId == 0 || !_watchedInventoryItemIds.Contains(itemId))
                {
                    continue;
                }

                changedItemIds.Add(itemId);

                if (planning목록.건너뛰기IfEnough && _watchedPrecraftResultItemIds.Contains(itemId)
                 || planning목록.건너뛰기IfEnough && planning목록.건너뛰기FinalIfEnough && _watchedOriginalResultItemIds.Contains(itemId))
                {
                    graphAffected = true;
                }
            }
        }

        if (changedItemIds.Count == 0)
        {
            return;
        }

        foreach (var itemId in changedItemIds)
        {
            _cachedInventorySplitCounts.제거(itemId);
            _inventoryRefreshTimes.제거(itemId);
        }

        Interlocked.Increment(ref _materialCacheVersion);

        if (!graphAffected)
        {
            return;
        }

        lock (_inventoryChangeLock)
        {
            _pendingQueueRefreshFromInventory = true;
            _pending재료RefreshFromInventory = true;
            _lastGraphAffectingInventoryChange = DateTime.Now;
        }
    }

    private static IEnumerable<uint> GetAffectedTrackedInventoryItemIds(InventoryEventArgs inventoryEvent)
    {
        switch (inventoryEvent)
        {
            case InventoryComplexEventArgs complexEvent:
                {
                    if (IsTrackedInventoryContainer(complexEvent.SourceInventory))
                    {
                        var sourceItemId = complexEvent.SourceEvent.Item.BaseItemId;
                        if (sourceItemId > 0)
                        {
                            yield return sourceItemId;
                        }
                    }

                    if (IsTrackedInventoryContainer(complexEvent.TargetInventory))
                    {
                        var targetItemId = complexEvent.TargetEvent.Item.BaseItemId;
                        if (targetItemId > 0)
                        {
                            yield return targetItemId;
                        }
                    }

                    yield break;
                }
            case InventoryItemAddedArgs addedEvent when IsTrackedInventoryContainer(addedEvent.Inventory):
                {
                    var itemId = addedEvent.Item.BaseItemId;
                    if (itemId > 0)
                    {
                        yield return itemId;
                    }

                    yield break;
                }
            case InventoryItem제거dArgs removedEvent when IsTrackedInventoryContainer(removedEvent.Inventory):
                {
                    var itemId = removedEvent.Item.BaseItemId;
                    if (itemId > 0)
                    {
                        yield return itemId;
                    }

                    yield break;
                }
            case InventoryItemChangedArgs changedEvent when IsTrackedInventoryContainer(changedEvent.Inventory):
                {
                    var oldItemId = changedEvent.OldItemState.BaseItemId;
                    if (oldItemId > 0)
                    {
                        yield return oldItemId;
                    }

                    var itemId = changedEvent.Item.BaseItemId;
                    if (itemId > 0 && itemId != oldItemId)
                    {
                        yield return itemId;
                    }

                    yield break;
                }
            default:
                {
                    if (!IsTrackedInventoryContainer(inventoryEvent.Item.ContainerType))
                    {
                        yield break;
                    }

                    var itemId = inventoryEvent.Item.BaseItemId;
                    if (itemId > 0)
                    {
                        yield return itemId;
                    }

                    yield break;
                }
        }
    }

    private void ProcessPendingInventoryChanges()
    {
        bool refreshQueue;
        bool refresh재료;
        lock (_inventoryChangeLock)
        {
            if (!_pendingQueueRefreshFromInventory && !_pending재료RefreshFromInventory)
            {
                return;
            }

            if ((DateTime.Now - _lastGraphAffectingInventoryChange).TotalSeconds < InventoryChangeDebounceSeconds)
            {
                return;
            }

            refreshQueue = _pendingQueueRefreshFromInventory;
            refresh재료 = _pending재료RefreshFromInventory;
            _pendingQueueRefreshFromInventory = false;
            _pending재료RefreshFromInventory = false;
        }

        if (refreshQueue)
        {
            InvalidateQueueCache();
            InvalidateQueuePresentationCaches();
            TriggerQueueRegeneration();
        }

        if (refresh재료)
        {
            InvalidateMaterialCaches();
            Trigger재료Regeneration();
        }
    }

    private void EnsureWatchedInventoryItems()
    {
        var currentHash = Compute목록Hash();
        if (currentHash == _watchedInventoryHash)
        {
            return;
        }

        _watchedInventoryItemIds.Clear();
        _watchedOriginalResultItemIds.Clear();
        _watchedPrecraftResultItemIds.Clear();

        var visited레시피 = new HashSet<uint>();
        foreach (var item in GetPlanning목록().레시피)
        {
            if (item.Options.건너뛰기ping || item.Quantity <= 0)
            {
                continue;
            }

            var recipe = RecipeManager.GetRecipe(item.RecipeId);
            if (recipe == null)
            {
                continue;
            }

            CollectWatchedInventoryItems(recipe.Value, true, visited레시피);
        }

        _watchedInventoryHash = currentHash;
    }

    private void CollectWatchedInventoryItems(Recipe recipe, bool isOriginalRecipe, HashSet<uint> visited레시피)
    {
        var resultItemId = recipe.ItemResult.RowId;
        if (resultItemId > 0)
        {
            _watchedInventoryItemIds.Add(resultItemId);
            if (isOriginalRecipe)
            {
                _watchedOriginalResultItemIds.Add(resultItemId);
            }
            else
            {
                _watchedPrecraftResultItemIds.Add(resultItemId);
            }
        }

        if (!visited레시피.Add(recipe.RowId))
        {
            return;
        }

        foreach (var (itemId, _) in RecipeManager.GetIngredients(recipe))
        {
            if (itemId > 0)
            {
                _watchedInventoryItemIds.Add(itemId);
            }

            var subRecipe = RecipeManager.GetRecipeForItem(itemId);
            if (subRecipe.HasValue)
            {
                CollectWatchedInventoryItems(subRecipe.Value, false, visited레시피);
            }
        }
    }

    private static bool IsTrackedInventoryContainer(GameInventoryType inventoryType)
        => inventoryType is GameInventoryType.Inventory1
            or GameInventoryType.Inventory2
            or GameInventoryType.Inventory3
            or GameInventoryType.Inventory4
            or GameInventoryType.Crystals;

    private const string ConfirmFailedMacrosDialogId = "그래도 제작 시작###gbr_confirm_failed_macros";
    private const string RecipePickerPopupId = "##recipe_picker_menu";
    private const string ArtisanLoadedTooltip = "Artisan 플러그인이 실행 중입니다. Vulcan 제작 시스템을 사용하려면 Artisan을 종료하세요.";
    private static readonly M3PluginRequirement[] AllaganToolsPlugin = [new("InventoryTools", "Allagan Tools")];
    private static readonly Vector4 HueQuickSynth = new(0.30f, 0.90f, 0.90f, 1f);

    private static float QueueRowHeight
        => MathF.Max(ImGui.GetFrameHeight(), M3.FitText(30f, 4f));

    private void DrawQueuePane()
    {
        var planning목록 = GetPlanning목록();
        var activeExecutionPlan = GetActiveExecutionPlan();
        var has레시피 = planning목록.레시피.Count > 0;
        DrawQueueHeader(has레시피);
        if (!has레시피)
        {
            M3Widgets.EmptyState("##queue_empty", "제작할 항목이 없습니다", "오른쪽에서 레시피를 추가해 대기열을 구성하세요.", FontAwesomeIcon.Hammer);
            return;
        }

        var spacing = ImGui.GetStyle().ItemSpacing.Y;
        var footerHeight = M3Widgets.ButtonHeight * 2f + 8f * M3.Scale + spacing * 4f;
        var queueHeight = MathF.Max(ImGui.GetContentRegionAvail().Y - footerHeight, ImGui.GetTextLineHeightWithSpacing() * 3f);
        using (var queue = ImRaii.Child("Queue목록", new Vector2(-1f, queueHeight), false))
        {
            if (queue)
            {
                DrawQueueRows(planning목록, activeExecutionPlan);
            }
        }

        DrawQueueFooter();
    }

    private void DrawQueueHeader(bool has레시피)
    {
        const string title = "제작 대기열";
        const string precraftsLabel = "사전 제작";
        var start = ImGui.GetCursorPos();
        var width = ImGui.GetContentRegionAvail().X;
        float titleHeight;
        using (ImRaii.PushFont(M3.TitleMedium))
        {
            titleHeight = ImGui.CalcTextSize(title).Y;
        }

        var rowHeight = has레시피 ? MathF.Max(titleHeight, M3Widgets.ChipHeight) : titleHeight;
        ImGui.SetCursorPos(new Vector2(start.X, start.Y + (rowHeight - titleHeight) * 0.5f));
        using (ImRaii.PushFont(M3.TitleMedium))
        {
            ImGui.TextUnformatted(title);
        }

        if (has레시피)
        {
            var chipWidth = M3Widgets.ChipWidth(precraftsLabel, FontAwesomeIcon.LayerGroup);
            ImGui.SetCursorPos(new Vector2(start.X + MathF.Max(0f, width - chipWidth), start.Y + (rowHeight - M3Widgets.ChipHeight) * 0.5f));
            if (M3Widgets.Chip("##queue_show_precrafts", precraftsLabel, _show사전 제작, FontAwesomeIcon.LayerGroup,
                    "최종 아이템 전에 제작할 사전 제작 아이템 표시"))
            {
                _show사전 제작 = !_show사전 제작;
            }
        }

        ImGui.SetCursorPos(new Vector2(start.X, start.Y + rowHeight));
        ImGui.Dummy(new Vector2(0f, M3.Space1));
    }

    private void DrawQueueRows(Crafting목록Definition planning목록, CraftingExecutionPlan? activeExecutionPlan)
    {
        if (_isGeneratingQueue)
        {
            M3Widgets.LinearProgressIndeterminate(new Vector2(0f, 4f * M3.Scale));
            M3Text.Draw("제작 대기열 계산 중...", M3TextStyle.Muted);
            return;
        }

        var displayRows = GetDisplayQueueRows(planning목록, activeExecutionPlan);
        if (displayRows.Count == 0)
        {
            M3Text.Draw("대기열이 비어 있습니다.", M3TextStyle.Muted);
            return;
        }

        _queueIndexWidth = ImGui.CalcTextSize($"{displayRows.Count}.").X;
        var rowHeight = QueueRowHeight;
        var clipper = ImGui.ImGui목록Clipper();
        clipper.Begin(displayRows.Count);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                DrawQueueRow(displayRows[i], planning목록, rowHeight);
            }
        }

        clipper.End();
        clipper.Destroy();
    }

    private void DrawQueueFooter()
    {
        var width = ImGui.GetContentRegionAvail().X;
        M3Widgets.Divider(4f);
        if (IPCSubscriber.IsReady("Artisan"))
        {
            M3Widgets.Button("##queue_start", "Artisan 감지됨", M3ButtonStyle.Filled, FontAwesomeIcon.Ban, width, false, ArtisanLoadedTooltip);
        }
        else
        {
            var (hardFails, warnings) = CountValidationIssues();
            var style = hardFails > 0 ? M3ButtonStyle.Danger : M3ButtonStyle.Filled;
            Vector4? accent = hardFails == 0 && warnings > 0 ? M3.Scheme.Warning : null;
            var tooltip = hardFails > 0
                ? $"{hardFails} macro(s) will fail their craft. Click to confirm and start anyway."
                : warnings > 0
                    ? $"{warnings} macro(s) have warnings."
                    : "부족한 재료를 채집한 다음 대기열을 제작합니다.";
            if (M3Widgets.Button("##queue_start", "채집 및 제작", style, FontAwesomeIcon.Play, width, tooltip: tooltip, accent: accent))
            {
                if (hardFails > 0)
                {
                    M3Dialog.Open(ConfirmFailedMacrosDialogId);
                }
                else
                {
                    OnStartCrafting?.Invoke(_list);
                }
            }

            DrawConfirmFailedMacrosDialog(hardFails);
        }

        var gap = M3.Space1;
        var third = MathF.Floor((width - gap * 2f) / 3f);
        if (ToolButton("##queue_gather_list", "채집 목록", FontAwesomeIcon.Leaf, third, M3ButtonStyle.Outlined,
                "이 목록의 재료로 채집 목록 만들기"))
        {
            var materials = new Dictionary<uint, int>(GetCached재료());
            var gather목록Name = $"{_list.Name}...Auto-Generated";
            CraftingGatherBridge.CreatePersistentGather목록(gather목록Name, materials);
            M3Snackbar.Show($"Made the gather list '{gather목록Name}'.");
        }

        ImGui.SameLine(0, gap);
        var materialsWindow = GatherBuddy.Crafting재료Window;
        var materialsShown = materialsWindow is { IsOpen: true, IsMinimized: false };
        if (ToolButton("##queue_materials", "재료", FontAwesomeIcon.Boxes, third,
                materialsShown ? M3ButtonStyle.Tonal : M3ButtonStyle.Outlined,
                materialsShown ? "재료 창 숨기기" : "이 목록에 필요한 재료 표시")
         && materialsWindow != null)
        {
            if (materialsShown)
            {
                materialsWindow.IsOpen = false;
            }
            else
            {
                materialsWindow.SetEditor(this);
                materialsWindow.OpenAndRestore();
            }
        }

        ImGui.SameLine(0, gap);
        var treeWindow = GatherBuddy.Crafting트리Window;
        var treeShown = treeWindow is { IsOpen: true, IsMinimized: false };
        if (ToolButton("##queue_tree", "트리", FontAwesomeIcon.Sitemap, MathF.Max(1f, width - third * 2f - gap * 2f),
                treeShown ? M3ButtonStyle.Tonal : M3ButtonStyle.Outlined,
                treeShown ? "제작 트리 숨기기" : "레시피의 재료 구성 표시")
         && treeWindow != null)
        {
            if (treeShown)
            {
                treeWindow.IsOpen = false;
            }
            else
            {
                treeWindow.SetEditor(this);
                treeWindow.OpenAndRestore();
            }
        }
    }

    private static bool ToolButton(string id, string label, FontAwesomeIcon icon, float width, M3ButtonStyle style, string tooltip)
    {
        var fits = M3Widgets.ButtonWidth(icon, label) <= width;
        return M3Widgets.Button(id, fits ? label : string.Empty, style, icon, width, tooltip: fits ? tooltip : $"{label}: {tooltip}");
    }

    private void DrawConfirmFailedMacrosDialog(int hardFails)
    {
        if (!ImGui.IsPopupOpen(ConfirmFailedMacrosDialogId))
        {
            return;
        }

        using var dialog = M3Dialog.Begin(ConfirmFailedMacrosDialogId, "그래도 시작할까요?",
            $"{hardFails} macro(s) are predicted to fail their craft, so those items may not be finished.", FontAwesomeIcon.ExclamationTriangle, 380f);
        if (!dialog.IsOpen)
        {
            return;
        }

        if (M3Dialog.Actions(
            [
                new M3DialogAction("취소"),
                new M3DialogAction("그래도 시작", M3ButtonStyle.Danger, FontAwesomeIcon.Play),
            ]) == 1)
        {
            OnStartCrafting?.Invoke(_list);
        }
    }

    private void DrawDetailsPane()
    {
        Draw목록InfoCard();
        DrawQueueOptionsCard();
        DrawConsumablesCard();
        DrawAddRecipeCard();
        DrawRecipe목록Card();
    }

    private static float CardContentWidth()
        => MathF.Max(1f, ImGui.GetContentRegionAvail().X - M3Card.RightInset);

    private void Draw목록InfoCard()
    {
        using var card = M3Card.Begin("##list_info_card", "목록", FontAwesomeIcon.Clipboard목록, M3.AccentFor(0));
        var width = CardContentWidth();
        using var listId = ImRaii.PushId(_list.ID);
        var nameField = Ui.TextField("##listName", "목록 name", ref _editingName, width, 128);
        if (nameField.Changed)
        {
            _nameConflict = false;
        }

        if (nameField.DeactivatedAfterEdit)
        {
            var trimmed = _editingName.Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                _editingName = _list.Name;
            }
            else if (GatherBuddy.Crafting목록Manager.IsNameUnique(trimmed, _list.ID))
            {
                _list.Name = trimmed;
                _editingName = trimmed;
                GatherBuddy.Crafting목록Manager.Save목록(_list);
                GatherBuddy.Log.Debug($"[Crafting목록Editor] Renamed list to '{trimmed}'");
            }
            else
            {
                _nameConflict = true;
            }
        }

        if (_nameConflict)
        {
            M3Text.Draw("같은 이름의 목록이 이미 있습니다.", M3TextStyle.Error);
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
        M3Text.Draw("메모", M3TextStyle.Label);
        Draw메모(width);
        ImGui.Dummy(new Vector2(0f, M3.Space1));

        const string exportLabel = "내보내기 문자열 복사";
        const string teamCraftLabel = "TeamCraft 링크 복사";
        var flow = new M3Flow(M3.Space1, width);
        flow.Next(M3Widgets.ButtonWidth(FontAwesomeIcon.Copy, exportLabel));
        if (M3Widgets.Button("##export목록", exportLabel, M3ButtonStyle.Text, FontAwesomeIcon.Copy,
                tooltip: "Copy GatherBuddy's list export string to the clipboard."))
        {
            VulcanWindow.Copy목록Export(_list);
        }

        flow.Next(M3Widgets.ButtonWidth(FontAwesomeIcon.Link, teamCraftLabel));
        if (M3Widgets.Button("##teamCraftExport", teamCraftLabel, M3ButtonStyle.Text, FontAwesomeIcon.Link,
                tooltip: "Copy a TeamCraft import link built from this list's recipes."))
        {
            VulcanWindow.CopyTeamCraftLink(_list);
        }
    }

    private void Draw메모(float width)
    {
        var s = M3.Scheme;
        var minHeight = VulcanUiScaling.Scaled(60f);
        if (_editingDescActive)
        {
            if (_focusDescNext)
            {
                ImGui.SetKeyboardFocusHere();
                _focusDescNext = false;
            }

            ImGui.InputTextMultiline("##listDesc", ref _editingDescription, 512, new Vector2(width, minHeight));
            if (ImGui.IsItemDeactivated())
            {
                _list.Description = _editingDescription;
                GatherBuddy.Crafting목록Manager.Save목록(_list);
                _editingDescActive = false;
                GatherBuddy.Log.Debug($"[Crafting목록Editor] Updated description for list '{_list.Name}'");
            }

            return;
        }

        var style = ImGui.GetStyle();
        var has메모 = !string.IsNullOrEmpty(_editingDescription);
        var textHeight = has메모
            ? ImGui.CalcTextSize(_editingDescription, false, MathF.Max(1f, width - style.WindowPadding.X * 2f - style.ScrollbarSize)).Y
            : ImGui.GetTextLineHeight();
        var height = Math.Clamp(textHeight + style.WindowPadding.Y * 2f, minHeight, VulcanUiScaling.Scaled(150f));
        using (ImRaii.PushColor(ImGuiCol.ChildBg, M3.Alpha(s.SurfaceContainerHighest, 0.45f))
                   .Push(ImGuiCol.Border, M3.Alpha(s.OutlineVariant, 0.5f)))
        using (ImRaii.PushStyle(ImGuiStyleVar.ChildBorderSize, 1f)
                   .Push(ImGuiStyleVar.ChildRounding, M3.ShapeSmall))
        {
            using var notes = ImRaii.Child("##notesDisplay", new Vector2(width, height), true);
            if (!notes)
            {
                return;
            }

            if (has메모)
            {
                M3Text.Draw(_editingDescription, M3TextStyle.Muted, true);
            }
            else
            {
                M3Text.Draw("클릭하여 메모 추가...", M3TextStyle.Faint);
            }

            if (ImGui.IsWindowHovered())
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.TextInput);
                if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                {
                    _editingDescActive = true;
                    _focusDescNext = true;
                }
            }
        }
    }

    private void DrawQueueOptionsCard()
    {
        using var card = M3Card.Begin("##queue_options_card", "대기열 옵션", FontAwesomeIcon.SlidersH, M3.AccentFor(1));
        var skipIfEnough = _list.건너뛰기IfEnough;
        if (M3Widgets.RowSwitch("충분히 보유한 아이템 건너뛰기##sie", ref skipIfEnough, "Leave out precrafts you already have enough of."))
        {
            _list.건너뛰기IfEnough = skipIfEnough;
            InvalidateQueueCache();
            InvalidateMaterialCaches();
            InvalidatePresentationCaches();
            GatherBuddy.Crafting목록Manager.Save목록(_list);
            TriggerQueueRegeneration();
            RefreshInventoryCounts();
        }

        if (_list.건너뛰기IfEnough)
        {
            using var skipOptions = M3SubGroup.Begin();
            var skipFinalIfEnough = _list.건너뛰기FinalIfEnough;
            if (M3Widgets.RowSwitch("최종 제작 포함##sife", ref skipFinalIfEnough,
                    "Also reduce final crafts based on how many you already have. Useful for resuming an interrupted list."))
            {
                _list.건너뛰기FinalIfEnough = skipFinalIfEnough;
                InvalidateQueueCache();
                InvalidatePresentationCaches();
                GatherBuddy.Crafting목록Manager.Save목록(_list);
                TriggerQueueRegeneration();
            }
        }

        var quickSynthAll = _list.QuickSynthAll;
        if (M3Widgets.RowSwitch("모두 간이 제작##qsa", ref quickSynthAll, "Force quick synthesis on eligible items in this list."))
        {
            _list.QuickSynthAll = quickSynthAll;
            Save목록AndRefresh(true);
        }

        if (_list.QuickSynthAll)
        {
            using var quickSynthOptions = M3SubGroup.Begin();
            var quickSynthAllPreferNQ = _list.QuickSynthAllPreferNQ;
            if (M3Widgets.RowSwitch("일반 품질 우선##qsapnq", ref quickSynthAllPreferNQ,
                    "Turn on quick synthesis' 'Synthesize NQ items only' option for these crafts."))
            {
                _list.QuickSynthAllPreferNQ = quickSynthAllPreferNQ;
                Save목록AndRefresh(true);
            }

            var quickSynthAll사전 제작Only = _list.QuickSynthAll사전 제작Only;
            if (M3Widgets.RowSwitch("사전 제작 only##qsapo", ref quickSynthAll사전 제작Only,
                    "Apply Quick synth all and Prefer NQ only to generated precrafts, leaving the final items unchanged."))
            {
                _list.QuickSynthAll사전 제작Only = quickSynthAll사전 제작Only;
                Save목록AndRefresh(true);
            }
        }

        var allagan활성화d = AllaganTools.활성화d;
        var retainerRestock = _list.RetainerRestock;
        if (M3Widgets.RowPluginSwitch("집사에서 재료 보충##rrr", ref retainerRestock, AllaganToolsPlugin,
                allagan활성화d
                    ? "Withdraw needed materials from retainers before generating the gather list. Respects HQ/NQ preferences."
                    : "Allagan Tools를 설치하고 활성화해야 합니다.",
                enabled: allagan활성화d))
        {
            _list.RetainerRestock = retainerRestock;
            Save목록AndRefresh(true);
        }
    }

    private void Save목록AndRefresh(bool regenerate재료)
    {
        GatherBuddy.Crafting목록Manager.Save목록(_list);
        InvalidateQueueCache();
        InvalidateMaterialCaches();
        InvalidatePresentationCaches();
        TriggerQueueRegeneration();
        if (regenerate재료)
        {
            Trigger재료Regeneration();
        }
    }

    private void DrawConsumablesCard()
    {
        using var card = M3Card.Begin("##consumables_card", "소모품 및 매크로", FontAwesomeIcon.Flask, M3.AccentFor(2));
        var consumables = _list.Consumables;
        var hasAny = false;
        if (consumables.음식ItemId.HasValue)
        {
            M3Widgets.RowValue("음식", GetItemLabel(consumables.음식ItemId.Value, consumables.음식HQ));
            hasAny = true;
        }

        if (consumables.약품ItemId.HasValue)
        {
            M3Widgets.RowValue("약품", GetItemLabel(consumables.약품ItemId.Value, consumables.약품HQ));
            hasAny = true;
        }

        if (consumables.수첩ItemId.HasValue)
        {
            M3Widgets.RowValue("수첩", GetItemLabel(consumables.수첩ItemId.Value, false));
            hasAny = true;
        }

        if (consumables.Squadron수첩ItemId.HasValue)
        {
            M3Widgets.RowValue("소대 수첩", GetItemLabel(consumables.Squadron수첩ItemId.Value, false));
            hasAny = true;
        }

        if (_list.UseAllHQ)
        {
            M3Widgets.RowValue("고품질 재료", "모두 고품질");
            hasAny = true;
        }

        if (!hasAny)
        {
            M3Text.Draw("설정되지 않음", M3TextStyle.Muted);
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
        if (M3Widgets.Button("##editConsumables", "소모품 및 매크로 편집", M3ButtonStyle.Tonal, FontAwesomeIcon.Pen))
        {
            _consumablesPopup.Open목록Defaults(_list);
        }
    }

    private void DrawAddRecipeCard()
    {
        using var card = M3Card.Begin("##add_recipe_card", "레시피 추가", FontAwesomeIcon.Plus, M3.AccentFor(0));
        Ensure레시피Loaded();
        DrawRecipePicker(CardContentWidth());
        ImGui.Dummy(new Vector2(0f, M3.Space1));

        var searchQtyWidth = MathF.Ceiling(Ui.ActiveNumberFieldWidth(
            ref _activeSearchQuantityInputId,
            M3Widgets.NumberFieldWidth(_searchQuantity.ToString(CultureInfo.InvariantCulture), true),
            true));
        var prevSearchActiveId = ImGuiP.GetActiveID();
        M3Widgets.NumberField("##quantity", ref _searchQuantity, searchQtyWidth, 1, 1);
        Ui.TrackActiveInput(ref _activeSearchQuantityInputId, prevSearchActiveId);
        M3Tooltip.Hovered("How many times to craft it");
        ImGui.SameLine(0, M3.Space2);

        var canAdd = _selectedRecipe != null;
        var tooltip = canAdd
            ? $"Add {_recipeLabels.GetValueOrDefault(_selectedRecipe!.Value.RowId, "it")} x{_searchQuantity} to the list"
            : "먼저 레시피를 선택하세요";
        var clicked = M3Widgets.Button("##addRecipeBtn", "목록에 추가", M3ButtonStyle.Filled, FontAwesomeIcon.Plus, enabled: canAdd, tooltip: tooltip);
        if (!clicked && canAdd && ImGui.IsItemHovered() && ImGui.IsMouseReleased(ImGuiMouseButton.Left))
        {
            clicked = true;
        }

        if (!clicked || _selectedRecipe == null)
        {
            return;
        }

        _list.AddRecipe(_selectedRecipe.Value.RowId, _searchQuantity);
        GatherBuddy.Crafting목록Manager.Save목록(_list);
        RaphaelAssessmentService.QueueWarmupForAdded목록Recipe(_selectedRecipe.Value.RowId, _list);
        InvalidateQueueCache();
        InvalidateMaterialCaches();
        InvalidatePresentationCaches();
        TriggerQueueRegeneration();
        _selectedRecipe = null;
        _searchQuantity = 1;
    }

    private void DrawRecipePicker(float width)
    {
        var scale = M3.Scale;
        var open = ImGui.IsPopupOpen(RecipePickerPopupId);
        var selected = _selectedRecipe;
        var label = selected.HasValue
            ? _recipeLabels.GetValueOrDefault(selected.Value.RowId, "레시피 선택")
            : "추가할 레시피 검색";
        var icon = selected.HasValue ? M3ActionIcon.GameIcon(selected.Value.ItemResult.Value.Icon) : null;
        if (M3Widgets.PickerField("##recipe_picker_field", label, width, open, !selected.HasValue, icon))
        {
            ImGui.OpenPopup(RecipePickerPopupId);
        }

        var fieldMin = ImGui.GetItemRectMin();
        var fieldMax = ImGui.GetItemRectMax();
        ImGui.SetNextWindowPos(new Vector2(fieldMin.X, fieldMax.Y + 4f * scale), ImGuiCond.Appearing);
        ImGui.SetNextWindowSizeConstraints(new Vector2(width, 0f), new Vector2(width, 440f * scale));
        using var menu = M3Menu.Begin(RecipePickerPopupId);
        if (!menu.IsOpen)
        {
            return;
        }

        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
        }

        M3Widgets.SearchField("##recipe_search", "이름, 직업 또는 레벨로 검색", ref _lastComboFilter, ImGui.GetContentRegionAvail().X);
        UpdateRecipeFilter();
        ImGui.Dummy(new Vector2(0f, M3.Space1));
        if (_keywordFiltered레시피.Count == 0)
        {
            M3Text.Draw("일치하는 레시피가 없습니다.", M3TextStyle.Muted);
            return;
        }

        var rowHeight = M3Widgets.MenuItemHeight;
        var listHeight = MathF.Min(_keywordFiltered레시피.Count * rowHeight, 360f * scale);
        using var list = ImRaii.Child("##recipe_results", new Vector2(0f, listHeight), false);
        if (!list)
        {
            return;
        }

        var clipper = ImGui.ImGui목록Clipper();
        clipper.Begin(_keywordFiltered레시피.Count, rowHeight);
        while (clipper.Step())
        {
            for (var row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
            {
                var recipe = _keywordFiltered레시피[row];
                var rowId = recipe.RowId;
                if (M3Widgets.MenuItem($"##recipe_{rowId}", _recipeNames.GetValueOrDefault(rowId, string.Empty), selected?.RowId == rowId,
                        shortcut: _recipeDetails.GetValueOrDefault(rowId), texture: M3ActionIcon.GameIcon(recipe.ItemResult.Value.Icon)))
                {
                    _selectedRecipe = recipe;
                    ImGui.CloseCurrentPopup();
                }
            }
        }

        clipper.End();
        clipper.Destroy();
    }

    private void UpdateRecipeFilter()
    {
        if (_appliedRecipeFilter == _lastComboFilter)
        {
            return;
        }

        _appliedRecipeFilter = _lastComboFilter;
        _keywordFiltered레시피.Clear();
        var keywords = _lastComboFilter.Split(' ', StringSplitOptions.제거EmptyEntries);
        foreach (var recipe in _all레시피)
        {
            var label = _recipeLabels.GetValueOrDefault(recipe.RowId, string.Empty);
            var matches = true;
            foreach (var keyword in keywords)
            {
                if (!label.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                {
                    matches = false;
                    break;
                }
            }

            if (matches)
            {
                _keywordFiltered레시피.Add(recipe);
            }
        }
    }

    private void Ensure레시피Loaded()
    {
        if (_recipesLoaded)
        {
            return;
        }

        var recipeSheet = Dalamud.GameData.GetExcelSheet<Recipe>();
        if (recipeSheet == null)
        {
            return;
        }

        _all레시피.Clear();
        foreach (var recipe in recipeSheet)
        {
            try
            {
                if (recipe.ItemResult.RowId == 0 || recipe.Number == 0)
                {
                    continue;
                }

                if (!_recipeLabels.ContainsKey(recipe.RowId))
                {
                    var name = recipe.ItemResult.Value.Name.ExtractText();
                    var detail = $"{GetCraftingJobName(recipe.CraftType.RowId)} {recipe.RecipeLevelTable.Value.ClassJobLevel}";
                    _recipeNames[recipe.RowId] = name;
                    _recipeDetails[recipe.RowId] = detail;
                    _recipeLabels[recipe.RowId] = $"{name} ({detail})";
                }

                _all레시피.Add(recipe);
            }
            catch
            {
            }
        }

        _all레시피.Sort((a, b) =>
        {
            var levelCmp = b.RecipeLevelTable.Value.ClassJobLevel.CompareTo(a.RecipeLevelTable.Value.ClassJobLevel);
            if (levelCmp != 0)
            {
                return levelCmp;
            }

            return _recipeNames.GetValueOrDefault(a.RowId, string.Empty).CompareTo(_recipeNames.GetValueOrDefault(b.RowId, string.Empty));
        });

        _recipesLoaded = true;
        _appliedRecipeFilter = null;
    }

    private void DrawRecipe목록Card()
    {
        var count = _list.레시피.Count;
        using var card = M3Card.Begin("##recipe_list_card", "레시피", FontAwesomeIcon.목록Ul, M3.AccentFor(1),
            subtitle: count > 1 ? "Click to select. Hold Ctrl or Shift to select more. Right-click a recipe for its settings." : null);
        if (count == 0)
        {
            M3Text.Draw("레시피가 없습니다. 위에서 추가하세요.", M3TextStyle.Muted);
            return;
        }

        var indicesTo제거 = new 목록<int>();
        if (_selectedRecipeIndices.Count > 1)
        {
            DrawRecipeBulkActions(indicesTo제거);
        }

        var recipeRows = GetRecipeDisplayRows();
        var quantityWidth = M3Widgets.NumberFieldWidth(true);
        for (var i = 0; i < _list.레시피.Count; ++i)
        {
            quantityWidth = MathF.Max(quantityWidth, M3Widgets.NumberFieldWidth(_list.레시피[i].Quantity.ToString(CultureInfo.InvariantCulture), true));
        }

        quantityWidth = MathF.Ceiling(Ui.ActiveNumberFieldWidth(ref _activeRecipeQuantityInputId, quantityWidth, true));

        var clipper = ImGui.ImGui목록Clipper();
        clipper.Begin(recipeRows.Count);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                DrawRecipe목록Row(recipeRows[i], indicesTo제거, quantityWidth);
            }
        }

        clipper.End();
        clipper.Destroy();

        if (indicesTo제거.Count == 0)
        {
            return;
        }

        indicesTo제거.Sort();
        var last제거d = -1;
        for (var i = indicesTo제거.Count - 1; i >= 0; --i)
        {
            var idx = indicesTo제거[i];
            if (idx == last제거d || idx < 0 || idx >= _list.레시피.Count)
            {
                continue;
            }

            _list.레시피.제거At(idx);
            last제거d = idx;
        }

        _selectedRecipeIndices.Clear();
        _lastClickedRecipeIndex = -1;
        Save목록AndRefresh(false);
    }

    private void DrawRecipeBulkActions(목록<int> indicesTo제거)
    {
        var selectionCount = _selectedRecipeIndices.Count;
        Ui.RowText($"{selectionCount} selected", M3Widgets.ButtonHeight, M3TextStyle.Muted);
        ImGui.SameLine(0, M3.Space2);
        if (M3Widgets.Button("##skipSelected", "건너뛰기", M3ButtonStyle.Text, FontAwesomeIcon.Ban,
                tooltip: $"Mark all {selectionCount} selected recipes as skipped."))
        {
            BulkSet건너뛰기ping(true);
        }

        ImGui.SameLine(0, M3.Space1);
        if (M3Widgets.Button("##enableSelected", "활성화", M3ButtonStyle.Text, FontAwesomeIcon.Check,
                tooltip: $"Re-enable all {selectionCount} selected recipes."))
        {
            BulkSet건너뛰기ping(false);
        }

        ImGui.SameLine(0, M3.Space1);
        if (M3Widgets.Button("##removeSelected", "제거", M3ButtonStyle.Text, FontAwesomeIcon.Trash,
                tooltip: $"제거 the {selectionCount} selected recipes from this list.", accent: M3.Scheme.Error))
        {
            indicesTo제거.AddRange(_selectedRecipeIndices);
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
    }

    private 목록<QueueDisplayRow> GetDisplayQueueRows(Crafting목록Definition planning목록, CraftingExecutionPlan? activeExecutionPlan)
    {
        EnsureQueueDisplayRows(planning목록, activeExecutionPlan);
        return _show사전 제작
            ? (_cachedQueueDisplayRows ?? [])
            : (_cachedOriginalQueueDisplayRows ?? []);
    }

    private void EnsureQueueDisplayRows(Crafting목록Definition planning목록, CraftingExecutionPlan? activeExecutionPlan)
    {
        var queueCache = GetQueueCache();
        if (queueCache == null)
        {
            return;
        }

        var currentHash = Compute목록Hash();
        if (_cachedQueueDisplayRowsValid && _cachedQueueDisplayRowsHash == currentHash
         && _cachedQueueDisplayRows != null && _cachedOriginalQueueDisplayRows != null)
        {
            return;
        }

        try
        {
            var sortedQueue = queueCache.SortedQueue;
            _cachedQueueDisplayRows = BuildQueueDisplayRows(sortedQueue, planning목록);
            var originalQueue = activeExecutionPlan != null
                ? activeExecutionPlan.Original레시피View
                : BuildOriginalQueue(sortedQueue);
            _cachedOriginalQueueDisplayRows = BuildQueueDisplayRows(originalQueue, planning목록);
            _cachedQueueDisplayRowsHash = currentHash;
            _cachedQueueDisplayRowsValid = true;
            _cachedValidationIssueCountsHash = string.Empty;
            _cachedValidationIssueCountsValid = false;
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Error($"[Crafting목록Editor] Failed to rebuild queue display cache for list '{_list.Name}': {ex.Message}");
            _cachedQueueDisplayRows = [];
            _cachedOriginalQueueDisplayRows = [];
            _cachedQueueDisplayRowsHash = currentHash;
            _cachedQueueDisplayRowsValid = true;
            _cachedValidationIssueCountsHash = string.Empty;
            _cachedValidationIssueCountsValid = false;
        }
    }

    private static 목록<Crafting목록Item> BuildOriginalQueue(목록<Crafting목록Item> sortedQueue)
    {
        var originalQueue = new 목록<Crafting목록Item>();
        foreach (var queueItem in sortedQueue)
        {
            if (queueItem.IsOriginalRecipe)
            {
                originalQueue.Add(new Crafting목록Item(queueItem.RecipeId, queueItem.Quantity)
                {
                    IsOriginalRecipe = true,
                });
            }
        }

        return originalQueue;
    }

    private Crafting목록Item? Find목록Item(uint recipeId)
    {
        foreach (var recipeItem in _list.레시피)
        {
            if (recipeItem.RecipeId == recipeId)
            {
                return recipeItem;
            }
        }

        return null;
    }

    private 목록<QueueDisplayRow> BuildQueueDisplayRows(IReadOnly목록<Crafting목록Item> sourceQueue, Crafting목록Definition planning목록)
    {
        var rows = new 목록<QueueDisplayRow>(sourceQueue.Count);
        for (var i = 0; i < sourceQueue.Count; i++)
        {
            var queueItem = sourceQueue[i];
            var recipeData = RecipeManager.GetRecipe(queueItem.RecipeId);
            if (recipeData == null)
            {
                continue;
            }

            var itemName = recipeData.Value.ItemResult.Value.Name.ExtractText();
            var recipeOptions = planning목록.GetRecipeOptions(queueItem.RecipeId, queueItem.IsOriginalRecipe);
            var effectiveQuickSynth = recipeOptions.NQOnly || planning목록.ShouldForceQuickSynth(recipeData.Value, queueItem.IsOriginalRecipe);
            var forceQuickSynth = planning목록.ShouldForceQuickSynth(recipeData.Value, queueItem.IsOriginalRecipe);
            var forcePreferNQNoQuickSynth = !recipeData.Value.CanQuickSynth && planning목록.ShouldForcePreferNQ(queueItem.IsOriginalRecipe);
            var queueItemCraft설정 = GetEffectiveCraft설정(queueItem.RecipeId, queueItem.IsOriginalRecipe);
            var hasExecutionContext = CraftingContextResolver.TryResolve목록ExecutionContext(
                planning목록,
                queueItem.RecipeId,
                queueItem.IsOriginalRecipe,
                out var executionContext);
            var usesQuickSynth = hasExecutionContext
                ? executionContext.UseQuickSynthesis
                : WillUseQuickSynth(recipeData.Value, queueItem.RecipeId, queueItem.IsOriginalRecipe);
            var validation = usesQuickSynth
                ? null
                : MacroValidator.GetOrCompute(queueItem.RecipeId,
                    ResolveEffectiveMacroId(queueItemCraft설정, !queueItem.IsOriginalRecipe),
                    queueItemCraft설정,
                    planning목록.Consumables);
            RaphaelAssessment? raphaelAssessment = null;
            if (hasExecutionContext
             && CraftingContextResolver.UsesRaphaelSolver(executionContext))
            {
                RaphaelAssessmentService.TryAssess목록QueueItem(queueItem.RecipeId, queueItem.IsOriginalRecipe, planning목록, out var resolvedAssessment);
                raphaelAssessment = resolvedAssessment;
            }
            rows.Add(new QueueDisplayRow
            {
                QueueIndex = i,
                Quantity = queueItem.Quantity,
                IsOriginalRecipe = queueItem.IsOriginalRecipe,
                Recipe = recipeData.Value,
                ItemName = itemName,
                IndexText = $"{i + 1}.",
                QuantityText = $" ×{queueItem.Quantity}",
                EffectiveQuickSynth = effectiveQuickSynth,
                ForceQuickSynth = forceQuickSynth,
                ForcePreferNQ = forcePreferNQNoQuickSynth,
                Validation = validation,
                RaphaelAssessment = raphaelAssessment,
            });
        }

        return rows;
    }

    private void DrawQueueRow(QueueDisplayRow row, Crafting목록Definition planning목록, float rowHeight)
    {
        var s = M3.Scheme;
        var willBe건너뛰기ped = planning목록.건너뛰기IfEnough
            && (!row.IsOriginalRecipe
                ? WillBe건너뛰기pedDueToInventory(row.Recipe)
                : planning목록.건너뛰기FinalIfEnough && row.Quantity == 0);

        using var id = ImRaii.PushId(row.QueueIndex);
        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        if (ImGui.InvisibleButton("##queue_row", new Vector2(width, rowHeight)))
        {
            _selectedQueueIndex = row.QueueIndex;
        }

        var hovered = ImGui.IsItemHovered();
        var held = ImGui.IsItemActive();
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var draw목록 = ImGui.GetWindowDraw목록();
        DrawQueueRowMenu(row, planning목록);

        if (_selectedQueueIndex == row.QueueIndex)
        {
            draw목록.AddRectFilled(min, max, M3.U32(s.SecondaryContainer, 0.9f), M3.ShapeSmall);
        }

        if (hovered || held)
        {
            draw목록.AddRectFilled(min, max, M3.U32(s.OnSurface, held ? M3.StatePressed : M3.StateHover), M3.ShapeSmall);
        }

        _rowTags.Clear();
        if (row.EffectiveQuickSynth)
        {
            _rowTags.Add(new RowTag("QS", M3.CustomColor(HueQuickSynth).Color, "간이 제작"));
        }
        else if (row.ForcePreferNQ)
        {
            _rowTags.Add(new RowTag("NQ", s.OnSurfaceVariant, "Prefer NQ: crafted from NQ ingredients"));
        }

        if (willBe건너뛰기ped)
        {
            _rowTags.Add(new RowTag("건너뛰기ped", s.Error, "건너뛰기ped: you already have enough"));
        }

        var nameColor = willBe건너뛰기ped ? s.Error : row.IsOriginalRecipe ? s.OnSurface : s.OnSurfaceVariant;
        var tooltip = DrawRowContent(draw목록, min, max, hovered, row.RaphaelAssessment, row.Validation, row.IndexText, _queueIndexWidth,
            row.ItemName, row.QuantityText, nameColor, false, row.Recipe);
        if (tooltip != null)
        {
            M3Tooltip.Show(tooltip);
        }
    }

    private void DrawQueueRowMenu(QueueDisplayRow row, Crafting목록Definition planning목록)
    {
        using var menu = M3Menu.BeginContext("##queue_menu");
        if (!menu.IsOpen)
        {
            return;
        }

        if (M3Menu.Item("##queue_settings", "제작 설정...", FontAwesomeIcon.Cog))
        {
            if (row.IsOriginalRecipe)
            {
                var listItem = Find목록Item(row.Recipe.RowId);
                if (listItem != null)
                {
                    _craft설정Popup.OpenFor목록Item(listItem, _list, row.ItemName);
                }
            }
            else
            {
                _craft설정Popup.OpenForPrecraft(row.Recipe.RowId, row.ItemName, _list);
            }
        }

        var resultItemId = row.Recipe.ItemResult.RowId;
        var alt레시피 = RecipeManager.Get레시피ForItem(resultItemId);
        if (alt레시피.Count > 1)
        {
            var picked = false;
            using (var jobs = M3Menu.BeginSub("##queue_change_job", "직업 변경", FontAwesomeIcon.ExchangeAlt))
            {
                if (jobs.IsOpen)
                {
                    picked = row.IsOriginalRecipe
                        ? DrawFinalJobChoices(row.Recipe.RowId, alt레시피)
                        : DrawPrecraftJobChoices(resultItemId, alt레시피);
                }
            }

            if (picked)
            {
                M3Menu.Close();
            }
        }

        M3Menu.Divider();
        if (row.Recipe.CanQuickSynth)
        {
            var recipeOptions = planning목록.GetRecipeOptions(row.Recipe.RowId, row.IsOriginalRecipe);
            if (M3Menu.Item("##queue_quick_synth", "간이 제작", FontAwesomeIcon.FastForward, !row.ForceQuickSynth, row.EffectiveQuickSynth,
                    tooltip: row.ForceQuickSynth
                        ? "Forced on by Quick Synth All for this recipe. Disable the list-level override to edit the per-item quick synth setting."
                        : "Use quick synthesis for this recipe (NQ only)"))
            {
                _list.SetRecipeQuickSynth(row.Recipe.RowId, !recipeOptions.NQOnly, row.IsOriginalRecipe);
                Save목록AndRefresh(true);
            }
        }
        else
        {
            M3Menu.Item("##queue_quick_synth", "간이 제작 unavailable", FontAwesomeIcon.FastForward, false,
                tooltip: "Recipe must be unlocked and previously crafted to use Quick Synthesis");
        }
    }

    private bool DrawFinalJobChoices(uint currentRecipeId, IReadOnly목록<Recipe> alt레시피)
    {
        var picked = false;
        foreach (var alt in alt레시피)
        {
            var isCurrent = alt.RowId == currentRecipeId;
            if (!M3Menu.Item($"##job_{alt.RowId}", GetCraftingJobName(alt.CraftType.RowId), selected: isCurrent))
            {
                continue;
            }

            picked = true;
            if (isCurrent)
            {
                continue;
            }

            var listItem = Find목록Item(currentRecipeId);
            if (listItem != null)
            {
                listItem.RecipeId = alt.RowId;
                Save목록AndRefresh(true);
            }
        }

        return picked;
    }

    private bool DrawPrecraftJobChoices(uint resultItemId, IReadOnly목록<Recipe> alt레시피)
    {
        var picked = false;
        var activeRecipeId = _list.PrecraftRecipeOverrides.TryGetValue(resultItemId, out var overrideRecipeId)
            ? overrideRecipeId
            : alt레시피[0].RowId;
        foreach (var alt in alt레시피)
        {
            var isCurrent = alt.RowId == activeRecipeId;
            if (!M3Menu.Item($"##job_{alt.RowId}", GetCraftingJobName(alt.CraftType.RowId), selected: isCurrent))
            {
                continue;
            }

            picked = true;
            if (!isCurrent)
            {
                _list.PrecraftRecipeOverrides[resultItemId] = alt.RowId;
                Save목록AndRefresh(true);
            }
        }

        if (_list.PrecraftRecipeOverrides.ContainsKey(resultItemId))
        {
            M3Menu.Divider();
            if (M3Menu.Item("##job_reset", "기본값으로 초기화", FontAwesomeIcon.Undo))
            {
                picked = true;
                _list.PrecraftRecipeOverrides.제거(resultItemId);
                Save목록AndRefresh(true);
            }
        }

        return picked;
    }

    private 목록<RecipeDisplayRow> GetRecipeDisplayRows()
    {
        if (_cachedRecipeDisplayRowsValid && _cachedRecipeDisplayRows != null)
        {
            return _cachedRecipeDisplayRows;
        }

        try
        {
            _cachedRecipeDisplayRows = BuildRecipeDisplayRows();
            _cachedRecipeDisplayRowsValid = true;
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Error($"[Crafting목록Editor] Failed to rebuild recipe display cache for list '{_list.Name}': {ex.Message}");
            _cachedRecipeDisplayRows = [];
            _cachedRecipeDisplayRowsValid = true;
        }

        return _cachedRecipeDisplayRows;
    }

    private 목록<RecipeDisplayRow> BuildRecipeDisplayRows()
    {
        var planning목록 = GetPlanning목록();
        var rows = new 목록<RecipeDisplayRow>(_list.레시피.Count);
        for (var i = 0; i < _list.레시피.Count; i++)
        {
            var item = _list.레시피[i];
            var recipe = RecipeManager.GetRecipe(item.RecipeId);
            if (recipe == null)
            {
                continue;
            }

            var itemName = recipe.Value.ItemResult.Value.Name.ExtractText();
            var effectiveCraft설정 = GetEffectiveCraft설정(item.RecipeId, true);
            var effectiveQuickSynth = IsEffectivelyQuickSynth(recipe.Value, item.RecipeId, true);
            var forcePreferNQNoQuickSynth = !recipe.Value.CanQuickSynth && planning목록.ShouldForcePreferNQ(true);
            var hasExecutionContext = CraftingContextResolver.TryResolve목록ExecutionContext(
                planning목록,
                item,
                out var executionContext);
            var usesQuickSynth = hasExecutionContext
                ? executionContext.UseQuickSynthesis
                : WillUseQuickSynth(recipe.Value, item.RecipeId, true);
            var validation = usesQuickSynth
                ? null
                : MacroValidator.GetOrCompute(item.RecipeId,
                    ResolveEffectiveMacroId(effectiveCraft설정, false),
                    effectiveCraft설정,
                    planning목록.Consumables);
            RaphaelAssessment? raphaelAssessment = null;
            if (hasExecutionContext
             && CraftingContextResolver.UsesRaphaelSolver(executionContext)
             && RaphaelAssessmentService.TryAssess목록Recipe(item.RecipeId, planning목록, effectiveCraft설정, out var resolvedAssessment))
            {
                raphaelAssessment = resolvedAssessment;
            }

            rows.Add(new RecipeDisplayRow
            {
                목록Index = i,
                Recipe = recipe.Value,
                ItemName = itemName,
                EffectiveQuickSynth = effectiveQuickSynth,
                ForcePreferNQ = forcePreferNQNoQuickSynth,
                HasCustom설정 = item.Craft설정?.HasAny설정() == true,
                HasIngredientPreferences = effectiveCraft설정?.IngredientPreferences.Count > 0,
                Validation = validation,
                RaphaelAssessment = raphaelAssessment,
            });
        }

        return rows;
    }

    private void DrawRecipe목록Row(RecipeDisplayRow row, 목록<int> indicesTo제거, float quantityWidth)
    {
        if (row.목록Index >= _list.레시피.Count)
        {
            return;
        }

        var s = M3.Scheme;
        var scale = M3.Scale;
        var item = _list.레시피[row.목록Index];
        using var id = ImRaii.PushId(row.목록Index);

        var rowHeight = M3Widgets.NumberFieldHeight;
        var buttonSize = MathF.Min(M3Widgets.IconButtonSize, rowHeight);
        var gap = M3.Space1;
        var rowWidth = CardContentWidth();
        var labelWidth = MathF.Max(60f * scale, rowWidth - quantityWidth - buttonSize * 2f - gap * 2f);
        var top = ImGui.GetCursorScreenPos();

        if (ImGui.InvisibleButton("##recipe_row", new Vector2(labelWidth, rowHeight)))
        {
            SelectRecipeRow(row.목록Index);
        }

        var hovered = ImGui.IsItemHovered();
        var held = ImGui.IsItemActive();
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var draw목록 = ImGui.GetWindowDraw목록();
        DrawRecipeRowMenu(row, item);

        if (_selectedRecipeIndices.Contains(row.목록Index))
        {
            draw목록.AddRectFilled(min, max, M3.U32(s.SecondaryContainer, 0.9f), M3.ShapeSmall);
        }

        if (hovered || held)
        {
            draw목록.AddRectFilled(min, max, M3.U32(s.OnSurface, held ? M3.StatePressed : M3.StateHover), M3.ShapeSmall);
        }

        var skipping = item.Options.건너뛰기ping;
        _rowTags.Clear();
        if (row.EffectiveQuickSynth)
        {
            _rowTags.Add(new RowTag("QS", M3.CustomColor(HueQuickSynth).Color, "간이 제작"));
        }
        else if (row.ForcePreferNQ)
        {
            _rowTags.Add(new RowTag("NQ", s.OnSurfaceVariant, "Prefer NQ: crafted from NQ ingredients"));
        }

        if (row.HasCustom설정)
        {
            _rowTags.Add(new RowTag("설정", s.Primary, "Has its own craft settings. Right-click for Craft settings."));
        }

        if (row.HasIngredientPreferences)
        {
            _rowTags.Add(new RowTag("HQ", s.Tertiary, "Uses HQ ingredient preferences"));
        }

        if (skipping)
        {
            _rowTags.Add(new RowTag("건너뛰기ped", s.Error, "건너뛰기ped in the queue"));
        }

        var nameColor = skipping ? M3.Alpha(s.OnSurfaceVariant, 0.7f) : s.OnSurface;
        var tooltip = DrawRowContent(draw목록, min, max, hovered, row.RaphaelAssessment, row.Validation, null, 0f, row.ItemName, null, nameColor,
            skipping, row.Recipe);
        if (tooltip != null)
        {
            M3Tooltip.Show(tooltip);
        }

        ImGui.SetCursorScreenPos(new Vector2(min.X + labelWidth + gap, top.Y));
        var io = ImGui.GetIO();
        var quantity = item.Quantity;
        var step = io.KeyShift ? 100 : io.KeyCtrl ? 10 : 1;
        var prevActiveId = ImGuiP.GetActiveID();
        if (M3Widgets.NumberField("##qty", ref quantity, quantityWidth, step, 1))
        {
            quantity = Math.Max(1, quantity);
            if (quantity != item.Quantity)
            {
                _list.UpdateRecipeQuantity(item.RecipeId, quantity);
                Save목록AndRefresh(false);
            }
        }

        Ui.TrackActiveInput(ref _activeRecipeQuantityInputId, prevActiveId);

        M3Tooltip.Hovered("Click - or + to change it by 1.\nHold Ctrl for 10, Shift for 100.");

        ImGui.SameLine(0, gap);
        ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, top.Y + (rowHeight - buttonSize) * 0.5f));
        if (M3Widgets.IconButton("##skip", skipping ? FontAwesomeIcon.Check : FontAwesomeIcon.Ban,
                skipping ? "Re-enable this recipe in the queue." : "건너뛰기 this recipe in the queue.", tint: skipping ? s.Primary : null,
                diameter: buttonSize))
        {
            item.Options.건너뛰기ping = !skipping;
            Save목록AndRefresh(false);
        }

        ImGui.SameLine(0, 0);
        ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, top.Y + (rowHeight - buttonSize) * 0.5f));
        if (M3Widgets.IconButton("##remove", FontAwesomeIcon.Trash, "제거 this recipe from the list.", diameter: buttonSize))
        {
            indicesTo제거.Add(row.목록Index);
        }
    }

    private void SelectRecipeRow(int index)
    {
        var io = ImGui.GetIO();
        if (io.KeyShift && _lastClickedRecipeIndex >= 0)
        {
            if (!io.KeyCtrl)
            {
                _selectedRecipeIndices.Clear();
            }

            var min = Math.Min(_lastClickedRecipeIndex, index);
            var max = Math.Max(_lastClickedRecipeIndex, index);
            for (var i = min; i <= max; i++)
            {
                _selectedRecipeIndices.Add(i);
            }
        }
        else if (io.KeyCtrl)
        {
            if (!_selectedRecipeIndices.제거(index))
            {
                _selectedRecipeIndices.Add(index);
            }

            _lastClickedRecipeIndex = index;
        }
        else
        {
            _selectedRecipeIndices.Clear();
            _selectedRecipeIndices.Add(index);
            _lastClickedRecipeIndex = index;
        }
    }

    private void DrawRecipeRowMenu(RecipeDisplayRow row, Crafting목록Item item)
    {
        using var menu = M3Menu.BeginContext("##recipe_menu");
        if (!menu.IsOpen)
        {
            return;
        }

        if (M3Menu.Item("##recipe_settings", "제작 설정...", FontAwesomeIcon.Cog))
        {
            _craft설정Popup.OpenFor목록Item(item, _list, row.ItemName);
        }

        var alt레시피 = RecipeManager.Get레시피ForItem(row.Recipe.ItemResult.RowId);
        if (alt레시피.Count <= 1)
        {
            return;
        }

        var picked = false;
        using (var jobs = M3Menu.BeginSub("##recipe_change_job", "직업 변경", FontAwesomeIcon.ExchangeAlt))
        {
            if (jobs.IsOpen)
            {
                foreach (var alt in alt레시피)
                {
                    var isCurrent = alt.RowId == item.RecipeId;
                    if (!M3Menu.Item($"##job_{alt.RowId}", GetCraftingJobName(alt.CraftType.RowId), selected: isCurrent))
                    {
                        continue;
                    }

                    picked = true;
                    if (!isCurrent)
                    {
                        item.RecipeId = alt.RowId;
                        Save목록AndRefresh(true);
                    }
                }
            }
        }

        if (picked)
        {
            M3Menu.Close();
        }
    }

    private void BulkSet건너뛰기ping(bool skipping)
    {
        var changed = false;
        foreach (var idx in _selectedRecipeIndices)
        {
            if (idx < 0 || idx >= _list.레시피.Count)
            {
                continue;
            }

            var recipe = _list.레시피[idx];
            if (recipe.Options.건너뛰기ping == skipping)
            {
                continue;
            }

            recipe.Options.건너뛰기ping = skipping;
            changed = true;
        }
        if (!changed)
        {
            return;
        }

        GatherBuddy.Crafting목록Manager.Save목록(_list);
        InvalidateQueueCache();
        InvalidateMaterialCaches();
        InvalidatePresentationCaches();
        TriggerQueueRegeneration();
    }

    private readonly record struct RowTag(string Label, Vector4 Tone, string Tooltip);

    private readonly 목록<RowTag> _rowTags = [];

    private static Vector4 ValidationColor(MacroValidationResult validation)
    {
        var s = M3.Scheme;
        if (validation.IsValid)
        {
            return s.Success;
        }

        return validation.Failure is MacroValidationFailure.InsufficientProgress or MacroValidationFailure.ActionUnusable
            ? s.Warning
            : s.Error;
    }

    private static string ValidationTooltip(MacroValidationResult validation)
        => validation.IsValid
            ? $"Macro: PASS\nProgress: {validation.FinalProgress}/{validation.RequiredProgress}\nQuality: {validation.FinalQuality}\nDurability: {validation.FinalDurability}"
            : $"Macro: {validation.Failure} at step {validation.FailedAtStep}\nProgress: {validation.FinalProgress}/{validation.RequiredProgress}";

    private static Vector4 RaphaelColor(RaphaelAssessment assessment)
    {
        var s = M3.Scheme;
        return assessment.State switch
        {
            RaphaelAssessmentState.Ready when assessment.Outcome is RaphaelAssessmentOutcome.FullQuality
                or RaphaelAssessmentOutcome.CollectibleTier3
                or RaphaelAssessmentOutcome.MinimumQualityMet
                or RaphaelAssessmentOutcome.NoQualityRequired
                => s.Success,
            RaphaelAssessmentState.Ready => s.Warning,
            RaphaelAssessmentState.Generating => s.Info,
            RaphaelAssessmentState.Failed => s.Error,
            RaphaelAssessmentState.Unavailable => s.Warning,
            _ => s.OnSurfaceVariant,
        };
    }

    private static string RaphaelTooltip(RaphaelAssessment assessment)
        => $"Raphael: {assessment.Summary}\n{assessment.Details}";

    private string? DrawRowContent(ImDraw목록Ptr draw목록, Vector2 min, Vector2 max, bool hovered, RaphaelAssessment? raphael,
        MacroValidationResult? validation, string? prefix, float prefixWidth, string name, string? quantity, Vector4 nameColor, bool strike, Recipe recipe)
    {
        var s = M3.Scheme;
        var scale = M3.Scale;
        var centerY = (min.Y + max.Y) * 0.5f;
        var lineHeight = ImGui.GetTextLineHeight();
        var textY = centerY - lineHeight * 0.5f;
        var x = min.X + 8f * scale;
        string? tooltip = null;

        if (raphael != null)
        {
            if (M3Draw.StatusDot(draw목록, new Vector2(x + 4f * scale, centerY), RaphaelColor(raphael)) && hovered)
            {
                tooltip = RaphaelTooltip(raphael);
            }

            x += 14f * scale;
        }

        if (validation != null)
        {
            if (M3Draw.StatusDot(draw목록, new Vector2(x + 4f * scale, centerY), ValidationColor(validation)) && hovered)
            {
                tooltip ??= ValidationTooltip(validation);
            }

            x += 14f * scale;
        }

        if (prefix != null)
        {
            draw목록.AddText(new Vector2(x, textY), M3.U32(s.OnSurfaceVariant, 0.75f), prefix);
            x += MathF.Max(prefixWidth, ImGui.CalcTextSize(prefix).X) + 6f * scale;
        }

        var crafter = CraftingRowIcons.GetCrafterIcon(recipe);
        var iconSize = MathF.Min(max.Y - min.Y - 6f * scale, lineHeight + 2f * scale);
        var iconMin = new Vector2(max.X - 8f * scale - iconSize, centerY - iconSize * 0.5f);
        var icon = M3ActionIcon.GameIcon(crafter.IconId);
        if (icon != null)
        {
            M3Draw.Texture(draw목록, icon, iconMin, iconSize);
        }

        if (hovered && tooltip == null && !string.IsNullOrEmpty(crafter.Tooltip) && ImGui.IsMouseHoveringRect(iconMin, iconMin + new Vector2(iconSize)))
        {
            tooltip = crafter.Tooltip;
        }

        var right = iconMin.X - 6f * scale;
        for (var i = _rowTags.Count - 1; i >= 0; i--)
        {
            var tag = _rowTags[i];
            var size = M3Badge.Size(tag.Label);
            var tagMin = new Vector2(right - size.X, centerY - size.Y * 0.5f);
            if (tagMin.X < x + 40f * scale)
            {
                break;
            }

            M3Badge.Paint(draw목록, tagMin, tag.Label, tag.Tone);
            if (hovered && tooltip == null && ImGui.IsMouseHoveringRect(tagMin, tagMin + size))
            {
                tooltip = tag.Tooltip;
            }

            right = tagMin.X - 4f * scale;
        }

        var quantityWidth = string.IsNullOrEmpty(quantity) ? 0f : ImGui.CalcTextSize(quantity).X;
        var shown = M3Navigation.Truncate(name, MathF.Max(8f * scale, right - 4f * scale - x - quantityWidth));
        var nameWidth = ImGui.CalcTextSize(shown).X;
        draw목록.AddText(new Vector2(x, textY), M3.U32(nameColor), shown);
        if (strike)
        {
            draw목록.AddLine(new Vector2(x, centerY), new Vector2(x + nameWidth, centerY), M3.U32(nameColor), MathF.Max(1f, scale));
        }

        if (quantityWidth > 0f)
        {
            draw목록.AddText(new Vector2(x + nameWidth, textY), M3.U32(s.OnSurfaceVariant), quantity);
        }

        if (hovered && tooltip == null && shown != name && ImGui.IsMouseHoveringRect(new Vector2(x, min.Y), new Vector2(x + nameWidth, max.Y)))
        {
            tooltip = name;
        }

        return tooltip;
    }

    private string Compute목록Hash()
    {
        var activeExecutionPlan = GetActiveExecutionPlan();
        var planning목록 = activeExecutionPlan?.PlanningSnapshot ?? _list;
        var hashParts = new 목록<string>
        {
            $"건너뛰기IfEnough:{planning목록.건너뛰기IfEnough}",
            $"건너뛰기FinalIfEnough:{planning목록.건너뛰기FinalIfEnough}",
            $"RetainerRestock:{planning목록.RetainerRestock}"
        };
        foreach (var item in planning목록.레시피)
        {
            hashParts.Add($"{item.RecipeId}:{item.Quantity}:{item.Options.건너뛰기ping}");
        }
        if (activeExecutionPlan != null)
        {
            hashParts.Add($"ExecutionPlanVersion:{activeExecutionPlan.Version}");
        }

        return string.Join("|", hashParts);
    }

    private void InvalidateMaterialCaches()
    {
        Volatile.Write(ref _materialCache, null);
        Interlocked.Increment(ref _materialGenerationVersion);
        Interlocked.Increment(ref _materialCacheVersion);
    }
    private static QueueCacheSnapshot BuildQueueCacheSnapshot(Crafting목록Plan plan, string hash)
        => new()
        {
            Hash = hash,
            SortedQueue = BuildDisplayQueue(plan),
        };

    private static MaterialCacheSnapshot BuildMaterialCacheSnapshot(Crafting목록Definition planning목록, string hash)
        => BuildMaterialCacheSnapshot(
            planning목록.CreatePlan(ShouldUseRetainerCraftablePlanning(planning목록)),
            planning목록,
            hash);

    private static MaterialCacheSnapshot BuildMaterialCacheSnapshot(Crafting목록Plan plan, Crafting목록Definition planning목록, string hash)
    {
        var precraft재료 = BuildCraftPanel재료(plan);
        var displayPlan = BuildDisplayMaterialPlan(planning목록);
        var displayPrecraft재료 = BuildCraftPanel재료(displayPlan, planning목록.레시피);
        return new MaterialCacheSnapshot
        {
            Hash = hash,
            재료 = [with(plan.재료)],
            Precraft재료 = precraft재료,
            IngredientDemands = [with(plan.IngredientDemands)],
            CraftMaterialDemands = BuildCraftPanelDemands(plan, precraft재료),
            Display재료 = [with(displayPlan.재료)],
            DisplayPrecraft재료 = displayPrecraft재료,
            DisplayIngredientDemands = [with(displayPlan.IngredientDemands)],
            DisplayCraftMaterialDemands = BuildCraftPanelDemands(displayPlan, displayPrecraft재료, planning목록.레시피),
        };
    }


    private static Crafting목록Plan BuildDisplayMaterialPlan(Crafting목록Definition planning목록)
        => Crafting목록Planner.Build(planning목록, new Crafting목록PlannerOptions(
            UseRetainerCraftableAvailability: ShouldUseRetainerCraftablePlanning(planning목록),
            ConsumeIntermediateAvailability: true,
            ConsumeFinalAvailability: true));

    private static bool ShouldUseRetainerCraftablePlanning(Crafting목록Definition planning목록)
        => planning목록.건너뛰기IfEnough && planning목록.RetainerRestock && AllaganTools.활성화d;

    private MaterialCacheSnapshot EnsureMaterialCache(string hash)
    {
        if (TryCacheActiveExecutionPlan(hash))
        {
            return GetMaterialCache()!;
        }

        var materialCache = GetMaterialCache();
        if (materialCache != null && materialCache.Hash == hash)
        {
            return materialCache;
        }

        var planningSnapshot = CreatePlanningSnapshot();
        materialCache = BuildMaterialCacheSnapshot(planningSnapshot, hash);
        PublishMaterialCache(materialCache);
        return materialCache;
    }

    private static Dictionary<uint, int> BuildCraftPanel재료(Crafting목록Plan plan, IEnumerable<Crafting목록Item>? finalSource레시피 = null)
    {
        var itemSheet = Dalamud.GameData.GetExcelSheet<Item>();
        var craftPanel재료 = new Dictionary<uint, int>();

        foreach (var (itemId, quantity) in plan.사전 제작)
        {
            if (quantity <= 0)
            {
                continue;
            }

            if (itemSheet != null && itemSheet.TryGetRow(itemId, out var item) && IsEquippableCraftPanelItem(item))
            {
                continue;
            }

            craftPanel재료[itemId] = quantity;
        }

        foreach (var originalRecipe in finalSource레시피 ?? plan.Original레시피)
        {
            if (originalRecipe.Options.건너뛰기ping || originalRecipe.Quantity <= 0)
            {
                continue;
            }

            var recipe = RecipeManager.GetRecipe(originalRecipe.RecipeId);
            if (recipe == null)
            {
                continue;
            }

            var resultItem = recipe.Value.ItemResult.Value;
            if (IsEquippableCraftPanelItem(resultItem))
            {
                continue;
            }

            var resultItemId = resultItem.RowId;
            var finalItemCount = originalRecipe.Quantity * (int)recipe.Value.AmountResult;
            if (craftPanel재료.TryGetValue(resultItemId, out var existingCount))
            {
                craftPanel재료[resultItemId] = existingCount + finalItemCount;
            }
            else
            {
                craftPanel재료[resultItemId] = finalItemCount;
            }
        }

        return craftPanel재료;
    }

    private static bool IsEquippableCraftPanelItem(Item item)
        => item.RowId > 0 && item.EquipSlotCategory.RowId > 0;

    private static Dictionary<uint, IngredientQualityDemand> BuildCraftPanelDemands(Crafting목록Plan plan, Dictionary<uint, int> craftPanel재료, IEnumerable<Crafting목록Item>? finalSource레시피 = null)
    {
        var demands = new Dictionary<uint, IngredientQualityDemand>();
        foreach (var (itemId, demand) in plan.IngredientDemands)
        {
            if (craftPanel재료.ContainsKey(itemId))
            {
                demands.Add(itemId, demand);
            }
        }

        foreach (var originalRecipe in finalSource레시피 ?? plan.Original레시피)
        {
            if (originalRecipe.Options.건너뛰기ping || originalRecipe.Quantity <= 0)
            {
                continue;
            }

            var recipe = RecipeManager.GetRecipe(originalRecipe.RecipeId);
            if (recipe == null)
            {
                continue;
            }

            var resultItemId = recipe.Value.ItemResult.RowId;
            if (!craftPanel재료.ContainsKey(resultItemId))
            {
                continue;
            }

            var finalItemCount = originalRecipe.Quantity * (int)recipe.Value.AmountResult;
            var finalDemand = IngredientQualityDemand.FromPreferNQ(finalItemCount);
            demands[resultItemId] = demands.TryGetValue(resultItemId, out var existing)
                ? existing.Add(finalDemand)
                : finalDemand;
        }

        return demands;
    }

    private void TriggerQueueRegeneration()
    {
        var currentHash = Compute목록Hash();
        var queueCache = GetQueueCache();
        if (queueCache != null && queueCache.Hash == currentHash)
        {
            return;
        }

        var generation = Interlocked.Increment(ref _queueGenerationVersion);

        if (TryCacheActiveExecutionPlan(currentHash))
        {
            _queue취소lationSource?.취소();
            _queue취소lationSource?.Dispose();
            _queue취소lationSource = null;
            _queueGenerationTask = null;
            _isGeneratingQueue = false;
            return;
        }

        var planningSnapshot = CreatePlanningSnapshot();

        _queue취소lationSource?.취소();
        _queue취소lationSource?.Dispose();
        _queue취소lationSource = new 취소lationTokenSource();

        _isGeneratingQueue = true;
        var token = _queue취소lationSource.Token;
        var hash = currentHash;

        _queueGenerationTask = Task.Run(() =>
        {
            try
            {
                if (token.Is취소lationRequested)
                {
                    return;
                }

                var queueCacheSnapshot = BuildQueueCacheSnapshot(
                    planningSnapshot.CreatePlan(ShouldUseRetainerCraftablePlanning(planningSnapshot)),
                    hash);
                TryPublishQueueCache(queueCacheSnapshot, generation, token);
            }
            catch (Exception ex)
            {
                GatherBuddy.Log.Error($"Error generating queue: {ex.Message}");
            }
            finally
            {
                if (generation == Volatile.Read(ref _queueGenerationVersion))
                {
                    _isGeneratingQueue = false;
                }
            }
        }, token);
    }

    internal void Trigger재료Regeneration()
    {
        ProcessPendingInventoryChanges();
        var currentHash = Compute목록Hash();
        var materialCache = GetMaterialCache();
        if (materialCache != null && materialCache.Hash == currentHash)
        {
            return;
        }

        var generation = Interlocked.Increment(ref _materialGenerationVersion);

        if (TryCacheActiveExecutionPlan(currentHash))
        {
            _materials취소lationSource?.취소();
            _materials취소lationSource?.Dispose();
            _materials취소lationSource = null;
            _materialsGenerationTask = null;
            _isGenerating재료 = false;
            return;
        }

        var planningSnapshot = CreatePlanningSnapshot();

        _materials취소lationSource?.취소();
        _materials취소lationSource?.Dispose();
        _materials취소lationSource = new 취소lationTokenSource();

        _isGenerating재료 = true;
        var token = _materials취소lationSource.Token;
        var hash = currentHash;

        _materialsGenerationTask = Task.Run(() =>
        {
            try
            {
                if (token.Is취소lationRequested)
                {
                    return;
                }

                var materialCacheSnapshot = BuildMaterialCacheSnapshot(planningSnapshot, hash);
                TryPublishMaterialCache(materialCacheSnapshot, generation, token);
            }
            catch (Exception ex)
            {
                GatherBuddy.Log.Error($"Error generating materials: {ex.Message}");
            }
            finally
            {
                if (generation == Volatile.Read(ref _materialGenerationVersion))
                {
                    _isGenerating재료 = false;
                }
            }
        }, token);
    }

    private 목록<Crafting목록Item> GetSortedQueue()
    {
        ProcessPendingInventoryChanges();
        var queueCache = GetQueueCache();
        if (queueCache != null)
        {
            return queueCache.SortedQueue;
        }

        return [];
    }


    private static 목록<Crafting목록Item> BuildDisplayQueue(Crafting목록Plan plan)
        => Crafting목록QueueBuilder.CreateGroupedQueue(plan);

    private RecipeCraft설정? GetEffectiveCraft설정(uint recipeId, bool isOriginalRecipe)
    {
        var planning목록 = GetPlanning목록();
        var source설정 = isOriginalRecipe
            ? planning목록.레시피.Find(r => r.RecipeId == recipeId)?.Craft설정
            : planning목록.PrecraftCraft설정.GetValueOrDefault(recipeId);
        var recipe = RecipeManager.GetRecipe(recipeId);
        if (!recipe.HasValue)
        {
            return source설정?.Clone();
        }

        var forcePreferNQ = !recipe.Value.CanQuickSynth && planning목록.ShouldForcePreferNQ(isOriginalRecipe);
        return CraftingQualityPolicyResolver.BuildEffective설정(recipe.Value, source설정, planning목록.UseAllHQ, forcePreferNQ);
    }

    private bool IsEffectivelyQuickSynth(Recipe recipe, uint recipeId, bool isOriginalRecipe)
    {
        var planning목록 = GetPlanning목록();
        var recipeOptions = planning목록.GetRecipeOptions(recipeId, isOriginalRecipe);
        return recipeOptions.NQOnly || planning목록.ShouldForceQuickSynth(recipe, isOriginalRecipe);
    }

    private bool WillUseQuickSynth(Recipe recipe, uint recipeId, bool isOriginalRecipe)
        => IsEffectivelyQuickSynth(recipe, recipeId, isOriginalRecipe) && recipe.CanQuickSynth && HasRecipeCraftedBefore(recipe);

    private static bool HasRecipeCraftedBefore(Recipe recipe)
    {
        if (recipe.SecretRecipeBook.RowId > 0)
        {
            return true;
        }

        return FFXIVClientStructs.FFXIV.Client.Game.QuestManager.IsRecipeComplete(recipe.RowId);
    }

    internal Dictionary<uint, int> GetCached재료()
    {
        ProcessPendingInventoryChanges();
        var materialCache = EnsureMaterialCache(Compute목록Hash());
        return materialCache.재료;
    }

    internal Dictionary<uint, int> GetCachedPrecraft재료()
    {
        ProcessPendingInventoryChanges();
        var materialCache = EnsureMaterialCache(Compute목록Hash());
        return materialCache.Precraft재료;
    }

    internal Dictionary<uint, int> GetDisplay재료()
    {
        ProcessPendingInventoryChanges();
        var materialCache = EnsureMaterialCache(Compute목록Hash());
        return materialCache.Display재료;
    }

    internal Dictionary<uint, int> GetDisplayPrecraft재료()
    {
        ProcessPendingInventoryChanges();
        var materialCache = EnsureMaterialCache(Compute목록Hash());
        return materialCache.DisplayPrecraft재료;
    }

    internal IReadOnlyDictionary<uint, IngredientQualityDemand> GetCachedIngredientDemands()
    {
        ProcessPendingInventoryChanges();
        var materialCache = EnsureMaterialCache(Compute목록Hash());
        return materialCache.IngredientDemands;
    }

    internal IReadOnlyDictionary<uint, IngredientQualityDemand> GetDisplayIngredientDemands()
    {
        ProcessPendingInventoryChanges();
        var materialCache = EnsureMaterialCache(Compute목록Hash());
        return materialCache.DisplayIngredientDemands;
    }

    private static string GetConsumableSummary(Crafting목록Consumable설정 settings)
    {
        var parts = new 목록<string>();

        if (settings.음식ItemId.HasValue)
        {
            parts.Add($"음식: {GetItemLabel(settings.음식ItemId.Value, settings.음식HQ)}");
        }

        if (settings.약품ItemId.HasValue)
        {
            parts.Add($"약품: {GetItemLabel(settings.약품ItemId.Value, settings.약품HQ)}");
        }

        if (settings.수첩ItemId.HasValue)
        {
            parts.Add($"수첩: {GetItemLabel(settings.수첩ItemId.Value, false)}");
        }

        if (settings.Squadron수첩ItemId.HasValue)
        {
            parts.Add($"Squadron: {GetItemLabel(settings.Squadron수첩ItemId.Value, false)}");
        }

        return parts.Count > 0 ? string.Join(" | ", parts) : "None";
    }

    private static string GetItemLabel(uint itemId, bool hq)
    {
        var itemSheet = Dalamud.GameData.GetExcelSheet<Item>();
        if (itemSheet != null && itemSheet.TryGetRow(itemId, out var item))
        {
            return item.Name.ExtractText() + (hq ? " HQ" : "");
        }

        return itemId.ToString();
    }

    internal int GetInventoryCount(uint itemId)
    {
        var (nqCount, hqCount) = GetInventorySplitCounts(itemId);
        return nqCount + hqCount;
    }

    internal unsafe (int NQ, int HQ) GetInventorySplitCounts(uint itemId)
    {
        var now = DateTime.Now;

        if (_inventoryRefreshTimes.TryGetValue(itemId, out var lastRefresh))
        {
            if ((now - lastRefresh).TotalSeconds < InventoryRefreshIntervalSeconds
             && _cachedInventorySplitCounts.TryGetValue(itemId, out var cachedCounts))
            {
                return cachedCounts;
            }
        }

        try
        {
            var inventory = FFXIVClientStructs.FFXIV.Client.Game.InventoryManager.Instance();
            if (inventory == null)
            {
                return (0, 0);
            }

            var counts = (
                (int)inventory->GetInventoryItemCount(itemId, false, false, false),
                (int)inventory->GetInventoryItemCount(itemId, true, false, false));
            _cachedInventorySplitCounts[itemId] = counts;
            _inventoryRefreshTimes[itemId] = now;
            return counts;
        }
        catch
        {
            return (0, 0);
        }
    }

    internal static int GetRetainerCount(uint itemId)
        => RetainerItemQuery.GetTotalCount(itemId);
    internal void InvalidateRetainerSnapshot()
    {
        _cachedRetainerSnapshot = RetainerItemSnapshot.Empty;
        _cachedRetainerSnapshotItemIds = [];
        _cachedRetainerSnapshotAt = DateTime.MinValue;
        Interlocked.Increment(ref _materialCacheVersion);
    }

    internal RetainerItemSnapshot GetRetainerSnapshot(IEnumerable<uint> itemIds, bool forceRefresh = false)
    {
        if (!AllaganTools.활성화d)
        {
            return RetainerItemSnapshot.Empty;
        }

        var uniqueItemIds = new HashSet<uint>();
        foreach (var id in itemIds)
        {
            if (id > 0)
            {
                uniqueItemIds.Add(id);
            }
        }

        var snapshotItemIds = new uint[uniqueItemIds.Count];
        uniqueItemIds.CopyTo(snapshotItemIds);
        Array.Sort(snapshotItemIds);

        if (snapshotItemIds.Length == 0)
        {
            return RetainerItemSnapshot.Empty;
        }

        if (!forceRefresh && _cachedRetainerSnapshotItemIds.AsSpan().SequenceEqual(snapshotItemIds))
        {
            if (_cachedRetainerSnapshot.IsComplete)
            {
                return _cachedRetainerSnapshot;
            }

            if ((DateTime.Now - _cachedRetainerSnapshotAt).TotalSeconds < RetainerSnapshotRetryIntervalSeconds)
            {
                return _cachedRetainerSnapshot;
            }
        }

        _cachedRetainerSnapshot = RetainerItemQuery.CreateSnapshot(snapshotItemIds);
        _cachedRetainerSnapshotItemIds = snapshotItemIds;
        _cachedRetainerSnapshotAt = DateTime.Now;
        return _cachedRetainerSnapshot;
    }

    internal int GetQualityAwareAvailableCount(uint itemId, int retNQ, int retHQ, bool countRetainersTowardNeed)
        => GetQualityAwareAvailableCount(itemId, GetIngredientDemand(itemId), retNQ, retHQ, countRetainersTowardNeed);

    internal int GetCraftMaterialAvailableCount(uint itemId, int retNQ, int retHQ, bool countRetainersTowardNeed)
    {
        var materialCache = GetMaterialCache();
        var demand = materialCache != null && materialCache.CraftMaterialDemands.TryGetValue(itemId, out var craftDemand)
            ? craftDemand
            : GetIngredientDemand(itemId);
        return GetQualityAwareAvailableCount(itemId, demand, retNQ, retHQ, countRetainersTowardNeed);
    }

    internal int GetDisplayMaterialAvailableCount(uint itemId, int retNQ, int retHQ, bool countRetainersTowardNeed)
        => GetQualityAwareAvailableCount(itemId, GetDisplayIngredientDemand(itemId), retNQ, retHQ, countRetainersTowardNeed);

    internal int GetDisplayCraftMaterialAvailableCount(uint itemId, int retNQ, int retHQ, bool countRetainersTowardNeed)
    {
        var materialCache = GetMaterialCache();
        var demand = materialCache != null && materialCache.DisplayCraftMaterialDemands.TryGetValue(itemId, out var craftDemand)
            ? craftDemand
            : GetDisplayIngredientDemand(itemId);
        return GetQualityAwareAvailableCount(itemId, demand, retNQ, retHQ, countRetainersTowardNeed);
    }

    private int GetQualityAwareAvailableCount(uint itemId, IngredientQualityDemand demand, int retNQ, int retHQ, bool countRetainersTowardNeed)
    {
        var (inventoryNQ, inventoryHQ) = GetInventorySplitCounts(itemId);
        var availableNQ = inventoryNQ + (countRetainersTowardNeed ? retNQ : 0);
        var availableHQ = inventoryHQ + (countRetainersTowardNeed ? retHQ : 0);
        if (demand.Total <= 0)
        {
            return availableNQ + availableHQ;
        }

        var remaining = demand.ConsumeSplit(availableNQ, availableHQ, out _, out _);
        return demand.Total - remaining.Total;
    }

    private IngredientQualityDemand GetIngredientDemand(uint itemId)
    {
        var ingredientDemands = GetCachedIngredientDemands();
        return ingredientDemands.TryGetValue(itemId, out var demand)
            ? demand
            : default;
    }

    private IngredientQualityDemand GetDisplayIngredientDemand(uint itemId)
    {
        var ingredientDemands = GetDisplayIngredientDemands();
        return ingredientDemands.TryGetValue(itemId, out var demand)
            ? demand
            : default;
    }


    private bool WillBe건너뛰기pedDueToInventory(Recipe recipe)
    {
        var demand = GetIngredientDemand(recipe.ItemResult.RowId);
        if (demand.Total <= 0)
        {
            return false;
        }

        var (nqCount, hqCount) = GetInventorySplitCounts(recipe.ItemResult.RowId);
        return demand.ConsumeSplit(nqCount, hqCount, out _, out _).Total == 0;
    }

    private static void ProcessPrecraftWithDependencies(Crafting목록Item recipeItem, 목록<Crafting목록Item> all레시피, HashSet<uint> processed, 목록<Crafting목록Item> result)
    {
        if (processed.Contains(recipeItem.RecipeId))
        {
            return;
        }

        var recipe = RecipeManager.GetRecipe(recipeItem.RecipeId);
        if (recipe == null)
        {
            return;
        }

        var ingredients = RecipeManager.GetIngredients(recipe.Value);
        foreach (var (itemId, _) in ingredients)
        {
            var depRecipe = RecipeManager.GetRecipeForItem(itemId);
            if (depRecipe.HasValue)
            {
                var depItem = all레시피.Find(r => r.RecipeId == depRecipe.Value.RowId && !r.IsOriginalRecipe);
                if (depItem != null)
                {
                    ProcessPrecraftWithDependencies(depItem, all레시피, processed, result);
                }
            }
        }

        processed.Add(recipeItem.RecipeId);
        result.Add(recipeItem);
    }

    private string? ResolveEffectiveMacroId(RecipeCraft설정? settings, bool isPrecraft)
    {
        var planning목록 = GetPlanning목록();
        var isSpecific = settings != null
            && (settings.MacroMode == MacroOverrideMode.Specific
                || settings.MacroMode == MacroOverrideMode.Inherit
                    && (!string.IsNullOrEmpty(settings.SelectedMacroId) || settings.SolverOverride != SolverOverrideMode.Default));
        if (isSpecific)
        {
            return settings?.SolverOverride == SolverOverrideMode.Default ? settings?.SelectedMacroId : null;
        }

        var defaultSolverOverride = isPrecraft ? planning목록.DefaultPrecraftSolverOverride : planning목록.DefaultFinalSolverOverride;
        if (defaultSolverOverride != SolverOverrideMode.Default)
        {
            return null;
        }

        return isPrecraft ? planning목록.DefaultPrecraftMacroId : planning목록.DefaultFinalMacroId;
    }

    private (int hardFails, int warnings) CountValidationIssues()
    {
        ProcessPendingInventoryChanges();

        var currentHash = Compute목록Hash();
        if (_cachedValidationIssueCountsValid && _cachedValidationIssueCountsHash == currentHash)
        {
            return _cachedValidationIssueCounts;
        }

        var hardFails = 0;
        var warnings = 0;

        foreach (var row in GetRecipeDisplayRows())
        {
            AccumulateValidationIssue(row.Validation, ref hardFails, ref warnings);
        }

        if (GetQueueCache() != null)
        {
            EnsureQueueDisplayRows(GetPlanning목록(), GetActiveExecutionPlan());
            if (_cachedQueueDisplayRows != null)
            {
                foreach (var row in _cachedQueueDisplayRows)
                {
                    if (row.IsOriginalRecipe)
                    {
                        continue;
                    }

                    AccumulateValidationIssue(row.Validation, ref hardFails, ref warnings);
                }
            }

            _cachedValidationIssueCounts = (hardFails, warnings);
            _cachedValidationIssueCountsHash = currentHash;
            _cachedValidationIssueCountsValid = true;
        }

        return (hardFails, warnings);
    }

    private static void AccumulateValidationIssue(MacroValidationResult? validation, ref int hardFails, ref int warnings)
    {
        if (validation == null || validation.IsValid || validation.Failure == MacroValidationFailure.NoStats)
        {
            return;
        }

        if (validation.Failure is MacroValidationFailure.CPExhausted or MacroValidationFailure.DurabilityFailed)
        {
            hardFails++;
        }
        else
        {
            warnings++;
        }
    }

    private static string GetCraftingJobName(uint craftTypeId)
    {
        var classJobSheet = Dalamud.GameData.GetExcelSheet<ClassJob>();
        if (classJobSheet != null)
        {
            var classJobId = craftTypeId + 8;
            var classJob = classJobSheet.GetRow(classJobId);
            if (classJob.RowId > 0)
            {
                return classJob.Abbreviation.ExtractText();
            }
        }
        return "Unknown";
    }
}
