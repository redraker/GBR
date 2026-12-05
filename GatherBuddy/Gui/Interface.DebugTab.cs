using Dalamud.Bindings.ImGui;
using Dalamud.Game;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Interface;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using GatherBuddy.AutoGather;
using GatherBuddy.AutoGather.Lists;
using GatherBuddy.Classes;
using GatherBuddy.CustomInfo;
using GatherBuddy.Enums;
using GatherBuddy.FishTimer;
using GatherBuddy.Levenshtein;
using GatherBuddy.Plugin;
using GatherBuddy.RebornUI;
using GatherBuddy.SeFunctions;
using GatherBuddy.Structs;
using GatherBuddy.Time;
using Lumina.Excel.Sheets;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using Action = System.Action;
using Aetheryte = GatherBuddy.Classes.Aetheryte;
using Effects = GatherBuddy.Models.Effects;
using FishingSpot = GatherBuddy.Classes.FishingSpot;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public partial class Interface
{
    [GeneratedRegex(@"(?<Name>.*) \((?<Id>\d{5})\)$", RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking)]
    private static partial Regex CosmicMissionRegex();

    private static uint _startId = 10031;
    private static uint _endId = 10096;

    private static void DrawDebugAetheryte(Aetheryte a)
    {
        DebugCell(a.Id.ToString());
        DebugCell(a.Name);
        DebugCell(a.Territory.Name);
        DebugCell($"{a.XCoord}-{a.YCoord}");
        DebugCell($"{a.XStream}-{a.YStream}-{a.Plane}");
    }

    private static void DrawDebugTerritory(Territory t)
    {
        DebugCell(t.Id.ToString());
        DebugCell(t.Name);
        DebugCell(t.SizeFactor.ToString(CultureInfo.InvariantCulture));
        DebugCell(t.WeatherRates.Rates.Length.ToString());
        DebugCell(JoinCell(", ", t.WeatherRates.Rates, static r => $"{r.Weather.Name} ({r.Weather.Id})"));
    }

    private static void DrawDebugBait(Bait b)
    {
        DebugCell(b.Id.ToString());
        DebugCell(b.Name);
    }

    private static void DrawGatherableDebug(Gatherable g)
    {
        DebugCell(g.ItemId.ToString());
        DebugCell(g.GatheringId.ToString());
        DebugCell(g.Name.English);
        DebugCell(g.LevelString());
        DebugCell(g.NodeList.Count.ToString());
    }

    private static void DrawGatheringNodeDebug(GatheringNode n)
    {
        DebugCell(n.Id.ToString());
        DebugCell(n.Name);
        DebugCell(n.GatheringType.ToString());
        DebugCell(n.Level.ToString());
        DebugCell(n.NodeType.ToString());
        DebugCell($"{n.Territory.Name} ({n.Territory.Id})");
        DebugCell($"{n.IntegralXCoord}-{n.IntegralYCoord}");
        DebugCell(n.ClosestAetheryte?.Name ?? "Unknown");
        DebugCell(n.Folklore);
        DebugCell(n.Times.PrintHours(true));
        DebugCell(n.PrintItems());
        DebugCell(ToCoordString(n.WorldPositions));
    }

    private static string ToCoordString(Dictionary<uint, List<Vector3>> worldCoords)
    {
        var result = string.Empty;
        foreach (var (key, value) in worldCoords)
        {
            result += $"{key}: {string.Join('|', value)} ";
        }

        return result;
    }

    private static void DrawFishDebug(Fish f)
    {
        DebugCell(f.ItemId.ToString());
        DebugCell($"{f.FishId}{(f.IsSpearFish ? " (sf)" : "")}");
        DebugCell(f.Name.English);
        DebugCell(f.FishRestrictions.ToString());
        DebugCell(f.Folklore);
        DebugCell(f.InLog.ToString());
        DebugCell(f.IsBigFish.ToString());
        DebugCell(JoinCell("|", f.FishingSpots, static s => s.Name));
    }

    private Dictionary<ushort, int>? _fishingSpotDataCounts;

    private static bool ArePositionsIdentical(Vector3 pos1, Vector3 pos2)
    {
        const float epsilon = 1.0f;
        return Math.Abs(pos1.X - pos2.X) < epsilon
            && Math.Abs(pos1.Y - pos2.Y) < epsilon
            && Math.Abs(pos1.Z - pos2.Z) < epsilon;
    }

    private class Vector3Comparer : IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 x, Vector3 y)
            => ArePositionsIdentical(x, y);

        public int GetHashCode(Vector3 obj)
        {
            var x = (int)obj.X;
            var y = (int)obj.Y;
            var z = (int)obj.Z;
            return HashCode.Combine(x, y, z);
        }
    }

    private static Dictionary<ushort, int> CountDistinctSpotPositions(List<FishRecord> records)
    {
        var positionsBySpot = new Dictionary<ushort, HashSet<Vector3>>();
        var comparer = new Vector3Comparer();
        foreach (var fishRecord in records)
        {
            if (!fishRecord.PositionDataValid)
            {
                continue;
            }

            if (!positionsBySpot.TryGetValue(fishRecord.SpotId, out var positions))
            {
                positions = new HashSet<Vector3>(comparer);
                positionsBySpot.Add(fishRecord.SpotId, positions);
            }

            positions.Add(fishRecord.Position);
        }

        var counts = new Dictionary<ushort, int>(positionsBySpot.Count);
        foreach (var (spotId, positions) in positionsBySpot)
        {
            counts.Add(spotId, positions.Count);
        }

        return counts;
    }

    private static int CountItems<T>(IEnumerable<T> source)
    {
        if (source is ICollection<T> collection)
        {
            return collection.Count;
        }

        var count = 0;
        foreach (var _ in source)
        {
            count++;
        }

        return count;
    }

    private void DrawFishingSpotDebug(FishingSpot s)
    {
        _fishingSpotDataCounts ??= CountDistinctSpotPositions(_plugin.FishRecorder.RemoteRecords);

        DebugCell($"{s.Id}{(s.Spearfishing ? " (sf)" : "")}");
        DebugCell(s.Name);
        var dataCount = _fishingSpotDataCounts.GetValueOrDefault((ushort)s.Id, 0);
        DebugCell(dataCount.ToString());
        DebugCell($"{s.Territory.Name} ({s.Territory.Id})");
        DebugCell(s.ClosestAetheryte?.Name ?? "Unknown");
        DebugCell($"{s.IntegralXCoord / 100f:00.00}-{s.IntegralYCoord / 100f:00.00}");
        DebugCell($"{s.SpearfishingSpotData?.IsShadowNode ?? false}");
        DebugCell(JoinCell("|", s.Items, static fish => fish.Name.ToString()));
    }

    private static void PrintNode<T>(PatriciaTrie<T>.Node node)
    {
        var name = node.TotalWord.ToString();
        if (name.Length == 0)
        {
            name = "루트";
        }

        if (node.Children.Count == 0)
        {
            ImGui.Text(name);
        }
        else
        {
            if (!ImGui.TreeNodeEx(name))
            {
                return;
            }

            foreach (var child in node.Children)
            {
                PrintNode(child);
            }

            ImGui.TreePop();
        }
    }

    private unsafe void DrawDebugButtons()
    {
        if (ImGui.CollapsingHeader("디버그"))
        {
            if (ImGui.Button("날씨 데이터 갱신 표시"))
            {
                _weatherTable.SetDirty();
            }

            if (ImGui.Button("장소 데이터 갱신 표시"))
            {
                GatherBuddy.UptimeManager.ResetLocations();
            }

            if (ImGui.Button("디아뎀 목록 채우기"))
            {
                var list = new AutoGatherList()
                {
                    Name = "디아뎀 디버그",
                    Description = "디아뎀 채집 아이템 디버그 목록",
                };
                foreach (var item in GatherBuddy.GameData.Gatherables.Values)
                {
                    if (!item.Name[ClientLanguage.English].Contains("하늘강철 4등급", StringComparison.InvariantCultureIgnoreCase))
                    {
                        continue;
                    }

                    list.Add(item);
                    list.SetQuantity(item, 1000);
                }
                _plugin.AutoGatherListsManager.AddList(list);
            }


            if (ImGui.Button("확장 날씨 테스트"))
            {
                var enhancedWeather = EnhancedCurrentWeather.GetCurrentWeatherWithDebug();
                var originalWeather = WeatherManager.Instance()->GetCurrentWeather();

                GatherBuddy.Log.Information($"[Weather Test] Enhanced: {enhancedWeather}, Original: {originalWeather}");

                if (GatherBuddy.GameData.Weathers.TryGetValue(enhancedWeather, out var eWeather))
                {
                    GatherBuddy.Log.Information($"[Weather Test] Enhanced Weather Name: {eWeather.Name}");
                }

                if (GatherBuddy.GameData.Weathers.TryGetValue(originalWeather, out var oWeather))
                {
                    GatherBuddy.Log.Information($"[Weather Test] Original Weather Name: {oWeather.Name}");
                }
            }

            if (ImGui.Button("모든 물고기 해금 처리"))
            {
                GatherBuddy.FishLog.SetAllUnlocked();
            }

            if (FishTimerWindow.CollectableIcon.TryGetWrap(out var wrapCollectable, out _))
            {
                ImGui.Image(wrapCollectable.Handle, wrapCollectable.Size);
            }

            ImGui.SameLine();
            if (FishTimerWindow.DoubleHookIcon.TryGetWrap(out var wrapDoubleHook, out _))
            {
                ImGui.Image(wrapDoubleHook.Handle, wrapDoubleHook.Size);
            }

            ImGui.SameLine();
            if (FishTimerWindow.TripleHookIcon.TryGetWrap(out var wrapTripleHook, out _))
            {
                ImGui.Image(wrapTripleHook.Handle, wrapTripleHook.Size);
            }

            ImGui.SameLine();
            if (FishTimerWindow.QuadHookIcon.TryGetWrap(out var wrapQuadHook, out _))
            {
                ImGui.Image(wrapQuadHook.Handle, wrapQuadHook.Size);
            }

            ImGui.SameLine();
            if (FishTimerWindow.OctopusIcon.TryGetWrap(out var wrapOctopus, out _))
            {
                ImGui.Image(wrapOctopus.Handle, wrapOctopus.Size);
            }

            ImGui.SameLine();
            if (FishTimerWindow.SharkIcon.TryGetWrap(out var wrapShark, out _))
            {
                ImGui.Image(wrapShark.Handle, wrapShark.Size);
            }

            ImGui.SameLine();
            if (FishTimerWindow.JellyfishIcon.TryGetWrap(out var wrapJellyfish, out _))
            {
                ImGui.Image(wrapJellyfish.Handle, wrapJellyfish.Size);
            }

            ImGui.SameLine();
            if (FishTimerWindow.SeadragonIcon.TryGetWrap(out var wrapSeadragon, out _))
            {
                ImGui.Image(wrapSeadragon.Handle, wrapSeadragon.Size);
            }

            ImGui.SameLine();
            if (FishTimerWindow.FuguIcon.TryGetWrap(out var wrapFugu, out _))
            {
                ImGui.Image(wrapFugu.Handle, wrapFugu.Size);
            }

            ImGui.SameLine();
            if (FishTimerWindow.CrabIcon.TryGetWrap(out var wrapCrab, out _))
            {
                ImGui.Image(wrapCrab.Handle, wrapCrab.Size);
            }

            ImGui.SameLine();
            if (FishTimerWindow.MantaIcon.TryGetWrap(out var wrapManta, out _))
            {
                ImGui.Image(wrapManta.Handle, wrapManta.Size);
            }

            ImGui.SameLine();
            if (FishTimerWindow.ShellfishIcon.TryGetWrap(out var wrapShellfish, out _))
            {
                ImGui.Image(wrapShellfish.Handle, wrapShellfish.Size);
            }

            ImGui.SameLine();
            if (FishTimerWindow.SquidIcon.TryGetWrap(out var wrapSquid, out _))
            {
                ImGui.Image(wrapSquid.Handle, wrapSquid.Size);
            }

            ImGui.SameLine();
            if (FishTimerWindow.ShrimpIcon.TryGetWrap(out var wrapShrimp, out _))
            {
                ImGui.Image(wrapShrimp.Handle, wrapShrimp.Size);
            }
        }
    }

    private static unsafe void DrawDebugTime()
    {
        if (!ImGui.CollapsingHeader("시간"))
        {
            return;
        }

        using var table = ImRaii.Table("##Times", 2);
        if (!table)
        {
            return;
        }

        var fw = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework.Instance();
        DebugCell("프레임워크 타임스탬프");
        DebugCell(fw == null ? "NULL" : fw->UtcTime.Timestamp.ToString());
        DebugCell("프레임워크 에오르제아 시간");
        DebugCell(fw == null ? "NULL" : fw->ClientTime.EorzeaTime.ToString());
        DebugCell("프레임워크 함수");
        DebugCell(FFXIVClientStructs.FFXIV.Client.System.Framework.Framework.GetServerTime().ToString());
        DebugCell("날짜/시간 오프셋");
        DebugCell(DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
        DebugCell("GatherBuddy 타임스탬프");
        DebugCell(GatherBuddy.Time.ServerTime.Time.ToString());
        DebugCell("GatherBuddy 에오르제아 시간");
        DebugCell(GatherBuddy.Time.EorzeaTime.Time.ToString());
        DebugCell("현재 계산된 날씨");
        DebugCell(Dalamud.ClientState.TerritoryType != 0
            ? GatherBuddy.WeatherManager.FindLastCurrentNextWeather(Dalamud.ClientState.TerritoryType).Current.Name
            : "None");
        DebugCell("현재 실제 날씨");
        DebugCell(Dalamud.ClientState.TerritoryType != 0
         && GatherBuddy.GameData.Weathers.TryGetValue(WeatherManager.Instance()->GetCurrentWeather(), out var w)
                ? w.Name
                : "None");
        DebugCell("확장 날씨(ClientStructs)");
        var enhancedId = EnhancedCurrentWeather.GetCurrentWeatherId();
        DebugCell(Dalamud.ClientState.TerritoryType != 0
         && GatherBuddy.GameData.Weathers.TryGetValue(enhancedId, out var ew)
                ? $"{ew.Name} ({enhancedId})"
                : $"None ({enhancedId})");
    }

    private static unsafe void DrawDebugFishingState()
    {
        if (!ImGui.CollapsingHeader("낚시 상태"))
        {
            return;
        }

        ImGui.Text($"Remote Task State (Upload): {_plugin.FishRecorder.RemoteRecordsUploadTask.Status}");
        if (ImGui.Button("강제 취소"))
        {
            _plugin.FishRecorder.StopRemoteRecordsRequests();
        }

        using var table = ImRaii.Table("##Framework", 2);
        if (!table)
        {
            return;
        }

        DebugCell("현재 저장 변경 사항");
        DebugCell(_plugin.FishRecorder.Changes.ToString());
        DebugCell("다음 예약 저장");
        DebugCell(_plugin.FishRecorder.SaveTime == TimeStamp.MaxValue
            ? "없음"
            : TimeInterval.DurationString(_plugin.FishRecorder.SaveTime, TimeStamp.UtcNow, false));
        DebugCell("UiState 주소");
        DebugCell($"{(IntPtr)FFXIVClientStructs.FFXIV.Client.Game.UI.UIState.Instance():X}");
        DebugCell("FishingEventHandler 주소");
        DebugCell($"0x{(nint)GatherBuddy.EventFramework.FishingEventHandler:X}");
        DebugCell("낚시 상태");
        DebugCell(GatherBuddy.EventFramework.FishingState.ToString());
        DebugCell("수영 미끼 수");
        DebugCell(GatherBuddy.EventFramework.NumSwimBait.ToString());
        DebugCell("선택한 수영 미끼");
        DebugCell(GatherBuddy.EventFramework.CurrentSwimBait?.ToString() ?? "NULL");
        DebugCell("수영 미끼 1");
        DebugCell(GatherBuddy.EventFramework.SwimBait(0)?.ToString() ?? "NULL");
        DebugCell("수영 미끼 2");
        DebugCell(GatherBuddy.EventFramework.SwimBait(1)?.ToString() ?? "NULL");
        DebugCell("수영 미끼 3");
        DebugCell(GatherBuddy.EventFramework.SwimBait(2)?.ToString() ?? "NULL");
        DebugCell("입질 유형 주소");
        DebugCell(GatherBuddy.TugType.Address.ToString("X"));
        DebugCell("입질 유형");
        DebugCell(GatherBuddy.TugType.Bite.ToString());

        var record = _plugin.FishRecorder.Record;
        DebugCell("이전 낚시 상태");
        DebugCell(_plugin.FishRecorder.LastState.ToString());
        DebugCell("현재 단계");
        DebugCell(_plugin.FishRecorder.Step.ToString());
        DebugCell("채집");
        DebugCell(record.Gathering.ToString());
        DebugCell("감별력");
        DebugCell(record.Perception.ToString());
        DebugCell("시작 시간");
        DebugCell((record.TimeStamp / 1000).ToString());
        DebugCell("현재 낚시터");
        DebugCell($"{record.FishingSpot?.Name ?? "Unknown"} ({record.FishingSpot?.Id ?? 0})");
        if (CosmicMissionRegex().Match(record.FishingSpot?.Name ?? string.Empty).Groups["Id"] is { Success: true, Value: { } mission })
        {
            var id = uint.Parse(mission);
            if (Dalamud.GameData.GetExcelSheet<WKSMissionUnit>().TryGetRow(id, out var row))
            {
                DebugCell("현재 임무");
                DebugCell($"{row.Name.ExtractText()} ({id})");
            }
        }

        DebugCell("선택한 미끼");
        var baitId = GatherBuddy.CurrentBait.Current;
        DebugCell($"{GatherBuddy.GameData.Bait.GetValueOrDefault(baitId, Bait.Unknown).Name} ({baitId})");
        DebugCell("현재 미끼");
        DebugCell($"{record.Bait.Name} ({record.Bait.Id})");
        DebugCell("지속 시간");
        DebugCell(_plugin.FishRecorder.Timer.ElapsedMilliseconds.ToString());
        DebugCell("입질 유형");
        DebugCell(record.Tug.ToString());
        DebugCell("챔질");
        DebugCell(record.Hook.ToString());
        DebugCell("마지막 낚은 물고기");
        DebugCell(
            $"{_plugin.FishRecorder.LastCatch?.Name[ClientLanguage.English] ?? "None"} ({_plugin.FishRecorder.LastCatch?.ItemId ?? 0} - {_plugin.FishRecorder.LastCatch?.FishId ?? 0})");
        DebugCell("현재 낚은 물고기");
        DebugCell(
            $"{record.Catch?.Name[ClientLanguage.English] ?? "None"} ({record.Catch?.ItemId ?? 0} - {record.Catch?.FishId ?? 0}) - of size {record.Size / 10f} times {record.Amount}");
        foreach (var flag in Enum.GetValues<Effects>())
        {
            DebugCell(flag.ToString());
            DebugCell(record.Flags.HasFlag(flag).ToString());
        }
    }

    private static unsafe void DrawDebugFishingTimes()
    {
        if (!ImGui.CollapsingHeader("낚시 시간"))
        {
            return;
        }

        using var table = ImRaii.Table("##Fishing Times", 6);
        if (!table)
        {
            return;
        }

        foreach (var (fishId, data) in _plugin.FishRecorder.Times)
        {
            DebugCell(GatherBuddy.GameData.Fishes[fishId].Name[ClientLanguage.English]);
            DebugCell("전체");
            DebugCell(data.All.Min.ToString());
            DebugCell(data.All.Max.ToString());
            DebugCell(data.All.MinChum.ToString());
            DebugCell(data.All.MaxChum.ToString());
            foreach (var (baitId, times) in data.Data)
            {
                var bait = GatherBuddy.GameData.Bait.TryGetValue(baitId, out var b)
                    ? b
                    : new Bait(GatherBuddy.GameData.Fishes[fishId].ItemData);
                ImGui.TableNextColumn();
                DebugCell(bait.Name);
                DebugCell(times.Min.ToString());
                DebugCell(times.Max.ToString());
                DebugCell(times.MinChum.ToString());
                DebugCell(times.MaxChum.ToString());
            }
        }
    }

    private static void DrawUptimeManagerTable()
    {
        if (!ImGui.CollapsingHeader($"Uptimes ({GatherBuddy.GameData.TimedGatherables})"))
        {
            return;
        }

        using var table = ImRaii.Table("##Uptimes", 6, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit);
        if (!table)
        {
            return;
        }

        foreach (var item in GatherBuddy.GameData.Gatherables.Values)
        {
            if (item.InternalLocationId == 0)
            {
                continue;
            }

            DebugCell(Math.Abs(item.InternalLocationId).ToString("0000"));
            DebugCell(item.Name[ClientLanguage.English]);
            DebugCell(item.NodeList.Count.ToString());
            var (loc, time) = GatherBuddy.UptimeManager.BestLocation(item);
            DebugCell(loc.Name);
            if (item.InternalLocationId > 0)
            {
                if (time == TimeInterval.Invalid)
                {
                    DebugCell("잘못됨");
                    DebugCell(string.Empty);
                }
                else if (time == TimeInterval.Never)
                {
                    DebugCell("없음");
                    DebugCell(string.Empty);
                }
                else
                {
                    DebugCell(time.Start.ToString());
                    DebugCell(time.End.ToString());
                }
            }
            else
            {
                DebugCell("항상");
                ImGui.TableNextColumn();
            }
        }

        foreach (var fish in GatherBuddy.GameData.Fishes.Values)
        {
            if (fish.InternalLocationId == 0)
            {
                continue;
            }

            DebugCell(Math.Abs(fish.InternalLocationId).ToString("0000"));
            DebugCell(fish.Name[ClientLanguage.English]);
            DebugCell(fish.FishingSpots.Count.ToString());
            var (loc, time) = GatherBuddy.UptimeManager.BestLocation(fish);
            DebugCell(loc.Name);
            if (fish.InternalLocationId > 0)
            {
                if (time == TimeInterval.Invalid)
                {
                    DebugCell("잘못됨");
                    DebugCell(string.Empty);
                }
                else if (time == TimeInterval.Never)
                {
                    DebugCell("없음");
                    DebugCell(string.Empty);
                }
                else
                {
                    DebugCell(time.Start.ToString());
                    DebugCell(time.End.ToString());
                }
            }
            else
            {
                DebugCell("항상");
                ImGui.TableNextColumn();
            }
        }
    }

    private static void DrawAlarmDebug()
    {
        if (!ImGui.CollapsingHeader("Alarms##AlarmDebug"))
        {
            return;
        }

        using var table = ImRaii.Table("##Alarms", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit);
        if (!table)
        {
            return;
        }

        var nextAlarm = _plugin.AlarmManager.ActiveAlarms.Count > 0 ? _plugin.AlarmManager.ActiveAlarms[0].Item2 : TimeStamp.Epoch;
        var (abs, rel) = nextAlarm != TimeStamp.Epoch
            ? (nextAlarm.LocalTime.ToString(CultureInfo.InvariantCulture),
                TimeInterval.DurationString(nextAlarm, GatherBuddy.Time.ServerTime, false))
            : ("없음", "없음");

        DebugCell("활성화");
        DebugCell(GatherBuddy.Config.AlarmsEnabled.ToString());
        DebugCell("갱신 필요");
        DebugCell(_plugin.AlarmManager.Dirty.ToString());
        DebugCell("다음 변경(절대 시간)");
        DebugCell(abs);
        DebugCell("다음 변경(상대 시간)");
        DebugCell(rel);
        DebugCell("알림 그룹 수");
        DebugCell(_plugin.AlarmManager.Alarms.Count.ToString());
        DebugCell("활성화된 알림 수");
        DebugCell(_plugin.AlarmManager.ActiveAlarms.Count.ToString());
        foreach (var (alarm, state) in _plugin.AlarmManager.ActiveAlarms)
        {
            DebugCell(alarm.Name.Length != 0 ? alarm.Name : alarm.Item.Name[ClientLanguage.English]);
            DebugCell($"{state} ({TimeInterval.DurationString(state, GatherBuddy.Time.ServerTime, false)})");
        }
    }

    private string _identifyTest = string.Empty;
    private uint _lastItemIdentified = 0;
    private bool _subscribeToAutoGatherWaiting = false;
    private bool _subscribeToAutoGatherEnabledChanged = false;
    private long _lastAutoGatherWaitingTime = 0;
    private long _lastAutoGatherEnabledChangedTime = 0;
    private bool _lastAutoGatherEnabledValue = false;
    private Action? _autoGatherWaitingHandler = null;
    private Action<bool>? _autoGatherEnabledChangedHandler = null;

    private static void DrawWaymarkTab()
    {
        if (!ImGui.CollapsingHeader("징표##WaymarkDebug"))
        {
            return;
        }

        ImGui.TextUnformatted($"Waymark Manager: 0x{GatherBuddy.WaymarkManager.Address:X}");
        var baseAddr = System.Diagnostics.Process.GetCurrentProcess().MainModule?.BaseAddress ?? IntPtr.Zero;
        ImGui.TextUnformatted(
            $"Waymark Manager Offset: +0x{(ulong)GatherBuddy.WaymarkManager.Address - (ulong)baseAddr:X}");
        using var table = ImRaii.Table("##Waymarks", 9, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit);
        if (!table)
        {
            return;
        }

        for (var i = 0; i < GatherBuddy.WaymarkManager.Count; ++i)
        {
            using var id = ImRaii.PushId(i);
            var waymark = GatherBuddy.WaymarkManager[i];
            ImGui.TableNextColumn();
            if (ImGui.Button("초기화"))
            {
                GatherBuddy.WaymarkManager.ClearWaymark(i);
            }

            ImGui.TableNextColumn();
            if (ImGui.Button("설정"))
            {
                GatherBuddy.WaymarkManager.SetWaymark(i);
            }

            DebugCell(waymark.Active.ToString());
            DebugCell(waymark.Position.X.ToString());
            DebugCell(waymark.Position.Y.ToString());
            DebugCell(waymark.Position.Z.ToString());
            DebugCell(waymark.X.ToString());
            DebugCell(waymark.Y.ToString());
            DebugCell(waymark.Z.ToString());
        }
    }

    private static void DrawOceanTab()
    {
        if (!ImGui.CollapsingHeader("먼바다 낚시 경로##OceanDebug"))
        {
            return;
        }

        using (var table = ImRaii.Table("##Ocean", 9, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.BordersOuter))
        {
            if (table)
            {
                ImGui.TableSetupColumn("경로"u8);
                ImGui.TableSetupColumn("시간"u8);
                ImGui.TableSetupColumn("지역"u8);
                ImGui.TableSetupColumn("낚시터 1 일반"u8);
                ImGui.TableSetupColumn("낚시터 1 환영"u8);
                ImGui.TableSetupColumn("낚시터 2 일반"u8);
                ImGui.TableSetupColumn("낚시터 2 환영"u8);
                ImGui.TableSetupColumn("낚시터 3 일반"u8);
                ImGui.TableSetupColumn("낚시터 3 환영"u8);
                ImGui.TableHeadersRow();
                foreach (var route in GatherBuddy.GameData.OceanRoutes)
                {
                    DebugCell(route.ToString());
                    DebugCell(route.StartTime.ToString());
                    DebugCell(route.Area.ToString());
                    DebugCell(route.GetSpots(0).Normal.Name);
                    DebugCell(route.GetSpots(0).Spectral.Name);
                    DebugCell(route.GetSpots(1).Normal.Name);
                    DebugCell(route.GetSpots(1).Spectral.Name);
                    DebugCell(route.GetSpots(2).Normal.Name);
                    DebugCell(route.GetSpots(2).Spectral.Name);
                }
            }
        }

        using (var table = ImRaii.Table("##OceanTimeline", 9,
                   ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.BordersOuter))
        {
            if (table)
            {
                ImGui.TableSetupColumn("#"u8);
                ImGui.TableSetupColumn("알데나드"u8);
                ImGui.TableSetupColumn("낚시터 1###A"u8);
                ImGui.TableSetupColumn("낚시터 2###A"u8);
                ImGui.TableSetupColumn("낚시터 3###A"u8);
                ImGui.TableSetupColumn("오사드"u8);
                ImGui.TableSetupColumn("낚시터 1###O"u8);
                ImGui.TableSetupColumn("낚시터 2###O"u8);
                ImGui.TableSetupColumn("낚시터 3###O"u8);
                ImGui.TableHeadersRow();
                for (var idx = 0; idx < GatherBuddy.GameData.OceanTimeline.Count; ++idx)
                {
                    var routeAldenard = GatherBuddy.GameData.OceanTimeline[OceanArea.Aldenard][idx];
                    var routeOthard = GatherBuddy.GameData.OceanTimeline[OceanArea.Othard][idx];
                    DebugCell(idx.ToString());
                    DebugCell(routeAldenard.ToString());
                    ImGui.TableSetBgColor(ImGuiTableBgTarget.CellBg, ImGui.GetColorU32(ImGuiCol.TableHeaderBg));
                    DebugCell(routeAldenard.GetSpots(0).Normal.Name);
                    DebugCell(routeAldenard.GetSpots(1).Normal.Name);
                    DebugCell(routeAldenard.GetSpots(2).Normal.Name);
                    DebugCell(routeOthard.ToString());
                    ImGui.TableSetBgColor(ImGuiTableBgTarget.CellBg, ImGui.GetColorU32(ImGuiCol.TableHeaderBg));
                    DebugCell(routeOthard.GetSpots(0).Normal.Name);
                    DebugCell(routeOthard.GetSpots(1).Normal.Name);
                    DebugCell(routeOthard.GetSpots(2).Normal.Name);
                }
            }
        }
    }

    private static void DrawCosmicTab()
    {
        if (!ImGui.CollapsingHeader("우주 탐사 낚시 임무##CosmicDebug"))
        {
            return;
        }

        if (_debugCosmicMissions == null)
        {
            _debugCosmicMissions = [.. GatherBuddy.GameData.CosmicFishingMissions.Values];
            Array.Sort(_debugCosmicMissions, static (a, b) => a.Id.CompareTo(b.Id));
        }

        using var table = ImRaii.Table("##Cosmic", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit);
        if (table)
        {
            foreach (var mission in _debugCosmicMissions)
            {
                DebugCell($"{mission.Id}");
                DebugCell(mission.Name);
            }
        }
    }

    private sealed record FishBaitId(string Name, uint Id, bool Mooch);

    private static CosmicMission[]? _debugCosmicMissions;
    private List<Territory>? _debugTerritories;
    private List<string>? _debugWeathers;
    private List<FishBaitId>? _debugFishBait;
    private int _debugTerritoryIdx = -1;
    private int _debugWeatherIdx = -1;
    private int _debugFishBaitIdx = -1;

    private static void DebugCell(string text)
    {
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(text);
    }

    private static string JoinCell<T>(string separator, IReadOnlyList<T> items, Func<T, string> selector)
    {
        if (items.Count == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(selector(items[0]));
        for (var i = 1; i < items.Count; ++i)
        {
            builder.Append(separator).Append(selector(items[i]));
        }

        return builder.ToString();
    }

    private static void DrawTabbedTable<T>(string label, IEnumerable<T> data, Action<T> drawRow, ImGuiTableFlags flags = ImGuiTableFlags.None,
        params string[] columnTitles)
    {
        if (columnTitles.Length == 0 || !ImGui.CollapsingHeader(label))
        {
            return;
        }

        using var table = ImRaii.Table($"{label}##Table", columnTitles.Length, flags);
        if (!table)
        {
            return;
        }

        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        foreach (var title in columnTitles)
        {
            ImGui.TableNextColumn();
            M3Table.Header(title, center: false);
        }

        foreach (var datum in data)
        {
            ImGui.TableNextRow();
            drawRow(datum);
        }

        if (flags.HasFlag(ImGuiTableFlags.SizingFixedFit))
        {
            using var pad = ImRaii.PushStyle(ImGuiStyleVar.CellPadding, new Vector2(ImGui.GetStyle().CellPadding.X, 0f));
            ImGui.TableNextRow();
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, 0);
            foreach (var title in columnTitles)
            {
                ImGui.TableNextColumn();
                ImGui.Dummy(new Vector2(MathF.Ceiling(M3Text.Measure(title, M3TextStyle.Label).X), 0f));
            }
        }
    }

    private void DrawDebugFishHelper()
    {
        if (_debugTerritories == null)
        {
            _debugTerritories = [.. GatherBuddy.GameData.Territories.Values];
            _debugTerritories.Sort(static (a, b) =>
            {
                var order = string.Compare(a.Name, b.Name, StringComparison.CurrentCulture);
                return order != 0 ? order : a.Id.CompareTo(b.Id);
            });
        }

        if (_debugWeathers == null)
        {
            var weatherNames = new HashSet<string>();
            foreach (var weatherData in GatherBuddy.GameData.Weathers.Values)
            {
                weatherNames.Add(weatherData.Name);
            }

            _debugWeathers = [.. weatherNames];
            _debugWeathers.Sort(StringComparer.CurrentCulture);
        }

        if (_debugFishBait == null)
        {
            _debugFishBait = new List<FishBaitId>(GatherBuddy.GameData.Fishes.Count + GatherBuddy.GameData.Bait.Count);
            foreach (var fishData in GatherBuddy.GameData.Fishes.Values)
            {
                _debugFishBait.Add(new FishBaitId(fishData.Name.English, fishData.ItemId, true));
            }

            foreach (var baitData in GatherBuddy.GameData.Bait.Values)
            {
                _debugFishBait.Add(new FishBaitId(baitData.Name, baitData.Id, false));
            }
        }

        var territories = _debugTerritories;
        M3Widgets.Combo("##Territory", ref _debugTerritoryIdx, territories.Count, i => $"{territories[i].Name} ({territories[i].Id})", 300 * M3.Scale,
            "지역 선택", true);
        ImGui.SameLine(0, M3.Space2);
        M3Widgets.Combo("##Weather", ref _debugWeatherIdx, _debugWeathers, 180 * M3.Scale, "날씨 선택", true);
        if (_debugTerritoryIdx >= 0 && _debugWeatherIdx >= 0)
        {
            var territory = territories[_debugTerritoryIdx];
            var weather = _debugWeathers[_debugWeatherIdx];
            var weathers = new List<uint>();
            foreach (var (rateWeather, _) in territory.WeatherRates.Rates)
            {
                if (rateWeather.Name == weather)
                {
                    weathers.Add(rateWeather.Id);
                }
            }

            ImGui.SameLine(0, M3.Space2);
            if (weathers.Count > 0)
            {
                var weatherIds = string.Join(", ", weathers);
                M3Widgets.CopyButton("##weatherIds", weatherIds, weatherIds, "복사했습니다", M3ButtonStyle.Text, tooltip: "날씨 ID 복사");
            }
            else
            {
                Ui.RowText("이 지역에는 해당 날씨가 없습니다.", M3Widgets.ComboHeight, M3TextStyle.Muted);
            }
        }

        var fishBait = _debugFishBait;
        M3Widgets.Combo("##fish", ref _debugFishBaitIdx, fishBait.Count, i => fishBait[i].Name, 300 * M3.Scale, "물고기 또는 미끼 선택", true);
        if (_debugFishBaitIdx >= 0)
        {
            var fish = fishBait[_debugFishBaitIdx];
            ImGui.SameLine(0, M3.Space2);
            M3Widgets.CopyButton("##fishId", fish.Id.ToString(), fish.Mooch ? $"{fish.Id} (mooch)" : fish.Id.ToString(), "복사했습니다", M3ButtonStyle.Text,
                tooltip: "아이템 ID 복사");
        }
    }

    private void DrawDebugPage()
    {
        using var id = ImRaii.PushId("디버그");
        var s = M3.Scheme;
        using var headers = ImRaii.PushColor(ImGuiCol.Header, s.SurfaceContainerHigh)
            .Push(ImGuiCol.HeaderHovered, M3.StateLayer(s.SurfaceContainerHigh, s.OnSurface, true, false))
            .Push(ImGuiCol.HeaderActive, M3.StateLayer(s.SurfaceContainerHigh, s.OnSurface, true, true));
        using var rounding = ImRaii.PushStyle(ImGuiStyleVar.FrameRounding, M3.ShapeSmall);
        using var tables = M3Table.PushStyle();
        DrawDebugFishHelper();
        ImGui.Dummy(new Vector2(0, M3.Space1));

        using var child = ImRaii.Child(string.Empty);
        if (!child)
        {
            return;
        }

        const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit;

        DrawDebugButtons();
        DrawDebugTime();
        DrawDebugFishingState();
        DrawDebugFishingTimes();
        DrawAlarmDebug();
        DrawAutoGatherDebug();
        DrawReflectionDebug();
        DrawTabbedTable($"Aetherytes ({GatherBuddy.GameData.Aetherytes.Count})", GatherBuddy.GameData.Aetherytes.Values,
            DrawDebugAetheryte, flags, "Id", "이름", "지역", "좌표", "풍맥");
        DrawTabbedTable($"Territories ({GatherBuddy.GameData.WeatherTerritories.Length})", GatherBuddy.GameData.WeatherTerritories,
            DrawDebugTerritory, flags, "Id", "이름", "크기 배율", "날씨 수", "날씨");
        DrawTabbedTable($"Bait ({GatherBuddy.GameData.Bait.Count})", GatherBuddy.GameData.Bait.Values,
            DrawDebugBait, flags, "Id", "이름");
        var sortedGatherables = new List<Gatherable>(GatherBuddy.GameData.Gatherables.Values);
        sortedGatherables.Sort(static (lhs, rhs) => lhs.ItemId.CompareTo(rhs.ItemId));
        DrawTabbedTable($"Gatherables ({GatherBuddy.GameData.Gatherables.Count})",
            sortedGatherables,
            DrawGatherableDebug, flags, "아이템 ID", "채집 ID", "이름", "레벨", "채집 지점 수");
        DrawTabbedTable($"Gathering Nodes ({GatherBuddy.GameData.GatheringNodes.Count})", GatherBuddy.GameData.GatheringNodes.Values,
            DrawGatheringNodeDebug, flags, "Id", "이름", "직업", "레벨", "유형", "지역", "좌표", "에테라이트", "전승록", "출현 시간",
            "아이템", "월드 좌표");
        DrawTabbedTable($"Fish ({GatherBuddy.GameData.Fishes.Count})", GatherBuddy.GameData.Fishes.Values,
            DrawFishDebug, flags, "아이템 ID", "물고기 ID", "이름", "제한 조건", "전승록", "도감 등록", "대물", "낚시터");
        DrawTabbedTable($"Fishing Spots ({GatherBuddy.GameData.FishingSpots.Count})", GatherBuddy.GameData.FishingSpots.Values,
            DrawFishingSpotDebug, flags, "Id", "이름", "데이터", "지역", "에테라이트", "좌표", "그림자", "물고기");
        DrawUptimeManagerTable();
        DrawOceanTab();
        DrawCosmicTab();
        DrawWaymarkTab();
        if (ImGui.CollapsingHeader("채집 트리"))
        {
            id.Push("채집 트리");
            PrintNode(GatherBuddy.GameData.GatherablesTrie.Root);
            id.Pop();
        }

        if (ImGui.CollapsingHeader("낚시 트리"))
        {
            id.Push("낚시 트리");
            PrintNode(GatherBuddy.GameData.FishTrie.Root);
            id.Pop();
        }

        if (ImGui.CollapsingHeader("IPC"))
        {
            var autoGatherEnabled = Dalamud.PluginInterface.GetIpcSubscriber<bool>($"{GatherBuddy.InternalName}.IsAutoGatherEnabled").InvokeFunc();
            var autoGatherWaiting = Dalamud.PluginInterface.GetIpcSubscriber<bool>($"{GatherBuddy.InternalName}.IsAutoGatherWaiting").InvokeFunc();
            var autoGatherStatusText = Dalamud.PluginInterface.GetIpcSubscriber<string>($"{GatherBuddy.InternalName}.GetAutoGatherStatusText").InvokeFunc();
            var versionText = Dalamud.PluginInterface.GetIpcSubscriber<int>($"{GatherBuddy.InternalName}.Version").InvokeFunc().ToString();

            // Create a table for IPC methods and values
            using var table = ImRaii.Table("##IPCTable", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit);
            if (table)
            {
                // Version
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.Text($"int {GatherBuddy.InternalName}.Version()");
                ImGui.TableNextColumn();
                ImGui.Text(versionText);

                // Identify
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.Text($"uint {GatherBuddy.InternalName}.Identify(string)");
                ImGui.SameLine();
                ImGui.TableNextColumn();
                ImGui.Text($"{_lastItemIdentified,-6}");
                ImGui.SameLine();
                ImGui.SetNextItemWidth(200);
                if (ImGui.InputTextWithHint("##IPCIdentifyTest", "식별...", ref _identifyTest, 64))
                {
                    _lastItemIdentified = Dalamud.PluginInterface.GetIpcSubscriber<string, uint>($"{GatherBuddy.InternalName}.Identify")
                        .InvokeFunc(_identifyTest);
                }

                // IsAutoGatherEnabled
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.Text($"bool {GatherBuddy.InternalName}.IsAutoGatherEnabled()");
                ImGui.TableNextColumn();
                ImGui.Text(autoGatherEnabled.ToString());

                // IsAutoGatherWaiting
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.Text($"bool {GatherBuddy.InternalName}.IsAutoGatherWaiting()");
                ImGui.TableNextColumn();
                ImGui.Text(autoGatherWaiting.ToString());

                // GetAutoGatherStatusText
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.Text($"string {GatherBuddy.InternalName}.GetAutoGatherStatusText()");
                ImGui.TableNextColumn();
                ImGui.Text(autoGatherStatusText);

                // SetAutoGatherEnabled
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.Text($"void {GatherBuddy.InternalName}.SetAutoGatherEnabled(bool)");
                ImGui.TableNextColumn();
                if (ImGui.Button("전환"))
                {
                    Dalamud.PluginInterface.GetIpcSubscriber<bool, object>($"{GatherBuddy.InternalName}.SetAutoGatherEnabled")
                        .InvokeAction(!autoGatherEnabled);
                }
                // AutoGatherWaiting event
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                if (ImGui.Checkbox($"Subscribe to {GatherBuddy.InternalName}.AutoGatherWaiting", ref _subscribeToAutoGatherWaiting))
                {
                    if (_subscribeToAutoGatherWaiting)
                    {
                        _autoGatherWaitingHandler = () => _lastAutoGatherWaitingTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                        Dalamud.PluginInterface.GetIpcSubscriber<Action>($"{GatherBuddy.InternalName}.AutoGatherWaiting")
                            .Subscribe(_autoGatherWaitingHandler);
                    }
                    else if (_autoGatherWaitingHandler != null)
                    {
                        Dalamud.PluginInterface.GetIpcSubscriber<Action>($"{GatherBuddy.InternalName}.AutoGatherWaiting")
                            .Unsubscribe(_autoGatherWaitingHandler);
                        _autoGatherWaitingHandler = null;
                        _lastAutoGatherWaitingTime = default;
                    }
                }
                ImGui.TableNextColumn();
                var secondsSinceWaiting = _lastAutoGatherWaitingTime > 0
                    ? (int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - _lastAutoGatherWaitingTime)
                    : -1;
                ImGui.Text($"{(secondsSinceWaiting >= 0 ? $"{secondsSinceWaiting}s ago" : "없음")}");

                // AutoGatherEnabledChanged event
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                if (ImGui.Checkbox($"Subscribe to {GatherBuddy.InternalName}.AutoGatherEnabledChanged(bool)", ref _subscribeToAutoGatherEnabledChanged))
                {
                    if (_subscribeToAutoGatherEnabledChanged)
                    {
                        _autoGatherEnabledChangedHandler = value =>
                        {
                            _lastAutoGatherEnabledChangedTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                            _lastAutoGatherEnabledValue = value;
                        };
                        Dalamud.PluginInterface.GetIpcSubscriber<bool, object>($"{GatherBuddy.InternalName}.AutoGatherEnabledChanged")
                            .Subscribe(_autoGatherEnabledChangedHandler);
                    }
                    else if (_autoGatherEnabledChangedHandler != null)
                    {
                        Dalamud.PluginInterface.GetIpcSubscriber<bool, object>($"{GatherBuddy.InternalName}.AutoGatherEnabledChanged")
                            .Unsubscribe(_autoGatherEnabledChangedHandler);
                        _autoGatherEnabledChangedHandler = null;
                        _lastAutoGatherEnabledValue = default;
                        _lastAutoGatherEnabledChangedTime = default;
                    }
                }
                ImGui.TableNextColumn();
                var secondsSinceEnabled = _lastAutoGatherEnabledChangedTime > 0
                    ? (int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - _lastAutoGatherEnabledChangedTime)
                    : -1;
                ImGui.Text($"{(secondsSinceEnabled >= 0 ? $"{secondsSinceEnabled}s ago (value: {_lastAutoGatherEnabledValue})" : "없음")}");
            }
        }

        if (ImGui.CollapsingHeader("월드 오브젝트"))
        {
            using var group = ImRaii.Group();
            ImGui.Text("200얄름 이내의 채집 지점");
            foreach (var obj in Dalamud.Objects)
            {
                if (obj.ObjectKind != ObjectKind.GatheringPoint)
                {
                    continue;
                }

                ImGui.PushID(obj.GameObjectId.ToString());
                var node = GatherBuddy.GameData.GatheringNodes.TryGetValue((uint)obj.GameObjectId, out var n) ? n : null;
                ImGui.Text($"{obj.GameObjectId}: {obj.Name ?? "Unknown"} - BaseId: {obj.BaseId}");
                ImGui.SameLine();
                if (ImGui.SmallButton("이동"))
                {
                    VNavmesh.SimpleMove.PathfindAndMoveTo(obj.Position, true);
                }
                ImGui.SameLine();
                ImGui.PopID();
            }
        }

        if (ImGui.CollapsingHeader("저장된 월드 오브젝트"))
        {
            using var group = ImRaii.Group();
            ImGui.Text("저장된 채집 지점");
            foreach (var kvp in WorldData.WorldLocationsByNodeId)
            {
                ImGui.PushID(kvp.Key.ToString());
                ImGui.Text($"{kvp.Key}");
                foreach (var loc in kvp.Value)
                {
                    ImGui.Indent();
                    ImGui.Text($"{loc}");
                    ImGui.Unindent();
                }
                ImGui.PopID();
            }
        }
    }

    private void DrawAutoGatherDebug()
    {
        if (!ImGui.CollapsingHeader("자동 채집"))
        {
            return;
        }

        if (ImGui.Button("시간제 채집 지점 기록 초기화"))
        {
            GatherBuddy.Log.Information("시간제 채집 지점 기록을 수동으로 초기화했습니다!");
            GatherBuddy.AutoGather.DebugClearVisited();
        }

        ImGui.Text($"Enabled: {GatherBuddy.AutoGather.Enabled}");
        ImGui.Text($"Status: {GatherBuddy.AutoGather.AutoStatus}");
        ImGui.Text($"Current Destination: {GatherBuddy.AutoGather.CurrentDestination}");
        ImGui.Text($"IsGathering: {AutoGather.AutoGather.IsGathering}");
        ImGui.Text($"IsPathing: {AutoGather.AutoGather.IsPathing}");
        ImGui.Text($"IsPathGenerating: {GatherBuddy.AutoGather.IsPathGenerating}");
        ImGui.Text($"NavReady: {AutoGather.AutoGather.NavReady}");
        ImGui.Text($"CanAct: {AutoGather.AutoGather.CanAct}");
        ImGui.Text($"BlacklistedNodes: {GatherBuddy.Config.AutoGatherConfig.BlacklistedNodesByTerritoryId.Count}");
        ImGui.Text($"ItemsToGatherInZone: {CountItems(GatherBuddy.AutoGather.ItemsToGatherInZone)}");
        ImGui.Text($"ItemsToGather: {CountItems(GatherBuddy.AutoGather.ItemsToGather)}");
        ImGui.Text($"ShouldUseFlag: {AutoGather.AutoGather.ShouldUseFlag}");
        ImGui.Text($"LastIntegrity: {GatherBuddy.AutoGather.LastIntegrity}");
        ImGui.Text($"LastCollectScore: {GatherBuddy.AutoGather.LastCollectability}");
        ImGui.Text($"IsCordialOnCooldown: {GatherBuddy.AutoGather.IsCordialOnCooldown}");
        //ImGui.Text($"IsFoodBuffUp: {GatherBuddy.AutoGather.GetIsFoodBuffUp()}");
        //ImGui.Text($"IsPotionBuffUp: {GatherBuddy.AutoGather.GetIsPotionBuffUp()}");
        ImGui.Text($"IsManualBuffUp: {AutoGather.AutoGather.IsManualBuffUp}");
        //ImGui.Text($"IsSquadronManualBuffUp: {GatherBuddy.AutoGather.GetIsSquadronManualBuffUp()}");
        //ImGui.Text($"IsSquadronPassBuffUp: {GatherBuddy.AutoGather.GetIsSquadronPassBuffUp()}");
        ImGui.Text($"SortingMethodType: {GatherBuddy.Config.AutoGatherConfig.SortingMethod.ToString()}");

        unsafe
        {
            var addon = (AddonGatheringMasterpiece*)(nint)Dalamud.GameGui.GetAddonByName("GatheringMasterpiece");
            if (addon != null && addon->IsFullyLoaded() && addon->IsReady)
            {
                ImGui.Text($"Min collectability: {addon->GetComponentByNodeId(13)->GetTextNodeById(3)->GetAsAtkTextNode()->NodeText} {addon->AtkUnitBase.GetNodeById(13)->IsVisible()}");
                ImGui.Text($"Med collectability: {addon->GetComponentByNodeId(14)->GetTextNodeById(3)->GetAsAtkTextNode()->NodeText} {addon->AtkUnitBase.GetNodeById(14)->IsVisible()}");
                ImGui.Text($"Max collectability: {addon->GetComponentByNodeId(15)->GetTextNodeById(3)->GetAsAtkTextNode()->NodeText} {addon->AtkUnitBase.GetNodeById(15)->IsVisible()}");
            }
        }

        if (ImGui.CollapsingHeader("시간제 채집 지점 기록"))
        {
            foreach (var (location, time) in GatherBuddy.AutoGather.DebugVisitedTimedLocations)
            {
                ImGui.Text($"{location.Name} {time.End.ConvertToEorzea().DateTime.ToString("HH:mm", CultureInfo.InvariantCulture)} ET");
            }
        }

        if (ImGui.CollapsingHeader("방문한 채집 지점"))
        {
            foreach (var pos in GatherBuddy.AutoGather.VisitedNodes)
            {
                ImGui.Text($"{pos}");
            }
        }

        if (ImGui.CollapsingHeader("지금까지 확인한 원거리 채집 지점"))
        {
            foreach (var pos in GatherBuddy.AutoGather.FarNodesSeenSoFar)
            {
                ImGui.Text($"{pos}");
            }
        }

        if (ImGui.CollapsingHeader("채집할 아이템"))
        {
            foreach (var x in GatherBuddy.AutoGather.ItemsToGather)
            {
                ImGui.Text($"Item: {x.Item.Name}; Location: {x.Location.Name}; Valid until: {(x.Time == TimeInterval.Always ? "항상" : x.Time.End.ConvertToEorzea().DateTime.ToString("HH:mm", CultureInfo.InvariantCulture))} ET; Quantity: {x.Quantity}");
                if (x.Time == TimeInterval.Always || x.Node == null || x.Node.NodeType is not NodeType.Unspoiled and not NodeType.Legendary and not NodeType.Clouded)
                {
                    continue;
                }

                ImGui.SameLine();
                if (ImGui.Button($"Mark Visited##{x.Item.ItemId}"))
                {
                    GatherBuddy.AutoGather.DebugMarkVisited(x);
                }
            }
        }

        var tr = GatherBuddy.AutoGather.GatheringWindowReader;
        if (ImGui.CollapsingHeader("채집 창 판독기"))
        {
            var text = new StringBuilder();
            if (tr != null)
            {
                text.AppendLine($"Touched: {tr.Touched}");
                text.AppendLine($"HasUnhidden: {tr.HasUnhidden}");
                text.AppendLine($"Integrty: {tr.IntegrityRemaining}/{tr.IntegrityMax}");
                text.Append($"Quick gathering: {(!tr.QuickGatheringAllowed ? "not" : "")} allowed");
                if (tr.QuickGatheringAllowed)
                {
                    text.Append($", {(!tr.QuickGatheringEnabled ? "not" : "")} checked");
                }

                if (tr.QuickGatheringInProgress)
                {
                    text.Append($", in progress");
                }

                text.AppendLine();
                for (var i = 0; i < 8; i++)
                {
                    var n = tr.ItemSlots[i];
                    text.Append($"Slot {i}:");
                    if (n.IsEmpty)
                    {
                        text.AppendLine(" empty;");
                        continue;
                    }
                    text.Append($" {(!n.IsEmpty ? n.Item.Name[GatherBuddy.Language] : "None")};");
                    //if (!n.Enabled) text.Append(" disabled;");
                    text.Append($" level: {n.ItemLevel}; yield: {n.Yield}{(n.HasGivingLandBuff ? "+?" : "")}; chance: {n.GatherChance}; boon: {n.BoonChance};");
                    if (n.IsHidden)
                    {
                        text.Append(" hidden;");
                    }

                    if (n.IsRare)
                    {
                        text.Append(" rare;");
                    }

                    if (n.HasBonus)
                    {
                        text.Append(" bonus;");
                    }

                    if (n.IsCollectable)
                    {
                        text.Append($" collectable;");
                    }

                    text.AppendLine();
                }
            }
            else
            {
                text.AppendLine("준비되지 않음");
            }

            ImGui.TextWrapped(text.ToString());
        }

        AutoGatherUI.DrawDebugTables();
    }

    private static void DrawReflectionDebug()
    {

        if (!ImGui.CollapsingHeader("리플렉션"))
        {
            return;
        }

        var exporter = GatherBuddy.AutoGather.ArtisanExporter;
        ImGui.Text($"Artisan Assembly Enabled: {AutoGather.Helpers.Reflection.ArtisanExporter.ArtisanAssemblyEnabled}");
        if (exporter.TouchArtisanAssembly)
        {
            ImGui.Text($"Artisan Instance: {exporter.ArtisanAssemblyInstance}");
        }

        DrawCosmicFishDataButton();
    }

    private static void DrawCosmicFishDataButton()
    {
        ImGui.PushItemWidth(100);
        var startId = (int)_startId;
        if (ImGui.InputInt($"Start ID: {GatherBuddy.GameData.FishingSpots.GetValueOrDefault(_startId)?.Name}###startid", ref startId))
        {
            _startId = (uint)Math.Max(0, startId);
        }

        var endId = (int)_endId;
        if (ImGui.InputInt($"End ID: {GatherBuddy.GameData.FishingSpots.GetValueOrDefault(_endId)?.Name}###endid", ref endId))
        {
            _endId = (uint)Math.Max(0, endId);
        }
        ImGui.PopItemWidth();

        if (!M3Widgets.Button("##copyUnknown", "최근 확인된 미등록 물고기 데이터 복사", M3ButtonStyle.Tonal, FontAwesomeIcon.Copy))
        {
            return;
        }

        var patch = $"{nameof(Patch)}.{Enum.GetValues<Patch>()[^1]}";
        var text = "";
        foreach (var spot in GatherBuddy.GameData.FishingSpots.Values)
        {
            if (spot.Id < _startId || spot.Id > _endId)
            {
                continue;
            }

            if (spot.Items.Length is 0)
            {
                continue;
            }

            var match = CosmicMissionRegex().Match(spot.Name);
            uint missionId = 0;
            var name = spot.Name;
            if (match.Success)
            {
                var spotName = match.Groups[1].Value;
                missionId = uint.Parse(match.Groups[2].Value);
                name = spotName
                  + " "
                  + (Dalamud.GameData.GetExcelSheet<WKSMissionUnit>().GetRowOrDefault(missionId)?.Name.ExtractText() ?? "Unknown");
            }

            text += $"\n        // {name}\n";
            foreach (var fish in spot.Items)
            {
                text += $"        data.Apply({fish.ItemId}, {patch}) // {fish.Name}\n";
                text += "            .Bait(data)\n";
                if (missionId is not 0)
                {
                    text += $"            .Mission(data, {missionId})\n";
                }

                text += "            .Bite(data, HookSet.Unknown, BiteType.Unknown);\n";
            }
        }

        ImGui.SetClipboardText(text);
    }
}
