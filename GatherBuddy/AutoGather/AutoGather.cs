using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Gui.Toast;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using GatherBuddy.AutoGather.Extensions;
using GatherBuddy.AutoGather.Helpers;
using GatherBuddy.AutoGather.Lists;
using GatherBuddy.AutoGather.Movement;
using GatherBuddy.Automation;
using GatherBuddy.Classes;
using GatherBuddy.Crafting;
using GatherBuddy.CustomInfo;
using GatherBuddy.Data;
using GatherBuddy.Enums;
using GatherBuddy.Helpers;
using GatherBuddy.Plugin;
using GatherBuddy.SeFunctions;
using GatherBuddy.Time;
using GatherBuddy.Utilities;
using GatherBuddy.Vulcan.Vendors;
using Lumina.Excel.Sheets;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading.Tasks;
using Fish = GatherBuddy.Classes.Fish;
using GatheringType = GatherBuddy.Enums.GatheringType;
using NodeType = GatherBuddy.Enums.NodeType;
using ObjectKind = Dalamud.Game.ClientState.Objects.Enums.ObjectKind;

namespace GatherBuddy.AutoGather
{
    public partial class AutoGather : IDisposable
    {
        public AutoGather(GatherBuddy plugin)
        {
            // Initialize the task manager
            TaskManager = new(Dalamud.Framework)
            {
                ShowDebug = false
            };
            _plugin = plugin;
            _soundHelper = new SoundHelper();
            _advancedUnstuck = new();
            _activeItemList = new ActiveItemList(plugin.AutoGatherListsManager, this);
            _diadem = new Diadem();
            ArtisanExporter = new Reflection.ArtisanExporter(plugin.AutoGatherListsManager);
            Dalamud.Chat.CheckMessageHandled += OnMessageHandled;
            Dalamud.ToastGui.QuestToast += OnQuestToast;
            //Dalamud.AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, "Gathering", OnGatheringFinalize);
            _plugin.FishRecorder.Parser.CaughtFish += OnFishCaught;
        }
        public Fish? LastCaughtFish { get; private set; }
        public Fish? PreviouslyCaughtFish { get; private set; }
        private void OnFishCaught(Fish arg1, ushort arg2, byte arg3, bool arg4, bool arg5)
        {
            PreviouslyCaughtFish = LastCaughtFish;
            LastCaughtFish = arg1;

            if (_consecutiveAmissCount > 0)
            {
                GatherBuddy.Log.Information($"[AutoGather] Fish caught successfully! Amiss counter reset from {_consecutiveAmissCount} to 0.");
                _consecutiveAmissCount = 0;
            }

            if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
            {
                if (_currentAutoHookTarget?.Fish?.ItemId == arg1.ItemId)
                {
                    var targetQuantity = _currentAutoHookTarget.Value.Quantity;
                    var currentCount = arg1.GetInventoryCount();

                    if (currentCount >= targetQuantity)
                    {
                        GatherBuddy.Log.Information($"[AutoGather] Target fish count reached ({currentCount}/{targetQuantity}), stopping fishing immediately");
                        AutoHook.SetPluginState?.Invoke(false);
                        AutoHook.SetAutoStartFishing?.Invoke(false);

                        TaskManager.Enqueue(() =>
                        {
                            if (IsFishing)
                            {
                                CleanupAutoHook();
                                QueueQuitFishingTasks();
                                _activeItemList.ForceRefresh();
                            }
                            return true;
                        });
                    }
                }
            }
        }

        // Track the current gather target for robust node handling
        private GatherTarget? _currentGatherTarget;
        private bool _waitingForFishingToFinishAfterTargetChange = false;
        private volatile bool _fishDetectedPlayer = false;
        private volatile bool _fishWaryDetected = false;
        private volatile bool _processingFishingToast = false;
        private int _consecutiveAmissCount = 0;
        private DateTime _stuckAtSpotStartTime = DateTime.MinValue;
        private DateTime _lastJiggleTime = DateTime.MinValue;
        private readonly Dictionary<GatherTarget, int> _jiggleAttempts = [];
        private readonly Dictionary<GatherTarget, DateTime> _fishingSpotArrivalTime = [];
        private GatherTarget? _fishingApproachTarget;
        private Vector3 _fishingApproachPosition;
        private readonly List<Vector3> _failedFishingApproachPositions = [];
        private DateTime _fishingApproachLastProgressTime = DateTime.MinValue;
        private DateTime _fishingApproachLastCheckTime = DateTime.MinValue;
        private float _fishingApproachBestRoute = float.MaxValue;
        private float _fishingApproachStartDistance;
        private int _fishingApproachRetryCount;
        private bool _fishingApproachPathObserved;
        private bool _fishingApproachRecoveryPending;
        private const float MaxFishingAlternateDistance = 25f;
        private const float FishingArrivalTolerance = 3f;
        private const uint FishWaryMessageId = 5517;
        private const uint FishAmissMessageId = 3516;
        private string? _fishWaryText;
        private string? _fishAmissText;

        private void OnQuestToast(ref SeString message, ref QuestToastOptions options, ref bool isHandled)
        {
            if (!Enabled || _currentRequestedTarget is not Fish { IsSpearFish: false }
             || (!IsFishing && _currentGatherTarget?.Fish == null) || _processingFishingToast)
            {
                return;
            }

            try
            {
                var text = message.TextValue;
                if (string.IsNullOrEmpty(text))
                {
                    return;
                }

                if (_fishWaryText == null || _fishAmissText == null)
                {
                    var messages = Dalamud.GameData.GetExcelSheet<LogMessage>();
                    _fishWaryText = messages.GetRowOrDefault(FishWaryMessageId)?.Text.ExtractText();
                    _fishAmissText = messages.GetRowOrDefault(FishAmissMessageId)?.Text.ExtractText();
                }

                if (text == _fishWaryText)
                {
                    GatherBuddy.Log.Warning($"[AutoGather] Fish wary warning: '{text}'");
                    _fishWaryDetected = true;
                }
                else if (text == _fishAmissText)
                {
                    _consecutiveAmissCount++;
                    GatherBuddy.Log.Warning($"[AutoGather] Fish amiss detected (count: {_consecutiveAmissCount}): '{text}'");
                    _fishDetectedPlayer = true;
                }
            }
            catch (Exception e)
            {
                GatherBuddy.Log.Error($"[AutoGather] Failed to handle quest toast: {e}");
            }
        }

        private void OnMessageHandled(IHandleableChatMessage chatMessage)
        {
            try
            {
                if (chatMessage.LogKind is (XivChatType)2243)
                {
                    var text = chatMessage.Message.TextValue;
                    var id = 0u;
                    foreach (var row in Dalamud.GameData.GetExcelSheet<LogMessage>())
                    {
                        if (row.Text.ToString() == text)
                        {
                            id = row.RowId;
                            break;
                        }
                    }

                    var lureFish = false;
                    foreach (var fish in GatherBuddy.GameData.Fishes.Values)
                    {
                        if (fish.FishData?.Unknown_70_1 == text)
                        {
                            lureFish = true;
                            break;
                        }
                    }

                    LureSuccess = lureFish;

                    if (LureSuccess)
                    {
                        return;
                    }

                    LureSuccess = id is 5565 or 5569;
                }
            }
            catch (Exception e)
            {
                GatherBuddy.Log.Error($"Failed to handle message: {e}");
            }
        }

        private void ResetPendingFishingTargetChange()
            => _waitingForFishingToFinishAfterTargetChange = false;

        private bool FishingApproachOwnsRecovery
            => _fishingApproachTarget.HasValue;

        private void ResetFishingApproachState()
        {
            if (_fishingApproachRecoveryPending)
            {
                _advancedUnstuck.Cancel();
            }

            _fishingApproachTarget = null;
            _fishingApproachPosition = default;
            _failedFishingApproachPositions.Clear();
            _fishingApproachLastProgressTime = DateTime.MinValue;
            _fishingApproachLastCheckTime = DateTime.MinValue;
            _fishingApproachBestRoute = float.MaxValue;
            _fishingApproachRetryCount = 0;
            _fishingApproachPathObserved = false;
            _fishingApproachRecoveryPending = false;
            _fishingSpotDismountAttempts.Clear();
            _fishingMountWaitStart = 0;
        }

        private void EnsureFishingApproachTarget(GatherTarget target)
        {
            if (_fishingApproachTarget is { } current
             && current.Item.ItemId == target.Item.ItemId
             && current.FishingSpot?.Id == target.FishingSpot?.Id)
            {
                return;
            }

            ResetFishingApproachState();
            _fishingApproachTarget = target;
        }

        private void SetFishingApproachPosition(GatherTarget target, Vector3 position)
        {
            EnsureFishingApproachTarget(target);
            _fishingApproachPosition = position;
            _fishingApproachBestRoute = float.MaxValue;
            _fishingApproachLastProgressTime = DateTime.Now;
            _fishingApproachLastCheckTime = DateTime.MinValue;
            _fishingApproachRetryCount = 0;
            _fishingApproachPathObserved = false;
        }

        private void FailFishingApproach(GatherTarget target, string reason, string failureStatus, bool retrySamePosition, bool runUnstuck)
        {
            var position = _fishingApproachPosition != default
                ? _fishingApproachPosition
                : FishingSpotData.GetValueOrDefault(target).Position;
            var routeState = $"destination={CurrentDestination}, pathing={IsPathing}, generating={IsPathGenerating}";

            if (retrySamePosition && _fishingApproachRetryCount == 0)
            {
                _fishingApproachRetryCount = 1;
                GatherBuddy.Log.Warning(
                    $"[AutoGather] Fishing approach stalled for {target.Fish!.Name[GatherBuddy.Language]} at {target.FishingSpot!.Name}: {reason}; retrying position={position}; {routeState}");
                StopNavigation();
                _fishingSpotArrivalTime.Remove(target);
                _fishingApproachBestRoute = float.MaxValue;
                _fishingApproachLastProgressTime = DateTime.Now;
                _fishingApproachLastCheckTime = DateTime.MinValue;
                _fishingApproachPathObserved = false;
                AutoStatus = "낚시 경로가 막혔습니다. 같은 위치에서 다시 시도합니다...";
                return;
            }

            if (position != default && _failedFishingApproachPositions.TrueForAll(p => Vector3.DistanceSquared(p, position) >= 1f))
            {
                _failedFishingApproachPositions.Add(position);
            }

            GatherBuddy.Log.Warning(
                $"[AutoGather] Fishing approach failed for {target.Fish!.Name[GatherBuddy.Language]} at {target.FishingSpot!.Name}: {reason}; position={position}; {routeState}");

            StopNavigation();
            FishingSpotData.Remove(target);
            _fishingSpotDismountAttempts.Remove(position);
            _fishingSpotArrivalTime.Remove(target);
            _jiggleAttempts.Remove(target);
            _fishingApproachPosition = default;
            _fishingApproachBestRoute = float.MaxValue;
            _fishingApproachLastProgressTime = DateTime.MinValue;
            _fishingApproachLastCheckTime = DateTime.MinValue;
            _fishingApproachPathObserved = false;

            if (runUnstuck)
            {
                _advancedUnstuck.ForceFishing();
                if (!_advancedUnstuck.IsRunning)
                {
                    AbortAutoGather($"{target.FishingSpot!.Name}의 낚시 접근 위치를 복구하지 못했습니다.");
                    return;
                }

                _fishingApproachRecoveryPending = true;
            }

            AutoStatus = failureStatus;
        }

        private static float RemainingRouteLength(float fallback)
        {
            var waypoints = Navigation.Path.ListWaypoints();
            if (waypoints.Count == 0)
            {
                return fallback;
            }

            var length = 0f;
            var previous = Player.Position;
            foreach (var waypoint in waypoints)
            {
                length += Vector3.Distance(previous, waypoint);
                previous = waypoint;
            }

            return length;
        }

        private bool CheckFishingApproachProgress(GatherTarget target, Vector3 destination, bool isPathing, bool isPathGenerating)
        {
            var distance = destination.DistanceToPlayer();
            if (distance < 1f)
            {
                return true;
            }

            var now = DateTime.Now;
            if (_fishingApproachLastCheckTime != DateTime.MinValue
             && (now - _fishingApproachLastCheckTime).TotalSeconds > 1)
            {
                _fishingApproachBestRoute = float.MaxValue;
                _fishingApproachLastProgressTime = now;
            }
            _fishingApproachLastCheckTime = now;

            if (!NavReady
             || isPathGenerating
             || TaskManager.IsBusy
             || _advancedUnstuck.IsRunning
             || Dalamud.Conditions[ConditionFlag.BetweenAreas]
             || Dalamud.Conditions[ConditionFlag.BetweenAreas51]
             || Dalamud.Conditions[ConditionFlag.Mounting]
             || Dalamud.Conditions[ConditionFlag.Mounting71]
             || Dalamud.Conditions[ConditionFlag.MountOrOrnamentTransition])
            {
                _fishingApproachBestRoute = float.MaxValue;
                _fishingApproachLastProgressTime = now;
                return true;
            }

            if (CurrentDestination != destination)
            {
                return true;
            }

            if (isPathing)
            {
                var remaining = RemainingRouteLength(distance);
                if (!_fishingApproachPathObserved)
                {
                    _fishingApproachPathObserved = true;
                    _fishingApproachStartDistance = distance;
                    _fishingApproachBestRoute = remaining;
                    _fishingApproachLastProgressTime = now;
                    return true;
                }

                if (_fishingApproachBestRoute - remaining >= 1f)
                {
                    _fishingApproachBestRoute = remaining;
                    _fishingApproachLastProgressTime = now;
                    return true;
                }

                if ((now - _fishingApproachLastProgressTime).TotalSeconds > GatherBuddy.Config.AutoGatherConfig.NavResetThreshold)
                {
                    FailFishingApproach(target, $"no route progress for {(now - _fishingApproachLastProgressTime).TotalSeconds:F1}s", "낚시 경로가 두 번 막혔습니다. 주변의 다른 지점을 찾습니다...", true, false);
                    return false;
                }

                return true;
            }

            if (!_fishingApproachPathObserved)
            {
                return true;
            }

            if (_fishingApproachStartDistance - distance >= MaxFishingAlternateDistance)
            {
                GatherBuddy.Log.Debug($"[AutoGather] Partial fishing route ended {distance:F1}y from {destination}, started {_fishingApproachStartDistance:F1}y away; continuing from here.");
                StopNavigation();
                _fishingApproachPathObserved = false;
                _fishingApproachBestRoute = float.MaxValue;
                _fishingApproachLastProgressTime = now;
                return false;
            }

            FailFishingApproach(target, $"path stopped {distance:F1}y from destination", "낚시 경로가 목적지에 도달하기 전에 두 번 중단되었습니다. 주변의 다른 지점을 찾습니다...", true, false);
            return false;
        }

        private readonly GatherBuddy _plugin;
        private readonly SoundHelper _soundHelper;
        private readonly AdvancedUnstuck _advancedUnstuck;
        private readonly ActiveItemList _activeItemList;
        private readonly Diadem _diadem;

        public Reflection.ArtisanExporter ArtisanExporter;
        public TaskManager TaskManager { get; }

        private bool _enabled { get; set; } = false;

        public bool Waiting
        {
            get;
            private set
            {
                field = value;
            }
        } = false;

        public unsafe bool Enabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value)
                {
                    return;
                }

                if (!value)
                {
                    AutoStatus = "대기 중...";
                    TaskManager.Abort();
                    YesAlready.Unlock();
                    PandorasBox.RestoreAutoInteractGathering();

                    _activeItemList.Reset();
                    _currentRequestedTarget = null;
                    _currentGatherTarget = null;
                    Waiting = false;
                    ActionSequence = null;
                    CurrentCollectableRotation = null;

                    CleanupAutoHook();

                    StopNavigation();
                    _homeWorldWarning = false;
                    _diademQueuingInProgress = false;
                    FarNodesSeenSoFar.Clear();
                    VisitedNodes.Clear();
                    _lastAetherTarget = DateTime.MinValue;
                    _diademPathIndex = -1;
                    _fishDetectedPlayer = false;
                    _fishWaryDetected = false;
                    _processingFishingToast = false;
                    _consecutiveAmissCount = 0;
                    _stuckAtSpotStartTime = DateTime.MinValue;
                    _lastJiggleTime = DateTime.MinValue;
                    _jiggleAttempts.Clear();
                    _fishingSpotArrivalTime.Clear();
                    ResetFishingApproachState();
                    ResetPendingFishingTargetChange();
                    Dalamud.ToastGui.ErrorToast -= HandleNodeInteractionErrorToast;

                    M3Gamepad.EnableInputBlocking();

                    if (_autoRetainerMultiModeEnabled && AutoRetainer.IsEnabled)
                    {
                        try
                        {
                            AutoRetainer.DisableAllFunctions?.Invoke();
                            _autoRetainerMultiModeEnabled = false;
                            _originalCharacterNameWorld = null;
                            GatherBuddy.Log.Debug("Disabled AutoRetainer MultiMode on AutoGather shutdown");
                        }
                        catch (Exception e)
                        {
                            GatherBuddy.Log.Error($"Failed to disable AutoRetainer MultiMode: {e.Message}");
                        }
                    }

                    if (GatherBuddy.CollectableManager?.IsRunning == true)
                    {
                        GatherBuddy.Log.Debug("[AutoGather] Stopping collectable turn-in (user disabled AutoGather)");
                        GatherBuddy.CollectableManager?.Stop();
                    }

                    if (Crafting.CraftingGatherBridge.GetTemporaryGatherList() != null && !Crafting.CraftingGatherBridge.PreserveListOnDisable)
                    {
                        GatherBuddy.Log.Debug("[AutoGather] Cleaning up temporary Vulcan gather list (user disabled AutoGather)");
                        Crafting.CraftingGatherBridge.DeleteTemporaryGatherList();
                    }
                }
                else
                {
                    if (!ValidateActiveItemsPerception())
                    {
                        return;
                    }

                    WentHome = true; //Prevents going home right after enabling auto-gather
                    if (AutoHook.Enabled)
                    {
                        AutoHook.SetPluginState?.Invoke(false);
                        AutoHook.SetAutoStartFishing?.Invoke(false);
                    }
                    YesAlready.Lock();
                    PandorasBox.DisableAutoInteractGathering();
                    DisableQuickGathering();

                    M3Gamepad.EnableInputBlocking(movement: false, camera: false);
                }

                _aethernetFishingSpot = null;
                _fishingAethernetAttempted = false;
                _enabled = value;
                _plugin.Ipc?.AutoGatherEnabledChanged?.Invoke(value);
            }
        }

        public bool GoHome()
        {
            StopNavigation();

            if (WentHome)
            {
                return false;
            }

            WentHome = true;

            if (Dalamud.Conditions[ConditionFlag.BoundByDuty])
            {
                return false;
            }

            if (Lifestream.Enabled && !Lifestream.IsBusy())
            {
                var command = GatherBuddy.Config.AutoGatherConfig.LifestreamCommand;
                if (command.Contains("/li "))
                {
                    command = command.Replace("/li ", "");
                }

                Lifestream.ExecuteCommand(command);
                TaskManager.EnqueueImmediate(() => !Lifestream.IsBusy(), 120000, "Wait until Lifestream is done");
                return true;
            }
            else
            {
                GatherBuddy.Log.Warning("Lifestream not found or not ready");
                return false;
            }
        }

        private unsafe void DisableQuickGathering()
        {
            try
            {
                var raptureAtkModule = RaptureAtkModule.Instance();
                if (raptureAtkModule == null)
                {
                    return;
                }

                raptureAtkModule->QuickGatheringEnabled = false;
            }
            catch (Exception e)
            {
                GatherBuddy.Log.Error($"Failed to disable Quick Gathering: {e.Message}");
            }
        }

        private class NoGatherableItemsInNodeException : Exception
        { }

        private class NoCollectableActionsException : Exception
        { }

        private bool _diademQueuingInProgress = false;
        private bool _homeWorldWarning = false;
        private bool _autoRetainerMultiModeEnabled = false;
        private string? _originalCharacterNameWorld = null;

        public void DoAutoGather()
        {
            var currentTerritory = Dalamud.ClientState.TerritoryType;
            if (_lastTerritory != currentTerritory)
            {
                ResetFishingApproachState();
                _lastTerritory = currentTerritory;
                _diademPathIndex = -1;
            }

            // Reset the flag before checking Enabled to get correct state even if auto-gather is disabled.
            // Integrity == 0 is checked to ensure we can use Luck if Revisit triggers.
            if (LuckUsed && (!IsGathering || (GatheringWindowReader?.IntegrityRemaining ?? 0) == 0))
            {
                LuckUsed = false;
            }

            if (!Enabled)
            {
                return;
            }

            // If we are not gathering and _currentGatherTarget is set, we just finished gathering or left the node
            if (!IsGathering && _currentGatherTarget != null)
            {
                var gatherTarget = _currentGatherTarget.Value;
                // Mark the node as visited if possible
                var targetNode = Dalamud.Targets.Target ?? Dalamud.Targets.PreviousTarget;
                if (targetNode != null && targetNode.ObjectKind is ObjectKind.GatheringPoint)
                {
                    _activeItemList.MarkVisited(targetNode);
                    var gatherable = gatherTarget.Gatherable;
                    var node = gatherTarget.Node;
                    var fishingSpot = gatherTarget.FishingSpot;

                    if (gatherable != null && (gatherable.NodeType == NodeType.Regular || gatherable.NodeType == NodeType.Ephemeral)
                        && LastVisitedNode != targetNode.BaseId
                        && node != null && node.WorldPositions.ContainsKey(targetNode.BaseId))
                    {
                        FarNodesSeenSoFar.Clear();

                        while (VisitedNodes.Count > (node.WorldPositions.Count <= 4 ? 2 : 4) - 1)
                        {
                            VisitedNodes.RemoveAt(0);
                        }

                        if (node.WorldPositions.Count > 2)
                        {
                            VisitedNodes.Add(targetNode.BaseId);
                        }
                    }
                    else if (gatherTarget.Fish?.IsSpearFish == true && fishingSpot != null
                        && LastVisitedNode != targetNode.BaseId
                        && fishingSpot.WorldPositions.ContainsKey(targetNode.BaseId))
                    {
                        FarNodesSeenSoFar.Clear();

                        while (VisitedNodes.Count > (fishingSpot.WorldPositions.Count <= 4 ? 2 : 4) - 1)
                        {
                            VisitedNodes.RemoveAt(0);
                        }

                        if (fishingSpot.WorldPositions.Count > 2)
                        {
                            VisitedNodes.Add(targetNode.BaseId);
                        }
                    }
                }
                _plugin.AutoGatherListsManager.RemoveCompletedItemsFromLists();
                // Unset the current gather target when leaving the node
                _currentGatherTarget = null;
                ResetPendingFishingTargetChange();
            }


            //try
            //{
            //    if (!NavReady)
            //    {
            //        AutoStatus = "Waiting for Navmesh...";
            //        return;
            //    }
            //}
            //catch (Exception)
            //{
            //    //GatherBuddy.Log.Error(e.Message);
            //    AutoStatus = "vnavmesh communication failed. Do you have it installed??";
            //    return;
            //}

            if (HandleFishingCollectable())
            {
                return;
            }

            if (!IsGathering && NavigationEnabled && Navigation.IsControlledElsewhere)
            {
                if (CurrentDestination != default)
                {
                    StopNavigation();
                }

                AutoStatus = "MappingTheRealm의 경로 이동이 끝날 때까지 기다리는 중...";
                return;
            }

            HandlePathfinding(); // This should be done before checking TaskManager
            if (!Enabled)
            {
                return;
            }

            if (Dalamud.Conditions[ConditionFlag.Jumping61] && IsPathing) // Jumping Windmire
            {
                StopNavigation();
            }

            if (TaskManager.IsBusy)
            {
                //GatherBuddy.Log.Verbose("TaskManager has tasks, skipping DoAutoGather");
                return;
            }

            if (!_homeWorldWarning && !Functions.OnHomeWorld())
            {
                _homeWorldWarning = true;
                Communicator.PrintError("현재 홈 월드가 아니므로 일부 아이템은 채집할 수 없습니다.");
            }

            if (DiscipleOfLand.NextTreasureMapAllowance == DateTime.MinValue)
            {
                //Wait for timer refresh
                AutoStatus = "타이머를 새로 고치는 중...";
                DiscipleOfLand.RefreshNextTreasureMapAllowance();
                return;
            }

            if (!CanAct && !_diademQueuingInProgress)
            {
                if (!Dalamud.Conditions[ConditionFlag.ExecutingGatheringAction])
                {
                    AutoStatus = "플레이어가 다른 작업을 수행 중입니다...";
                }

                return;
            }


            if (FreeInventorySlots == 0)
            {
                if (GatherBuddy.CollectableManager?.IsRunning == true)
                {
                    AutoStatus = "소장품을 납품하는 중...";
                    return;
                }

                if (HasReducibleItems())
                {
                    if (Player.Job == 18 /* FSH */ && GatherBuddy.Config.AutoGatherConfig.DeferReductionDuringFishingBuffs && (IsFishing || HasActiveFishingBuff()))
                    {
                        return;
                    }
                    else if (IsGathering)
                    {
                        CloseGatheringAddons();
                    }
                    else
                    {
                        ReduceItems(false);
                    }
                }
                else if (HasCollectables())
                {
                    GatherBuddy.Log.Information("[AutoGather] Inventory full with collectables - starting turn-in");
                    AutoStatus = "소장품을 납품하는 중...";
                    if (IsGathering)
                    {
                        CloseGatheringAddons();
                    }
                    else
                    {
                        GatherBuddy.CollectableManager?.Start(Collectables.CollectableRunSource.AutoGather);
                    }
                }
                else
                {
                    AbortAutoGather("인벤토리가 가득 찼습니다.");
                }

                return;
            }

            if (Player.Job == 18 /* FSH */ && _currentGatherTarget != null && IsFishing)
            {
                var fish = _currentGatherTarget.GetValueOrDefault();
                if (FishingSpotData.TryGetValue(fish, out var fishingSpotData))
                {
                    if (GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes > 0 && fishingSpotData.Expiration < DateTime.Now)
                    {
                        GatherBuddy.Log.Information($"[AutoGather] Fishing spot timer expired in main loop ({GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes} minutes), relocating...");

                        if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
                        {
                            AutoHook.SetPluginState?.Invoke(false);
                            AutoHook.SetAutoStartFishing?.Invoke(false);
                        }
                        QueueQuitFishingTasks();
                        return;
                    }
                }
            }

            if (IsGathering)
            {
                // Set the current gather target when entering a node
                if (_currentGatherTarget == null)
                {
                    _currentGatherTarget = _activeItemList.CurrentOrDefault;
                }
                _currentRequestedTarget = _currentGatherTarget.Value.Item;

                if (!GatherBuddy.Config.AutoGatherConfig.DoGathering)
                {
                    return;
                }

                StopNavigation();

                if (Player.Job == 18 /* FSH */)
                {
                    AutoStatus = "낚시 중...";
                    var fish = _currentGatherTarget.GetValueOrDefault();
                    var isSpearfishing = Dalamud.Targets.Target?.ObjectKind == ObjectKind.GatheringPoint;

                    if (isSpearfishing && fish.Fish != null)
                    {
                        _wasGatheringSpearfish = true;
                        var currentFishId = fish.Fish.ItemId;
                        var targetFishId = _currentAutoHookTarget?.Fish?.ItemId ?? 0;
                        var now = DateTime.Now;

                        if (!_currentAutoHookTarget.HasValue
                         || targetFishId != currentFishId
                         || _currentAutoHookTarget.Value.FishingSpot?.Id != fish.FishingSpot?.Id)
                        {
                            SetupAutoHookForFishing(fish);
                            _lastAutoHookSetupTime = now;
                            _autoHookSetupComplete = false;
                        }
                        else if (!_autoHookSetupComplete && (now - _lastAutoHookSetupTime).TotalSeconds >= 1.0)
                        {
                            SetupAutoHookForFishing(fish);
                            _lastAutoHookSetupTime = now;
                        }
                        return;
                    }

                    var nextTarget = _activeItemList.GetNextOrDefault();
                    if (!isSpearfishing && (nextTarget == default || nextTarget.Item != _currentGatherTarget?.Item))
                    {
                        if (IsFishing && AutoHook.Enabled)
                        {
                            AutoStatus = "대상을 변경하기 전에 현재 낚시를 마무리하는 중...";
                            if (!_waitingForFishingToFinishAfterTargetChange)
                            {
                                _waitingForFishingToFinishAfterTargetChange = true;
                                var nextTargetName = nextTarget == default ? "no active target" : nextTarget.Item.Name[GatherBuddy.Language];
                                GatherBuddy.Log.Debug($"[AutoGather] Current fishing target {fish.Item.Name[GatherBuddy.Language]} is no longer active, waiting for cast to finish before switching to {nextTargetName}.");
                                AutoHook.SetAutoStartFishing?.Invoke(false);
                            }
                        }
                        else
                        {
                            ResetPendingFishingTargetChange();
                            CleanupAutoHook();
                            QueueQuitFishingTasks();
                        }
                        return;
                    }
                    ResetPendingFishingTargetChange();

                    if (NavigationEnabled)
                    {
                        DoFishMovement(fish);
                    }
                    DoFishingTasks(fish);
                    return;
                }

                AutoStatus = "채집 중...";

                try
                {
                    DoActionTasks(_currentGatherTarget.Value);
                }
                catch (NoGatherableItemsInNodeException)
                {
                    CloseGatheringAddons();
                }
                catch (NoCollectableActionsException)
                {
                    Communicator.PrintError(
                        "소장 가치 증가 기술을 선택할 수 없습니다. 소장품 관련 기술을 하나 이상 활성화했는지 확인하세요.");
                    AbortAutoGather();
                }


                return;
            }

            if (AutoRetainer.IsEnabled && GatherBuddy.Config.AutoGatherConfig.AutoRetainerMultiMode)
            {
                if (ShouldWaitForAutoRetainer())
                {
                    Waiting = true;
                    _plugin.Ipc?.AutoGatherWaiting?.Invoke();
                    return;
                }
            }

            if (_wasGatheringSpearfish)
            {
                GatherBuddy.Log.Debug("[AutoGather] Finished spearfishing, refreshing targets");
                _wasGatheringSpearfish = false;
                _activeItemList.ForceRefresh();
            }

            ActionSequence = null;
            CurrentCollectableRotation = null;

            //Cache IPC call results
            var isPathGenerating = IsPathGenerating;
            var isPathing = IsPathing;

            if (_advancedUnstuck.IsRunning || !FishingApproachOwnsRecovery && !_advancedUnstuck.Check(CurrentDestination, isPathing && !Navigation.Path.IsPlanning()))
            {
                StopNavigation();
                AutoStatus = "고급 끼임 탈출을 진행 중입니다!";
                return;
            }

            if (isPathGenerating)
            {
                AutoStatus = "이동 경로를 생성하는 중...";
                return;
            }

            if (Player.Job is 17 /* BTN */ or 16 /* MIN */ or 18 /* FSH */
             && !isPathing
             && !Dalamud.Conditions[ConditionFlag.Mounted])
            {
                if (Player.Job == 18 /* FSH */ && TryUseFishingConsumables(GetFishingConsumablesPreset()))
                {
                    return;
                }

                if (SpiritbondMax > 0)
                {
                    if (Player.Job == 18 /* FSH */ && GatherBuddy.Config.AutoGatherConfig.DeferMateriaExtractionDuringFishingBuffs && (IsFishing || HasActiveFishingBuff()))
                    {
                        return;
                    }
                    else
                    {
                        GatherBuddy.Log.Debug($"[Materia] Triggering extraction. IsGathering={IsGathering}, SpiritbondMax={SpiritbondMax}");
                        if (IsGathering)
                        {
                            QueueQuitFishingTasks();
                        }

                        DoMateriaExtraction();
                        return;
                    }
                }

                if (FreeInventorySlots < 20 && HasReducibleItems())
                {
                    if (Player.Job == 18 /* FSH */ && GatherBuddy.Config.AutoGatherConfig.DeferReductionDuringFishingBuffs && (IsFishing || HasActiveFishingBuff()))
                    {
                        return;
                    }
                    else
                    {
                        ReduceItems(GatherBuddy.Config.AutoGatherConfig.AlwaysReduceAllItems);
                        return;
                    }
                }
            }

            if (TryUseAetherCannon())
            {
                return;
            }

            var next = _activeItemList.GetNextOrDefault();
            _currentRequestedTarget = next != default ? next.Item : null;

            if (next.Fish == null || next.FishingSpot?.Spearfishing == true)
            {
                ResetFishingApproachState();
            }

            if (next.Fish != null)
            {
                if (!GatherBuddy.Config.AutoGatherConfig.FishDataCollection)
                {
                    GatherBuddy.Log.Warning("[AutoGather] Fishing data collection opt-in is disabled. Enable fishing data collection in configuration or remove fish from auto-gather lists.");
                    Communicator.PrintError(
                        "자동 채집 목록에 물고기가 있지만 낚시 데이터 수집에 동의하지 않았습니다. 자동 채집을 계속할 수 없습니다. 설정에서 낚시 데이터 수집을 활성화하거나 자동 채집 목록에서 물고기를 제거하세요.");
                    AbortAutoGather();
                    return;
                }

                if (!AutoHook.Enabled)
                {
                    Communicator.PrintError(
                        "[GatherBuddyReborn] 자동 채집 목록에 물고기가 있지만 AutoHook이 설치되어 있지 않거나 활성화되지 않았습니다. 자동 채집을 계속할 수 없습니다. AutoHook을 설치하고 활성화하거나 자동 채집 목록에서 물고기를 제거하세요.");
                    AbortAutoGather();
                    return;
                }
            }

            if (Diadem.IsInside && GatherBuddy.Config.AutoGatherConfig.DiademFarmCloudedNodes && _activeItemList.IsCloudedNodeConsumed)
            {
                var currentWeather = EnhancedCurrentWeather.GetCurrentWeatherId();
                var hasUmbralTarget = false;
                foreach (var target in _activeItemList)
                {
                    if (target.Node?.NodeType == NodeType.Clouded && target.Node.UmbralWeather.Id == currentWeather)
                    {
                        hasUmbralTarget = true;
                        break;
                    }
                }

                if (hasUmbralTarget)
                {
                    GatherBuddy.Log.Information($"[Umbral] Gathered umbral node - leaving Diadem to reset session");
                    StopNavigation();
                    LeaveTheDiadem();
                    return;
                }
            }

            if (next == default)
            {
                if (!_activeItemList.HasItemsToGather)
                {
                    AbortAutoGather();
                    return;
                }

                if (GatherBuddy.CollectableManager?.IsRunning == true)
                {
                    AutoStatus = "소장품을 납품하는 중...";
                    return;
                }

                if (HasCollectables())
                {
                    AutoStatus = "소장품을 납품하는 중...";
                    GatherBuddy.CollectableManager?.Start(Collectables.CollectableRunSource.AutoGather);
                    return;
                }

                var waitAtAetheryte = false;
                if (GatherBuddy.Config.AutoGatherConfig.TeleportBetweenZones && GatherBuddy.Config.AutoGatherConfig.TeleportToNextNode)
                {
                    var nextTimed = _activeItemList.PeekNextTimed();
                    waitAtAetheryte = nextTimed != default;
                    if (waitAtAetheryte && nextTimed.Location.Territory.Id != currentTerritory)
                    {
                        // Replace next target and fall through to teleport to its location.
                        next = nextTimed;
                    }
                }

                if (!waitAtAetheryte && GatherBuddy.Config.AutoGatherConfig.GoHomeWhenIdle)
                {
                    if (GoHome())
                    {
                        return;
                    }
                }

                if (HasReducibleItems())
                {
                    if (Player.Job == 18 /* FSH */)
                    {
                        if (GatherBuddy.Config.AutoGatherConfig.DeferReductionDuringFishingBuffs && (IsFishing || HasActiveFishingBuff()))
                        {
                            return;
                        }
                        else
                        {
                            if (IsGathering)
                            {
                                QueueQuitFishingTasks();
                                return;
                            }

                            if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
                            {
                                TaskManager.Enqueue(() =>
                                {
                                    AutoHook.SetPluginState?.Invoke(false);
                                    AutoHook.SetAutoStartFishing?.Invoke(false);
                                });
                            }

                            ReduceItems(true, () =>
                            {
                                if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
                                {
                                    AutoHook.SetPluginState?.Invoke(true);
                                    AutoHook.SetAutoStartFishing?.Invoke(true);
                                }
                            });
                        }
                    }
                    else
                    {
                        ReduceItems(true);
                    }

                    return;
                }

                if (next == default)
                {
                    if (!Waiting)
                    {
                        Waiting = true;
                        _plugin.Ipc.AutoGatherWaiting();
                    }

                    AutoStatus = "채집할 수 있는 아이템이 없습니다.";
                    return;
                }
            }

            _currentRequestedTarget = next.Item;
            Waiting = false;

            if (next.Item.ItemData.IsCollectable
                 && !CheckCollectablesUnlocked(next.Location.GatheringType.ToGroup()))
            {
                AbortAutoGather();
                return;
            }

            if (RepairIfNeeded())
            {
                return;
            }

            if (GatherBuddy.CollectableManager?.IsRunning == true)
            {
                AutoStatus = "소장품을 납품하는 중...";
                return;
            }

            if (HasCollectables())
            {
                AutoStatus = "소장품을 납품하는 중...";
                GatherBuddy.CollectableManager?.Start(Collectables.CollectableRunSource.AutoGather);
                return;
            }

            if (!NavigationEnabled)
            {
                AutoStatus = "채집 지점을 기다리는 중입니다... (내비게이션 모드 꺼짐)";
                return;
            }

            var territoryId = currentTerritory;
            var targetTerritoryId = next.Location.Territory.Id;

            var canWalkToDiadem = territoryId == 886 && targetTerritoryId == Diadem.Territory.Id;
            if (!GatherBuddy.Config.AutoGatherConfig.TeleportBetweenZones && targetTerritoryId != territoryId && !canWalkToDiadem)
            {
                if (CurrentDestination != default)
                {
                    StopNavigation();
                }

                AutoStatus = $"Teleport is disabled, travel to {next.Location.Territory.Name} manually";
                return;
            }

            if ((territoryId == 129 && targetTerritoryId == 128
             || territoryId == 128 && targetTerritoryId == 129
             || territoryId == 132 && targetTerritoryId == 133
             || territoryId == 133 && targetTerritoryId == 132
             || territoryId == 130 && targetTerritoryId == 131
             || territoryId == 131 && targetTerritoryId == 130) && Lifestream.Enabled)
            {
                if (!Lifestream.IsBusy())
                {
                    if (Dalamud.Conditions[ConditionFlag.Gathering])
                    {
                        AutoStatus = "순간이동하기 전에 채집 창을 닫는 중...";
                        CloseGatheringAddons();
                        return;
                    }
                    AutoStatus = "에테라이트 망을 이용하는 중...";
                    StopNavigation();
                    var name = string.Empty;
                    var territorySheet = Dalamud.GameData.GetExcelSheet<TerritoryType>();
                    var aetheryteSheet = Dalamud.GameData.GetExcelSheet<Lumina.Excel.Sheets.Aetheryte>();

                    var targetTerritory = territorySheet.GetRow((uint)targetTerritoryId);
                    var aethernetShard = default(Lumina.Excel.Sheets.Aetheryte);
                    foreach (var a in aetheryteSheet)
                    {
                        if (a.Territory.RowId == targetTerritoryId && !a.IsAetheryte && a.AethernetName.RowId > 0)
                        {
                            aethernetShard = a;
                            break;
                        }
                    }

                    if (aethernetShard.RowId > 0)
                    {
                        name = aethernetShard.AethernetName.Value.Name.ToString();
                        if (aethernetShard.AethernetGroup > 0
                            && next.FishingSpot is { Spearfishing: false } fishingSpot
                            && _plugin.FishRecorder.GetPositionForFishingSpot(fishingSpot) is { } recordedPosition
                            && VendorNavigator.TryFindNearestShardInTerritory(targetTerritoryId, recordedPosition.Position,
                                out var nearerShard, out _, out _, aethernetShard.AethernetGroup))
                        {
                            name = nearerShard;
                        }
                    }
                    else
                    {
                        name = targetTerritory.PlaceName.Value.Name.ToString();
                    }

                    TaskManager.Enqueue(() => Lifestream.AethernetTeleport(name));
                    TaskManager.DelayNext(1000);
                    TaskManager.Enqueue(() => GenericHelpers.IsScreenReady());
                }

                return;
            }

            var housingWardTerritories = new uint[] { 339, 340, 341, 649, 641 };
            var isTargetHousingWard = housingWardTerritories.Contains((uint)targetTerritoryId);

            if (isTargetHousingWard && Lifestream.Enabled)
            {
                var canAccessFromCurrentTerritory = territoryId == 129 && targetTerritoryId == 339  // Limsa -> Mist
                                                  || territoryId is 130 or 131 && targetTerritoryId == 341  // Ul'dah -> Goblet
                                                  || territoryId == 132 && targetTerritoryId == 340  // Gridania -> Lavender
                                                  || territoryId == 418 && targetTerritoryId == 649  // Foundation -> Empyreum
                                                  || territoryId == 628 && targetTerritoryId == 641; // Kugane -> Shirogane

                if (canAccessFromCurrentTerritory)
                {
                    if (!Lifestream.IsBusy())
                    {
                        if (IsFishing)
                        {
                            if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
                            {
                                AutoHook.SetPluginState?.Invoke(false);
                                AutoHook.SetAutoStartFishing?.Invoke(false);
                            }
                            AutoStatus = "순간이동하기 전에 낚시를 종료하는 중...";
                            QueueQuitFishingTasks();
                            return;
                        }

                        if (Dalamud.Conditions[ConditionFlag.Gathering])
                        {
                            AutoStatus = "순간이동하기 전에 채집 창을 닫는 중...";
                            CloseGatheringAddons();
                            return;
                        }

                        AutoStatus = "주거 구역으로 순간이동하는 중...";
                        StopNavigation();

                        var wardCommand = targetTerritoryId switch
                        {
                            339 => "mist 1 1",
                            341 => "goblet 1 1",
                            340 => "lavender 1 1",
                            649 => "empyreum 1 1",
                            641 => "shirogane 1 1",
                            _ => ""
                        };

                        if (!string.IsNullOrEmpty(wardCommand))
                        {
                            TaskManager.Enqueue(() => Lifestream.ExecuteCommand(wardCommand));
                            TaskManager.DelayNext(1000);
                            TaskManager.Enqueue(() => GenericHelpers.IsScreenReady());
                        }
                    }

                    return;
                }
            }

            //Idyllshire to The Dravanian Hinterlands
            if (territoryId == 478 && next.Location.Territory.Id == 399)
            {
                IGameObject? aetheryte = null;
                var aetheryteDistance = float.MaxValue;
                foreach (var x in Dalamud.Objects)
                {
                    if (x.ObjectKind != ObjectKind.Aetheryte || !x.IsTargetable)
                    {
                        continue;
                    }

                    var distance = x.Position.DistanceToPlayer();
                    if (aetheryte == null || distance < aetheryteDistance)
                    {
                        aetheryte = x;
                        aetheryteDistance = distance;
                    }
                }
                if (aetheryte != null)
                {
                    if (aetheryte.Position.DistanceToPlayer() > 10)
                    {
                        AutoStatus = "에테라이트로 이동하는 중...";
                        if (!isPathing && !isPathGenerating)
                        {
                            Navigate(aetheryte.Position, false);
                        }
                    }
                    else if (!Lifestream.IsBusy())
                    {
                        if (Dalamud.Conditions[ConditionFlag.Gathering])
                        {
                            AutoStatus = "순간이동하기 전에 채집 창을 닫는 중...";
                            CloseGatheringAddons();
                            return;
                        }
                        AutoStatus = "순간이동하는 중...";
                        StopNavigation();
                        var xCoord = next.Location.DefaultXCoord;
                        var exit = xCoord < 2000 ? 91u : 92u;
                        var name = Dalamud.GameData.GetExcelSheet<Lumina.Excel.Sheets.Aetheryte>().GetRow(exit).AethernetName.Value.Name.ToString();

                        TaskManager.Enqueue(() => Lifestream.AethernetTeleport(name));
                        TaskManager.DelayNext(1000);
                        TaskManager.Enqueue(() => GenericHelpers.IsScreenReady());
                    }

                    return;
                }
            }

            if (territoryId == 886 && next.Location.Territory.Id == Diadem.Territory.Id)
            {
                if (JobAsGatheringType == GatheringType.Unknown)
                {
                    var requiredGatheringType = next.Location.GatheringType.ToGroup();
                    if (ChangeGearSet(requiredGatheringType, 2400))
                    {
                        return;
                    }
                    else
                    {
                        AbortAutoGather();
                        return;
                    }
                }

                var dutyNpc = FindGameObject(o => o.BaseId == 1031694);
                var selectStringAddon = Dalamud.GameGui.GetAddonByName("SelectString");
                var talkAddon = Dalamud.GameGui.GetAddonByName("Talk");
                var selectYesNoAddon = Dalamud.GameGui.GetAddonByName("SelectYesno");
                var contentsFinderConfirmAddon = Dalamud.GameGui.GetAddonByName("ContentsFinderConfirm");
                GatherBuddy.Log.Verbose($"Addons: {selectStringAddon}, {talkAddon}, {selectYesNoAddon}, {contentsFinderConfirmAddon}");
                if (dutyNpc != null && dutyNpc.Position.DistanceToPlayer() > 3)
                {
                    AutoStatus = "디아뎀 NPC로 이동하는 중...";
                    var point = Navigation.Query.Mesh.NearestPoint(dutyNpc.Position, 10, 10000).GetValueOrDefault(dutyNpc.Position);
                    if (CurrentDestination != point || !isPathing && !isPathGenerating)
                    {
                        Navigate(point, false);
                    }
                    return;
                }
                else if (dutyNpc != null)
                {
                    switch (Dalamud.Conditions[ConditionFlag.OccupiedInQuestEvent])
                    {
                        case false when contentsFinderConfirmAddon > 0:
                            {
                                var contents = new AddonMaster.ContentsFinderConfirm(contentsFinderConfirmAddon);
                                contents.Commence();
                                TaskManager.DelayNext(500);
                                TaskManager.Enqueue(() => _diademQueuingInProgress = false);
                                TaskManager.Enqueue(() => Dalamud.Conditions[ConditionFlag.BoundByDuty]);
                                return;
                            }
                        case false when contentsFinderConfirmAddon == nint.Zero
                         && selectStringAddon == nint.Zero
                         && selectYesNoAddon == nint.Zero:
                        unsafe
                        {
                            var targetSystem = TargetSystem.Instance();
                            if (targetSystem == null)
                            {
                                return;
                            }

                            TaskManager.Enqueue(StopNavigation);
                            TaskManager.Enqueue(()
                                => targetSystem->OpenObjectInteraction(
                                    (FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)dutyNpc.Address));
                            TaskManager.Enqueue(() => Dalamud.Conditions[ConditionFlag.OccupiedInQuestEvent]);
                            TaskManager.Enqueue(() => _diademQueuingInProgress = true);
                            return;
                        }
                        case true when selectStringAddon > 0:
                            {
                                var select = new AddonMaster.SelectString(selectStringAddon);
                                TaskManager.Enqueue(() => select.Entries[0].Select());
                                return;
                            }
                        case true when selectYesNoAddon > 0:
                            {
                                var yesNo = new AddonMaster.SelectYesno(selectYesNoAddon);
                                TaskManager.Enqueue(yesNo.Yes);
                                TaskManager.DelayNext(5000);
                                return;
                            }
                        case true when talkAddon > 0:
                            {
                                var talk = new AddonMaster.Talk(talkAddon);
                                TaskManager.Enqueue(talk.Click);
                                return;
                            }
                    }
                }
            }

            if (territoryId != Diadem.Territory.Id && territoryId != 886 && next.Location.Territory == Diadem.Territory && Lifestream.Enabled)
            {
                if (!Lifestream.IsBusy())
                {
                    AutoStatus = "순간이동하는 중...";
                    StopNavigation();
                    TaskManager.Enqueue(() => Lifestream.ExecuteCommand("firmament"));
                    TaskManager.Enqueue(() => !Lifestream.IsBusy(), 30000);
                }
                return;
            }

            var forcedAetheryte = Array.Find(ForcedAetherytes.ZonesWithoutAetherytes, z => z.ZoneId == next.Location.Territory.Id);
            if (forcedAetheryte.ZoneId != 0
             && GatherBuddy.GameData.Aetherytes[forcedAetheryte.AetheryteId].Territory.Id == territoryId)
            {
                var needsLifestream = territoryId == 478 || territoryId == 129 || territoryId == 128 || territoryId == 132 || territoryId == 133 || territoryId == 130 || territoryId == 131;
                if (needsLifestream && !Lifestream.Enabled)
                {
                    AutoStatus = $"Lifestream을 설치하거나 {next.Location.Territory.Name}(으)로 직접 순간이동하세요.";
                }
                else
                {
                    AutoStatus = "수동으로 순간이동해야 합니다.";
                }

                return;
            }

            var housingWardTerritoriesCheck = new uint[] { 339, 340, 341, 649, 641 };
            if (housingWardTerritoriesCheck.Contains((uint)targetTerritoryId) && !Lifestream.Enabled)
            {
                AutoStatus = "주거 구역에 접근하려면 Lifestream을 설치하세요.";
                return;
            }

            // At this point, we are definitely going to gather something, so we may go home after that.
            if (Lifestream.Enabled)
            {
                Lifestream.Abort();
            }

            WentHome = false;

            var isInSameCityPair = territoryId is 128 or 129 && targetTerritoryId is 128 or 129
                                || territoryId is 132 or 133 && targetTerritoryId is 132 or 133
                                || territoryId is 130 or 131 && targetTerritoryId is 130 or 131;

            if (next.Location.Territory.Id != territoryId && !isInSameCityPair)
            {
                if (Dalamud.Conditions[ConditionFlag.BoundByDuty] && !Diadem.IsInside)
                {
                    AutoStatus = "임무 수행 중에는 순간이동할 수 없습니다.";
                    return;
                }
                else if (Diadem.IsInside)
                {
                    LeaveTheDiadem();
                    return;
                }

                if (Dalamud.Conditions[ConditionFlag.Gathering]
                 || Dalamud.Conditions[ConditionFlag.ExecutingGatheringAction]
                 || Dalamud.Conditions[ConditionFlag.Occupied]
                 || Dalamud.Conditions[ConditionFlag.Fishing]
                 || Dalamud.Conditions[ConditionFlag.Casting]
                 || Dalamud.Conditions[ConditionFlag.Mounting]
                 || Dalamud.Conditions[ConditionFlag.Mounting71])
                {
                    AutoStatus = "순간이동하기 전에 현재 행동이 끝나기를 기다리는 중...";
                    return;
                }

                if (TaskManager.IsBusy)
                {
                    AutoStatus = "순간이동하기 전에 현재 작업이 끝나기를 기다리는 중...";
                    return;
                }

                if (Environment.TickCount64 - _lastNodeInteractionTime < 5000)
                {
                    AutoStatus = "최근 채집 지점과 상호작용했으므로 잠시 기다린 후 순간이동합니다...";
                    return;
                }

                AutoStatus = "순간이동하는 중...";
                StopNavigation();

                if (!MoveToTerritory(next.Location))
                {
                    AbortAutoGather();
                }

                return;
            }

            var targetGatheringType = next.Location.GatheringType.ToGroup();

            var config = next.Fish != null
                ? MatchConfigPreset(next.Fish)
                : MatchConfigPreset(next.Gatherable);

            if (DoUseConsumablesWithoutCastTime(config))
            {
                return;
            }

            if (JobAsGatheringType != targetGatheringType)
            {
                if (!ChangeGearSet(targetGatheringType, 2400))
                {
                    AbortAutoGather();
                }

                return;
            }

            if (next.Fish != null)
            {
                if (next.FishingSpot?.Spearfishing == true)
                {
                    DoNodeMovement(next, config);
                    return;
                }

                DoFishMovement(next);
                return;
            }


            if (next.Gatherable != null)
            {
                DoNodeMovement(next, config);
                return;
            }

            AutoStatus = "제어 루프가 예기치 않게 종료되었습니다. 이 오류를 제보해 주세요.";
            return;
        }

        public readonly Dictionary<GatherTarget, (Vector3 Position, Angle Rotation, DateTime Expiration)> FishingSpotData = [];
        private readonly Dictionary<Vector3, DateTime> _fishingSpotDismountAttempts = [];

        private KeyValuePair<GatherTarget, (Vector3 Position, Angle Rotation, DateTime Expiration)> FindFishingSpotEntry(GatherTarget target)
        {
            var spotId = target.FishingSpot?.Id;
            foreach (var entry in FishingSpotData)
            {
                if (entry.Key.FishingSpot?.Id == spotId)
                {
                    return entry;
                }
            }

            return default;
        }

        private Classes.FishingSpot? _aethernetFishingSpot;
        private bool _fishingAethernetAttempted;

        private bool TryUseFishingAethernet(Classes.FishingSpot spot, Vector3 destination)
        {
            if (_aethernetFishingSpot != spot)
            {
                _aethernetFishingSpot = spot;
                _fishingAethernetAttempted = false;
            }

            if (_fishingAethernetAttempted || !Lifestream.Enabled || IsGathering || IsFishing
                || Player.Object == null || Dalamud.ClientState.TerritoryType != spot.Territory.Id
                || Dalamud.Conditions[ConditionFlag.Casting] || Dalamud.Conditions[ConditionFlag.Occupied])
            {
                return false;
            }

            var activeId = Lifestream.ActiveAetheryteId;
            if (activeId == 0 || Lifestream.IsBusy())
            {
                return false;
            }

            var source = Dalamud.GameData.GetExcelSheet<Lumina.Excel.Sheets.Aetheryte>().GetRowOrDefault(activeId);
            if (source is not { AethernetGroup: > 0 } active || active.Territory.RowId != spot.Territory.Id)
            {
                return false;
            }

            _fishingAethernetAttempted = true;
            if (!VendorNavigator.TryFindNearestShardInTerritory(spot.Territory.Id, destination,
                    out var shard, out var remainingDistance, out var shardDistanceToPlayer, active.AethernetGroup))
            {
                return false;
            }

            var player = Player.Position;
            var directDistance = Vector2.Distance(new Vector2(player.X, player.Z), new Vector2(destination.X, destination.Z));
            if (shardDistanceToPlayer <= 10f || directDistance - remainingDistance < 15f)
            {
                return false;
            }

            StopNavigation();
            if (!Lifestream.AethernetTeleport(shard))
            {
                return false;
            }

            AutoStatus = $"에테라이트 망으로 {shard}(으)로 이동하는 중...";
            GatherBuddy.Log.Debug($"[AutoGather] Fishing aethernet to '{shard}' for '{spot.Name}': direct={directDistance:F1}y, remaining={remainingDistance:F1}y");
            TaskManager.DelayNext(1000);
            TaskManager.Enqueue(() => !Lifestream.Enabled || !Lifestream.IsBusy(), 30000);
            return true;
        }

        private void DoFishMovement(GatherTarget next)
        {
            Debug.Assert(next.Fish != null);
            Debug.Assert(next.FishingSpot != null);

            var fish = next;
            var territoryId = Dalamud.ClientState.TerritoryType;

            var isPathGenerating = IsPathGenerating;
            var isPathing = IsPathing;

            EnsureFishingApproachTarget(fish);
            if (_fishingApproachRecoveryPending)
            {
                if (_advancedUnstuck.IsRunning)
                {
                    AutoStatus = "낚시 복구를 진행 중입니다...";
                    return;
                }

                _fishingApproachRecoveryPending = false;
            }

            if (!FishingSpotData.TryGetValue(fish, out var fishingSpotData))
            {
                var existingEntryForSameSpot = FindFishingSpotEntry(fish);
                if (existingEntryForSameSpot.Key.Fish != null)
                {
                    GatherBuddy.Log.Information($"[AutoGather] Reusing position for same fishing spot (switching from {existingEntryForSameSpot.Key.Fish.Name[GatherBuddy.Language]} to {fish.Fish!.Name[GatherBuddy.Language]})");
                    FishingSpotData.Add(fish, existingEntryForSameSpot.Value);
                    SetFishingApproachPosition(fish, existingEntryForSameSpot.Value.Position);

                    if (IsFishing)
                    {
                        if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
                        {
                            AutoHook.SetPluginState?.Invoke(false);
                            AutoHook.SetAutoStartFishing?.Invoke(false);
                        }
                        AutoStatus = "대상을 변경하기 위해 낚시를 중단하는 중...";
                        QueueQuitFishingTasks();
                    }

                    return;
                }

                if (IsFishing)
                {
                    if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
                    {
                        AutoHook.SetPluginState?.Invoke(false);
                        AutoHook.SetAutoStartFishing?.Invoke(false);
                    }
                    AutoStatus = "대상을 변경하기 위해 낚시를 중단하는 중...";
                    QueueQuitFishingTasks();
                    return;
                }

                var selectingAlternate = _failedFishingApproachPositions.Count > 0;
                var positionData = selectingAlternate
                    ? _plugin.FishRecorder.GetPositionForFishingSpot(fish!.FishingSpot, _failedFishingApproachPositions, Player.Position)
                    : _plugin.FishRecorder.GetPositionForFishingSpot(fish!.FishingSpot);
                if (!positionData.HasValue)
                {
                    if (_failedFishingApproachPositions.Count > 0)
                    {
                        var failedPositions = FormatFailedFishingPositions();
                        GatherBuddy.Log.Error(
                            $"[AutoGather] No untried fishing positions remain for {fish.Fish!.Name[GatherBuddy.Language]} at {fish.FishingSpot.Name}; failed={failedPositions}; destination={CurrentDestination}; pathing={IsPathing}; generating={IsPathGenerating}");
                        AbortAutoGather($"{fish.FishingSpot.Name}에서 아직 시도하지 않은 낚시 위치가 없습니다.");
                        return;
                    }

                    Communicator.PrintError(
                        $"낚시터 {fish.FishingSpot.Name}의 위치 데이터가 없습니다. 자동 낚시를 계속할 수 없습니다. GBR이 위치를 파악할 수 있도록 해당 낚시터에서 수동으로 한 번 이상 낚시하세요.");
                    AbortAutoGather();
                    return;
                }

                if (selectingAlternate)
                {
                    var alternateDistance = positionData.Value.Position.DistanceToPlayer();
                    if (alternateDistance > MaxFishingAlternateDistance)
                    {
                        var failedPositions = FormatFailedFishingPositions();
                        GatherBuddy.Log.Error(
                            $"[AutoGather] Nearest untried fishing position for {fish.Fish!.Name[GatherBuddy.Language]} at {fish.FishingSpot.Name} is {alternateDistance:F1}y away, exceeding the {MaxFishingAlternateDistance:F1}y recovery limit; failed={failedPositions}; destination={CurrentDestination}; pathing={IsPathing}; generating={IsPathGenerating}");
                        AbortAutoGather($"가장 가까운 미시도 낚시 위치가 {alternateDistance:F1}y 떨어져 있어 이동하지 않고 자동 채집을 중단합니다.");
                        return;
                    }
                }

                FishingSpotData.Add(fish, (positionData.Value.Position, positionData.Value.Rotation, DateTime.MaxValue));
                SetFishingApproachPosition(fish, positionData.Value.Position);
                return;
            }

            if (_fishingApproachPosition == default)
            {
                SetFishingApproachPosition(fish, fishingSpotData.Position);
            }

            if (TryUseFishingAethernet(next.FishingSpot!, fishingSpotData.Position))
            {
                return;
            }

            if (next.Fish.UmbralWeather.IsUmbral)
            {
                var currentWeather = EnhancedCurrentWeather.GetCurrentWeatherId();
                if (next.Fish.UmbralWeather.Id != currentWeather)
                {
                    if (IsGathering)
                    {
                        if (IsFishing && AutoHook.Enabled)
                        {
                            AutoHook.SetAutoStartFishing?.Invoke(false);
                        }
                        else
                        {
                            CleanupAutoHook();
                            QueueQuitFishingTasks();
                        }
                    }
                    else
                    {
                        AutoStatus = "올바른 특수 날씨가 나타나기를 기다리는 중입니다.";
                    }

                    return;
                }
            }

            if (_fishDetectedPlayer)
            {
                _fishDetectedPlayer = false;
                _processingFishingToast = true;

                if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
                {
                    AutoHook.SetPluginState?.Invoke(false);
                    AutoHook.SetAutoStartFishing?.Invoke(false);
                }

                if (_consecutiveAmissCount == 1)
                {
                    GatherBuddy.Log.Warning($"[AutoGather] First amiss detection - relocating within spot...");
                    var oldPosition = fishingSpotData.Position;

                    const float MinRelocationDistance = 10.0f;
                    var positionData = _plugin.FishRecorder.GetPositionForFishingSpot(
                        fish!.FishingSpot,
                        oldPosition,
                        MinRelocationDistance,
                        _failedFishingApproachPositions);

                    if (!positionData.HasValue)
                    {
                        _processingFishingToast = false;
                        Communicator.PrintError(
                            $"낚시터 {fish.FishingSpot.Name}의 대체 위치 데이터가 없습니다. 자동 낚시를 계속할 수 없습니다.");
                        AbortAutoGather();
                        return;
                    }

                    var newPos = positionData.Value.Position;
                    var newRot = positionData.Value.Rotation;
                    var dist = Vector3.Distance(newPos, oldPosition);

                    GatherBuddy.Log.Information($"[AutoGather] Relocating within '{fish.FishingSpot.Name}' " +
                              $"from {oldPosition} to {newPos}, distance={dist}y");

                    FishingSpotData[fish] = (newPos, newRot, DateTime.MaxValue);
                    SetFishingApproachPosition(fish, newPos);

                    AutoStatus = "물고기가 감지되었습니다! 위치를 옮겨 기다리는 중...";
                    QueueQuitFishingTasks();

                    TaskManager.DelayNext(30000);
                    TaskManager.Enqueue(() =>
                    {
                        _processingFishingToast = false;
                        GatherBuddy.Log.Information("[AutoGather] Wait complete, resuming fishing...");
                        return true;
                    });
                }
                else if (!GatherBuddy.Config.AutoGatherConfig.TeleportBetweenZones)
                {
                    GatherBuddy.Log.Warning($"[AutoGather] Persistent amiss (count: {_consecutiveAmissCount}) - teleport is disabled, waiting at the current location...");

                    AutoStatus = "물고기가 계속 경계하고 있습니다. 텔레포가 꺼져 있어 대기 중입니다...";
                    QueueQuitFishingTasks();
                    TaskManager.DelayNext(10000);
                    TaskManager.Enqueue(() =>
                    {
                        _consecutiveAmissCount = 0;
                        _processingFishingToast = false;
                        return true;
                    });
                }
                else
                {
                    GatherBuddy.Log.Warning($"[AutoGather] Persistent amiss (count: {_consecutiveAmissCount}) - teleporting out of zone to clear state...");

                    AutoStatus = "이상 상태가 지속됩니다! 초기화를 위해 다른 곳으로 순간이동합니다...";
                    QueueQuitFishingTasks();

                    TaskManager.Enqueue(() =>
                    {
                        var wentHome = GoHome();
                        if (wentHome)
                        {
                            GatherBuddy.Log.Information("[AutoGather] Teleported home. Waiting before returning to fishing spot...");
                        }
                        else
                        {
                            GatherBuddy.Log.Warning("[AutoGather] Could not teleport home (Lifestream not available?). Waiting at current location...");
                        }
                        return true;
                    });

                    TaskManager.DelayNext(10000);

                    TaskManager.Enqueue(() =>
                    {
                        _consecutiveAmissCount = 0;
                        _processingFishingToast = false;
                        WentHome = false;
                        GatherBuddy.Log.Information("[AutoGather] Amiss cleared by zone teleport. Returning to fishing spot...");
                        AutoStatus = "낚시 지점으로 돌아가는 중...";
                        return true;
                    });
                }

                return;
            }

            if (IsFishing)
            {
                if (GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes > 0)
                {
                    GatherBuddy.Log.Verbose($"[AutoGather] IsFishing block entered, timer will be checked. MaxFishingSpotMinutes={GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes}, Expiration={fishingSpotData.Expiration}");
                }
                if (_fishWaryDetected)
                {
                    _fishWaryDetected = false;
                    _processingFishingToast = true;
                    GatherBuddy.Log.Information($"[AutoGather] Fish wary warning - doing simple relocation (not counted toward amiss)...");

                    var oldPosition = fishingSpotData.Position;
                    const float MinRelocationDistance = 10.0f;
                    var positionData = _plugin.FishRecorder.GetPositionForFishingSpot(
                        fish!.FishingSpot,
                        oldPosition,
                        MinRelocationDistance,
                        _failedFishingApproachPositions);

                    if (positionData.HasValue)
                    {
                        var newPos = positionData.Value.Position;
                        var newRot = positionData.Value.Rotation;
                        var dist = Vector3.Distance(newPos, oldPosition);

                        GatherBuddy.Log.Information($"[AutoGather] Wary relocation: {oldPosition} → {newPos}, distance={dist}y");
                        FishingSpotData[fish] = (newPos, newRot, DateTime.MaxValue);
                        SetFishingApproachPosition(fish, newPos);

                        if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
                        {
                            AutoHook.SetPluginState?.Invoke(false);
                            AutoHook.SetAutoStartFishing?.Invoke(false);
                        }

                        AutoStatus = "물고기가 경계하고 있습니다. 위치를 옮기는 중...";
                        QueueQuitFishingTasks();

                        TaskManager.Enqueue(() =>
                        {
                            _processingFishingToast = false;
                            GatherBuddy.Log.Debug("[AutoGather] Wary processing complete, ready for new toasts.");
                            return true;
                        });
                    }
                    else
                    {
                        _processingFishingToast = false;
                        GatherBuddy.Log.Warning("[AutoGather] No alternate position for wary relocation, continuing...");
                    }

                    return;
                }

                if (GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes > 0 && fishingSpotData.Expiration < DateTime.Now)
                {
                    GatherBuddy.Log.Information($"[AutoGather] Fishing spot timer expired ({GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes} minutes), relocating...");
                    var oldPosition = fishingSpotData.Position;

                    const float MinRelocationDistance = 10.0f;
                    var positionData = _plugin.FishRecorder.GetPositionForFishingSpot(
                        fish!.FishingSpot,
                        oldPosition,
                        MinRelocationDistance,
                        _failedFishingApproachPositions);

                    if (!positionData.HasValue)
                    {
                        Communicator.PrintError(
                            $"낚시터 {fish.FishingSpot.Name}의 대체 위치 데이터가 없습니다. 자동 낚시를 계속할 수 없습니다.");
                        AbortAutoGather();
                        return;
                    }

                    var newPos = positionData.Value.Position;
                    var newRot = positionData.Value.Rotation;
                    var dist = Vector3.Distance(newPos, oldPosition);

                    GatherBuddy.Log.Debug($"[AutoGather] Relocating fishing spot for '{fish.FishingSpot.Name}' " +
                                  $"from {oldPosition} to {newPos}, distance={dist}");

                    FishingSpotData[fish] = (newPos, newRot, DateTime.MaxValue);
                    SetFishingApproachPosition(fish, newPos);

                    if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
                    {
                        AutoHook.SetPluginState?.Invoke(false);
                        AutoHook.SetAutoStartFishing?.Invoke(false);
                    }

                    AutoStatus = "새 낚시 지점으로 이동하기 위해 낚시를 중단하는 중...";
                    QueueQuitFishingTasks();
                    return;
                }

                DoFishingTasks(next);
                return;
            }

            if (GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes > 0 && fishingSpotData.Expiration < DateTime.Now)
            {
                GatherBuddy.Log.Debug("[AutoGather] Time for a new fishing spot!");
                var oldPosition = fishingSpotData.Position;

                const float MinRelocationDistance = 10.0f;
                var positionData = _plugin.FishRecorder.GetPositionForFishingSpot(
                    fish!.FishingSpot,
                    oldPosition,
                    MinRelocationDistance,
                    _failedFishingApproachPositions);

                if (!positionData.HasValue)
                {
                    Communicator.PrintError(
                        $"낚시터 {fish.FishingSpot.Name}의 대체 위치 데이터가 없습니다. 자동 낚시를 계속할 수 없습니다.");
                    AbortAutoGather();
                    return;
                }

                var newPos = positionData.Value.Position;
                var newRot = positionData.Value.Rotation;
                var dist = Vector3.Distance(newPos, oldPosition);

                GatherBuddy.Log.Debug($"[AutoGather] Relocating fishing spot for '{fish.FishingSpot.Name}' " +
                              $"from {oldPosition} to {newPos}, distance={dist}");

                FishingSpotData[fish] = (newPos, newRot, DateTime.MaxValue);
                SetFishingApproachPosition(fish, newPos);

                AutoStatus = "새 낚시 지점으로 이동하는 중...";
                MoveToFishingSpot(newPos, newRot);
                return;
            }

            var distanceToFishingSpot = Vector3.Distance(fishingSpotData.Position, Player.Position);
            var pathEndedNearFishingSpot = !isPathing && !isPathGenerating
                && CurrentDestination == fishingSpotData.Position
                && distanceToFishingSpot <= FishingArrivalTolerance;
            if (distanceToFishingSpot < 1f || pathEndedNearFishingSpot)
            {
                if (IsPathing || IsPathGenerating)
                {
                    StopNavigation();
                }

                if (Dalamud.Conditions[ConditionFlag.Mounted])
                {
                    if (!_fishingSpotDismountAttempts.TryGetValue(fishingSpotData.Position, out var firstAttempt))
                    {
                        _fishingSpotDismountAttempts[fishingSpotData.Position] = DateTime.Now;
                    }
                    else if ((DateTime.Now - firstAttempt).TotalSeconds > 5)
                    {
                        FailFishingApproach(fish, "failed to dismount for more than 5s", "이곳에는 착륙할 수 없습니다. 주변 위치를 선택하기 전에 복구를 진행합니다...", false, true);
                        return;
                    }

                    EnqueueDismount();
                    AutoStatus = "탈것에서 내리는 중...";
                    return;
                }

                if (_fishingSpotDismountAttempts.ContainsKey(fishingSpotData.Position))
                {
                    _fishingSpotDismountAttempts.Remove(fishingSpotData.Position);
                }

                var playerAngle = new Angle(Player.Rotation);
                if (!playerAngle.AlmostEqual(fishingSpotData.Rotation, 1.Degrees().Rad))
                {
                    TaskManager.Enqueue(() => SetRotation(fishingSpotData.Rotation));
                    _fishingSpotArrivalTime.Remove(fish);
                    AutoStatus = "방향을 조정하는 중...";
                    return;
                }

                if (TaskManager.IsBusy)
                {
                    AutoStatus = "방향 조정이 끝나기를 기다리는 중...";
                    return;
                }

                if (!_fishingSpotArrivalTime.ContainsKey(fish))
                {
                    _fishingSpotArrivalTime[fish] = DateTime.Now;
                }

                var timeSinceArrival = (DateTime.Now - _fishingSpotArrivalTime[fish]).TotalSeconds;
                if (timeSinceArrival < 1.0)
                {
                    AutoStatus = $"낚시 가능 여부를 확인하기 위해 기다리는 중 ({1.0 - timeSinceArrival:F1}초)...";
                    return;
                }

                if (fishingSpotData.Expiration == DateTime.MaxValue && GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes > 0)
                {
                    var newExpiration = DateTime.Now.AddMinutes(GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes);
                    FishingSpotData[fish] = (fishingSpotData.Position, fishingSpotData.Rotation, newExpiration);
                    GatherBuddy.Log.Information($"[AutoGather] Started fishing spot timer: {GatherBuddy.Config.AutoGatherConfig.MaxFishingSpotMinutes} minutes");
                }
                else
                {
                    GatherBuddy.Log.Debug($"Fishing Spot is valid for {(fishingSpotData.Expiration - DateTime.Now).TotalSeconds} seconds");
                }


                uint castStatus;
                unsafe
                {
                    castStatus = ActionManager.Instance()->GetActionStatus(ActionType.Action, 289);
                }

                if (castStatus != 0)
                {
                    GatherBuddy.Log.Debug($"[AutoGather] Cast action status is {castStatus}, checking if jiggle needed");

                    var attemptCount = _jiggleAttempts.GetValueOrDefault(fish, 0);
                    if (attemptCount >= 3)
                    {
                        FailFishingApproach(fish, $"Cast remained unavailable after {attemptCount} jiggle attempts", "위치 조정 시도가 너무 많습니다. 주변의 다른 지점을 찾습니다...", false, false);
                        return;
                    }

                    if ((DateTime.Now - _lastJiggleTime).TotalSeconds < 5)
                    {
                        GatherBuddy.Log.Debug($"[AutoGather] Jiggle on cooldown, {5 - (DateTime.Now - _lastJiggleTime).TotalSeconds:F0}s remaining");
                        return;
                    }

                    GatherBuddy.Log.Information($"[AutoGather] Cast unavailable (status: {castStatus}), attempting position adjustment (attempt {attemptCount + 1}/3)");

                    Vector3 newPos;
                    var newRotation = fishingSpotData.Rotation;

                    var forwardDirection = new Vector3(
                        (float)System.Math.Sin(Player.Rotation),
                        0,
                        (float)System.Math.Cos(Player.Rotation)
                    );

                    var stepSize = 1.0f;
                    var testPos = Player.Position + forwardDirection * stepSize;
                    var meshPoint = Navigation.Query.Mesh.NearestPoint(testPos, 0.5f, 1.0f);
                    if (meshPoint.HasValue)
                    {
                        newPos = meshPoint.Value;
                        GatherBuddy.Log.Information($"[AutoGather] Moving {stepSize:F1}y forward in facing direction");
                    }
                    else
                    {
                        GatherBuddy.Log.Warning("[AutoGather] Could not find valid adjustment position on navmesh");
                        _jiggleAttempts[fish] = attemptCount + 1;
                        _lastJiggleTime = DateTime.Now;
                        return;
                    }

                    _jiggleAttempts[fish] = attemptCount + 1;
                    FishingSpotData[fish] = (newPos, newRotation, fishingSpotData.Expiration);
                    _lastJiggleTime = DateTime.Now;

                    AutoStatus = "낚시를 위해 위치를 조정하는 중...";
                    MoveToFishingSpot(newPos, newRotation);
                    return;
                }
                else
                {
                    if (_jiggleAttempts.ContainsKey(fish))
                    {
                        GatherBuddy.Log.Information($"[AutoGather] Cast now available after jiggle, clearing attempt counter");
                        _jiggleAttempts.Remove(fish);
                    }
                }

                StopNavigation();
                AutoStatus = "낚시 중...";
                DoFishingTasks(next);
                return;
            }

            AutoStatus = "낚시 지점으로 이동하는 중...";
            if (!CheckFishingApproachProgress(fish, fishingSpotData.Position, isPathing, isPathGenerating))
            {
                return;
            }

            if (CurrentDestination != fishingSpotData.Position)
            {
                StopNavigation();
                var autoHookArmed =
                    GatherBuddy.Config.AutoGatherConfig.UseAutoHook
                    && AutoHook.Enabled
                    && AutoHook.GetAutoStartFishing?.Invoke() == true;

                if (IsGathering || IsFishing || autoHookArmed)
                {
                    AutoStatus = "대상을 변경하기 위해 낚시를 중단하는 중...";
                    QueueQuitFishingTasks();
                    return;
                }

                MoveToFishingSpot(fishingSpotData.Position, fishingSpotData.Rotation);
            }
        }

        private bool DoNodeMovementDiadem(GatherTarget next, ConfigPreset config)
        {
            Debug.Assert(next.Gatherable != null);
            Debug.Assert(next.Node != null);

            var player = Player.Position;

            // ActiveItemsList prioritizes umbral items with matching weather,
            // so we only need to check the first item in the list.
            // Let the normal navigation logic handle Skybuilders' Tools quest items and Umbral nodes.

            if (next.Node.NodeType == NodeType.Clouded)
            {
                var currentWeather = EnhancedCurrentWeather.GetCurrentWeatherId();
                if (next.Node.UmbralWeather.Id != currentWeather || _activeItemList.IsCloudedNodeConsumed)
                {
                    AutoStatus = "올바른 특수 날씨가 나타나기를 기다리는 중입니다.";
                    StopNavigation();
                    return true;
                }

                // Check if the node hasn't spawned due to a game bug.
                var flag = TimedNodePosition;
                var nodeId = FirstNodeId(next.Node.WorldPositions);
                if (flag.HasValue && Vector2.Distance(flag.Value, player.ToVector2()) < NodeVisibilityDistance
                    && FindGameObject(o => o.ObjectKind == ObjectKind.GatheringPoint && o.IsTargetable && nodeId == o.BaseId) == null)
                {
                    GatherBuddy.Log.Warning("Looks like the Clouded node hasn't spawned due to a game bug. Trying to move away.");

                    // Pick a random node far away and move there.
                    var pos = Vector3.Zero;
                    var farPositions = 0;
                    foreach (var diademNode in GatherBuddy.GameData.GatheringNodes.Values)
                    {
                        if (diademNode.Territory != Diadem.Territory)
                        {
                            continue;
                        }

                        foreach (var positions in diademNode.WorldPositions.Values)
                        {
                            foreach (var position in positions)
                            {
                                if (Vector2.DistanceSquared(position.ToVector2(), flag.Value) > 200f * 200f && Random.Shared.Next(++farPositions) == 0)
                                {
                                    pos = position;
                                }
                            }
                        }
                    }

                    Navigate(pos, true, direct: true);
                    TaskManager.Enqueue(() => !IsPathGenerating);
                    TaskManager.Enqueue(() => FindGameObject(o => o.ObjectKind == ObjectKind.GatheringPoint && nodeId == o.BaseId) == null || !IsPathing, 10000);
                    TaskManager.Enqueue(StopNavigation);

                    AutoStatus = "오류가 발생한 흐린 채집 지점을 초기화하는 중...";
                    return true;
                }
                return false;
            }

            if (next.Item is Gatherable oddlyDelicateCandidate && Diadem.OddlyDelicateItems.Contains(oddlyDelicateCandidate))
            {
                return false;
            }

            // For regular nodes, we go in a full circle along the pre-calculated optimal path.
            var path = Diadem.ShortestPaths[JobAsGatheringType];
            if (_diademPathIndex == -1)
            {
                // Find the closest node to start the path.
                var closestDist = float.PositiveInfinity;
                for (var i = 0; i < path.Length; i++)
                {
                    if (!_diadem.IsNodeAvailable(path[i]))
                    {
                        continue;
                    }

                    var positionSum = Vector3.Zero;
                    var positionCount = 0;
                    foreach (var position in WorldData.WorldLocationsByNodeId[path[i]])
                    {
                        if (!IsBlacklisted(position))
                        {
                            positionSum += position;
                            ++positionCount;
                        }
                    }

                    if (positionCount == 0)
                    {
                        continue;
                    }

                    var dist = Vector3.Distance(player, positionSum / positionCount);
                    // If there are several close nodes within 50y of each other, pick the one with the lowest index.
                    if (dist + 50f < closestDist)
                    {
                        closestDist = dist;
                        _diademPathIndex = i;
                    }
                }
            }
            else
            {
                var prevIndex = _diademPathIndex;
                while (!_diadem.IsNodeAvailable(path[_diademPathIndex]) || WorldData.WorldLocationsByNodeId[path[_diademPathIndex]].TrueForAll(IsBlacklisted))
                {
                    _diademPathIndex = (_diademPathIndex + 1) % path.Length;
                    if (prevIndex == _diademPathIndex)
                    {
                        _diademPathIndex = -1;
                        break;
                    }
                }
            }

            if (_diademPathIndex < 0)
            {
                Enabled = false;
                AutoStatus = "No available Diadem nodes on the route";
                return true;
            }

            var nextNodeId = path[_diademPathIndex];
            var nextNode = FindGameObject(o => o.ObjectKind == ObjectKind.GatheringPoint && o.BaseId == nextNodeId && o.IsTargetable);
            if (nextNode != null)
            {
                if (IsBlacklisted(nextNode.Position))
                {
                    _diademPathIndex = (_diademPathIndex + 1) % path.Length;
                }
                else
                {
                    AutoStatus = $"다음 디아뎀 채집 지점으로 이동하는 중 ({Vector3.Distance(player, nextNode.Position):F0}y)...";
                    var pos = nextNode.Position;
                    if (TryWindmireJump(ref pos))
                    {
                        Navigate(pos, ShouldFly(pos), direct: true, nodeId: nextNode.BaseId);
                    }
                    else
                    {
                        MoveToCloseNode(nextNode, next.Gatherable!, config);
                    }
                }
            }
            else
            {
                var nodeId = path[_diademPathIndex];
                var nodePositions = WorldData.WorldLocationsByNodeId[nodeId];
                if (nodePositions.Count == 0)
                {
                    throw new InvalidOperationException($"Diadem node {nodeId} has no known positions.");
                }

                var pos = nodePositions[0];
                var posDistance = Vector3.DistanceSquared(pos, player);
                for (var i = 1; i < nodePositions.Count; ++i)
                {
                    var distance = Vector3.DistanceSquared(nodePositions[i], player);
                    if (distance < posDistance)
                    {
                        pos = nodePositions[i];
                        posDistance = distance;
                    }
                }

                AutoStatus = $"다음 디아뎀 채집 지점으로 이동하는 중 ({Vector3.Distance(player, pos):F0}y)...";

                var jump = TryWindmireJump(ref pos);
                Navigate(pos, ShouldFly(pos), direct: jump, nodeId: nodeId);
            }
            return true;
        }

        private static bool TryWindmireJump(ref Vector3 destination)
        {
            if (!GatherBuddy.Config.AutoGatherConfig.DiademWindmireJumps)
            {
                return false;
            }

            var pos = destination;
            var player = Player.Position;

            var windmire = Vector3.Zero;
            var windmireDistance = float.MaxValue;
            foreach (var (jumpFrom, jumpTo) in Diadem.Windmires)
            {
                var distance = Vector3.Distance(player, jumpFrom) + Vector3.Distance(jumpTo, pos);
                if (distance < windmireDistance)
                {
                    windmire = jumpFrom;
                    windmireDistance = distance;
                }
            }

            var directDistance = Vector3.Distance(player, pos);

            // Use Windmire only if it provides a 2x advantage in distance.
            if (windmireDistance * 2f < directDistance)
            {
                destination = windmire;
                return true;
            }
            return false;
        }

        private void DoNodeMovement(GatherTarget next, ConfigPreset config)
        {
            if (Diadem.IsInside)
            {
                if (DoNodeMovementDiadem(next, config))
                {
                    return;
                }

                _diademPathIndex = -1;
            }

            var allPositions = new List<(uint Id, Vector3 Position)>();
            foreach (var (worldNodeId, worldPositions) in next.Location.WorldPositions)
            {
                if (VisitedNodes.Contains(worldNodeId))
                {
                    continue;
                }

                foreach (var worldPosition in worldPositions)
                {
                    if (!IsBlacklisted(worldPosition))
                    {
                        allPositions.Add((worldNodeId, worldPosition));
                    }
                }
            }

            var isSpearfishing = next.Fish?.IsSpearFish == true;
            var visibleNodes = new List<IGameObject>();
            if (isSpearfishing && next.FishingSpot is { } spearfishingSpot)
            {
                foreach (var gameObject in Dalamud.Objects)
                {
                    if (TryGetSpearfishingNodeState(gameObject, out var state)
                     && state.RemainingCount > 0
                     && MatchesSpearfishingSpot(spearfishingSpot, state)
                     && !IsVisitedSpearfishingNode(state))
                    {
                        visibleNodes.Add(gameObject);
                    }
                }
            }
            else
            {
                foreach (var gameObject in Dalamud.Objects)
                {
                    if (allPositions.Contains((gameObject.BaseId, gameObject.Position)))
                    {
                        visibleNodes.Add(gameObject);
                    }
                }
            }

            var closestTargetableNode = FindClosestObject(visibleNodes, true);

            if (!isSpearfishing)
            {
                var isTimedNode = next.Gatherable?.NodeType is NodeType.Unspoiled or NodeType.Legendary or NodeType.Clouded;
                if (ActivateGatheringBuffs(isTimedNode))
                {
                    return;
                }
            }

            if (closestTargetableNode != null)
            {
                AutoStatus = "채집 지점으로 이동하는 중...";

                if (next.Gatherable != null)
                {
                    MoveToCloseNode(closestTargetableNode, next.Gatherable, config);
                }
                else if (next.Fish != null)
                {
                    MoveToCloseSpearfishingNode(closestTargetableNode, next.Fish, next.FishingSpot!);
                }
                return;
            }

            if (isSpearfishing && FindClosestObject(visibleNodes, false) is { } visibleSpearfishingNode)
            {
                AutoStatus = visibleSpearfishingNode.IsTargetable ? "채집 지점으로 이동하는 중..." : "채집 지점을 대상으로 지정할 수 있을 때까지 기다리는 중...";
                MoveToCloseSpearfishingNode(visibleSpearfishingNode, next.Fish!, next.FishingSpot!);
                return;
            }

            if (isSpearfishing && next.FishingSpot is { IsShadowNode: true } shadowSpot)
            {
                if (TryGetSwimmingShadowsMarker(shadowSpot, out var shadowMarker))
                {
                    AutoStatus = "수영하는 그림자 지점으로 이동하는 중...";
                    if (CurrentDestination != default
                     && IsPathing
                     && Vector2.DistanceSquared(CurrentDestination.ToVector2(), shadowMarker.ToVector2()) <= 10 * 10)
                    {
                        return;
                    }

                    var destination = Navigation.Query.Mesh.NearestPoint(shadowMarker, 10, 10000).GetValueOrDefault(shadowMarker);
                    Navigate(destination, ShouldFly(destination));
                    return;
                }

                StopNavigation();
                _activeItemList.ForceRefresh();
                AutoStatus = "수영하는 그림자 상태를 새로 고치는 중...";
                return;
            }

            AutoStatus = "먼 채집 지점으로 이동하는 중...";

            if (CurrentDestination != default && IsPathing)
            {
                var currentNode = visibleNodes.Find(o => o.Position == CurrentDestination);
                if (currentNode != null && !currentNode.IsTargetable)
                {
                    GatherBuddy.Log.Verbose($"Far node is not targetable, distance {currentNode.Position.DistanceToPlayer()}.");
                }

                //It takes some time (roundtrip to the server) before a node becomes targetable after it becomes visible,
                //so we need to delay excluding it. But instead of measuring time, we use distance, since character is traveling at a constant speed.
                //Value 50 was determined empirically.
                foreach (var node in allPositions)
                {
                    if (node.Position.DistanceToPlayer() < NodeVisibilityDistance)
                    {
                        FarNodesSeenSoFar.Add(node.Position);
                    }
                }

                if (CurrentDestination.DistanceToPlayer() < NodeVisibilityDistance)
                {
                    GatherBuddy.Log.Verbose("Far node is not targetable, choosing another");
                }
                else
                {
                    return;
                }
            }

            (uint? Id, Vector3 Position) selectedFarNode;

            // Only Legendary, Unspoiled, and Clouded nodes show a map marker.
            var mapMarkerAvailable = next.Node?.NodeType is NodeType.Legendary or NodeType.Unspoiled or NodeType.Clouded;
            // Wait an additional 8 seconds because it takes a few seconds for the previous flag to disappear.
            var gracePeriod = next.Time == TimeInterval.Always ? 0 : next.Time.Start - GatherBuddy.Time.ServerTime.AddSeconds(-8);
            var mapMarker = mapMarkerAvailable && gracePeriod <= 0 ? TimedNodePosition : null;

            if (mapMarkerAvailable && ShouldUseFlag)
            {
                if (mapMarker == null)
                {
                    AutoStatus = "지도 표식이 나타나기를 기다리는 중..." + (gracePeriod > 0 ? $" (유예 시간: {gracePeriod / RealTime.MillisecondsPerSecond}초)" : "");
                    return;
                }

                selectedFarNode = FindClosestPosition(allPositions, mapMarker.Value, null);

                if (selectedFarNode.Position == default || Vector2.DistanceSquared(mapMarker.Value, selectedFarNode.Position.ToVector2()) > 10 * 10)
                {
                    var point = new Vector3(mapMarker.Value.X, 0, mapMarker.Value.Y);
                    selectedFarNode = (null, Navigation.Query.Mesh.NearestPoint(point, 10, 10000).GetValueOrDefault(point));
                }
            }
            else
            {
                //Select the closest node
                selectedFarNode = FindClosestPosition(allPositions, mapMarker ?? Player.Position.ToVector2(), FarNodesSeenSoFar);

                if (selectedFarNode.Position == default)
                {
                    FarNodesSeenSoFar.Clear();
                    GatherBuddy.Log.Verbose($"Selected node was null and far node filters have been cleared");
                    return;
                }
            }

            var jump = Diadem.IsInside && TryWindmireJump(ref selectedFarNode.Position);

            Navigate(selectedFarNode.Position, ShouldFly(selectedFarNode.Position), direct: jump, nodeId: jump ? null : selectedFarNode.Id);
        }

        private uint LastVisitedNode
            => VisitedNodes.Count > 0 ? VisitedNodes[^1] : 0;

        private string FormatFailedFishingPositions()
            => string.Join(", ", _failedFishingApproachPositions.ConvertAll(p => $"({p.X:F1}, {p.Y:F1}, {p.Z:F1})"));

        private static IGameObject? FindGameObject(Predicate<IGameObject> match)
        {
            foreach (var gameObject in Dalamud.Objects)
            {
                if (match(gameObject))
                {
                    return gameObject;
                }
            }

            return null;
        }

        private static IGameObject? FindClosestObject(List<IGameObject> objects, bool targetableOnly)
        {
            var playerPosition = Player.Position;
            IGameObject? closest = null;
            var closestDistance = float.MaxValue;
            foreach (var gameObject in objects)
            {
                if (targetableOnly && !gameObject.IsTargetable)
                {
                    continue;
                }

                var distance = Vector3.Distance(playerPosition, gameObject.Position);
                if (closest == null || distance < closestDistance)
                {
                    closest = gameObject;
                    closestDistance = distance;
                }
            }

            return closest;
        }

        private static (uint? Id, Vector3 Position) FindClosestPosition(List<(uint Id, Vector3 Position)> positions, Vector2 target,
            HashSet<Vector3>? exclude)
        {
            (uint? Id, Vector3 Position) closest = default;
            var closestDistance = float.MaxValue;
            var found = false;
            foreach (var (id, position) in positions)
            {
                if (exclude != null && exclude.Contains(position))
                {
                    continue;
                }

                var distance = Vector2.DistanceSquared(target, position.ToVector2());
                if (!found || distance < closestDistance)
                {
                    closest = (id, position);
                    closestDistance = distance;
                    found = true;
                }
            }

            return closest;
        }

        private static uint FirstNodeId(Dictionary<uint, List<Vector3>> worldPositions)
        {
            foreach (var nodeId in worldPositions.Keys)
            {
                return nodeId;
            }

            throw new InvalidOperationException("The node has no world positions.");
        }

        private unsafe void LeaveTheDiadem()
        {
            TaskManager.Enqueue(() =>
            {
                AgentModule.Instance()->GetAgentByInternalId(AgentId.ContentsFinderMenu)->Show();
            });

            TaskManager.Enqueue(() =>
            {
                if (GenericHelpers.TryGetAddonByName("ContentsFinderMenu", out var addon) && addon->IsReady)
                {
                    var leaveCallback = stackalloc FFXIVClientStructs.FFXIV.Component.GUI.AtkValue[1];
                    addon->FireCallback(1, leaveCallback);
                    return true;
                }
                return false;
            }, "Wait for ContentsFinderMenu addon");

            TaskManager.DelayNext(500);

            TaskManager.Enqueue(() =>
            {
                if (GenericHelpers.TryGetAddonByName("SelectYesno", out var yesnoAddon) && yesnoAddon->IsReady)
                {
                    var yesNo = new AddonMaster.SelectYesno((nint)yesnoAddon);
                    yesNo.Yes();
                    return;
                }
            });

            TaskManager.DelayNext(500);
            TaskManager.Enqueue(() => !GenericHelpers.TryGetAddonByName("SelectYesno", out _), "Wait for SelectYesno to close");
            TaskManager.Enqueue(() => GenericHelpers.IsScreenReady());
        }

        private void AbortAutoGather(string? status = null)
        {
            ResetFishingApproachState();
            _currentRequestedTarget = null;

            if (Diadem.IsInside)
            {
                LeaveTheDiadem();
                return;
            }

            if (HasReducibleItems())
            {
                if (Player.Job == 18 && GatherBuddy.Config.AutoGatherConfig.DeferReductionDuringFishingBuffs && (IsFishing || HasActiveFishingBuff()))
                {
                    GatherBuddy.Log.Debug("[AutoGather] Skipping reduction during abort due to active fishing or buffs");
                }
                else
                {
                    GatherBuddy.Log.Debug("[AutoGather] Found reducible items during abort, reducing before shutdown");

                    if (Player.Job == 18)
                    {
                        if (IsGathering)
                        {
                            QueueQuitFishingTasks();
                            return;
                        }

                        if (GatherBuddy.Config.AutoGatherConfig.UseAutoHook && AutoHook.Enabled)
                        {
                            TaskManager.Enqueue(() =>
                            {
                                AutoHook.SetPluginState?.Invoke(false);
                                AutoHook.SetAutoStartFishing?.Invoke(false);
                            });
                        }

                        ReduceItems(true, () =>
                        {
                            AbortAutoGather(status);
                        });
                    }
                    else
                    {
                        ReduceItems(true, () =>
                        {
                            AbortAutoGather(status);
                        });
                    }

                    return;
                }
            }

            if (!string.IsNullOrEmpty(status))
            {
                AutoStatus = status;
            }

            if (GatherBuddy.Config.AutoGatherConfig.HonkMode)
            {
                Task.Run(() => SoundHelper.StartHonkSoundTask(3));
            }

            CloseGatheringAddons();
            if (GatherBuddy.Config.AutoGatherConfig.GoHomeWhenDone)
            {
                EnqueueActionWithDelay(() => { GoHome(); });
            }

            TaskManager.Enqueue(() =>
            {
                Enabled = false;
                AutoStatus = status ?? AutoStatus;
            });
        }

        private unsafe void CloseGatheringAddons(bool closeGathering = true)
        {
            var masterpieceOpen = MasterpieceAddon != null;
            var gatheringOpen = GatheringAddon != null;
            if (masterpieceOpen)
            {
                EnqueueActionWithDelay(() =>
                {
                    if (MasterpieceAddon is var addon and not null)
                    {
                        Callback.Fire(&addon->AtkUnitBase, true, -1);
                    }
                });
                TaskManager.Enqueue(() => MasterpieceAddon == null, "Wait until GatheringMasterpiece addon is closed");
                TaskManager.Enqueue(() => GatheringAddon is var addon and not null, "Wait until Gathering addon pops up");
                TaskManager.DelayNext(
                    300); //There is some delay after the moment the addon pops up (and is ready) before the callback can be used to close it. We wait some time and retry the callback.
            }

            if (closeGathering && (gatheringOpen || masterpieceOpen || SelectYesnoAddon != null))
            {
                const uint abandonGatheringNodePrompt = 12679;
                var expectedPrompt = AddonMaster.SelectYesno.NormalizePromptText(
                    Dalamud.GameData.GetExcelSheet<Addon>().GetRowOrDefault(abandonGatheringNodePrompt)?.Text.ExtractText() ?? string.Empty);
                long? lastCloseRequest = null;
                TaskManager.Enqueue(() =>
                {
                    var addon = SelectYesnoAddon;
                    if (addon != null && addon->IsVisible)
                    {
                        var dialog = new AddonMaster.SelectYesno(addon);
                        if (expectedPrompt.Length > 0 && dialog.TextLegacy == expectedPrompt)
                        {
                            if (dialog.CheckConfirmBox())
                            {
                                return false;
                            }

                            if (addon->YesButton == null || !addon->YesButton->IsEnabled)
                            {
                                return false;
                            }

                            dialog.Yes();
                            TaskManager.EnqueueImmediate(() => !IsGathering, "Wait until Gathering addon is closed");
                            return true;
                        }

                        return !IsGathering;
                    }

                    if (GatheringAddon is var gathering && gathering != null && gathering->IsVisible)
                    {
                        var now = Environment.TickCount64;
                        if (!lastCloseRequest.HasValue || now - lastCloseRequest.Value >= 100)
                        {
                            lastCloseRequest = now;
                            Callback.Fire(&gathering->AtkUnitBase, true, -1);
                        }
                        return false;
                    }

                    return !IsGathering;
                }, "Wait until Gathering addon is closed or SelectYesno addon pops up");
            }
        }

        private bool CheckCollectablesUnlocked(GatheringType gatheringType)
        {
            var level = gatheringType switch
            {
                GatheringType.Miner => DiscipleOfLand.MinerLevel,
                GatheringType.Botanist => DiscipleOfLand.BotanistLevel,
                GatheringType.Fisher => DiscipleOfLand.FisherLevel,
                GatheringType.Multiple => System.Math.Max(DiscipleOfLand.MinerLevel, DiscipleOfLand.BotanistLevel),
                _ => 0
            };
            if (level < Actions.Collect.MinLevel)
            {
                Communicator.PrintError("채집 목록에 소장품을 추가했지만, 해당 아이템을 채집하기에는 레벨이 부족합니다.");
                return false;
            }

            var questId = gatheringType switch
            {
                GatheringType.Miner => Actions.Collect.QuestIds.Miner,
                GatheringType.Botanist => Actions.Collect.QuestIds.Botanist,
                _ => 0u
            };

            if (questId != 0 && !QuestManager.IsQuestComplete(questId))
            {
                Communicator.PrintError("채집 목록에 소장품을 추가했지만, 소장품 기능을 아직 해금하지 않았습니다.");
                var sheet = Dalamud.GameData.GetExcelSheet<Lumina.Excel.Sheets.Quest>()!;
                var row = sheet.GetRow(questId)!;
                var loc = row.IssuerLocation.Value!;
                var map = loc.Map.Value!;
                var pos = MapUtil.WorldToMap(new Vector2(loc.X, loc.Z), map);
                var mapPayload = new MapLinkPayload(loc.Territory.RowId, loc.Map.RowId, pos.X, pos.Y);
                var text = new SeStringBuilder();
                text.AddText("Collectables are unlocked by ")
                    .AddUiForeground(0x0225)
                    .AddUiGlow(0x0226)
                    .AddQuestLink(questId)
                    .AddUiForeground(500)
                    .AddUiGlow(501)
                    .AddText($"{(char)SeIconChar.LinkMarker}")
                    .AddUiGlowOff()
                    .AddUiForegroundOff()
                    .AddText(row.Name.ToString())
                    .Add(RawPayload.LinkTerminator)
                    .AddUiGlowOff()
                    .AddUiForegroundOff()
                    .AddText(" quest, which can be started in ")
                    .AddUiForeground(0x0225)
                    .AddUiGlow(0x0226)
                    .Add(mapPayload)
                    .AddUiForeground(500)
                    .AddUiGlow(501)
                    .AddText($"{(char)SeIconChar.LinkMarker}")
                    .AddUiGlowOff()
                    .AddUiForegroundOff()
                    .AddText($"{mapPayload.PlaceName} {mapPayload.CoordinateString}")
                    .Add(RawPayload.LinkTerminator)
                    .AddUiGlowOff()
                    .AddUiForegroundOff()
                    .AddText(".");
                Communicator.Print(text.BuiltString);
                return false;
            }

            return true;
        }

        private unsafe bool ChangeGearSet(GatheringType job, int delay)
        {
            var (preferredName, classJobId) = job switch
            {
                GatheringType.Miner => (GatherBuddy.Config.MinerSetName, 16u),
                GatheringType.Botanist => (GatherBuddy.Config.BotanistSetName, 17u),
                GatheringType.Fisher => (GatherBuddy.Config.FisherSetName, 18u),
                _ => (null, 0u),
            };
            if (classJobId == 0)
            {
                Communicator.PrintError($"{job}에 해당하는 직업 유형이 없습니다.");
                return false;
            }

            var gearsetModule = RaptureGearsetModule.Instance();
            if (gearsetModule == null)
            {
                Communicator.PrintError("저장된 장비 세트를 읽을 수 없습니다.");
                return false;
            }

            if (!GearsetStatsReader.TryResolveExistingGearsetIndex(gearsetModule, classJobId, preferredName, out var gearsetIndex,
                    out var gearsetName))
            {
                Communicator.PrintError($"{job}의 저장된 장비 세트를 찾을 수 없습니다.");
                return false;
            }

            if (job is GatheringType.Miner or GatheringType.Botanist
                && Player.Job == 18 /* FSH */
                && GatherBuddy.Config.AutoGatherConfig.UseAutoHook
                && AutoHook.Enabled)
            {
                GatherBuddy.Log.Debug($"[AutoGather] Swapping from FSH to {job}, disabling AutoHook.");
                try
                {
                    AutoHook.SetPluginState?.Invoke(false);
                    AutoHook.SetAutoStartFishing?.Invoke(false);
                }
                catch (Exception e)
                {
                    GatherBuddy.Log.Error($"[AutoGather] Failed to disable AutoHook on gear change: {e}");
                }

                CleanupAutoHook();
            }

            _diademPathIndex = -1; // Reset The Diadem path after changing job
            GatherBuddy.Log.Information($"[AutoGather] Switching to {job} with gearset {gearsetIndex} ({gearsetName}).");
            gearsetModule->EquipGearset(gearsetIndex);
            TaskManager.DelayNext(Random.Shared.Next(delay, delay + 500)); // Add a random delay to be less suspicious
            return true;
        }

        private void EnqueueEnsureAutoHookDisabled()
        {
            if (!GatherBuddy.Config.AutoGatherConfig.UseAutoHook || !AutoHook.Enabled)
            {
                return;
            }

            const int maxAttempts = 10;
            var attempt = 0;

            void TryDisableOnce()
            {
                attempt++;

                var pluginOn = AutoHook.GetPluginState?.Invoke() == true;
                var autoStartOn = AutoHook.GetAutoStartFishing?.Invoke() == true;
                var stillEnabled = pluginOn || autoStartOn;

                if (!stillEnabled)
                {
                    GatherBuddy.Log.Debug($"[AutoGather] AutoHook fully disabled after {attempt} attempt(s).");
                    return;
                }

                GatherBuddy.Log.Debug($"[AutoGather] AutoHook still enabled (plugin={pluginOn}, autoStart={autoStartOn}), " +
                              $"attempt {attempt}/{maxAttempts} – sending IPC disable.");

                AutoHook.SetAutoStartFishing?.Invoke(false);
                AutoHook.SetPluginState?.Invoke(false);

                if (attempt >= maxAttempts)
                {
                    GatherBuddy.Log.Warning("[AutoGather] Failed to fully disable AutoHook after max attempts.");
                    return;
                }

                TaskManager.Enqueue(TryDisableOnce, "EnsureAutoHookDisabled");
            }

            TaskManager.Enqueue(TryDisableOnce, "EnsureAutoHookDisabled");
        }


        internal void DebugClearVisited()
        {
            _activeItemList.DebugClearVisited();
        }

        internal void DebugMarkVisited(GatherTarget target)
        {
            _activeItemList.DebugMarkVisited(target);
        }

        private bool ValidateActiveItemsPerception()
        {
            try
            {
                var currentJob = Dalamud.Objects.LocalPlayer?.ClassJob.RowId ?? 0;
                var isMiner = currentJob == 16;
                var isBotanist = currentJob == 17;

                if (!isMiner && !isBotanist)
                {
                    GatherBuddy.Log.Debug($"[AutoGather] Skipping perception validation on enable - player not on Miner or Botanist (current job: {currentJob})");
                    return true;
                }

                var playerPerception = DiscipleOfLand.Perception;
                var insufficientPerception = new List<(string Name, int Required)>();

                if (_activeItemList.GetType()
                    .GetField("_listsManager", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    ?.GetValue(_activeItemList) is not AutoGatherListsManager listsManager)
                {
                    return true;
                }

                foreach (var (item, _) in listsManager.ActiveItems)
                {
                    if (item is not Gatherable gatherable)
                    {
                        continue;
                    }

                    var requiredPerception = (int)gatherable.GatheringData.PerceptionReq;
                    if (requiredPerception == 0)
                    {
                        continue;
                    }

                    var gatheringType = gatherable.GatheringType.ToGroup();
                    if (isMiner && gatheringType != GatheringType.Miner || isBotanist && gatheringType != GatheringType.Botanist)
                    {
                        continue;
                    }

                    GatherBuddy.Log.Debug($"[AutoGather] Validating {gatherable.Name[GatherBuddy.Language]}: requires {requiredPerception} perception (current: {playerPerception})");

                    if (playerPerception < requiredPerception)
                    {
                        insufficientPerception.Add((gatherable.Name[GatherBuddy.Language], requiredPerception));
                    }
                }

                if (insufficientPerception.Count > 0)
                {
                    var itemDetails = string.Join(", ", insufficientPerception.ConvertAll(x => $"{x.Name} (needs {x.Required})"));
                    Communicator.PrintError($"[AutoGather] 자동 채집을 활성화할 수 없습니다. 감별력이 부족합니다(현재: {playerPerception}): {itemDetails}");
                    GatherBuddy.Log.Error($"[AutoGather] AutoGather not enabled: Insufficient perception {playerPerception}");
                    return false;
                }

                return true;
            }
            catch (System.Exception ex)
            {
                GatherBuddy.Log.Error($"[AutoGather] Error validating active items perception: {ex.Message}\n{ex.StackTrace}");
                return true;
            }
        }

        private bool ShouldWaitForAutoRetainer()
        {
            try
            {
                if (Diadem.IsInside || Dalamud.ClientState.TerritoryType == 886)
                {
                    if (_autoRetainerMultiModeEnabled)
                    {
                        AutoRetainer.DisableAllFunctions?.Invoke();
                        _autoRetainerMultiModeEnabled = false;
                    }
                    return false;
                }

                if (GatherBuddy.Config.AutoGatherConfig.AutoRetainerDelayForTimedNodes)
                {
                    if (_currentGatherTarget != null)
                    {
                        var target = _currentGatherTarget.Value;
                        if (target.Node?.NodeType is NodeType.Legendary or NodeType.Unspoiled)
                        {
                            return false;
                        }
                    }

                    var nextItem = _activeItemList.GetNextOrDefault();
                    if (nextItem != default)
                    {
                        if (nextItem.Node?.NodeType is NodeType.Legendary or NodeType.Unspoiled)
                        {
                            if (nextItem.Time.InRange(AdjustedServerTime) &&
                                !_activeItemList.DebugVisitedTimedLocations.ContainsKey(nextItem.Node))
                            {
                                return false;
                            }
                        }
                    }
                }

                if (AutoRetainer.GetEnabledRetainers == null || AutoRetainer.GetOfflineCharacterData == null)
                {
                    return false;
                }

                var enabledRetainers = AutoRetainer.GetEnabledRetainers();

                if (enabledRetainers == null || enabledRetainers.Count == 0)
                {
                    if (_autoRetainerMultiModeEnabled)
                    {
                        AutoRetainer.AbortAllTasks?.Invoke();
                        AutoRetainer.DisableAllFunctions?.Invoke();
                        _autoRetainerMultiModeEnabled = false;
                    }
                    return false;
                }

                var threshold = GatherBuddy.Config.AutoGatherConfig.AutoRetainerMultiModeThreshold;
                var currentTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                var hasRetainersReady = false;
                long? closestTime = null;

                foreach (var (cid, retainerNames) in enabledRetainers)
                {
                    if (retainerNames.Count == 0)
                    {
                        continue;
                    }

                    var charData = AutoRetainer.GetOfflineCharacterData(cid);
                    if (charData == null || charData.RetainerData == null)
                    {
                        continue;
                    }

                    if (!charData.Enabled)
                    {
                        continue;
                    }

                    foreach (var retainer in charData.RetainerData)
                    {
                        if (!retainerNames.Contains(retainer.Name))
                        {
                            continue;
                        }

                        if (!retainer.HasVenture)
                        {
                            continue;
                        }

                        var secondsRemaining = (long)retainer.VentureEndsAt - currentTime;

                        if (secondsRemaining <= 0 || secondsRemaining <= threshold)
                        {
                            hasRetainersReady = true;
                            var effectiveTime = secondsRemaining <= 0 ? 0 : secondsRemaining;
                            if (!closestTime.HasValue || effectiveTime < closestTime.Value)
                            {
                                closestTime = effectiveTime;
                            }
                        }
                    }
                }

                if (hasRetainersReady && closestTime.HasValue)
                {
                    if (!_autoRetainerMultiModeEnabled)
                    {
                        var player = Dalamud.Objects.LocalPlayer;
                        if (player != null)
                        {
                            _originalCharacterNameWorld = $"{player.Name}@{player.HomeWorld.Value.Name}";
                        }

                        AutoRetainer.EnableMultiMode?.Invoke();
                        _autoRetainerMultiModeEnabled = true;
                    }
                    AutoStatus = $"집사가 준비되기를 기다리는 중 (남은 시간: {closestTime.Value}초)...";
                    return true;
                }
                else
                {
                    if (_autoRetainerMultiModeEnabled)
                    {
                        AutoRetainer.AbortAllTasks?.Invoke();
                        AutoRetainer.DisableAllFunctions?.Invoke();
                        _autoRetainerMultiModeEnabled = false;
                    }

                    if (!string.IsNullOrEmpty(_originalCharacterNameWorld))
                    {
                        var currentPlayer = Dalamud.Objects.LocalPlayer;
                        if (currentPlayer != null)
                        {
                            var currentCharacter = $"{currentPlayer.Name}@{currentPlayer.HomeWorld.Value.Name}";
                            if (currentCharacter != _originalCharacterNameWorld)
                            {
                                if (Lifestream.IsBusy != null && Lifestream.IsBusy())
                                {
                                    AutoStatus = "캐릭터 변경이 완료되기를 기다리는 중...";
                                    return true;
                                }

                                if (Lifestream.Enabled && Lifestream.ChangeCharacter != null)
                                {
                                    var parts = _originalCharacterNameWorld.Split('@');
                                    if (parts.Length == 2)
                                    {
                                        var charName = parts[0];
                                        var worldName = parts[1];

                                        AutoStatus = $"{charName}@{worldName}(으)로 재접속하는 중...";

                                        var errorCode = Lifestream.ChangeCharacter(charName, worldName);
                                        if (errorCode == 0)
                                        {
                                            return true;
                                        }
                                        else
                                        {
                                            GatherBuddy.Log.Warning($"Failed to relog to {_originalCharacterNameWorld}. Error code: {errorCode}");
                                            _originalCharacterNameWorld = null;
                                        }
                                    }
                                    else
                                    {
                                        GatherBuddy.Log.Warning($"Invalid character format: {_originalCharacterNameWorld}");
                                        _originalCharacterNameWorld = null;
                                    }
                                }
                                else
                                {
                                    GatherBuddy.Log.Warning("Cannot relog - Lifestream not available");
                                    _originalCharacterNameWorld = null;
                                }
                            }
                            else
                            {
                                if (!Player.Available || !Player.Interactable)
                                {
                                    AutoStatus = "플레이어가 준비되기를 기다리는 중...";
                                    return true;
                                }

                                _originalCharacterNameWorld = null;
                            }
                        }

                        return true;
                    }

                    return false;
                }
            }
            catch (Exception e)
            {
                GatherBuddy.Log.Error($"Failed to check AutoRetainer venture times: {e.Message}");
                return false;
            }
        }

        public void Dispose()
        {
            _plugin.FishRecorder.Parser.CaughtFish -= OnFishCaught;
            Dalamud.ToastGui.ErrorToast -= HandleNodeInteractionErrorToast;
            Dalamud.Chat.CheckMessageHandled -= OnMessageHandled;
            Dalamud.ToastGui.QuestToast -= OnQuestToast;
            try
            {
                if (Enabled)
                {
                    Enabled = false;
                }
                else if (_navState.task != null || CurrentDestination != default)
                {
                    StopNavigation();
                }
            }
            finally
            {
                TaskManager.Dispose();
                _advancedUnstuck.Dispose();
                _activeItemList.Dispose();
                _diadem.Dispose();
            }
            GC.SuppressFinalize(this);
        }
    }
}
