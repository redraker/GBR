using Dalamud.Plugin.Services;
using GatherBuddy.Automation;
using GatherBuddy.Config;
using GatherBuddy.Helpers;
using GatherBuddy.Plugin;
using GatherBuddy.Vulcan.Vendors;
using System;
using System.Collections.Generic;

namespace GatherBuddy.AutoGather.Collectables;

internal enum CollectableState
{
    Idle,
    CheckingInventory,
    NavigatingToTurnInNpc,
    OpeningTurnInWindow,
    SelectingJob,
    SelectingItem,
    SubmittingItem,
    CheckingOvercapDialog,
    WaitingForSubmit,
    CheckingForMore,
    ClosingTurnInWindow,
    StartingPurchaseList,
    WaitingForPurchaseList,
    ReturningHome,
    Completed,
    Error,
}

public enum CollectableRunSource
{
    Manual,
    AutoGather,
    VulcanQueue,
}

public unsafe class CollectableManager : IDisposable
{
    private readonly Configuration _config;
    private readonly IFramework _framework;
    private readonly ICondition _condition;
    private readonly CollectableWindowHandler _windowHandler;

    public event Action? OnFinishCollecting;
    public event Action<string>? OnError;

    public bool IsRunning { get; private set; }
    public string StatusText { get; private set; } = "대기 중";
    public CollectableRunSource CurrentRunSource { get; private set; } = CollectableRunSource.Manual;

    private CollectableState _state = CollectableState.Idle;
    private Queue<CollectableTurnInItem> _turnInQueue = new();
    private readonly Queue<Guid> _pendingPurchaseListIds = new();
    private VendorNpc? _turnInVendor;
    private VendorNpcLocation? _turnInLocation;
    private Guid? _activePurchaseListId;
    private uint _currentItemId;
    private int _currentJobId = -1;
    private DateTime _lastAction = DateTime.MinValue;
    private DateTime _stateStartTime = DateTime.MinValue;
    private readonly TimeSpan _actionDelay = TimeSpan.FromMilliseconds(400);
    private bool _overcapInterrupted;
    private bool _purchaseAttemptedForOvercap;
    private bool _lastOvercapPurchaseHitScripReserveLimit;
    private bool _returnHomeAfterCompletion;
    private bool _homeReturnStarted;
    private bool _runContainsGatheringCollectables;
    private bool _runContainsCraftingCollectables;
    private string? _lastErrorText;
    private string? _completionMessage;
    private CollectableState _nextStateAfterWindowClose = CollectableState.Idle;
    private string? _statusAfterWindowClose;

    public CollectableManager(IFramework framework, ICondition condition, Configuration config)
    {
        _config = config;
        _framework = framework;
        _condition = condition;
        _windowHandler = new CollectableWindowHandler();
    }

    public bool Start(CollectableRunSource source = CollectableRunSource.Manual, bool returnHomeAfterCompletion = false)
    {
        if (IsRunning)
        {
            GatherBuddy.Log.Debug("[CollectableManager] Collectables run already active");
            return false;
        }

        if (!CollectableTurnInRequirements.IsAvailable)
        {
            StatusText = CollectableTurnInRequirements.UnavailableStatusText;
            GatherBuddy.Log.Debug("[CollectableManager] Blocked collectables start because neither AllaganTools nor AllaganItemSearch is loaded");
            return false;
        }

        CollectableInventoryHelper.InitializeAsync();
        if (!CollectableInventoryHelper.IsTurnInItemMetadataReady)
        {
            StatusText = CollectableInventoryHelper.IsTurnInItemMetadataLoading
                ? "소장품 아이템 데이터를 불러오는 중입니다."
                : "소장품 아이템 데이터를 사용할 수 없습니다.";
            return false;
        }

        var availableItems = CollectableInventoryHelper.GetTurnInItems();
        if (availableItems.Count == 0)
        {
            StatusText = "납품할 수 있는 소장품이 없습니다.";
            return false;
        }

        var route = CollectableTurnInRouteResolver.ResolvePreferredRoute(_config.CollectableConfig.PreferredTurnInRoute);
        if (route == null)
        {
            StatusText = CollectableTurnInRouteResolver.HasLookupData
                ? "소장품 납품 경로 위치 정보를 불러오는 중입니다."
                : "소장품 납품 경로 데이터를 사용할 수 없습니다.";
            return false;
        }

        _turnInVendor = route.Vendor;
        _turnInLocation = route.Location;
        _config.CollectableConfig.PreferredTurnInRoute = CollectableTurnInRouteResolver.ToPreference(route);
        _config.Save();

        _turnInQueue = new Queue<CollectableTurnInItem>(availableItems);
        UpdateRunCollectableTypes(availableItems);
        _pendingPurchaseListIds.Clear();
        _activePurchaseListId = null;
        _currentItemId = 0;
        _currentJobId = -1;
        _lastAction = DateTime.MinValue;
        _stateStartTime = DateTime.UtcNow;
        _overcapInterrupted = false;
        _purchaseAttemptedForOvercap = false;
        _lastOvercapPurchaseHitScripReserveLimit = false;
        _returnHomeAfterCompletion = returnHomeAfterCompletion;
        _homeReturnStarted = false;
        _lastErrorText = null;
        _completionMessage = null;
        CurrentRunSource = source;
        IsRunning = true;
        _state = CollectableState.CheckingInventory;
        StatusText = $"{DescribeSource(source)} 방식으로 {route.DisplayName}에서 소장품 납품을 시작합니다.";

        GatherBuddy.Log.Information($"[CollectableManager] Starting collectables run via {DescribeSource(source)} using {route.DisplayName}");
        _framework.Update += OnUpdate;
        return true;
    }

    public void Stop()
    {
        if (!IsRunning && _state == CollectableState.Idle)
        {
            return;
        }

        GatherBuddy.Log.Information("[CollectableManager] Stopping collectables run");
        CleanupCurrentRun(stopActivePurchaseList: true);
        StatusText = "소장품 납품 작업을 중지했습니다.";
    }

    public void ClearStatus()
    {
        if (!IsRunning)
        {
            StatusText = "대기 중";
        }
    }

    private void OnUpdate(IFramework framework)
    {
        try
        {
            if (!IsRunning)
            {
                return;
            }

            switch (_state)
            {
                case CollectableState.CheckingInventory:
                    CheckInventory();
                    break;
                case CollectableState.NavigatingToTurnInNpc:
                    UpdateTurnInNavigation();
                    break;
                case CollectableState.OpeningTurnInWindow:
                    OpenTurnInWindow();
                    break;
                case CollectableState.SelectingJob:
                    SelectJob();
                    break;
                case CollectableState.SelectingItem:
                    SelectItem();
                    break;
                case CollectableState.SubmittingItem:
                    SubmitItem();
                    break;
                case CollectableState.CheckingOvercapDialog:
                    CheckOvercapDialog();
                    break;
                case CollectableState.WaitingForSubmit:
                    WaitForSubmit();
                    break;
                case CollectableState.CheckingForMore:
                    CheckForMore();
                    break;
                case CollectableState.ClosingTurnInWindow:
                    CloseTurnInWindow();
                    break;
                case CollectableState.StartingPurchaseList:
                    StartPurchaseList();
                    break;
                case CollectableState.WaitingForPurchaseList:
                    WaitForPurchaseList();
                    break;
                case CollectableState.ReturningHome:
                    ReturnHome();
                    break;
                case CollectableState.Completed:
                    Complete();
                    break;
                case CollectableState.Error:
                    HandleError();
                    break;
            }
        }
        catch (Exception ex)
        {
            GatherBuddy.Log.Error($"[CollectableManager] Error in collectables run: {ex}");
            Fail("소장품 자동화 중 예기치 않은 오류가 발생했습니다.");
        }
    }

    private void CheckInventory()
    {
        CollectableInventoryHelper.InitializeAsync();
        if (!CollectableInventoryHelper.IsTurnInItemMetadataReady)
        {
            StatusText = CollectableInventoryHelper.IsTurnInItemMetadataLoading
                ? "소장품 아이템 데이터를 불러오는 중입니다."
                : "소장품 아이템 데이터를 사용할 수 없습니다.";
            return;
        }
        var route = CollectableTurnInRouteResolver.ResolvePreferredRoute(_config.CollectableConfig.PreferredTurnInRoute);
        if (route == null)
        {
            StatusText = CollectableTurnInRouteResolver.HasLookupData
                ? "소장품 납품 경로 위치 정보를 불러오는 중입니다."
                : "소장품 납품 경로 데이터를 사용할 수 없습니다.";
            return;
        }

        _turnInVendor = route.Vendor;
        _turnInLocation = route.Location;
        _config.CollectableConfig.PreferredTurnInRoute = CollectableTurnInRouteResolver.ToPreference(route);
        _config.Save();

        var items = CollectableInventoryHelper.GetTurnInItems();
        _turnInQueue = new Queue<CollectableTurnInItem>(items);
        UpdateRunCollectableTypes(items);
        _currentItemId = 0;
        _currentJobId = -1;

        if (_turnInQueue.Count == 0)
        {
            _completionMessage = "납품할 수 있는 소장품이 없습니다.";
            _state = CollectableState.Completed;
            return;
        }

        VendorInteractionHelper.ResetShopSelectionState(_turnInVendor);
        GatherBuddy.VendorNavigator.StartNavigation(_turnInLocation);
        _stateStartTime = DateTime.UtcNow;
        StatusText = $"소장품 납품을 위해 {_turnInVendor.Name}(으)로 이동합니다.";
        _state = CollectableState.NavigatingToTurnInNpc;
    }

    private void UpdateTurnInNavigation()
    {
        if (_turnInVendor == null || _turnInLocation == null)
        {
            Fail("소장품 납품 경로가 설정되어 있지 않습니다.");
            return;
        }

        if (GatherBuddy.VendorNavigator.IsFailed)
        {
            Fail($"소장품 납품을 위해 {_turnInVendor.Name}(으)로 이동하지 못했습니다.");
            return;
        }

        if (!GatherBuddy.VendorNavigator.IsReadyToPurchase)
        {
            return;
        }

        _stateStartTime = DateTime.UtcNow;
        _lastAction = DateTime.MinValue;
        StatusText = $"{_turnInVendor.Name}의 소장품 납품 메뉴를 엽니다.";
        _state = CollectableState.OpeningTurnInWindow;
    }

    private void OpenTurnInWindow()
    {
        if (_turnInVendor == null || _turnInLocation == null)
        {
            Fail("소장품 납품 경로가 설정되어 있지 않습니다.");
            return;
        }

        if (CollectableWindowHandler.IsReady)
        {
            _stateStartTime = DateTime.UtcNow;
            _lastAction = DateTime.MinValue;
            StatusText = "소장품 납품 직업을 선택합니다.";
            _state = CollectableState.SelectingJob;
            return;
        }

        if (DateTime.UtcNow - _lastAction < _actionDelay)
        {
            return;
        }

        if (VendorInteractionHelper.TryClickTalk())
        {
            _lastAction = DateTime.UtcNow;
            return;
        }

        if (VendorInteractionHelper.TrySelectShopOption(_turnInVendor, out var selectionError))
        {
            _lastAction = DateTime.UtcNow;
            return;
        }

        if (selectionError != null)
        {
            Fail(selectionError);
            return;
        }

        if (VendorInteractionHelper.TryInteractWithTarget(_turnInLocation))
        {
            _lastAction = DateTime.UtcNow;
            return;
        }

        if (DateTime.UtcNow - _stateStartTime > TimeSpan.FromSeconds(15))
        {
            Fail($"{_turnInVendor.Name}의 소장품 납품 메뉴를 여는 시간이 초과되었습니다.");
        }
    }

    private void SelectJob()
    {
        if (DateTime.UtcNow - _lastAction < _actionDelay)
        {
            return;
        }

        if (_turnInQueue.Count == 0)
        {
            BeginCompletionFlow();
            return;
        }

        var next = _turnInQueue.Peek();
        if (_currentJobId != next.JobId)
        {
            _windowHandler.SelectJob((uint)next.JobId);
            _currentJobId = next.JobId;
            _currentItemId = 0;
            _lastAction = DateTime.UtcNow;
            return;
        }

        _state = CollectableState.SelectingItem;
    }

    private void SelectItem()
    {
        if (DateTime.UtcNow - _lastAction < _actionDelay)
        {
            return;
        }

        var next = _turnInQueue.Peek();
        if (_currentItemId != next.ItemId)
        {
            _windowHandler.SelectItemById(next.ItemId);
            _currentItemId = next.ItemId;
            _lastAction = DateTime.UtcNow;
            StatusText = $"{next.ItemName} 납품을 선택합니다.";
            return;
        }

        _state = CollectableState.SubmittingItem;
    }

    private void SubmitItem()
    {
        if (DateTime.UtcNow - _lastAction < _actionDelay)
        {
            return;
        }

        var next = _turnInQueue.Peek();
        StatusText = $"{next.ItemName}을(를) 납품합니다.";
        _windowHandler.SubmitItem();
        _lastAction = DateTime.UtcNow;
        _stateStartTime = DateTime.UtcNow;
        _state = CollectableState.CheckingOvercapDialog;
    }

    private void CheckOvercapDialog()
    {
        if (GenericHelpers.TryGetAddonByName<FFXIVClientStructs.FFXIV.Client.UI.AddonSelectYesno>("SelectYesno", out var addon)
         && GenericHelpers.IsAddonReady((FFXIVClientStructs.FFXIV.Component.GUI.AtkUnitBase*)addon))
        {
            Callback.Fire((FFXIVClientStructs.FFXIV.Component.GUI.AtkUnitBase*)addon, true, 1);
            _lastAction = DateTime.UtcNow;
            _currentItemId = 0;
            _overcapInterrupted = true;
            GatherBuddy.Log.Warning("[CollectableManager] Scrip cap detected during collectables turn-in");

            if (_purchaseAttemptedForOvercap)
            {
                DisableAutoTurnInAndFail(_lastOvercapPurchaseHitScripReserveLimit
                    ? "구매 목록을 실행한 후에도 화폐 상한으로 인해 소장품 납품이 막혀 있습니다. 설정된 화폐 비축량 때문에 계속 진행할 만큼의 화폐를 사용할 수 없습니다."
                    : "구매 목록을 실행한 후에도 화폐 상한으로 인해 소장품 납품을 진행할 수 없습니다.");
                return;
            }

            if (!HasConfiguredPurchaseList())
            {
                DisableAutoTurnInAndFail("소장품 납품 중 화폐 상한에 도달했지만 소장품 구매 목록이 설정되어 있지 않습니다.");
                return;
            }

            TransitionAfterClosingTurnInWindow(CollectableState.StartingPurchaseList, "화폐 상한에 도달하여 소장품 구매 목록을 실행합니다.");
            return;
        }

        if (DateTime.UtcNow - _stateStartTime > TimeSpan.FromMilliseconds(500))
        {
            _state = CollectableState.WaitingForSubmit;
        }
    }

    private void WaitForSubmit()
    {
        if (DateTime.UtcNow - _lastAction < _actionDelay)
        {
            return;
        }

        if (_turnInQueue.Count == 0)
        {
            BeginCompletionFlow();
            return;
        }

        var current = _turnInQueue.Dequeue();
        var remainingCount = current.Count - 1;
        if (remainingCount > 0)
        {
            var requeued = new Queue<CollectableTurnInItem>(_turnInQueue.Count + 1);
            requeued.Enqueue(current with { Count = remainingCount });
            foreach (var queued in _turnInQueue)
            {
                requeued.Enqueue(queued);
            }

            _turnInQueue = requeued;
        }

        _purchaseAttemptedForOvercap = false;
        _lastOvercapPurchaseHitScripReserveLimit = false;
        _currentItemId = 0;
        _lastAction = DateTime.UtcNow;
        StatusText = $"{current.ItemName} 납품을 완료했습니다.";
        _state = CollectableState.CheckingForMore;
    }

    private void CheckForMore()
    {
        if (DateTime.UtcNow - _lastAction < _actionDelay)
        {
            return;
        }

        if (_turnInQueue.Count > 0)
        {
            _state = CollectableState.SelectingJob;
            return;
        }

        if (ShouldRunPurchaseList())
        {
            TransitionAfterClosingTurnInWindow(CollectableState.StartingPurchaseList, "소장품 구매 목록을 실행합니다.");
            return;
        }

        BeginCompletionFlow();
    }

    private VendorPurchaseConstraints? GetPurchaseConstraints()
    {
        var reserveScripAmount = Math.Clamp(_config.CollectableConfig.ReserveScripAmount, 0, 4000);
        return reserveScripAmount > 0
            ? new VendorPurchaseConstraints((uint)reserveScripAmount)
            : null;
    }

    private void CloseTurnInWindow()
    {
        if (!CollectableWindowHandler.IsReady)
        {
            var nextState = _nextStateAfterWindowClose;
            var nextStatus = _statusAfterWindowClose;
            _nextStateAfterWindowClose = CollectableState.Idle;
            _statusAfterWindowClose = null;
            _stateStartTime = DateTime.UtcNow;
            _lastAction = DateTime.MinValue;
            if (!string.IsNullOrWhiteSpace(nextStatus))
            {
                StatusText = nextStatus;
            }

            _state = nextState;
            return;
        }

        if (DateTime.UtcNow - _lastAction >= _actionDelay)
        {
            _windowHandler.CloseWindow();
            _lastAction = DateTime.UtcNow;
        }

        if (DateTime.UtcNow - _stateStartTime > TimeSpan.FromSeconds(10))
        {
            Fail("소장품 납품 창을 닫는 시간이 초과되었습니다.");
        }
    }

    private void StartPurchaseList()
    {
        if (_activePurchaseListId == null)
        {
            QueuePendingPurchaseLists();
            if (_pendingPurchaseListIds.Count == 0)
            {
                if (_overcapInterrupted)
                {
                    DisableAutoTurnInAndFail("소장품 납품 중 화폐 상한에 도달했지만 소장품 구매 목록이 설정되어 있지 않습니다.");
                }
                else
                {
                    BeginCompletionFlow();
                }

                return;
            }

            _activePurchaseListId = _pendingPurchaseListIds.Dequeue();
        }

        var purchaseListId = _activePurchaseListId.Value;
        if (purchaseListId == Guid.Empty)
        {
            if (_overcapInterrupted)
            {
                DisableAutoTurnInAndFail("소장품 납품 중 화폐 상한에 도달했지만 소장품 구매 목록이 설정되어 있지 않습니다.");
            }
            else
            {
                BeginCompletionFlow();
            }

            return;
        }

        var startResult = GatherBuddy.VendorBuyListManager.Start(purchaseListId, GetPurchaseConstraints());
        if (!string.IsNullOrWhiteSpace(GatherBuddy.VendorBuyListManager.StatusText))
        {
            StatusText = GatherBuddy.VendorBuyListManager.StatusText;
        }

        switch (startResult)
        {
            case VendorBuyListManager.StartResult.Started:
            case VendorBuyListManager.StartResult.AlreadyRunning:
            case VendorBuyListManager.StartResult.WaitingForPreviousInteraction:
                if (_overcapInterrupted)
                {
                    _purchaseAttemptedForOvercap = true;
                }

                if (GatherBuddy.VendorBuyListManager.IsBusy)
                {
                    _stateStartTime = DateTime.UtcNow;
                    _state = CollectableState.WaitingForPurchaseList;
                    return;
                }

                HandlePurchaseListCompletion();
                return;
            case VendorBuyListManager.StartResult.VendorDataLoading:
            case VendorBuyListManager.StartResult.LocationDataLoading:
            case VendorBuyListManager.StartResult.AnotherPurchaseRunning:
                return;
            case VendorBuyListManager.StartResult.AutomationUnavailable:
                if (_overcapInterrupted)
                {
                    DisableAutoTurnInAndFail("소장품 납품 중 화폐 상한에 도달했지만 Allagan Tools 또는 Allagan Item Search가 설치 및 활성화되어 있지 않아 상인 자동화를 사용할 수 없습니다.");
                    return;
                }
                _activePurchaseListId = null;
                AdvancePurchaseListsOrComplete();
                return;
            case VendorBuyListManager.StartResult.Empty:
            case VendorBuyListManager.StartResult.NoPendingEntries:
                if (_overcapInterrupted)
                {
                    DisableAutoTurnInAndFail($"소장품 납품 중 화폐 상한에 도달했지만 구매 목록 '{GetPurchaseListName(purchaseListId)}'에 남은 항목이 없습니다.");
                    return;
                }
                _activePurchaseListId = null;
                AdvancePurchaseListsOrComplete();
                return;
            case VendorBuyListManager.StartResult.NoList:
                if (_overcapInterrupted)
                {
                    DisableAutoTurnInAndFail("설정된 소장품 구매 목록을 사용할 수 없습니다.");
                }
                else
                {
                    _activePurchaseListId = null;
                    AdvancePurchaseListsOrComplete();
                }
                return;
        }
    }

    private void WaitForPurchaseList()
    {
        if (!string.IsNullOrWhiteSpace(GatherBuddy.VendorBuyListManager.StatusText))
        {
            StatusText = GatherBuddy.VendorBuyListManager.StatusText;
        }

        if (GatherBuddy.VendorBuyListManager.IsBusy)
        {
            return;
        }

        HandlePurchaseListCompletion();
    }

    private void HandlePurchaseListCompletion()
    {
        _activePurchaseListId = null;
        if (_overcapInterrupted)
        {
            _lastOvercapPurchaseHitScripReserveLimit = GatherBuddy.VendorBuyListManager.LastRunHitScripReserveLimit;
            _overcapInterrupted = false;
            _currentItemId = 0;
            _currentJobId = -1;
            _pendingPurchaseListIds.Clear();
            StatusText = "구매 목록 실행 후 소장품 납품을 재개합니다.";
            _state = CollectableState.CheckingInventory;
            return;
        }
        AdvancePurchaseListsOrComplete();
    }

    private void ReturnHome()
    {
        if (!_homeReturnStarted)
        {
            if (Lifestream.Enabled && Lifestream.IsBusy())
            {
                return;
            }

            if (!HomeNavigationHelper.TryStartReturnHome(out var error))
            {
                if (!string.IsNullOrWhiteSpace(error))
                {
                    GatherBuddy.Log.Warning($"[CollectableManager] {error}");
                }

                _completionMessage = string.IsNullOrWhiteSpace(error)
                    ? "소장품 납품을 완료했습니다."
                    : $"소장품 납품을 완료했지만 귀환하지 못했습니다: {error}";
                _state = CollectableState.Completed;
                return;
            }

            _homeReturnStarted = true;
            _lastAction = DateTime.UtcNow;
            StatusText = "소장품 납품을 마치고 귀환합니다.";
            return;
        }

        if (!HomeNavigationHelper.IsReturnComplete())
        {
            return;
        }

        _completionMessage = "소장품 납품을 완료했습니다.";
        _state = CollectableState.Completed;
    }

    private void BeginCompletionFlow()
    {
        if (_returnHomeAfterCompletion && HomeNavigationHelper.ShouldReturnHomeAfterCollectables())
        {
            _homeReturnStarted = false;
            TransitionAfterClosingTurnInWindow(CollectableState.ReturningHome, "소장품 납품을 마치고 귀환합니다.");
            return;
        }

        _completionMessage = "소장품 납품을 완료했습니다.";
        TransitionAfterClosingTurnInWindow(CollectableState.Completed, _completionMessage);
    }

    private void Complete()
    {
        _completionMessage ??= "소장품 납품을 완료했습니다.";
        GatherBuddy.Log.Information($"[CollectableManager] {_completionMessage}");
        CleanupCurrentRun(stopActivePurchaseList: false);
        StatusText = _completionMessage;
        OnFinishCollecting?.Invoke();
    }

    private void HandleError()
    {
        var errorMessage = _lastErrorText ?? "소장품 자동화 중 오류가 발생했습니다.";
        GatherBuddy.Log.Error($"[CollectableManager] {errorMessage}");
        CleanupCurrentRun(stopActivePurchaseList: true);
        StatusText = errorMessage;
        OnError?.Invoke(errorMessage);
    }

    private void Fail(string message)
    {
        _lastErrorText = message;
        StatusText = message;
        _state = CollectableState.Error;
    }

    private void DisableAutoTurnInAndFail(string message)
    {
        var hardFailMessage = $"{message} 반복적인 오류를 방지하기 위해 소장품 자동 납품을 비활성화했습니다. 소장품 비축량 또는 구매 목록을 조정한 후 자동 납품을 다시 활성화하세요.";
        var shouldSave = false;
        if (_config.CollectableConfig.AutoTurnInCollectables)
        {
            _config.CollectableConfig.AutoTurnInCollectables = false;
            shouldSave = true;
        }

        if (!string.Equals(_config.CollectableConfig.AutoTurnInHardFailReason, hardFailMessage, StringComparison.Ordinal))
        {
            _config.CollectableConfig.AutoTurnInHardFailReason = hardFailMessage;
            shouldSave = true;
        }

        if (shouldSave)
        {
            _config.Save();
        }

        Communicator.PrintError($"[GatherBuddyReborn] {hardFailMessage}");
        Fail(hardFailMessage);
    }

    private void TransitionAfterClosingTurnInWindow(CollectableState nextState, string nextStatus)
    {
        if (!CollectableWindowHandler.IsReady)
        {
            _stateStartTime = DateTime.UtcNow;
            _lastAction = DateTime.MinValue;
            StatusText = nextStatus;
            _state = nextState;
            return;
        }

        _nextStateAfterWindowClose = nextState;
        _statusAfterWindowClose = nextStatus;
        _stateStartTime = DateTime.UtcNow;
        _lastAction = DateTime.MinValue;
        StatusText = "소장품 납품 창을 닫습니다.";
        _state = CollectableState.ClosingTurnInWindow;
    }

    private void CleanupCurrentRun(bool stopActivePurchaseList)
    {
        _framework.Update -= OnUpdate;
        if (_turnInVendor != null)
        {
            VendorInteractionHelper.ResetShopSelectionState(_turnInVendor);
        }

        if (CollectableWindowHandler.IsReady)
        {
            _windowHandler.CloseWindow();
        }

        if (stopActivePurchaseList
         && _activePurchaseListId.HasValue
         && GatherBuddy.VendorBuyListManager.IsBusy
         && GatherBuddy.VendorBuyListManager.RunningListId == _activePurchaseListId.Value)
        {
            GatherBuddy.VendorBuyListManager.Stop();
        }
        else if (_activePurchaseListId == null && (GatherBuddy.VendorNavigator.IsActive || GatherBuddy.VendorNavigator.IsReadyToPurchase))
        {
            GatherBuddy.VendorNavigator.Stop();
        }

        IsRunning = false;
        _state = CollectableState.Idle;
        _turnInQueue.Clear();
        _pendingPurchaseListIds.Clear();
        _turnInVendor = null;
        _turnInLocation = null;
        _activePurchaseListId = null;
        _currentItemId = 0;
        _currentJobId = -1;
        _lastAction = DateTime.MinValue;
        _stateStartTime = DateTime.MinValue;
        _overcapInterrupted = false;
        _purchaseAttemptedForOvercap = false;
        _lastOvercapPurchaseHitScripReserveLimit = false;
        _returnHomeAfterCompletion = false;
        _homeReturnStarted = false;
        _runContainsGatheringCollectables = false;
        _runContainsCraftingCollectables = false;
        _completionMessage = null;
        _lastErrorText = null;
        _nextStateAfterWindowClose = CollectableState.Idle;
        _statusAfterWindowClose = null;
    }

    private bool HasConfiguredPurchaseList()
        => GetConfiguredPurchaseListIds(_overcapInterrupted).Count > 0;

    private bool ShouldRunPurchaseList()
        => _config.CollectableConfig.BuyAfterEachCollect && HasConfiguredPurchaseList();

    private void UpdateRunCollectableTypes(IReadOnlyCollection<CollectableTurnInItem> items)
    {
        _runContainsGatheringCollectables = false;
        _runContainsCraftingCollectables = false;

        foreach (var item in items)
        {
            if (IsGatheringCollectable(item))
            {
                _runContainsGatheringCollectables = true;
            }
            else
            {
                _runContainsCraftingCollectables = true;
            }
        }
    }

    private void QueuePendingPurchaseLists()
    {
        _pendingPurchaseListIds.Clear();
        foreach (var purchaseListId in GetConfiguredPurchaseListIds(_overcapInterrupted))
        {
            _pendingPurchaseListIds.Enqueue(purchaseListId);
        }
    }

    private List<Guid> GetConfiguredPurchaseListIds(bool prioritizeCurrentTurnInType)
    {
        var purchaseListIds = new List<Guid>();

        switch (CurrentRunSource)
        {
            case CollectableRunSource.AutoGather:
                AddPurchaseListIdIfConfigured(purchaseListIds, _config.CollectableConfig.GatheringPurchaseListId);
                break;
            case CollectableRunSource.VulcanQueue:
                AddPurchaseListIdIfConfigured(purchaseListIds, _config.CollectableConfig.CraftingPurchaseListId);
                break;
            default:
                if (prioritizeCurrentTurnInType && TryGetCurrentTurnInPurchaseListId(out var currentPurchaseListId))
                {
                    AddPurchaseListIdIfConfigured(purchaseListIds, currentPurchaseListId);
                    break;
                }

                if (_runContainsGatheringCollectables)
                {
                    AddPurchaseListIdIfConfigured(purchaseListIds, _config.CollectableConfig.GatheringPurchaseListId);
                }

                if (_runContainsCraftingCollectables)
                {
                    AddPurchaseListIdIfConfigured(purchaseListIds, _config.CollectableConfig.CraftingPurchaseListId);
                }

                break;
        }

        return purchaseListIds;
    }

    private void AdvancePurchaseListsOrComplete()
    {
        if (_pendingPurchaseListIds.Count > 0)
        {
            var nextPurchaseListId = _pendingPurchaseListIds.Peek();
            StatusText = $"소장품 구매 목록 '{GetPurchaseListName(nextPurchaseListId)}'을(를) 실행합니다.";
            _stateStartTime = DateTime.UtcNow;
            _state = CollectableState.StartingPurchaseList;
            return;
        }

        BeginCompletionFlow();
    }

    private bool TryGetCurrentTurnInPurchaseListId(out Guid purchaseListId)
    {
        purchaseListId = Guid.Empty;
        if (_turnInQueue.Count == 0)
        {
            return false;
        }

        var currentTurnInItem = _turnInQueue.Peek();
        purchaseListId = IsGatheringCollectable(currentTurnInItem)
            ? _config.CollectableConfig.GatheringPurchaseListId
            : _config.CollectableConfig.CraftingPurchaseListId;
        return purchaseListId != Guid.Empty;
    }

    private static void AddPurchaseListIdIfConfigured(ICollection<Guid> purchaseListIds, Guid purchaseListId)
    {
        if (purchaseListId != Guid.Empty && !purchaseListIds.Contains(purchaseListId))
        {
            purchaseListIds.Add(purchaseListId);
        }
    }

    private static bool IsGatheringCollectable(CollectableTurnInItem item)
        => item.JobId >= 8;

    private static string GetPurchaseListName(Guid purchaseListId)
        => VendorBuyListManager.GetList(purchaseListId)?.Name ?? purchaseListId.ToString();

    private static string DescribeSource(CollectableRunSource source)
        => source switch
        {
            CollectableRunSource.AutoGather => "자동 채집",
            CollectableRunSource.VulcanQueue => "Vulcan 대기열",
            _ => "수동 모드",
        };

    public void Dispose()
        => Stop();
}