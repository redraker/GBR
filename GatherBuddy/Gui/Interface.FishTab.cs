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
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public partial class Interface
{
    private sealed class 물고기Table : Table<Extended물고기>, IDisposable
    {
        private static float _nameColumnWidth;
        private static float _caughtColumnWidth;
        private static float _nextUptimeColumnWidth;
        private static float _uptimeColumnWidth;
        private static float _baitColumnWidth;
        private static float _closest에테라이트ColumnWidth;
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
                _baitColumnWidth = (MaxTextWidth(Items, static f => f.미끼[0].Name) + ItemSpacing.X + LineIconSize.X) / Scale;
                _closest에테라이트ColumnWidth = MaxTextWidth(GatherBuddy.GameData.에테라이트s.Values, static a => a.Name) / Scale;
                _typeColumnWidth = TextWidth("작살 채집") / Scale;
                _collectibleColumnWidth = TextWidth(_collectibleColumn.Label) / Scale + Table.ArrowWidth;
                _patchColumnWidth = TextWidth(_patchColumn.Label) / Scale + Table.ArrowWidth;
                _folkloreColumnWidth = MaxTextWidth(Items, static i => i.Data.전승록) / Scale;
                _bestSpotColumnWidth = MaxTextWidth(GatherBuddy.GameData.물고기ingSpots.Values, static a => a.Name) / Scale;
                _bestZoneColumnWidth = MaxTextWidth(GatherBuddy.GameData.Territories.Values, static a => a.Name) / Scale;
                _itemIdColumnWidth = Math.Max(TextWidth("999999") / Scale, TextWidth(_itemIdColumn.Label) / Scale + Table.ArrowWidth);
                _fishIdColumnWidth = Math.Max(TextWidth("99999") / Scale, TextWidth(_fishIdColumn.Label) / Scale + Table.ArrowWidth);
            }

            GatherBuddy.물고기도감.CheckForChanges();
        }

        public 물고기Table()
            : base("##물고기Table", Extended물고기List.Count > 0 ? _extended물고기List! : [], _nameColumn,
                _caughtColumn, _nextUptimeColumn, _uptimeColumn,
                _baitColumn, _bestSpotColumn, _typeColumn, _collectibleColumn, _patchColumn, _folkloreColumn, _aetheryteColumn, _bestZoneColumn,
                _itemIdColumn,
                _fishIdColumn)
        {
            Sortable = true;
            GatherBuddy.UptimeManager.UptimeChange += OnUptimeChange;
            Flags |= ImGuiTableFlags.Hideable | ImGuiTableFlags.Reorderable | ImGuiTableFlags.Resizable;
            GatherBuddy.물고기도감.Change += On도감Change;
        }

        private static readonly NameColumn _nameColumn = new() { Label = "물고기 필터" };
        private static readonly 낚음Column _caughtColumn = new() { Label = "도감" };
        private static readonly NextUptimeColumn _nextUptimeColumn = new() { Label = "다음 출현" };
        private static readonly UptimesColumn _uptimeColumn = new() { Label = "Up%" };
        private static readonly 미끼Column _baitColumn = new() { Label = "미끼" };
        private static readonly 에테라이트Column _aetheryteColumn = new() { Label = "에테라이트" };
        private static readonly TypeColumn _typeColumn = new() { Label = "물고기 유형" };
        private static readonly 소장품Column _collectibleColumn = new() { Label = "소장품" };
        private static readonly 패치Column _patchColumn = new() { Label = "패치" };
        private static readonly 전승록Column _folkloreColumn = new() { Label = "전승록" };
        private static readonly BestSpotColumn _bestSpotColumn = new() { Label = "추천 낚시터" };
        private static readonly BestZoneColumn _bestZoneColumn = new() { Label = "추천 지역" };
        private static readonly ItemIdColumn _itemIdColumn = new() { Label = "아이템 ID" };
        private static readonly 물고기IdColumn _fishIdColumn = new() { Label = "G. Id" };

        private class 물고기FilterColumn : ColumnFlags<물고기Filter, Extended물고기>
        {
            private 물고기Filter[] FlagValues = [];
            private string[] FlagNames = [];

            protected void SetFlags(params 물고기Filter[] flags)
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

            protected void SetFlagsAndNames(params 물고기Filter[] flags)
            {
                SetFlags(flags);
                SetNames(Array.ConvertAll(flags, f => f.ToString()));
            }

            protected sealed override IReadOnlyList<물고기Filter> Values
                => FlagValues;

            protected sealed override string[] Names
                => FlagNames;

            public sealed override 물고기Filter FilterValue
                => GatherBuddy.Config.Show물고기;

            protected sealed override void SetValue(물고기Filter f, bool value)
            {
                var tmp = value ? GatherBuddy.Config.Show물고기 | f : GatherBuddy.Config.Show물고기 & ~f;
                if (tmp == GatherBuddy.Config.Show물고기)
                {
                    return;
                }

                GatherBuddy.Config.Show물고기 = tmp;
                GatherBuddy.Config.Save();
            }
        }

        private sealed class NameColumn : ColumnString<Extended물고기>
        {
            public NameColumn()
                => Flags |= ImGuiTableColumnFlags.NoHide | ImGuiTableColumnFlags.NoReorder;

            public override string ToName(Extended물고기 item)
                => item.Data.Name[GatherBuddy.Language];

            public override float Width
                => _nameColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(Extended물고기 item, int id)
            {
                using var style = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, ItemSpacing / 2);
                Ui.HoverIcon(item.Icon, LineIconSize);
                ImGui.SameLine();
                bool selected;
                using (item.Data.HasOverridenData ? ImRaii.PushColor(ImGuiCol.Text, ColorId.Custom물고기Data.Value()) : null)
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

        private sealed class 낚음Column : 물고기FilterColumn
        {
            public 낚음Column()
            {
                Flags |= ImGuiTableColumnFlags.NoReorder;
                SetFlags(물고기Filter.Already낚음, 물고기Filter.미획득, 물고기Filter.NotIn도감);
                SetNames("이미 낚음", "미획득", "Not In 도감");
            }

            public override float Width
                => _caughtColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(Extended물고기 fish, int _)
            {
                if (!fish.Data.In도감)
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

            public override bool FilterFunc(Extended물고기 fish)
            {
                if (!fish.Data.In도감)
                {
                    return FilterValue.HasFlag(물고기Filter.NotIn도감);
                }

                return fish.Unlocked
                    ? FilterValue.HasFlag(물고기Filter.Already낚음)
                    : FilterValue.HasFlag(물고기Filter.미획득);
            }

            public override int Compare(Extended물고기 lhs, Extended물고기 rhs)
            {
                if (!lhs.Data.In도감)
                {
                    return rhs.Data.In도감 ? 1 : 0;
                }

                if (!rhs.Data.In도감)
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

        private sealed class NextUptimeColumn : 물고기FilterColumn
        {
            public NextUptimeColumn()
            {
                Flags |= ImGuiTableColumnFlags.DefaultSort;
                SetFlags(물고기Filter.Available, 물고기Filter.Unavailable, 물고기Filter.물고기Dependency);
                SetNames("현재 출현 중", "현재 출현하지 않음", "다른 조건에 종속됨");
            }

            public override float Width
                => _nextUptimeColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(Extended물고기 item, int _)
                => DrawTimeInterval(item.Uptime.Item2, item.UptimeDependency, true, item.Data);

            public override int Compare(Extended물고기 lhs, Extended물고기 rhs)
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

            public override bool FilterFunc(Extended물고기 item)
            {
                if (item.UptimeDependency && !FilterValue.HasFlag(물고기Filter.물고기Dependency))
                {
                    return false;
                }

                var (_, uptime) = item.Uptime;
                return FilterValue.HasFlag(uptime.InRange(GatherBuddy.Time.ServerTime)
                    ? 물고기Filter.Available
                    : 물고기Filter.Unavailable);
            }
        }

        private sealed class 미끼Column : ColumnString<Extended물고기>
        {
            public override string ToName(Extended물고기 item)
                => item.미끼[0].Name;

            public override float Width
                => _baitColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(Extended물고기 item, int _)
            {
                using var style = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, ItemSpacing / 2);
                var bait = item.미끼[0].물고기 as 미끼 ?? 미끼.Unknown;
                Ui.HoverIcon(item.미끼[0].Icon, LineIconSize);
                ImGui.SameLine();
                var (applyColor, color) = bait.Id != 0 && Current미끼.HasItem(bait.Id) > 0
                    ? (true, bait.Id == GatherBuddy.Current미끼.Current ? ColorId.HighlightText : ColorId.Available미끼)
                    : (false, ColorId.DisabledText);

                using (var c = ImRaii.PushColor(ImGuiCol.Text, color.Value(), applyColor))
                {
                    if (ImGui.Selectable(item.미끼[0].Name))
                    {
                        // Other communication handled by the game itself.
                        if (GatherBuddy.Current미끼.Change미끼(bait.Id) == Current미끼.Change미끼Return.NotInInventory)
                        {
                            Communicator.No미끼Found(bait);
                        }
                    }
                }

                CreateContextMenu(item.Data.Initial미끼);
            }
        }

        private sealed class 에테라이트Column : ColumnString<Extended물고기>
        {
            public override string ToName(Extended물고기 item)
                => item.Uptime.Item1.Closest에테라이트?.Name ?? "None";

            public override float Width
                => _closest에테라이트ColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(Extended물고기 item, int _)
            {
                var aetheryte = item.Uptime.Item1.Closest에테라이트;
                if (aetheryte == null)
                {
                    ImGui.Text("None");
                    return;
                }

                if (ImGui.Selectable(aetheryte.Name))
                {
                    Executor.TeleportTo에테라이트(aetheryte);
                }

                HoverTooltip(item.에테라이트s);
            }

            public override bool FilterFunc(Extended물고기 item)
            {
                var name = item.에테라이트s;
                if (FilterValue.Length == 0)
                {
                    return true;
                }

                return FilterRegex?.IsMatch(name) ?? name.Contains(FilterValue, StringComparison.InvariantCultureIgnoreCase);
            }
        }

        private sealed class 패치Column : ColumnFlags<패치Flag, Extended물고기>
        {
            public 패치Column()
            {
                var allFlags = default(패치Flag);
                foreach (var flag in Enum.GetValues<패치Flag>())
                {
                    allFlags |= flag;
                }

                AllFlags = allFlags;
            }

            private static readonly string[] FlagNames = Array.ConvertAll(Enum.GetValues<패치Flag>(), p => $"{p.To패치().ToVersionString()} - {p.To패치().To패치Name()}");

            protected override string[] Names
                => FlagNames;

            protected override IReadOnlyList<패치Flag> Values
                => Enum.GetValues<패치Flag>();

            public override float Width
                => _patchColumnWidth * ImGuiHelpers.GlobalScale;

            public override 패치Flag FilterValue
                => ~GatherBuddy.Config.Hide물고기패치;

            protected override void SetValue(패치Flag f, bool v)
            {
                var tmp = v ? GatherBuddy.Config.Hide물고기패치 & ~f : GatherBuddy.Config.Hide물고기패치 | f;
                if (tmp == GatherBuddy.Config.Hide물고기패치)
                {
                    return;
                }

                GatherBuddy.Config.Hide물고기패치 = tmp;
                GatherBuddy.Config.Save();
            }

            public override void DrawColumn(Extended물고기 item, int _)
            {
                ImGui.Text(item.Data.패치.ToVersionString());
                M3Tooltip.Hovered(item.Data.패치.To패치Name());
            }

            public override int Compare(Extended물고기 lhs, Extended물고기 rhs)
                => lhs.Data.패치.CompareTo(rhs.Data.패치);

            public override bool FilterFunc(Extended물고기 item)
                => FilterValue.HasFlag(item.Data.패치.To패치Flag());
        }

        private sealed class TypeColumn : 물고기FilterColumn
        {
            public override float Width
                => _typeColumnWidth * ImGuiHelpers.GlobalScale;

            public TypeColumn()
            {
                SetFlags(물고기Filter.Small물고기, 물고기Filter.Big물고기, 물고기Filter.작살 채집, 물고기Filter.Ocean물고기);
                SetNames("일반 물고기", "대물", "작살 채집", "먼바다 낚시");
            }

            public override void DrawColumn(Extended물고기 item, int _)
                => ImGui.Text(item.물고기Type);

            public override int Compare(Extended물고기 lhs, Extended물고기 rhs)
                => string.Compare(lhs.물고기Type, rhs.물고기Type, StringComparison.InvariantCulture);

            public override bool FilterFunc(Extended물고기 item)
            {
                if (item.Data.Ocean물고기)
                {
                    return FilterValue.HasFlag(물고기Filter.Ocean물고기);
                }

                if (item.Data.IsSpear물고기)
                {
                    return FilterValue.HasFlag(물고기Filter.작살 채집);
                }

                if (item.Data.IsBig물고기)
                {
                    return FilterValue.HasFlag(물고기Filter.Big물고기);
                }

                return FilterValue.HasFlag(물고기Filter.Small물고기);
            }
        }

        private sealed class 소장품Column : 물고기FilterColumn
        {
            public 소장품Column()
            {
                SetFlags(물고기Filter.소장품, 물고기Filter.Not소장품);
                SetNames("소장품", "Not 소장품");
            }

            public override float Width
                => _collectibleColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(Extended물고기 fish, int _)
            {
                if (fish.소장품)
                {
                    Ui.CenteredIcon(FontAwesomeIcon.Check, M3.Scheme.Success, "소장품");
                }
                else
                {
                    Ui.CenteredIcon(FontAwesomeIcon.Times, M3Text.ColorOf(M3TextStyle.Faint));
                }
            }

            public override bool FilterFunc(Extended물고기 fish)
                => fish.소장품
                    ? FilterValue.HasFlag(물고기Filter.소장품)
                    : FilterValue.HasFlag(물고기Filter.Not소장품);

            public override int Compare(Extended물고기 lhs, Extended물고기 rhs)
                => lhs.소장품 ? rhs.소장품 ? 0 : 1 : rhs.소장품 ? -1 : 0;
        }

        private sealed class 전승록Column : ColumnString<Extended물고기>
        {
            public override string ToName(Extended물고기 item)
                => item.Data.전승록;

            public override float Width
                => _folkloreColumnWidth * ImGuiHelpers.GlobalScale;
        }

        private sealed class UptimesColumn : 물고기FilterColumn
        {
            public UptimesColumn()
            {
                SetFlags(물고기Filter.TimeDependency, 물고기Filter.WeatherDependency, 물고기Filter.NoDependency);
                SetNames("시간 조건 있음", "날씨 조건 있음", "조건 없음");
            }

            public override float Width
                => _uptimeColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(Extended물고기 fish, int _)
                => Ui.RightAligned(fish.UptimeString);

            public override int Compare(Extended물고기 lhs, Extended물고기 rhs)
                => lhs.UptimePercent.CompareTo(rhs.UptimePercent);

            public override bool FilterFunc(Extended물고기 fish)
                => fish.Data.물고기Restrictions switch
                {
                    물고기Restrictions.None => FilterValue.HasFlag(물고기Filter.NoDependency),
                    물고기Restrictions.Time => FilterValue.HasFlag(물고기Filter.TimeDependency),
                    물고기Restrictions.Weather => FilterValue.HasFlag(물고기Filter.WeatherDependency),
                    물고기Restrictions.TimeAndWeather => FilterValue.HasFlag(물고기Filter.TimeDependency | 물고기Filter.WeatherDependency),
                    _ => false,
                };
        }

        private sealed class BestSpotColumn : ColumnString<Extended물고기>
        {
            public override string ToName(Extended물고기 item)
                => item.Uptime.Item1.Name;

            public override float Width
                => _bestSpotColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(Extended물고기 item, int _)
            {
                using (var color = ImRaii.PushColor(ImGuiCol.Text, ColorId.HighlightText.Value(),
                           _plugin.물고기Recorder.LastState != 물고기ingState.None && item.Uptime.Item1.Id == _plugin.물고기Recorder.Record.SpotId))
                {
                    if (ImGui.Selectable(ToName(item)))
                    {
                        _plugin.Executor.GatherLocation(item.Uptime.Item1);
                    }
                }

                CreateContextMenu(item.Uptime.Item1 as 물고기ingSpot);
                HoverTooltip(item.SpotNames);
            }

            public override bool FilterFunc(Extended물고기 item)
            {
                var name = item.SpotNames;
                if (FilterValue.Length == 0)
                {
                    return true;
                }

                return FilterRegex?.IsMatch(name) ?? name.Contains(FilterValue, StringComparison.InvariantCultureIgnoreCase);
            }
        }

        private sealed class BestZoneColumn : ColumnString<Extended물고기>
        {
            public override string ToName(Extended물고기 item)
                => item.Uptime.Item1.Territory.Name;

            public override float Width
                => _bestZoneColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(Extended물고기 item, int _)
            {
                using (var color = ImRaii.PushColor(ImGuiCol.Text, ColorId.HighlightText.Value(),
                           Dalamud.ClientState.TerritoryType == item.Uptime.Item1.Territory.Id))
                {
                    if (ImGui.Selectable(ToName(item)))
                    {
                        Executor.TeleportToTerritory(item.Uptime.Item1.Territory);
                    }
                }

                HoverTooltip(item.Territories);
            }

            public override bool FilterFunc(Extended물고기 item)
            {
                var name = item.Territories;
                if (FilterValue.Length == 0)
                {
                    return true;
                }

                return FilterRegex?.IsMatch(name) ?? name.Contains(FilterValue, StringComparison.InvariantCultureIgnoreCase);
            }
        }

        private sealed class ItemIdColumn : Column<Extended물고기>
        {
            public override float Width
                => _itemIdColumnWidth;

            public override int Compare(Extended물고기 lhs, Extended물고기 rhs)
                => lhs.Data.ItemId.CompareTo(rhs.Data.ItemId);

            public override void DrawColumn(Extended물고기 item, int _)
                => Ui.RightAligned($"{item.Data.ItemId}");
        }

        private sealed class 물고기IdColumn : Column<Extended물고기>
        {
            public override float Width
                => _fishIdColumnWidth;

            public override int Compare(Extended물고기 lhs, Extended물고기 rhs)
                => lhs.Data.물고기Id.CompareTo(rhs.Data.물고기Id);

            public override void DrawColumn(Extended물고기 item, int _)
                => Ui.RightAligned($"{item.Data.물고기Id}{(item.Data.IsSpear물고기 ? " (sf)" : string.Empty)}");
        }


        public void Dispose()
        {
            GatherBuddy.UptimeManager.UptimeChange -= OnUptimeChange;
            GatherBuddy.물고기도감.Change -= On도감Change;
        }

        private void On도감Change()
        {
            foreach (var fish in Items)
            {
                fish.Unlocked = GatherBuddy.물고기도감.IsUnlocked(fish.Data);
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
            if (item.Type != ObjectType.물고기)
            {
                return;
            }

            FilterDirty = true;
        }
    }

    private readonly 물고기Table _fishTable = new();

    private void Draw물고기Page()
    {
        using var id = ImRaii.PushId("물고기");
        _fishTable.ExtraHeight = TableFooterHeight;
        _fishTable.Draw(ImGui.GetTextLineHeightWithSpacing());
        DrawTableFooter(_fishTable, f => f.Data, "물고기", "물고기");
        DrawClippy();
    }
}
