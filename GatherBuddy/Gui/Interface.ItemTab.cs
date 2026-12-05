using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using GatherBuddy.Classes;
using GatherBuddy.Config;
using GatherBuddy.Enums;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using GatherBuddy.RebornUI;
using GatherBuddy.RebornUI.Tables;
using RebornMaterial;
using System;
using System.Collections.Generic;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public partial class Interface
{
    private sealed class ItemTable : Table<ExtendedGatherable>, IDisposable
    {
        private static float _nameColumnWidth;
        private static float _gatheredColumnWidth;
        private static float _levelingColumnWidth;
        private static float _nextUptimeColumnWidth;
        private static float _closest에테라이트ColumnWidth;
        private static float _levelColumnWidth;
        private static float _jobColumnWidth;
        private static float _typeColumnWidth;
        private static float _expansionColumnWidth;
        private static float _folkloreColumnWidth;
        private static float _uptimeColumnWidth;
        private static float _bestNodeColumnWidth;
        private static float _bestZoneColumnWidth;
        private static float _itemIdColumnWidth;
        private static float _gatheringIdColumnWidth;
        private static float _globalScale;
        private static IReadOnlyList<(int Key, string Label)>? _levelFilterOptions;
        private static IReadOnlyList<(uint Key, string Label)>? _folkloreFilterOptions;

        protected override void PreDraw()
        {
            if (ImGuiHelpers.GlobalScale != _globalScale)
            {
                _globalScale = ImGuiHelpers.GlobalScale;
                _nameColumnWidth = (MaxTextWidth(아이템, static i => i.Data.Name[GatherBuddy.Language]) + ItemSpacing.X + LineIconSize.X) / Scale;
                _gatheredColumnWidth = TextWidth(_gatheredColumn.Label) / Scale + Table.ArrowWidth;
                _levelingColumnWidth = TextWidth(_levelingColumn.Label) / Scale + Table.ArrowWidth;
                _nextUptimeColumnWidth = Math.Max(TextWidth("99:99분") / Scale,
                    TextWidth(_nextUptimeColumn.Label) / Scale + Table.ArrowWidth);
                _closest에테라이트ColumnWidth = MaxTextWidth(GatherBuddy.GameData.에테라이트s.Values, static a => a.Name) / Scale;
                _levelColumnWidth = Math.Max(TextWidth("99*****") / Scale,
                    TextWidth(_levelColumn.Label) / Scale + Table.ArrowWidth);
                var jobNameWidth = 0f;
                foreach (var jobName in Enum.GetNames<채집Type>())
                {
                    if (jobName != "작살 채집")
                    {
                        jobNameWidth = Math.Max(jobNameWidth, TextWidth(jobName));
                    }
                }

                _jobColumnWidth = Math.Max(TextWidth(_jobColumn.Label) / Scale + Table.ArrowWidth, jobNameWidth / Scale);
                _typeColumnWidth = Math.Max(TextWidth(_typeColumn.Label) / Scale + Table.ArrowWidth,
                    MaxTextWidth(Enum.GetNames<NodeType>(), static name => name) / Scale);
                _expansionColumnWidth = TextWidth(_expansionColumn.Label) / Scale + Table.ArrowWidth;
                _folkloreColumnWidth = MaxTextWidth(아이템, static i => i.전승록) / Scale;
                _uptimeColumnWidth = MaxTextWidth(아이템, static i => i.출현 시간) / Scale;
                _bestNodeColumnWidth = MaxTextWidth(GatherBuddy.GameData.채집Nodes.Values, static a => a.Name) / Scale;
                _bestZoneColumnWidth = MaxTextWidth(GatherBuddy.GameData.Territories.Values, static a => a.Name) / Scale;
                _itemIdColumnWidth = Math.Max(TextWidth("999999") / Scale, TextWidth(_itemIdColumn.Label) / Scale + Table.ArrowWidth);
                _gatheringIdColumnWidth = Math.Max(TextWidth("99999") / Scale, TextWidth(_gatheringIdColumn.Label) / Scale + Table.ArrowWidth);
            }
        }

        private sealed class 레벨링Column : ColumnFlags<레벨링Filter, ExtendedGatherable>
        {
            private static readonly 레벨링Filter[] FilterValues =
            [
                레벨링Filter.레벨링,
                레벨링Filter.Non레벨링,
            ];

            private static readonly string[] FilterNames =
            [
                "레벨링",
                "Non-레벨링",
            ];

            public 레벨링Column()
                => AllFlags = 레벨링Filter.All;

            protected override IReadOnlyList<레벨링Filter> Values
                => FilterValues;

            protected override string[] Names
                => FilterNames;

            public override 레벨링Filter FilterValue
                => GatherBuddy.Config.Show레벨링아이템;

            protected override void SetValue(레벨링Filter value, bool enable)
            {
                var tmp = enable ? FilterValue | value : FilterValue & ~value;
                if (tmp == FilterValue)
                {
                    return;
                }

                GatherBuddy.Config.Show레벨링아이템 = tmp;
                GatherBuddy.Config.Save();
            }

            public override float Width
                => _levelingColumnWidth * ImGuiHelpers.GlobalScale;

            public override bool FilterFunc(ExtendedGatherable item)
                => item.레벨링
                    ? FilterValue.HasFlag(레벨링Filter.레벨링)
                    : FilterValue.HasFlag(레벨링Filter.Non레벨링);

            public override int Compare(ExtendedGatherable lhs, ExtendedGatherable rhs)
                => lhs.레벨링.CompareTo(rhs.레벨링);

            public override void DrawColumn(ExtendedGatherable item, int _)
            {
                if (item.레벨링)
                {
                    Ui.CenteredIcon(FontAwesomeIcon.Check, M3.Scheme.Success, "레벨링에 유용");
                }
                else
                {
                    Ui.CenteredIcon(FontAwesomeIcon.Times, M3Text.ColorOf(M3TextStyle.Faint));
                }
            }
        }

        private static readonly NameColumn _nameColumn = new() { Label = "아이템 필터" };
        private static readonly GatheredColumn _gatheredColumn = new() { Label = "도감" };
        private static readonly 레벨링Column _levelingColumn = new() { Label = "레벨링" };
        private static readonly NextUptimeColumn _nextUptimeColumn = new() { Label = "다음 출현" };
        private static readonly 에테라이트Column _aetheryteColumn = new() { Label = "에테라이트" };
        private static readonly LevelColumn _levelColumn = new() { Label = "레벨" };
        private static readonly JobColumn _jobColumn = new() { Label = "채집" };
        private static readonly TypeColumn _typeColumn = new() { Label = "채집 지점 유형" };
        private static readonly ExpansionColumn _expansionColumn = new() { Label = "경험치" };
        private static readonly 전승록Column _folkloreColumn = new() { Label = "전승록" };
        private static readonly 출현 시간Column _uptimesColumn = new() { Label = "출현 시간" };
        private static readonly BestNodeColumn _bestNodeColumn = new() { Label = "추천 채집 지점" };
        private static readonly BestZoneColumn _bestZoneColumn = new() { Label = "추천 지역" };
        private static readonly ItemIdColumn _itemIdColumn = new() { Label = "아이템 ID" };
        private static readonly 채집IdColumn _gatheringIdColumn = new() { Label = "G. Id" };

        private class ItemFilterColumn : ColumnFlags<ItemFilter, ExtendedGatherable>
        {
            private ItemFilter[] FlagValues = [];
            private string[] FlagNames = [];

            protected void SetFlags(params ItemFilter[] flags)
            {
                FlagValues = flags;
                var allFlags = FlagValues[0];
                for (var i = 1; i < FlagValues.Length; i++)
                {
                    allFlags |= FlagValues[i];
                }

                AllFlags = allFlags;
            }

            protected void SetFlagsAndNames(params ItemFilter[] flags)
            {
                SetFlags(flags);
                SetNames(Array.ConvertAll(flags, f => f.ToString()));
            }

            protected void SetNames(params string[] names)
                => FlagNames = names;

            protected sealed override IReadOnlyList<ItemFilter> Values
                => FlagValues;

            protected sealed override string[] Names
                => FlagNames;

            public sealed override ItemFilter FilterValue
                => GatherBuddy.Config.Show아이템;

            protected sealed override void SetValue(ItemFilter f, bool v)
            {
                var tmp = v ? FilterValue | f : FilterValue & ~f;
                if (tmp == FilterValue)
                {
                    return;
                }

                GatherBuddy.Config.Show아이템 = tmp;
                GatherBuddy.Config.Save();
            }
        }

        private abstract class ItemValueFilterColumn<TValue> : ColumnString<ExtendedGatherable> where TValue : notnull
        {
            protected abstract IReadOnlyList<(TValue Key, string Label)> Options { get; }
            protected abstract List<TValue> DisabledValues { get; }
            protected abstract TValue ToFilterValue(ExtendedGatherable item);

            public override bool DrawFilter()
            {
                var changed = RemoveInvalidDisabledValues();

                using var id = ImRaii.PushId(FilterLabel);
                var all = DisabledValues.Count == 0;
                if (TableFilter.Button("##filter", Label, !all, TableFilter.CellWidth, out var cleared))
                {
                    ImGui.OpenPopup("##menu");
                }

                if (cleared)
                {
                    return SetAllOptions(true) || changed;
                }

                using var menu = M3Menu.Begin("##menu");
                if (!menu.IsOpen)
                {
                    return changed;
                }

                var enableAll = all;
                if (TableFilter.MenuCheckbox("모두 표시", ref enableAll))
                {
                    changed = SetAllOptions(enableAll) || changed;
                }

                M3Menu.Divider();
                foreach (var (key, label) in Options)
                {
                    var enabled = !DisabledValues.Contains(key);
                    if (!TableFilter.MenuCheckbox(label, ref enabled))
                    {
                        continue;
                    }

                    changed = SetOptionEnabled(key, enabled) || changed;
                }

                return changed;
            }

            public override bool FilterFunc(ExtendedGatherable item)
                => !DisabledValues.Contains(ToFilterValue(item));

            private bool RemoveInvalidDisabledValues()
            {
                var validOptions = new HashSet<TValue>();
                foreach (var (key, _) in Options)
                {
                    validOptions.Add(key);
                }

                var removed = DisabledValues.RemoveAll(value => !validOptions.Contains(value));
                if (removed == 0)
                {
                    return false;
                }

                GatherBuddy.Config.Save();
                return true;
            }

            private bool SetAllOptions(bool enabled)
            {
                if (enabled)
                {
                    if (DisabledValues.Count == 0)
                    {
                        return false;
                    }

                    DisabledValues.Clear();
                    GatherBuddy.Config.Save();
                    return true;
                }

                var changed = false;
                foreach (var (key, _) in Options)
                {
                    if (DisabledValues.Contains(key))
                    {
                        continue;
                    }

                    DisabledValues.Add(key);
                    changed = true;
                }

                if (!changed)
                {
                    return false;
                }

                GatherBuddy.Config.Save();
                return true;
            }

            private bool SetOptionEnabled(TValue key, bool enabled)
            {
                if (enabled)
                {
                    if (!DisabledValues.Remove(key))
                    {
                        return false;
                    }
                }
                else
                {
                    if (DisabledValues.Contains(key))
                    {
                        return false;
                    }

                    DisabledValues.Add(key);
                }

                GatherBuddy.Config.Save();
                return true;
            }
        }

        private sealed class NameColumn : ColumnString<ExtendedGatherable>
        {
            public NameColumn()
                => Flags |= ImGuiTableColumnFlags.NoHide | ImGuiTableColumnFlags.NoReorder;

            public override string ToName(ExtendedGatherable item)
                => item.Data.Name[GatherBuddy.Language];

            public override float Width
                => _nameColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(ExtendedGatherable item, int _)
            {
                using var style = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, ItemSpacing / 2);
                Ui.HoverIcon(item.Icon, LineIconSize);
                ImGui.SameLine();

                var selected = ImGui.Selectable(item.Data.Name[GatherBuddy.Language]);
                _plugin.Interface.CreateContextMenu(item.Data);

                if (selected)
                {
                    _plugin.Executor.GatherItem(item.Data);
                }
            }
        }

        private sealed class GatheredColumn : ColumnFlags<GatheredFilter, ExtendedGatherable>
        {
            private static readonly GatheredFilter[] FilterValues =
            [
                GatheredFilter.AlreadyGathered,
                GatheredFilter.미채집,
                GatheredFilter.NotTracked,
                GatheredFilter.Unknown도감State,
            ];

            private static readonly string[] FilterNames =
            [
                "이미 채집함",
                "미채집",
                "추적 안 함",
                "도감 State Unavailable",
            ];

            public GatheredColumn()
            {
                Flags |= ImGuiTableColumnFlags.NoReorder;
                AllFlags = GatheredFilter.All;
            }

            protected override IReadOnlyList<GatheredFilter> Values
                => FilterValues;

            protected override string[] Names
                => FilterNames;

            public override GatheredFilter FilterValue
                => GatherBuddy.Config.ShowGathered아이템;

            protected override void SetValue(GatheredFilter value, bool enable)
            {
                var tmp = enable ? FilterValue | value : FilterValue & ~value;
                if (tmp == FilterValue)
                {
                    return;
                }

                GatherBuddy.Config.ShowGathered아이템 = tmp;
                GatherBuddy.Config.Save();
            }

            public override float Width
                => _gatheredColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(ExtendedGatherable item, int _)
            {
                item.UpdateGatheredStatus();

                switch (item.GatheredState)
                {
                    case ExtendedGatherable.도감State.Gathered:
                        Ui.CenteredIcon(FontAwesomeIcon.Check, M3.Scheme.Success, "이미 채집함");
                        break;
                    case ExtendedGatherable.도감State.미채집:
                        Ui.CenteredIcon(FontAwesomeIcon.Times, M3.Scheme.Error, "아직 채집하지 않음");
                        break;
                    case ExtendedGatherable.도감State.NotTracked:
                        Ui.CenteredIcon(FontAwesomeIcon.Minus, M3Text.ColorOf(M3TextStyle.Faint), "채집 도감에서 추적하지 않음");
                        break;
                    default:
                        Ui.CenteredIcon(FontAwesomeIcon.Question, M3.Scheme.Info, "채집 도감 상태를 확인할 수 없습니다.");
                        break;
                }
            }

            public override bool FilterFunc(ExtendedGatherable item)
            {
                item.UpdateGatheredStatus();
                return item.GatheredState switch
                {
                    ExtendedGatherable.도감State.Gathered => FilterValue.HasFlag(GatheredFilter.AlreadyGathered),
                    ExtendedGatherable.도감State.미채집 => FilterValue.HasFlag(GatheredFilter.미채집),
                    ExtendedGatherable.도감State.NotTracked => FilterValue.HasFlag(GatheredFilter.NotTracked),
                    _ => FilterValue.HasFlag(GatheredFilter.Unknown도감State),
                };
            }

            public override int Compare(ExtendedGatherable lhs, ExtendedGatherable rhs)
            {
                lhs.UpdateGatheredStatus();
                rhs.UpdateGatheredStatus();

                static int Rank(ExtendedGatherable.도감State gatheredState)
                    => gatheredState switch
                    {
                        ExtendedGatherable.도감State.Gathered => 3,
                        ExtendedGatherable.도감State.미채집 => 2,
                        ExtendedGatherable.도감State.NotTracked => 1,
                        _ => 0,
                    };

                return Rank(lhs.GatheredState).CompareTo(Rank(rhs.GatheredState));
            }
        }

        private sealed class NextUptimeColumn : ItemFilterColumn
        {
            public override float Width
                => _nextUptimeColumnWidth * ImGuiHelpers.GlobalScale;

            public NextUptimeColumn()
            {
                Flags |= ImGuiTableColumnFlags.DefaultSort;
                SetFlags(ItemFilter.Available, ItemFilter.Unavailable);
                SetNames("현재 채집 가능", "현재 채집 불가");
            }

            public override void DrawColumn(ExtendedGatherable item, int _)
                => DrawTimeInterval(item.Uptime.Item2, false, true, item.Data);

            public override int Compare(ExtendedGatherable lhs, ExtendedGatherable rhs)
                => lhs.Uptime.Item2.Compare(rhs.Uptime.Item2);

            public override bool FilterFunc(ExtendedGatherable item)
            {
                var (_, uptime) = item.Uptime;
                return FilterValue.HasFlag(uptime.InRange(GatherBuddy.Time.ServerTime)
                    ? ItemFilter.Available
                    : ItemFilter.Unavailable);
            }
        }

        private sealed class 에테라이트Column : ColumnString<ExtendedGatherable>
        {
            public override string ToName(ExtendedGatherable item)
                => item.Uptime.Item1.Closest에테라이트?.Name ?? "None";

            public override float Width
                => _closest에테라이트ColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(ExtendedGatherable item, int _)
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

            public override bool FilterFunc(ExtendedGatherable item)
            {
                var name = item.에테라이트s;
                if (FilterValue.Length == 0)
                {
                    return true;
                }

                return FilterRegex?.IsMatch(name) ?? name.Contains(FilterValue, StringComparison.InvariantCultureIgnoreCase);
            }
        }

        private sealed class LevelColumn : ItemValueFilterColumn<int>
        {
            protected override IReadOnlyList<(int Key, string Label)> Options
                => GetLevelFilterOptions();

            protected override List<int> DisabledValues
                => GatherBuddy.Config.HiddenGatherableLevelFilters;

            protected override int ToFilterValue(ExtendedGatherable item)
                => GetLevelFilterKey(item.Data);
            public override string ToName(ExtendedGatherable item)
                => item.Level;

            public override float Width
                => _levelColumnWidth * ImGuiHelpers.GlobalScale;

            public override int Compare(ExtendedGatherable lhs, ExtendedGatherable rhs)
            {
                var diff = lhs.Data.Level - rhs.Data.Level;
                if (diff != 0)
                {
                    return diff;
                }

                return lhs.Data.Stars - rhs.Data.Stars;
            }
        }

        private sealed class JobColumn : ItemFilterColumn
        {
            public override float Width
                => _jobColumnWidth * ImGuiHelpers.GlobalScale;

            public JobColumn()
                => SetFlagsAndNames(ItemFilter.Mining, ItemFilter.Quarrying, ItemFilter.도감ging, ItemFilter.Harvesting);

            public override void DrawColumn(ExtendedGatherable item, int _)
                => ImGui.Text(item.Data.채집Type.ToString());

            public override int Compare(ExtendedGatherable lhs, ExtendedGatherable rhs)
                => lhs.Data.채집Type.CompareTo(rhs.Data.채집Type);

            public override bool FilterFunc(ExtendedGatherable item)
            {
                return item.Data.채집Type switch
                {
                    채집Type.Mining => FilterValue.HasFlag(ItemFilter.Mining),
                    채집Type.Quarrying => FilterValue.HasFlag(ItemFilter.Quarrying),
                    채집Type.도감ging => FilterValue.HasFlag(ItemFilter.도감ging),
                    채집Type.Harvesting => FilterValue.HasFlag(ItemFilter.Harvesting),
                    채집Type.Botanist => (FilterValue & (ItemFilter.도감ging | ItemFilter.Harvesting)) != 0,
                    채집Type.Miner => (FilterValue & (ItemFilter.Mining | ItemFilter.Quarrying)) != 0,
                    채집Type.Multiple => (FilterValue & AllFlags) != 0,
                    _ => false,
                };
            }
        }

        private sealed class TypeColumn : ItemFilterColumn
        {
            public override float Width
                => _typeColumnWidth * ImGuiHelpers.GlobalScale;

            public TypeColumn()
                => SetFlagsAndNames(ItemFilter.Regular, ItemFilter.Unspoiled, ItemFilter.Ephemeral, ItemFilter.Legendary, ItemFilter.Clouded);

            public override void DrawColumn(ExtendedGatherable item, int _)
                => ImGui.Text(item.Data.NodeType.ToString());

            public override int Compare(ExtendedGatherable lhs, ExtendedGatherable rhs)
                => lhs.Data.NodeType.CompareTo(rhs.Data.NodeType);

            public override bool FilterFunc(ExtendedGatherable item)
            {
                return item.Data.NodeType switch
                {
                    NodeType.Regular => FilterValue.HasFlag(ItemFilter.Regular),
                    NodeType.Unspoiled => FilterValue.HasFlag(ItemFilter.Unspoiled),
                    NodeType.Ephemeral => FilterValue.HasFlag(ItemFilter.Ephemeral),
                    NodeType.Legendary => FilterValue.HasFlag(ItemFilter.Legendary),
                    NodeType.Clouded => FilterValue.HasFlag(ItemFilter.Clouded),
                    _ => false,
                };
            }
        }

        private sealed class ExpansionColumn : ItemFilterColumn
        {
            public override float Width
                => _expansionColumnWidth * ImGuiHelpers.GlobalScale;

            public ExpansionColumn()
            {
                SetFlags(ItemFilter.ARealmReborn, ItemFilter.창천의 이슈가르드, ItemFilter.홍련의 해방자, ItemFilter.칠흑의 반역자,
                    ItemFilter.효월의 종언, ItemFilter.황금의 유산);
                SetNames("신생 에오르제아", "창천의 이슈가르드", "홍련의 해방자", "칠흑의 반역자", "효월의 종언", "황금의 유산");
            }

            public override void DrawColumn(ExtendedGatherable item, int _)
                => ImGui.Text(item.Expansion);

            public override int Compare(ExtendedGatherable lhs, ExtendedGatherable rhs)
                => lhs.Data.ExpansionIdx.CompareTo(rhs.Data.ExpansionIdx);

            public override bool FilterFunc(ExtendedGatherable item)
            {
                return item.Data.ExpansionIdx switch
                {
                    0 => FilterValue.HasFlag(ItemFilter.ARealmReborn),
                    1 => FilterValue.HasFlag(ItemFilter.창천의 이슈가르드),
                    2 => FilterValue.HasFlag(ItemFilter.홍련의 해방자),
                    3 => FilterValue.HasFlag(ItemFilter.칠흑의 반역자),
                    4 => FilterValue.HasFlag(ItemFilter.효월의 종언),
                    5 => FilterValue.HasFlag(ItemFilter.황금의 유산),
                    _ => false,
                };
            }
        }

        private sealed class 전승록Column : ItemValueFilterColumn<uint>
        {
            protected override IReadOnlyList<(uint Key, string Label)> Options
                => Get전승록FilterOptions();

            protected override List<uint> DisabledValues
                => GatherBuddy.Config.HiddenGatherable전승록Filters;

            protected override uint ToFilterValue(ExtendedGatherable item)
                => Get전승록FilterKey(item.Data);
            public override string ToName(ExtendedGatherable item)
                => item.전승록;

            public override float Width
                => _folkloreColumnWidth * ImGuiHelpers.GlobalScale;
        }

        private sealed class 출현 시간Column : ColumnString<ExtendedGatherable>
        {
            public override string ToName(ExtendedGatherable item)
                => item.출현 시간;

            public override float Width
                => _uptimeColumnWidth * ImGuiHelpers.GlobalScale;
        }

        private sealed class BestNodeColumn : ColumnString<ExtendedGatherable>
        {
            public override string ToName(ExtendedGatherable item)
                => item.Uptime.Item1.Name;

            public override float Width
                => _bestNodeColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(ExtendedGatherable item, int _)
            {
                if (ImGui.Selectable(ToName(item)))
                {
                    _plugin.Executor.GatherLocation(item.Uptime.Item1);
                }

                HoverTooltip(item.NodeNames);
            }

            public override bool FilterFunc(ExtendedGatherable item)
            {
                var name = item.NodeNames;
                if (FilterValue.Length == 0)
                {
                    return true;
                }

                return FilterRegex?.IsMatch(name) ?? name.Contains(FilterValue, StringComparison.InvariantCultureIgnoreCase);
            }
        }

        private sealed class BestZoneColumn : ColumnString<ExtendedGatherable>
        {
            public override string ToName(ExtendedGatherable item)
                => item.Uptime.Item1.Territory.Name;

            public override float Width
                => _bestZoneColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(ExtendedGatherable item, int _)
            {
                if (ImGui.Selectable(ToName(item)))
                {
                    Executor.TeleportToTerritory(item.Uptime.Item1.Territory);
                }

                HoverTooltip(item.Territories);
            }

            public override bool FilterFunc(ExtendedGatherable item)
            {
                var name = item.Territories;
                if (FilterValue.Length == 0)
                {
                    return true;
                }

                return FilterRegex?.IsMatch(name) ?? name.Contains(FilterValue, StringComparison.InvariantCultureIgnoreCase);
            }
        }

        private sealed class ItemIdColumn : Column<ExtendedGatherable>
        {
            public override float Width
                => _itemIdColumnWidth;

            public override int Compare(ExtendedGatherable lhs, ExtendedGatherable rhs)
                => lhs.Data.ItemId.CompareTo(rhs.Data.ItemId);

            public override void DrawColumn(ExtendedGatherable item, int _)
                => Ui.RightAligned($"{item.Data.ItemId}");
        }

        private sealed class 채집IdColumn : Column<ExtendedGatherable>
        {
            public override float Width
                => _gatheringIdColumnWidth;

            public override int Compare(ExtendedGatherable lhs, ExtendedGatherable rhs)
                => lhs.Data.채집Id.CompareTo(rhs.Data.채집Id);

            public override void DrawColumn(ExtendedGatherable item, int _)
                => Ui.RightAligned($"{item.Data.채집Id}");
        }

        private static IReadOnlyList<(int Key, string Label)> GetLevelFilterOptions()
        {
            if (_levelFilterOptions != null)
            {
                return _levelFilterOptions;
            }

            var options = new List<(int Key, string Label)>();
            var seenKeys = new HashSet<int>();
            foreach (var gatherable in GatherBuddy.GameData.채집 아이템.Values)
            {
                if (gatherable.채집Type == 채집Type.Unknown)
                {
                    continue;
                }

                var key = GetLevelFilterKey(gatherable);
                if (seenKeys.Add(key))
                {
                    options.Add((key, GetLevelFilterLabel(gatherable)));
                }
            }

            options.Sort(static (lhs, rhs) => lhs.Key.CompareTo(rhs.Key));
            return _levelFilterOptions = options;
        }

        private static IReadOnlyList<(uint Key, string Label)> Get전승록FilterOptions()
        {
            if (_folkloreFilterOptions != null)
            {
                return _folkloreFilterOptions;
            }

            var options = new List<(uint Key, string Label, int Index)>();
            var seenKeys = new HashSet<uint>();
            foreach (var gatherable in GatherBuddy.GameData.채집 아이템.Values)
            {
                if (gatherable.채집Type == 채집Type.Unknown)
                {
                    continue;
                }

                var key = Get전승록FilterKey(gatherable);
                if (seenKeys.Add(key))
                {
                    options.Add((key, Get전승록FilterLabel(gatherable), options.Count));
                }
            }

            options.Sort(static (lhs, rhs) =>
            {
                var order = (lhs.Key == 0 ? 0 : 1).CompareTo(rhs.Key == 0 ? 0 : 1);
                if (order != 0)
                {
                    return order;
                }

                order = StringComparer.InvariantCulture.Compare(lhs.Label, rhs.Label);
                return order != 0 ? order : lhs.Index.CompareTo(rhs.Index);
            });
            return _folkloreFilterOptions = options.ConvertAll(static option => (option.Key, option.Label));
        }

        private static int GetLevelFilterKey(Gatherable gatherable)
            => gatherable.Stars > 0
                ? 10_000 + (gatherable.Level << 3) + gatherable.Stars
                : (Math.Max(gatherable.Level, 1) - 1) / 5 * 5 + 1;

        private static string GetLevelFilterLabel(Gatherable gatherable)
        {
            if (gatherable.Stars > 0)
            {
                return gatherable.LevelString();
            }

            var rangeStart = GetLevelFilterKey(gatherable);
            return $"{rangeStart}-{rangeStart + 4}";
        }

        private static uint Get전승록FilterKey(Gatherable gatherable)
            => gatherable.NodeList.Count == 0 || gatherable.NodeList.Exists(node => node.전승록Id == 0)
                ? 0u
                : gatherable.NodeList[0].전승록Id;

        private static string Get전승록FilterLabel(Gatherable gatherable)
            => Get전승록FilterKey(gatherable) == 0
                ? "No 전승록"
                : gatherable.NodeList.Find(node => node.전승록.Length > 0)?.전승록 ?? "No 전승록";

        private static List<ExtendedGatherable> CreateRows()
        {
            var rows = new List<ExtendedGatherable>(GatherBuddy.GameData.채집 아이템.Count);
            foreach (var gatherable in GatherBuddy.GameData.채집 아이템.Values)
            {
                if (gatherable.채집Type != 채집Type.Unknown)
                {
                    rows.Add(new ExtendedGatherable(gatherable));
                }
            }

            return rows;
        }

        public ItemTable()
            : base("ItemTable", CreateRows(), _nameColumn, _gatheredColumn, _levelingColumn, _nextUptimeColumn, _aetheryteColumn,
                _levelColumn, _jobColumn, _typeColumn, _expansionColumn, _folkloreColumn, _uptimesColumn, _bestNodeColumn, _bestZoneColumn,
                _itemIdColumn, _gatheringIdColumn)
        {
            Sortable = true;
            GatherBuddy.UptimeManager.UptimeChange += OnUptimeChange;
            Flags |= ImGuiTableFlags.Hideable | ImGuiTableFlags.Reorderable | ImGuiTableFlags.Resizable;
        }


        public void Dispose()
        {
            GatherBuddy.UptimeManager.UptimeChange -= OnUptimeChange;
        }

        private void OnUptimeChange(IGatherable item)
        {
            if (item.Type != ObjectType.Gatherable)
            {
                return;
            }

            FilterDirty = true;
        }
    }

    private readonly ItemTable _itemTable = new();

    private void DrawItemPage()
    {
        using var id = ImRaii.PushId("채집 아이템");
        _itemTable.ExtraHeight = TableFooterHeight;
        _itemTable.Draw(ImGui.GetTextLineHeightWithSpacing());
        DrawTableFooter(_itemTable, g => g.Data, "채집 아이템", "아이템");
        DrawClippy();
    }
}
