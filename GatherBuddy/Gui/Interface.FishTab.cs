using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using GatherBuddy.Classes;
using GatherBuddy.Config;
using GatherBuddy.Enums;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using GatherBuddy.RebornUI;
using GatherBuddy.RebornUI.Tables;
using GatherBuddy.SeFunctions;
using GatherBuddy.Structs;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public partial class Interface
{
    private sealed class FishTable : Table<ExtendedFish>, IDisposable
    {
        private static float _nameColumnWidth;
        private static float _caughtColumnWidth;
        private static float _nextUptimeColumnWidth;
        private static float _uptimeColumnWidth;
        private static float _baitColumnWidth;
        private static float _closestAetheryteColumnWidth;
        private static float _typeColumnWidth;
        private static float _collectibleColumnWidth;
        private static float _patchColumnWidth;
        private static float _folkloreColumnWidth;
        private static float _bestSpotColumnWidth;
        private static float _bestZoneColumnWidth;
        private static float _itemIdColumnWidth;
        private static float _fishIdColumnWidth;
        private static float _globalScale;

        protected override void PreDraw()
        {
            if (_globalScale != ImGuiHelpers.GlobalScale)
            {
                _globalScale = ImGuiHelpers.GlobalScale;
                _caughtColumnWidth = TextWidth(_caughtColumn.Label) / Scale + Table.ArrowWidth;
                _nameColumnWidth = (MaxTextWidth(Items, static i => i.Data.Name[GatherBuddy.Language]) + ItemSpacing.X + LineIconSize.X) / Scale;
                _nextUptimeColumnWidth = Math.Max(TextWidth("99:99분") / Scale,
                    TextWidth(_nextUptimeColumn.Label) / Scale + Table.ArrowWidth);
                _uptimeColumnWidth = TextWidth("999.9%") / Scale;
                _baitColumnWidth = (MaxTextWidth(Items, static f => f.Bait[0].Name) + ItemSpacing.X + LineIconSize.X) / Scale;
                _closestAetheryteColumnWidth = MaxTextWidth(GatherBuddy.GameData.Aetherytes.Values, static a => a.Name) / Scale;
                _typeColumnWidth = TextWidth("작살 채집") / Scale;
                _collectibleColumnWidth = TextWidth(_collectibleColumn.Label) / Scale + Table.ArrowWidth;
                _patchColumnWidth = TextWidth(_patchColumn.Label) / Scale + Table.ArrowWidth;
                _folkloreColumnWidth = MaxTextWidth(Items, static i => i.Data.Folklore) / Scale;
                _bestSpotColumnWidth = MaxTextWidth(GatherBuddy.GameData.FishingSpots.Values, static a => a.Name) / Scale;
                _bestZoneColumnWidth = MaxTextWidth(GatherBuddy.GameData.Territories.Values, static a => a.Name) / Scale;
                _itemIdColumnWidth = Math.Max(TextWidth("999999") / Scale, TextWidth(_itemIdColumn.Label) / Scale + Table.ArrowWidth);
                _fishIdColumnWidth = Math.Max(TextWidth("99999") / Scale, TextWidth(_fishIdColumn.Label) / Scale + Table.ArrowWidth);
            }

            GatherBuddy.FishLog.CheckForChanges();
        }

        public FishTable()
            : base("##FishTable", ExtendedFishList.Count > 0 ? _extendedFishList! : [], _nameColumn,
                _caughtColumn, _nextUptimeColumn, _uptimeColumn,
                _baitColumn, _bestSpotColumn, _typeColumn, _collectibleColumn, _patchColumn, _folkloreColumn, _aetheryteColumn, _bestZoneColumn,
                _itemIdColumn,
                _fishIdColumn)
        {
            Sortable = true;
            GatherBuddy.UptimeManager.UptimeChange += OnUptimeChange;
            Flags |= ImGuiTableFlags.Hideable | ImGuiTableFlags.Reorderable | ImGuiTableFlags.Resizable;
            GatherBuddy.FishLog.Change += OnLogChange;
        }

        private static readonly NameColumn _nameColumn = new() { Label = "물고기 필터" };
        private static readonly CaughtColumn _caughtColumn = new() { Label = "도감" };
        private static readonly NextUptimeColumn _nextUptimeColumn = new() { Label = "다음 출현" };
        private static readonly UptimesColumn _uptimeColumn = new() { Label = "출현율" };
        private static readonly BaitColumn _baitColumn = new() { Label = "미끼" };
        private static readonly AetheryteColumn _aetheryteColumn = new() { Label = "에테라이트" };
        private static readonly TypeColumn _typeColumn = new() { Label = "물고기 유형" };
        private static readonly CollectibleColumn _collectibleColumn = new() { Label = "소장품" };
        private static readonly PatchColumn _patchColumn = new() { Label = "패치" };
        private static readonly FolkloreColumn _folkloreColumn = new() { Label = "전승록" };
        private static readonly BestSpotColumn _bestSpotColumn = new() { Label = "추천 낚시터" };
        private static readonly BestZoneColumn _bestZoneColumn = new() { Label = "추천 지역" };
        private static readonly ItemIdColumn _itemIdColumn = new() { Label = "아이템 ID" };
        private static readonly FishIdColumn _fishIdColumn = new() { Label = "물고기 ID" };

        private class FishFilterColumn : ColumnFlags<FishFilter, ExtendedFish>
        {
            private FishFilter[] FlagValues = [];
            private string[] FlagNames = [];

            protected void SetFlags(params FishFilter[] flags)
            {
                FlagValues = flags;
                var allFlags = flags[0];
                for (var i = 1; i < flags.Length; i++)
                {
                    allFlags |= flags[i];
                }

                AllFlags = allFlags;
            }

            protected void SetNames(params string[] names)
                => FlagNames = names;

            protected void SetFlagsAndNames(params FishFilter[] flags)
            {
                SetFlags(flags);
                SetNames(Array.ConvertAll(flags, f => f.ToString()));
            }

            protected sealed override IReadOnlyList<FishFilter> Values
                => FlagValues;

            protected sealed override string[] Names
                => FlagNames;

            public sealed override FishFilter FilterValue
                => GatherBuddy.Config.ShowFish;

            protected sealed override void SetValue(FishFilter f, bool value)
            {
                var tmp = value ? GatherBuddy.Config.ShowFish | f : GatherBuddy.Config.ShowFish & ~f;
                if (tmp == GatherBuddy.Config.ShowFish)
                {
                    return;
                }

                GatherBuddy.Config.ShowFish = tmp;
                GatherBuddy.Config.Save();
            }
        }

        private sealed class NameColumn : ColumnString<ExtendedFish>
        {
            public NameColumn()
                => Flags |= ImGuiTableColumnFlags.NoHide | ImGuiTableColumnFlags.NoReorder;

            public override string ToName(ExtendedFish item)
                => item.Data.Name[GatherBuddy.Language];

            public override float Width
                => _nameColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(ExtendedFish item, int id)
            {
                using var style = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, ItemSpacing / 2);
                Ui.HoverIcon(item.Icon, LineIconSize);
                ImGui.SameLine();
                bool selected;
                using (item.Data.HasOverridenData ? ImRaii.PushColor(ImGuiCol.Text, Ui.TextColor(ColorId.CustomFishData.Value())) : null)
                {
                    selected = ImGui.Selectable(item.Data.Name[GatherBuddy.Language]);
                }

                var hovered = ImGui.IsItemHovered();
                _plugin.Interface.CreateContextMenu(item.Data);

                if (selected)
                {
                    _plugin.Executor.GatherItem(item.Data);
                }

                if (hovered)
                {
                    item.SetTooltip(item.Uptime.Item1.Territory, IconSize, SmallIconSize, WeatherIconSize, false);
                }
            }
        }

        private sealed class CaughtColumn : FishFilterColumn
        {
            public CaughtColumn()
            {
                Flags |= ImGuiTableColumnFlags.NoReorder;
                SetFlags(FishFilter.AlreadyCaught, FishFilter.Uncaught, FishFilter.NotInLog);
                SetNames("이미 낚음", "미획득", "도감에 없음");
            }

            public override float Width
                => _caughtColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(ExtendedFish fish, int _)
            {
                if (!fish.Data.InLog)
                {
                    Ui.CenteredIcon(FontAwesomeIcon.Question, M3.Scheme.Info, "낚시 도감에 등록되지 않음");
                    return;
                }

                if (fish.Unlocked)
                {
                    Ui.CenteredIcon(FontAwesomeIcon.Check, M3.Scheme.Success, "낚음");
                }
                else
                {
                    Ui.CenteredIcon(FontAwesomeIcon.Times, M3.Scheme.Error, "아직 낚지 않음");
                }
            }

            public override bool FilterFunc(ExtendedFish fish)
            {
                if (!fish.Data.InLog)
                {
                    return FilterValue.HasFlag(FishFilter.NotInLog);
                }

                return fish.Unlocked
                    ? FilterValue.HasFlag(FishFilter.AlreadyCaught)
                    : FilterValue.HasFlag(FishFilter.Uncaught);
            }

            public override int Compare(ExtendedFish lhs, ExtendedFish rhs)
            {
                if (!lhs.Data.InLog)
                {
                    return rhs.Data.InLog ? 1 : 0;
                }

                if (!rhs.Data.InLog)
                {
                    return -1;
                }

                var logComparison = lhs.Unlocked ? rhs.Unlocked ? 0 : 1 : rhs.Unlocked ? -1 : 0;
                if (logComparison != 0)
                {
                    return logComparison;
                }

                return _nextUptimeColumn.Compare(lhs, rhs);
            }
        }

        private sealed class NextUptimeColumn : FishFilterColumn
        {
            public NextUptimeColumn()
            {
                Flags |= ImGuiTableColumnFlags.DefaultSort;
                SetFlags(FishFilter.Available, FishFilter.Unavailable, FishFilter.FishDependency);
                SetNames("현재 출현 중", "현재 출현하지 않음", "다른 조건에 종속됨");
            }

            public override float Width
                => _nextUptimeColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(ExtendedFish item, int _)
                => DrawTimeInterval(item.Uptime.Item2, item.UptimeDependency, true, item.Data);

            public override int Compare(ExtendedFish lhs, ExtendedFish rhs)
            {
                var lhsInterval = lhs.Uptime.Item2;
                var rhsInterval = rhs.Uptime.Item2;
                var now = GatherBuddy.Time.ServerTime;
                var lhsActive = lhsInterval.InRange(now);
                var rhsActive = rhsInterval.InRange(now);

                if (lhsActive != rhsActive)
                {
                    return rhsActive.CompareTo(lhsActive);
                }

                if (lhsActive)
                {
                    var endDiff = lhsInterval.End.CompareTo(rhsInterval.End);
                    if (endDiff != 0)
                    {
                        return endDiff;
                    }

                    return lhsInterval.Start.CompareTo(rhsInterval.Start);
                }

                var startDiff = lhsInterval.Start.CompareTo(rhsInterval.Start);
                if (startDiff != 0)
                {
                    return startDiff;
                }

                return lhsInterval.End.CompareTo(rhsInterval.End);
            }

            public override bool FilterFunc(ExtendedFish item)
            {
                if (item.UptimeDependency && !FilterValue.HasFlag(FishFilter.FishDependency))
                {
                    return false;
                }

                var (_, uptime) = item.Uptime;
                return FilterValue.HasFlag(uptime.InRange(GatherBuddy.Time.ServerTime)
                    ? FishFilter.Available
                    : FishFilter.Unavailable);
            }
        }

        private sealed class BaitColumn : ColumnString<ExtendedFish>
        {
            public override string ToName(ExtendedFish item)
                => item.Bait[0].Name;

            public override float Width
                => _baitColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(ExtendedFish item, int _)
            {
                using var style = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, ItemSpacing / 2);
                var bait = item.Bait[0].Fish as Bait ?? Bait.Unknown;
                Ui.HoverIcon(item.Bait[0].Icon, LineIconSize);
                ImGui.SameLine();
                var (applyColor, color) = bait.Id != 0 && CurrentBait.HasItem(bait.Id) > 0
                    ? (true, bait.Id == GatherBuddy.CurrentBait.Current ? ColorId.HighlightText : ColorId.AvailableBait)
                    : (false, ColorId.DisabledText);

                using (var c = ImRaii.PushColor(ImGuiCol.Text, Ui.TextColor(color.Value()), applyColor))
                {
                    if (ImGui.Selectable(item.Bait[0].Name))
                    {
                        // Other communication handled by the game itself.
                        if (GatherBuddy.CurrentBait.ChangeBait(bait.Id) == CurrentBait.ChangeBaitReturn.NotInInventory)
                        {
                            Communicator.NoBaitFound(bait);
                        }
                    }
                }

                CreateContextMenu(item.Data.InitialBait);
            }
        }

        private sealed class AetheryteColumn : ColumnString<ExtendedFish>
        {
            public override string ToName(ExtendedFish item)
                => item.Uptime.Item1.ClosestAetheryte?.Name ?? "없음";

            public override float Width
                => _closestAetheryteColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(ExtendedFish item, int _)
            {
                var aetheryte = item.Uptime.Item1.ClosestAetheryte;
                if (aetheryte == null)
                {
                    ImGui.Text("없음");
                    return;
                }

                if (ImGui.Selectable(aetheryte.Name))
                {
                    Executor.TeleportToAetheryte(aetheryte);
                }

                HoverTooltip(item.Aetherytes);
            }

            public override bool FilterFunc(ExtendedFish item)
            {
                var name = item.Aetherytes;
                if (FilterValue.Length == 0)
                {
                    return true;
                }

                return FilterRegex?.IsMatch(name) ?? name.Contains(FilterValue, StringComparison.InvariantCultureIgnoreCase);
            }
        }

        private sealed class PatchColumn : ColumnFlags<PatchFlag, ExtendedFish>
        {
            public PatchColumn()
            {
                var allFlags = default(PatchFlag);
                foreach (var flag in Enum.GetValues<PatchFlag>())
                {
                    allFlags |= flag;
                }

                AllFlags = allFlags;
            }

            private static readonly string[] FlagNames = Array.ConvertAll(Enum.GetValues<PatchFlag>(), p => $"{p.ToPatch().ToVersionString()} - {p.ToPatch().ToPatchName()}");

            protected override string[] Names
                => FlagNames;

            protected override IReadOnlyList<PatchFlag> Values
                => Enum.GetValues<PatchFlag>();

            public override float Width
                => _patchColumnWidth * ImGuiHelpers.GlobalScale;

            public override PatchFlag FilterValue
                => ~GatherBuddy.Config.HideFishPatch;

            protected override void SetValue(PatchFlag f, bool v)
            {
                var tmp = v ? GatherBuddy.Config.HideFishPatch & ~f : GatherBuddy.Config.HideFishPatch | f;
                if (tmp == GatherBuddy.Config.HideFishPatch)
                {
                    return;
                }

                GatherBuddy.Config.HideFishPatch = tmp;
                GatherBuddy.Config.Save();
            }

            public override void DrawColumn(ExtendedFish item, int _)
            {
                ImGui.Text(item.Data.Patch.ToVersionString());
                M3Tooltip.Hovered(item.Data.Patch.ToPatchName());
            }

            public override int Compare(ExtendedFish lhs, ExtendedFish rhs)
                => lhs.Data.Patch.CompareTo(rhs.Data.Patch);

            public override bool FilterFunc(ExtendedFish item)
                => FilterValue.HasFlag(item.Data.Patch.ToPatchFlag());
        }

        private sealed class TypeColumn : FishFilterColumn
        {
            public override float Width
                => _typeColumnWidth * ImGuiHelpers.GlobalScale;

            public TypeColumn()
            {
                SetFlags(FishFilter.SmallFish, FishFilter.BigFish, FishFilter.Spearfishing, FishFilter.OceanFish);
                SetNames("일반 물고기", "대물", "작살 채집", "먼바다 낚시");
            }

            public override void DrawColumn(ExtendedFish item, int _)
                => ImGui.Text(item.FishType);

            public override int Compare(ExtendedFish lhs, ExtendedFish rhs)
                => string.Compare(lhs.FishType, rhs.FishType, StringComparison.InvariantCulture);

            public override bool FilterFunc(ExtendedFish item)
            {
                if (item.Data.OceanFish)
                {
                    return FilterValue.HasFlag(FishFilter.OceanFish);
                }

                if (item.Data.IsSpearFish)
                {
                    return FilterValue.HasFlag(FishFilter.Spearfishing);
                }

                if (item.Data.IsBigFish)
                {
                    return FilterValue.HasFlag(FishFilter.BigFish);
                }

                return FilterValue.HasFlag(FishFilter.SmallFish);
            }
        }

        private sealed class CollectibleColumn : FishFilterColumn
        {
            public CollectibleColumn()
            {
                SetFlags(FishFilter.Collectible, FishFilter.NotCollectible);
                SetNames("소장품", "소장품 아님");
            }

            public override float Width
                => _collectibleColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(ExtendedFish fish, int _)
            {
                if (fish.Collectible)
                {
                    Ui.CenteredIcon(FontAwesomeIcon.Check, M3.Scheme.Success, "소장품");
                }
                else
                {
                    Ui.CenteredIcon(FontAwesomeIcon.Times, M3Text.ColorOf(M3TextStyle.Faint));
                }
            }

            public override bool FilterFunc(ExtendedFish fish)
                => fish.Collectible
                    ? FilterValue.HasFlag(FishFilter.Collectible)
                    : FilterValue.HasFlag(FishFilter.NotCollectible);

            public override int Compare(ExtendedFish lhs, ExtendedFish rhs)
                => lhs.Collectible ? rhs.Collectible ? 0 : 1 : rhs.Collectible ? -1 : 0;
        }

        private sealed class FolkloreColumn : ColumnString<ExtendedFish>
        {
            public override string ToName(ExtendedFish item)
                => item.Data.Folklore;

            public override float Width
                => _folkloreColumnWidth * ImGuiHelpers.GlobalScale;
        }

        private sealed class UptimesColumn : FishFilterColumn
        {
            public UptimesColumn()
            {
                SetFlags(FishFilter.TimeDependency, FishFilter.WeatherDependency, FishFilter.NoDependency);
                SetNames("시간 조건 있음", "날씨 조건 있음", "조건 없음");
            }

            public override float Width
                => _uptimeColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(ExtendedFish fish, int _)
                => Ui.RightAligned(fish.UptimeString);

            public override int Compare(ExtendedFish lhs, ExtendedFish rhs)
                => lhs.UptimePercent.CompareTo(rhs.UptimePercent);

            public override bool FilterFunc(ExtendedFish fish)
                => fish.Data.FishRestrictions switch
                {
                    FishRestrictions.None => FilterValue.HasFlag(FishFilter.NoDependency),
                    FishRestrictions.Time => FilterValue.HasFlag(FishFilter.TimeDependency),
                    FishRestrictions.Weather => FilterValue.HasFlag(FishFilter.WeatherDependency),
                    FishRestrictions.TimeAndWeather => FilterValue.HasFlag(FishFilter.TimeDependency | FishFilter.WeatherDependency),
                    _ => false,
                };
        }

        private sealed class BestSpotColumn : ColumnString<ExtendedFish>
        {
            public override string ToName(ExtendedFish item)
                => item.Uptime.Item1.Name;

            public override float Width
                => _bestSpotColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(ExtendedFish item, int _)
            {
                using (var color = ImRaii.PushColor(ImGuiCol.Text, Ui.TextColor(ColorId.HighlightText.Value()),
                           _plugin.FishRecorder.LastState != FishingState.None && item.Uptime.Item1.Id == _plugin.FishRecorder.Record.SpotId))
                {
                    if (ImGui.Selectable(ToName(item)))
                    {
                        _plugin.Executor.GatherLocation(item.Uptime.Item1);
                    }
                }

                CreateContextMenu(item.Uptime.Item1 as FishingSpot);
                HoverTooltip(item.SpotNames);
            }

            public override bool FilterFunc(ExtendedFish item)
            {
                var name = item.SpotNames;
                if (FilterValue.Length == 0)
                {
                    return true;
                }

                return FilterRegex?.IsMatch(name) ?? name.Contains(FilterValue, StringComparison.InvariantCultureIgnoreCase);
            }
        }

        private sealed class BestZoneColumn : ColumnString<ExtendedFish>
        {
            private readonly HashSet<uint> _hiddenTerritories = [];
            private List<Territory>? _territoryOptions;

            public override string ToName(ExtendedFish item)
                => item.Uptime.Item1.Territory.Name;

            public override float Width
                => Math.Max(_bestZoneColumnWidth * ImGuiHelpers.GlobalScale, TextWidth(Label) + Table.ArrowWidth * Scale);

            public override bool DrawFilter()
            {
                using var id = ImRaii.PushId(FilterLabel);
                var all = _hiddenTerritories.Count == 0;
                if (TableFilter.Button("##filter", Label, !all, TableFilter.CellWidth, out var cleared))
                {
                    ImGui.OpenPopup("##menu");
                }

                if (cleared)
                {
                    _hiddenTerritories.Clear();
                    return !all;
                }

                if (!ImGui.IsPopupOpen("##menu"))
                {
                    return false;
                }

                ImGui.SetNextWindowSizeConstraints(Vector2.Zero, new Vector2(float.MaxValue, 420 * Scale));
                using var menu = M3Menu.Begin("##menu");
                if (!menu.IsOpen)
                {
                    return false;
                }

                var options = _territoryOptions ??= GetTerritoryOptions();
                var changed = TableFilter.MenuCheckbox("모두 표시", ref all);
                if (changed)
                {
                    _hiddenTerritories.Clear();
                    if (!all)
                    {
                        foreach (var territory in options)
                        {
                            _hiddenTerritories.Add(territory.Id);
                        }
                    }
                }

                M3Menu.Divider();
                foreach (var territory in options)
                {
                    using var territoryId = ImRaii.PushId((int)territory.Id);
                    var enabled = !_hiddenTerritories.Contains(territory.Id);
                    var label = string.IsNullOrEmpty(territory.Name) ? "추천 지역 없음" : territory.Name;
                    if (TableFilter.MenuCheckbox(label, ref enabled))
                    {
                        changed |= enabled
                            ? _hiddenTerritories.Remove(territory.Id)
                            : _hiddenTerritories.Add(territory.Id);
                    }
                }

                return changed;
            }

            public override bool FilterFunc(ExtendedFish item)
                => _hiddenTerritories.Count == 0 || !_hiddenTerritories.Contains(item.Uptime.Item1.Territory.Id);

            private static List<Territory> GetTerritoryOptions()
            {
                var ids = new HashSet<uint>();
                var options = new List<Territory>();
                foreach (var spot in GatherBuddy.GameData.FishingSpots.Values)
                {
                    if (ids.Add(spot.Territory.Id))
                    {
                        options.Add(spot.Territory);
                    }
                }

                options.Sort(static (left, right) => StringComparer.CurrentCulture.Compare(left.Name, right.Name));
                if (ids.Add(Territory.Invalid.Id))
                {
                    options.Add(Territory.Invalid);
                }

                return options;
            }

            public override void DrawColumn(ExtendedFish item, int _)
            {
                using (var color = ImRaii.PushColor(ImGuiCol.Text, Ui.TextColor(ColorId.HighlightText.Value()),
                           Dalamud.ClientState.TerritoryType == item.Uptime.Item1.Territory.Id))
                {
                    if (ImGui.Selectable(ToName(item)))
                    {
                        Executor.TeleportToTerritory(item.Uptime.Item1.Territory);
                    }
                }

                HoverTooltip(item.Territories);
            }
        }

        private sealed class ItemIdColumn : Column<ExtendedFish>
        {
            public override float Width
                => _itemIdColumnWidth;

            public override int Compare(ExtendedFish lhs, ExtendedFish rhs)
                => lhs.Data.ItemId.CompareTo(rhs.Data.ItemId);

            public override void DrawColumn(ExtendedFish item, int _)
                => Ui.RightAligned($"{item.Data.ItemId}");
        }

        private sealed class FishIdColumn : Column<ExtendedFish>
        {
            public override float Width
                => _fishIdColumnWidth;

            public override int Compare(ExtendedFish lhs, ExtendedFish rhs)
                => lhs.Data.FishId.CompareTo(rhs.Data.FishId);

            public override void DrawColumn(ExtendedFish item, int _)
                => Ui.RightAligned($"{item.Data.FishId}{(item.Data.IsSpearFish ? " (sf)" : string.Empty)}");
        }


        public void Dispose()
        {
            GatherBuddy.UptimeManager.UptimeChange -= OnUptimeChange;
            GatherBuddy.FishLog.Change -= OnLogChange;
        }

        private void OnLogChange()
        {
            foreach (var fish in Items)
            {
                fish.Unlocked = GatherBuddy.FishLog.IsUnlocked(fish.Data);
            }

            if (_caughtColumn.FilterValue != _caughtColumn.AllFlags)
            {
                FilterDirty = true;
            }
            else if (SortIdx == 1)
            {
                SortDirty = true;
            }
        }

        private void OnUptimeChange(IGatherable item)
        {
            if (item.Type != ObjectType.Fish)
            {
                return;
            }

            FilterDirty = true;
        }
    }

    private readonly FishTable _fishTable = new();

    private void DrawFishPage()
    {
        using var id = ImRaii.PushId("물고기");
        _fishTable.ExtraHeight = TableFooterHeight;
        _fishTable.Draw(ImGui.GetTextLineHeightWithSpacing());
        DrawTableFooter(_fishTable, f => f.Data, "물고기", "물고기");
        DrawClippy();
    }
}
