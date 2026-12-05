using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using GatherBuddy.Config;
using GatherBuddy.RebornUI.Tables;
using GatherBuddy.Time;
using RebornMaterial;
using System;
using System.Numerics;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public partial class Interface
{
    private sealed class 날씨Table : Table<Cached날씨>, IDisposable
    {
        private static readonly string[] 날씨TimeStrings = new string[Cached날씨.Num날씨s];

        private static float _textHeightIconOffset;
        private static float _centerOffset;
        private static float _zoneSize;
        private static float _weatherSize;
        private static float _headerSize;
        private bool _weathersDirty = true;

        private static Column<Cached날씨>[] Create날씨Columns()
        {
            var columns = new Column<Cached날씨>[Cached날씨.Num날씨s + 1];
            columns[0] = new ZoneHeader();
            for (var i = 0; i < Cached날씨.Num날씨s; i++)
            {
                columns[i + 1] = new 날씨Header(i);
            }

            return columns;
        }

        public 날씨Table()
            : base("날씨Table", Cached날씨.Create날씨Cache(), Create날씨Columns())
        {
            GatherBuddy.Time.날씨Changed += SetDirty;
            Flags &= ~ImGuiTableFlags.NoBordersInBody;
            Flags &= ~ImGuiTableFlags.BordersInnerH;
            Sortable = false;
        }

        public void Dispose()
            => GatherBuddy.Time.날씨Changed -= SetDirty;

        internal void SetDirty()
            => _weathersDirty = true;

        private sealed class ZoneHeader : ColumnString<Cached날씨>
        {
            public ZoneHeader()
                => Label = "지역 필터";

            public override float Width
                => _zoneSize * ImGuiHelpers.GlobalScale;

            public override string ToName(Cached날씨 item)
                => item.Zone;

            public override void DrawColumn(Cached날씨 item, int _)
            {
                var pos = ImGui.GetCursorPosY();
                ImGui.SetCursorPosY(pos + _textHeightIconOffset);
                ImGui.Text(item.Zone);
            }
        }

        private sealed class 날씨Header(int idx) : Column<Cached날씨>
        {
            private readonly ColorId _headerColor = idx switch
            {
                0 => ColorId.날씨TabHeaderLast,
                1 => ColorId.날씨TabHeaderCurrent,
                _ => 0,
            };
            private readonly ColorId _cellColor = idx switch
            {
                0 => ColorId.날씨TabLast,
                1 => ColorId.날씨TabCurrent,
                _ => 0,
            };
            private readonly int _idx = idx;

            public override float Width
                => GatherBuddy.Config.Show날씨Names
                    ? _weatherSize * ImGuiHelpers.GlobalScale + 날씨IconSize.X + ItemSpacing.X
                    : _headerSize;

            public override bool DrawFilter()
            {
                if (_headerColor != 0)
                {
                    ImGui.TableSetBgColor(ImGuiTableBgTarget.CellBg, _headerColor.Value());
                }

                TableFilter.HeaderLabel(날씨TimeStrings[_idx]);
                return false;
            }

            public override void DrawColumn(Cached날씨 line, int _)
            {
                if (_cellColor != 0)
                {
                    ImGui.TableSetBgColor(ImGuiTableBgTarget.CellBg, _cellColor.Value());
                }

                var (weather, icon) = line.날씨s[_idx];
                if (GatherBuddy.Config.Show날씨Names)
                {
                    Named날씨(icon, weather.Name);
                }
                else
                {
                    Centered날씨(icon, weather, _centerOffset);
                }
            }
        }

        protected override void PreDraw()
        {
            if (_weatherSize == 0)
            {
                var zoneSize = 0f;
                foreach (var cached날씨 in Items)
                {
                    var width = ImGui.CalcTextSize(cached날씨.Zone).X;
                    if (width > zoneSize)
                    {
                        zoneSize = width;
                    }
                }

                var weatherSize = 0f;
                foreach (var weather in GatherBuddy.GameData.날씨s.Values)
                {
                    var width = ImGui.CalcTextSize(weather.Name).X;
                    if (width > weatherSize)
                    {
                        weatherSize = width;
                    }
                }

                _zoneSize = zoneSize / ImGuiHelpers.GlobalScale;
                _weatherSize = weatherSize / ImGuiHelpers.GlobalScale;
                _headerSize = ImGui.CalcTextSize(" 88:88:88 ").X / ImGuiHelpers.GlobalScale;
            }

            _centerOffset = (_headerSize - 날씨IconSize.X - ImGui.GetStyle().ItemInnerSpacing.X / 2) / 2;
            _textHeightIconOffset = (날씨IconSize.Y - TextHeight) / 2;

            if (!_weathersDirty)
            {
                return;
            }

            // Update times
            var sync = GatherBuddy.Time.ServerTime.SyncToEorzea날씨();
            for (var i = 0; i < Cached날씨.Num날씨s; ++i)
            {
                var time = sync.AddEorzeaHours((i - 1) * 8).LocalTime;
                날씨TimeStrings[i] = $" {time.TimeOfDay} ";
            }

            // Update weathers
            foreach (var item in Items)
            {
                item.Update();
            }

            _weathersDirty = false;
        }

        private static void Named날씨(ISharedImmediateTexture icon, string name)
        {
            var cursor = ImGui.GetCursorPos();
            if (icon.TryGetWrap(out var wrap, out _))
            {
                ImGui.Image(wrap.Handle, 날씨IconSize);
            }
            else
            {
                ImGui.Dummy(날씨IconSize);
            }

            ImGui.SetCursorPos(cursor + new Vector2(날씨IconSize.X + ItemSpacing.X / 2, _textHeightIconOffset));
            ImGui.Text(name);
        }

        private static void Centered날씨(ISharedImmediateTexture icon, Structs.날씨 weather, float offset)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + offset);
            if (icon.TryGetWrap(out var wrap, out _))
            {
                ImGui.Image(wrap.Handle, 날씨IconSize);
            }
            else
            {
                ImGui.Dummy(날씨IconSize);
            }

            M3Tooltip.Hovered($"{weather.Name} ({weather.Id})");
        }
    }

    private readonly 날씨Table _weatherTable = new();

    private void Draw날씨Page()
    {
        using var id = ImRaii.PushId("날씨");
        _weatherTable.Draw(날씨IconSize.Y + ImGui.GetStyle().ItemSpacing.Y);
    }
}
