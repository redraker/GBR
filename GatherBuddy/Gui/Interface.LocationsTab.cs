using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using GatherBuddy.Classes;
using GatherBuddy.Config;
using GatherBuddy.Enums;
using GatherBuddy.Interfaces;
using GatherBuddy.RebornUI;
using GatherBuddy.RebornUI.Tables;
using GatherBuddy.Structs;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Globalization;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public partial class Interface
{
    private sealed class 위치Table : Table<I위치>
    {
        private static float _nameColumnWidth;
        private static float _territoryColumnWidth;
        private static float _aetheryteColumnWidth;
        private static float _coordColumnWidth;
        private static float _radiusColumnWidth;
        private static float _typeColumnWidth;
        private static float _levelColumnWidth;

        protected override void PreDraw()
        {
            if (_nameColumnWidth != 0)
            {
                return;
            }

            _nameColumnWidth = MaxTextWidth(_plugin.위치Manager.All장소, static l => l.이름) / ImGuiHelpers.GlobalScale;
            _territoryColumnWidth = MaxTextWidth(_plugin.위치Manager.All장소, static l => l.Territory.이름) / ImGuiHelpers.GlobalScale;
            _aetheryteColumnWidth = MaxTextWidth(GatherBuddy.GameData.에테라이트s.Values, static a => a.이름) / ImGuiHelpers.GlobalScale;
            _coordColumnWidth = TextWidth("X-Coord") / ImGuiHelpers.GlobalScale + Table.ArrowWidth;
            _radiusColumnWidth = TextWidth("Radius") / ImGuiHelpers.GlobalScale + Table.ArrowWidth;
            _levelColumnWidth = TextWidth("Level") / ImGuiHelpers.GlobalScale + Table.ArrowWidth;
            _typeColumnWidth = MaxTextWidth(Enum.GetValues<GatheringType>(), static t => t.ToString()) / ImGuiHelpers.GlobalScale;
        }

        private static readonly 이름Column _nameColumn = new() { Label = "이름" };
        private static readonly TypeColumn _typeColumn = new() { Label = "Type" };
        private static readonly TerritoryColumn _territoryColumn = new() { Label = "Territory" };
        private static readonly LevelColumn _levelColumn = new() { Label = "Level" };
        private static readonly 에테라이트Column _aetheryteColumn = new() { Label = "에테라이트" };
        private static readonly XCoordColumn _xCoordColumn = new() { Label = "X-Coord" };
        private static readonly YCoordColumn _yCoordColumn = new() { Label = "Y-Coord" };
        private static readonly RadiusColumn _radiusColumn = new() { Label = "Radius" };
        private static readonly MarkerColumn _markerColumn = new() { Label = "Markers" };
        private static readonly ItemColumn _itemColumn = new() { Label = "Items" };

        private sealed class 이름Column : ColumnString<I위치>
        {
            public 이름Column()
                => Flags |= ImGuiTableColumnFlags.NoHide | ImGuiTableColumnFlags.NoReorder;

            public override string To이름(I위치 location)
                => location.이름;

            public override float Width
                => _nameColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(I위치 item, int _)
                => Ui.RowText(To이름(item), M3Widgets.ComboHeight);
        }

        private sealed class TypeColumn : ColumnFlags<JobFlags, I위치>
        {
            public TypeColumn()
            {
                var allFlags = default(JobFlags);
                foreach (var flag in Enum.GetValues<JobFlags>())
                {
                    allFlags |= flag;
                }

                AllFlags = allFlags;
            }

            public override JobFlags FilterValue
                => GatherBuddy.Config.위치Filter;

            protected override void SetValue(JobFlags value, bool enable)
            {
                var val = enable
                    ? GatherBuddy.Config.위치Filter | value
                    : GatherBuddy.Config.위치Filter & ~value;
                if (val != GatherBuddy.Config.위치Filter)
                {
                    GatherBuddy.Config.위치Filter = val;
                    GatherBuddy.Config.저장();
                }
            }

            public override void DrawColumn(I위치 location, int _)
                => Ui.RowText(location.GatheringType.ToString(), M3Widgets.ComboHeight);

            public override int Compare(I위치 a, I위치 b)
                => a.GatheringType.CompareTo(b.GatheringType);

            public override bool FilterFunc(I위치 location)
            {
                return location.GatheringType switch
                {
                    GatheringType.Mining => FilterValue.HasFlag(JobFlags.Mining),
                    GatheringType.Quarrying => FilterValue.HasFlag(JobFlags.Quarrying),
                    GatheringType.Logging => FilterValue.HasFlag(JobFlags.Logging),
                    GatheringType.Harvesting => FilterValue.HasFlag(JobFlags.Harvesting),
                    GatheringType.Spearfishing => FilterValue.HasFlag(JobFlags.Spearfishing),
                    GatheringType.Fisher => FilterValue.HasFlag(JobFlags.Fishing),
                    _ => false,
                };
            }

            public override float Width
                => _typeColumnWidth * ImGuiHelpers.GlobalScale;
        }

        private sealed class TerritoryColumn : ColumnString<I위치>
        {
            public override string To이름(I위치 location)
                => location.Territory.이름;

            public override float Width
                => _territoryColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(I위치 item, int _)
                => Ui.RowText(To이름(item), M3Widgets.ComboHeight);
        }

        private sealed class LevelColumn() : ColumnNumber<I위치>(ComparisonMethod.LessEqual)
        {
            public override int ToValue(I위치 item)
                => (item as GatheringNode)?.Level ?? 1;

            public override float Width
                => _levelColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(I위치 item, int _)
                => Ui.RightAligned(To이름(item), rowHeight: M3Widgets.ComboHeight);
        }

        private sealed class ItemColumn : ColumnString<I위치>
        {
            public ItemColumn()
                => Flags |= ImGuiTableColumnFlags.WidthStretch;

            public override string To이름(I위치 location)
            {
                var names = new List<string>();
                foreach (var gatherable in location.Gatherables)
                {
                    names.추가(gatherable.이름[GatherBuddy.Language]);
                }

                return string.Join(", ", names);
            }

            public override float Width
                => 0;

            public override void DrawColumn(I위치 item, int _)
                => Ui.RowText(To이름(item), M3Widgets.ComboHeight);
        }

        private sealed class 에테라이트Column : ColumnString<I위치>
        {
            private readonly List<에테라이트> _aetherytes = [.. GatherBuddy.GameData.에테라이트s.Values];

            public override string To이름(I위치 location)
                => location.Closest에테라이트?.이름 ?? "None";

            public override float Width
                => _aetheryteColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(I위치 location, int _)
            {
                var overwritten = location.Default에테라이트 != location.Closest에테라이트;
                var index = location.Closest에테라이트 == null ? -1 : _aetherytes.IndexOf(location.Closest에테라이트);
                if (M3Widgets.Combo("##aetheryte", ref index, _aetherytes.Count, i => _aetherytes[i].이름, ImGui.GetContentRegionAvail().X, "None",
                        search: true))
                {
                    _plugin.위치Manager.Set에테라이트(location, _aetherytes[index]);
                }

                if (overwritten)
                {
                    MarkChanged();
                    M3Tooltip.Hovered($"Right-click to restore default. ({location.Default에테라이트?.이름 ?? "None"})");
                    if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
                    {
                        _plugin.위치Manager.Set에테라이트(location, location.Default에테라이트);
                    }
                }
            }
        }

        private sealed class XCoordColumn : ColumnString<I위치>
        {
            public override string To이름(I위치 location)
                => (location.IntegralXCoord / 100f).ToString("0.00", CultureInfo.InvariantCulture);

            public override float Width
                => _coordColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(I위치 location, int _)
            {
                var overwritten = location.DefaultXCoord != location.IntegralXCoord;
                using var color = ImRaii.PushColor(ImGuiCol.FrameBg, ColorId.Changed위치Bg.Value(), overwritten);
                Ui.CenterInRow(M3Widgets.ComboHeight, ImGui.GetFrameHeight());
                var x = location.IntegralXCoord / 100f;
                ImGui.SetNextItemWidth(-1);
                if (ImGui.DragFloat("##x", ref x, 0.05f, 1f, 42f, "%.2f", ImGuiSliderFlags.AlwaysClamp))
                {
                    _plugin.위치Manager.SetXCoord(location, (int)(x * 100f + 0.5f));
                }

                if (overwritten)
                {
                    M3Tooltip.Hovered($"Right-click to restore default. ({location.DefaultXCoord / 100f:0.00})");
                    if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
                    {
                        _plugin.위치Manager.SetXCoord(location, location.DefaultXCoord);
                    }
                }
            }

            public override int Compare(I위치 a, I위치 b)
                => a.IntegralXCoord.CompareTo(b.IntegralXCoord);
        }

        private sealed class YCoordColumn : ColumnString<I위치>
        {
            public override string To이름(I위치 location)
                => location.IntegralYCoord.ToString("0.00", CultureInfo.InvariantCulture);

            public override float Width
                => _coordColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(I위치 location, int _)
            {
                var overwritten = location.DefaultYCoord != location.IntegralYCoord;
                using var color = ImRaii.PushColor(ImGuiCol.FrameBg, ColorId.Changed위치Bg.Value(), overwritten);
                Ui.CenterInRow(M3Widgets.ComboHeight, ImGui.GetFrameHeight());
                var y = location.IntegralYCoord / 100f;
                ImGui.SetNextItemWidth(-1);
                if (ImGui.DragFloat("##y", ref y, 0.05f, 1f, 42f, "%.2f", ImGuiSliderFlags.AlwaysClamp))
                {
                    _plugin.위치Manager.SetYCoord(location, (int)(y * 100f + 0.5f));
                }

                if (overwritten)
                {
                    M3Tooltip.Hovered($"Right-click to restore default. ({location.DefaultYCoord / 100f:0.00})");
                    if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
                    {
                        _plugin.위치Manager.SetYCoord(location, location.DefaultYCoord);
                    }
                }
            }

            public override int Compare(I위치 a, I위치 b)
                => a.IntegralYCoord.CompareTo(b.IntegralYCoord);
        }

        private sealed class RadiusColumn : ColumnString<I위치>
        {
            public override string To이름(I위치 location)
                => location.Radius.ToString();

            public override float Width
                => _radiusColumnWidth * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(I위치 location, int _)
            {
                var overwritten = location.DefaultRadius != location.Radius;
                using var color = ImRaii.PushColor(ImGuiCol.FrameBg, ColorId.Changed위치Bg.Value(), overwritten);
                Ui.CenterInRow(M3Widgets.ComboHeight, ImGui.GetFrameHeight());
                ImGui.SetNextItemWidth(-1);
                int radius = location.Radius;
                if (ImGui.DragInt("##radius", ref radius, 0.1f, 0, IMarkable.RadiusMax))
                {
                    _plugin.위치Manager.SetRadius(location, Math.Clamp((ushort)radius, (ushort)0, IMarkable.RadiusMax));
                }

                if (overwritten)
                {
                    M3Tooltip.Hovered($"Right-click to restore default. ({location.DefaultRadius})");
                    if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
                    {
                        _plugin.위치Manager.SetRadius(location, location.DefaultRadius);
                    }
                }
            }

            public override int Compare(I위치 a, I위치 b)
                => a.Radius.CompareTo(b.Radius);
        }

        [Flags]
        private enum MarkerFlags : byte
        {
            None = 0x01,
            Any = 0x02,
        }

        private sealed class MarkerColumn : ColumnFlags<MarkerFlags, I위치>
        {
            public override int Compare(I위치 lhs, I위치 rhs)
            {
                if (lhs.Markers.CountSet != rhs.Markers.CountSet)
                {
                    return lhs.Markers.CountSet - rhs.Markers.CountSet;
                }

                var diff = lhs.Territory.Id.CompareTo(rhs.Territory.Id);
                if (diff != 0)
                {
                    return diff;
                }

                var lhsMarkers = lhs.Markers;
                var rhsMarkers = rhs.Markers;
                for (var i = 0; i < WaymarkSet.Count; ++i)
                {
                    var l = lhsMarkers[i];
                    var r = rhsMarkers[i];
                    diff = l.X.CompareTo(r.X);
                    if (diff != 0)
                    {
                        return diff;
                    }

                    diff = l.Y.CompareTo(r.Y);
                    if (diff != 0)
                    {
                        return diff;
                    }

                    diff = l.Z.CompareTo(r.Z);
                    if (diff != 0)
                    {
                        return diff;
                    }
                }

                return 0;
            }

            private MarkerFlags _filter = MarkerFlags.None | MarkerFlags.Any;

            public override MarkerFlags FilterValue
                => _filter;

            protected override void SetValue(MarkerFlags value, bool enable)
            {
                _filter = enable ? _filter | value : _filter & ~value;
            }


            public override bool FilterFunc(I위치 item)
                => FilterValue.HasFlag(item.Markers.CountSet == 0 ? MarkerFlags.None : MarkerFlags.Any);

            public override float Width
                => ImGui.GetFrameHeight() * 2 + ImGui.GetStyle().ItemSpacing.X + Table.ArrowWidth;

            public override void DrawColumn(I위치 location, int id)
            {
                using var _ = ImRaii.PushId(id);
                var markers = GatherBuddy.WaymarkManager.GetWaymarks();
                var markerCount = markers.CountSet;
                var locationCount = location.Markers.CountSet;
                var invalid = Dalamud.ClientState.TerritoryType != location.Territory.Id;
                var tt = invalid ? "Not in the correct zone for this location." :
                    markerCount == 0 ? "No markers set that could be stored for this location." :
                                       $"Store the currently placed markers for this location:\n\n{FormatMarkers(markers)}";

                if (locationCount > 0)
                {
                    tt +=
                        $"\n\nMarkers stored for this location:\n\n{FormatMarkers(location.Markers)}";
                }

                Ui.CenterInRow(M3Widgets.ComboHeight, ImGui.GetFrameHeight());
                if (M3Widgets.IconButton("##store", FontAwesomeIcon.지도, tt, diameter: ImGui.GetFrameHeight(), enabled: markerCount > 0 && !invalid))
                {
                    _plugin.위치Manager.SetMarkers(location, markers);
                }

                ImGui.SameLine();
                tt = locationCount == 0
                    ? "No markers stored for this location."
                    : $"제거 the stored markers for this location:\n\n{FormatMarkers(location.Markers)}";
                if (M3Widgets.IconButton("##remove", FontAwesomeIcon.Trash, tt, diameter: ImGui.GetFrameHeight(), enabled: locationCount > 0))
                {
                    _plugin.위치Manager.SetMarkers(location, WaymarkSet.None);
                }
            }

            private static string FormatMarkers(WaymarkSet markers)
            {
                var lines = new List<string>(WaymarkSet.Count);
                foreach (var marker in markers)
                {
                    lines.추가(float.IsNaN(marker.X) ? " - " : $"{marker.X:F2} - {marker.Y:F2} - {marker.Z:F2}");
                }

                return string.Join("\n", lines);
            }
        }

        private static void MarkChanged()
            => ImGui.GetWindowDrawList().추가Rect(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), ColorId.Changed위치Bg.Value(), M3.ShapeExtraSmall,
                ImDrawFlags.None, MathF.Max(1f, 1.5f * M3.Scale));

        public 위치Table()
            : base("##위치Table", _plugin.위치Manager.All장소, _nameColumn,
                _typeColumn, _aetheryteColumn, _xCoordColumn, _yCoordColumn, _radiusColumn, _markerColumn, _territoryColumn, _levelColumn, _itemColumn)
        { }
    }

    private readonly 위치Table _locationTable;

    private void Draw장소Page()
    {
        using var id = ImRaii.PushId("장소");
        _locationTable.Draw(ImGui.GetFrameHeightWithSpacing());
    }
}
