using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility;
using GatherBuddy.Config;
using GatherBuddy.Enums;
using GatherBuddy.FishTimer;
using GatherBuddy.Plugin;
using GatherBuddy.RebornUI;
using GatherBuddy.RebornUI.Tables;
using GatherBuddy.Time;
using GatherBuddy.Weather;
using Newtonsoft.Json;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;
using Effects = GatherBuddy.Models.Effects;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public partial class Interface
{
    private sealed class RecordTable : Table<FishRecord>
    {
        public const string FileNamePopup = "FileNamePopup";

        public RecordTable()
            : base("낚시 기록", _plugin.FishRecorder.Records, _catchHeader, _baitHeader, _durationHeader, _castStartHeader,
                _biteTypeHeader, _hookHeader, _amountHeader, _spotHeader, _contentIdHeader, _gatheringHeader, _perceptionHeader, _sizeHeader,
                _flagHeader)
            => 상태 |= ImGuiTable상태.Resizable | ImGuiTable상태.Reorderable | ImGuiTable상태.Hideable;

        private int _lastCount;
        private static int _deleteIdx = -1;

        protected override void PreDraw()
        {
            if (_deleteIdx > -1)
            {
                _plugin.FishRecorder.Remove(_deleteIdx);
                _deleteIdx = -1;
            }

            if (_lastCount != Items.Count)
            {
                FilterDirty = true;
                _lastCount = Items.Count;
            }
        }

        private static readonly ContentIdHeader _contentIdHeader = new() { Label = "콘텐츠 ID" };
        private static readonly 미끼Header _baitHeader = new() { Label = "미끼" };
        private static readonly SpotHeader _spotHeader = new() { Label = "낚시터" };
        private static readonly CatchHeader _catchHeader = new() { Label = "획득한 물고기" };
        private static readonly CastStartHeader _castStartHeader = new() { Label = "시각" };
        private static readonly BiteTypeHeader _biteTypeHeader = new() { Label = "입질" };
        private static readonly HookHeader _hookHeader = new() { Label = "챔질" };
        private static readonly DurationHeader _durationHeader = new() { Label = "Bite" };
        private static readonly GatheringHeader _gatheringHeader = new() { Label = "채집력" };
        private static readonly PerceptionHeader _perceptionHeader = new() { Label = "감별력" };
        private static readonly AmountHeader _amountHeader = new() { Label = "수량" };
        private static readonly SizeHeader _sizeHeader = new() { Label = "일름" };
        private static readonly FlagHeader _flagHeader = new() { Label = "상태" };

        private sealed class GatheringHeader : ColumnString<FishRecord>
        {
            public override string ToName(FishRecord record)
                => record.Gathering.ToString();

            public override float Width
                => 50 * ImGuiHelpers.GlobalScale;

            public override int Compare(FishRecord lhs, FishRecord rhs)
                => lhs.Gathering.CompareTo(rhs.Gathering);

            public override void DrawColumn(FishRecord record, int _)
                => Ui.RightAligned(ToName(record));
        }

        private sealed class PerceptionHeader : ColumnString<FishRecord>
        {
            public override string ToName(FishRecord record)
                => record.Perception.ToString();

            public override float Width
                => 50 * ImGuiHelpers.GlobalScale;

            public override int Compare(FishRecord lhs, FishRecord rhs)
                => lhs.Perception.CompareTo(rhs.Perception);

            public override void DrawColumn(FishRecord record, int _)
                => Ui.RightAligned(ToName(record));
        }

        private sealed class AmountHeader : ColumnString<FishRecord>
        {
            public override string ToName(FishRecord record)
                => record.Amount.ToString();

            public override float Width
                => 35 * ImGuiHelpers.GlobalScale;

            public override int Compare(FishRecord lhs, FishRecord rhs)
                => lhs.Amount.CompareTo(rhs.Amount);

            public override void DrawColumn(FishRecord record, int _)
            {
                Ui.RightAligned(ToName(record));
            }
        }

        private sealed class SizeHeader : ColumnString<FishRecord>
        {
            public override string ToName(FishRecord record)
                => $"{record.Size / 10f:F1}";

            public override float Width
                => 50 * ImGuiHelpers.GlobalScale;

            public override int Compare(FishRecord lhs, FishRecord rhs)
                => lhs.Size.CompareTo(rhs.Size);

            public override void DrawColumn(FishRecord record, int _)
            {
                var tt = string.Empty;
                if (record.상태.HasFlag(Effects.Large))
                {
                    tt = "대물!";
                }

                if (record.상태.HasFlag(Effects.소장품))
                {
                    tt += tt.Length > 0 ? "\n소장품!" : "소장품!";
                }

                using var color = ImRaii.PushColor(ImGuiCol.Text, ColorId.DisabledText.Value(), tt.Length == 0);
                Ui.RightAligned(ToName(record));
                M3Tooltip.Hovered(tt);
            }
        }


        private sealed class ContentIdHeader : ColumnString<FishRecord>
        {
            public override string ToName(FishRecord item)
                => item.상태.HasFlag(Effects.이전 버전) ? "이전 버전" : item.ContentIdHash.ToString("X8");

            public override float Width
                => 75 * ImGuiHelpers.GlobalScale;

            public override int Compare(FishRecord lhs, FishRecord rhs)
                => lhs.ContentIdHash.CompareTo(rhs.ContentIdHash);
        }

        private sealed class 미끼Header : ColumnString<FishRecord>
        {
            public override string ToName(FishRecord item)
                => item.미끼.Name;

            public override float Width
                => 150 * ImGuiHelpers.GlobalScale;
        }

        private sealed class SpotHeader : ColumnString<FishRecord>
        {
            public override string ToName(FishRecord item)
                => item.FishingSpot?.Name ?? "알 수 없음";

            public override float Width
                => 200 * ImGuiHelpers.GlobalScale;
        }

        private sealed class CatchHeader : ColumnString<FishRecord>
        {
            public CatchHeader()
            {
                상태 |= ImGuiTableColumn상태.NoHide;
                상태 |= ImGuiTableColumn상태.NoReorder;
            }

            public override string ToName(FishRecord record)
                => record.Catch?.Name[GatherBuddy.Language] ?? "없음";

            public override float Width
                => 200 * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(FishRecord record, int idx)
            {
                base.DrawColumn(record, idx);
                if (ImGui.GetIO().KeyCtrl && ImGui.IsItemClicked(ImGuiMouseButton.Right))
                {
                    _deleteIdx = idx;
                }

                M3Tooltip.Hovered("Hold Control and right-click to delete...");
            }
        }

        private sealed class CastStartHeader : ColumnString<FishRecord>
        {
            public override string ToName(FishRecord record)
            {
                if (!GatherBuddy.Config.UseUnixTimeFishRecords)
                {
                    return (record.시각.Time / 1000).ToString();
                }

                var dateTime = DateTimeOffset.FromUnixTimeMilliseconds(record.시각.Time).ToLocalTime();
                return dateTime.ToString("g");
            }

            public override float Width
                => 80 * ImGuiHelpers.GlobalScale;

            public override int Compare(FishRecord lhs, FishRecord rhs)
                => lhs.시각.CompareTo(rhs.시각);

            public override void DrawColumn(FishRecord record, int _)
            {
                base.DrawColumn(record, _);
                if (ImGui.IsItemHovered())
                {
                    using var tt = ImRaii.Tooltip();
                    ImGui.TextUnformatted($"{record.시각}");
                    var et = record.시각.ConvertToEorzea().RoundToSecond();
                    ImGui.TextUnformatted($"{et.CurrentHour:D2}:{et.CurrentMinute:D2}:{et.CurrentSecond:D2} ET");
                }
            }
        }

        [상태]
        private enum 입질TypeFilter : byte
        {
            Weak = 0x01,
            Strong = 0x02,
            Legendary = 0x04,
            알 수 없음 = 0x08,
            없음 = 0x10,
        }

        private sealed class BiteTypeHeader : Column상태<입질TypeFilter, FishRecord>
        {
            public BiteTypeHeader()
            {
                All상태 = 입질TypeFilter.Weak | 입질TypeFilter.Strong | 입질TypeFilter.Legendary | 입질TypeFilter.알 수 없음 | 입질TypeFilter.없음;
                _filter = All상태;
            }

            public override int Compare(FishRecord lhs, FishRecord rhs)
                => lhs.입질.CompareTo(rhs.입질);

            public override void DrawColumn(FishRecord item, int idx)
                => ImGui.Text(item.입질.ToString());

            private 입질TypeFilter _filter;

            protected override void SetValue(입질TypeFilter value, bool enable)
            {
                if (enable)
                {
                    _filter |= value;
                }
                else
                {
                    _filter &= ~value;
                }
            }

            public override 입질TypeFilter FilterValue
                => _filter;

            public override bool FilterFunc(FishRecord item)
                => item.입질 switch
                {
                    BiteType.Weak => _filter.HasFlag(입질TypeFilter.Weak),
                    BiteType.Strong => _filter.HasFlag(입질TypeFilter.Strong),
                    BiteType.Legendary => _filter.HasFlag(입질TypeFilter.Legendary),
                    BiteType.없음 => _filter.HasFlag(입질TypeFilter.없음),
                    _ => _filter.HasFlag(입질TypeFilter.알 수 없음),
                };

            public override float Width
                => 60 * ImGuiHelpers.GlobalScale;
        }

        [상태]
        private enum HookSetFilter : byte
        {
            Regular = 0x01,
            Precise = 0x02,
            Powerful = 0x04,
            Double = 0x08,
            Triple = 0x10,
            알 수 없음 = 0x20,
            Stellar = 0x40,
            없음 = 0x80,
        }

        private sealed class HookHeader : Column상태<HookSetFilter, FishRecord>
        {
            public HookHeader()
            {
                All상태 = HookSetFilter.Precise
                  | HookSetFilter.Powerful
                  | HookSetFilter.Regular
                  | HookSetFilter.Double
                  | HookSetFilter.Triple
                  | HookSetFilter.Stellar
                  | HookSetFilter.알 수 없음
                  | HookSetFilter.없음;
                _filter = All상태;
            }

            public override int Compare(FishRecord lhs, FishRecord rhs)
                => lhs.Hook.CompareTo(rhs.Hook);

            public override void DrawColumn(FishRecord item, int idx)
                => ImGui.Text(item.Hook.ToName());

            private HookSetFilter _filter;

            protected override void SetValue(HookSetFilter value, bool enable)
            {
                if (enable)
                {
                    _filter |= value;
                }
                else
                {
                    _filter &= ~value;
                }
            }

            public override HookSetFilter FilterValue
                => _filter;

            public override bool FilterFunc(FishRecord item)
                => item.Hook switch
                {
                    HookSet.Precise => _filter.HasFlag(HookSetFilter.Precise),
                    HookSet.Powerful => _filter.HasFlag(HookSetFilter.Powerful),
                    HookSet.Hook => _filter.HasFlag(HookSetFilter.Regular),
                    HookSet.DoubleHook => _filter.HasFlag(HookSetFilter.Double),
                    HookSet.TripleHook => _filter.HasFlag(HookSetFilter.Triple),
                    HookSet.Stellar => _filter.HasFlag(HookSetFilter.Stellar),
                    HookSet.없음 => _filter.HasFlag(HookSetFilter.없음),
                    _ => _filter.HasFlag(HookSetFilter.알 수 없음),
                };

            public override float Width
                => 75 * ImGuiHelpers.GlobalScale;
        }

        private sealed class DurationHeader : ColumnString<FishRecord>
        {
            public override string ToName(FishRecord record)
                => $"{record.Bite / 1000}.{record.Bite % 1000:D3}";

            public override float Width
                => 50 * ImGuiHelpers.GlobalScale;

            public override void DrawColumn(FishRecord record, int _)
                => Ui.RightAligned(ToName(record));

            public override int Compare(FishRecord lhs, FishRecord rhs)
                => lhs.Bite.CompareTo(rhs.Bite);
        }

        private class FlagHeader : TriStateColumn상태<FlagHeader.ColumnEffects, FishRecord>
        {
            private float _iconScale;
            private readonly (ISharedImmediateTexture, Effects)[] _effects;

            [상태]
            public enum ColumnEffects : ulong
            {
                LargeCatch = Effects.Large,
                AverageCatch = (ulong)Effects.Large << 32,
                소장품On = Effects.소장품,
                소장품Off = (ulong)Effects.소장품 << 32,
                인내On = Effects.인내,
                인내Off = (ulong)Effects.인내 << 32,
                인내2On = Effects.인내2,
                인내2Off = (ulong)Effects.인내2 << 32,
                직감On = Effects.직감,
                직감Off = (ulong)Effects.직감 << 32,
                갈고리 낚기On = Effects.갈고리 낚기,
                갈고리 낚기Off = (ulong)Effects.갈고리 낚기 << 32,
                FishEyesOn = Effects.FishEyes,
                FishEyesOff = (ulong)Effects.FishEyes << 32,
                밑밥On = Effects.밑밥,
                밑밥Off = (ulong)Effects.밑밥 << 32,
                PrizeCatchOn = Effects.PrizeCatch,
                PrizeCatchOff = (ulong)Effects.PrizeCatch << 32,
                IdenticalCastOn = Effects.IdenticalCast,
                IdenticalCastOff = (ulong)Effects.IdenticalCast << 32,
                SurfaceSlapOn = Effects.SurfaceSlap,
                SurfaceSlapOff = (ulong)Effects.SurfaceSlap << 32,
                BigGameFishingOn = Effects.BigGameFishing,
                BigGameFishingOff = (ulong)Effects.BigGameFishing << 32,
                AmbitiousLureOn = Effects.AmbitiousLure1 | Effects.AmbitiousLure2,
                AmbitiousLureOff = (ulong)(Effects.AmbitiousLure1 | Effects.AmbitiousLure2) << 32,
                ModestLureOn = Effects.ModestLure1 | Effects.ModestLure2,
                ModestLureOff = (ulong)(Effects.ModestLure1 | Effects.ModestLure2) << 32,
            }

            private static readonly ColumnEffects Mask = CombineColumnEffects();

            private static ColumnEffects CombineColumnEffects()
            {
                var mask = default(ColumnEffects);
                foreach (var effect in Enum.GetValues<ColumnEffects>())
                {
                    mask |= effect;
                }

                return mask;
            }

            private static readonly (ColumnEffects On, ColumnEffects Off)[] _values =
            [
                (ColumnEffects.LargeCatch, ColumnEffects.AverageCatch),
                (ColumnEffects.소장품On, ColumnEffects.소장품Off),
                (ColumnEffects.인내On, ColumnEffects.인내Off),
                (ColumnEffects.인내2On, ColumnEffects.인내2Off),
                (ColumnEffects.직감On, ColumnEffects.직감Off),
                (ColumnEffects.갈고리 낚기On, ColumnEffects.갈고리 낚기Off),
                (ColumnEffects.FishEyesOn, ColumnEffects.FishEyesOff),
                (ColumnEffects.밑밥On, ColumnEffects.밑밥Off),
                (ColumnEffects.PrizeCatchOn, ColumnEffects.PrizeCatchOff),
                (ColumnEffects.IdenticalCastOn, ColumnEffects.IdenticalCastOff),
                (ColumnEffects.SurfaceSlapOn, ColumnEffects.SurfaceSlapOff),
                (ColumnEffects.BigGameFishingOn, ColumnEffects.BigGameFishingOff),
                (ColumnEffects.AmbitiousLureOn, ColumnEffects.AmbitiousLureOff),
                (ColumnEffects.ModestLureOn, ColumnEffects.ModestLureOff),
            ];

            private static readonly string[] _names =
            [
                "대물",
                "소장품",
                "인내",
                "인내 II",
                "직감",
                "갈고리 낚기",
                "물고기의 눈",
                "밑밥",
                "대어 낚기",
                "같은 미끼 던지기",
                "수면 강타",
                "대물 낚시",
                "야심찬 미끼",
                "소박한 미끼",
            ];

            protected override IReadOnlyList<(ColumnEffects On, ColumnEffects Off)> Values
                => _values;

            protected override string[] Names
                => _names;

            protected override void SetValue(ColumnEffects value, bool enable)
            {
                if (enable)
                {
                    _filter |= value;
                }
                else
                {
                    _filter &= ~value;
                }
            }

            protected override void SetValue((ColumnEffects On, ColumnEffects Off) value, bool? enable)
            {
                switch (enable)
                {
                    case null:
                        _filter |= value.On | value.Off;
                        break;
                    case true:
                        _filter = (_filter | value.On) & ~value.Off;
                        break;
                    case false:
                        _filter = (_filter | value.Off) & ~value.On;
                        break;
                }
            }

            private ColumnEffects _filter;

            public FlagHeader()
            {
                _effects =
                [
                    (Icons.DefaultStorage.TextureProvider.GetFromGameIcon(211112), (Effects)_values[00].On), // Nature's Bounty
                    (Icons.DefaultStorage.TextureProvider.GetFromGameIcon(211008), (Effects)_values[01].On), // Collector's Glove
                    (Icons.DefaultStorage.TextureProvider.GetFromGameIcon(216023), (Effects)_values[02].On), // 인내
                    (Icons.DefaultStorage.TextureProvider.GetFromGameIcon(211106), (Effects)_values[03].On), // 인내 II
                    (Icons.DefaultStorage.TextureProvider.GetFromGameIcon(211101), (Effects)_values[04].On), // 직감
                    (Icons.DefaultStorage.TextureProvider.GetFromGameIcon(211102), (Effects)_values[05].On), // 갈고리 낚기
                    (Icons.DefaultStorage.TextureProvider.GetFromGameIcon(211103), (Effects)_values[06].On), // 물고기의 눈
                    (Icons.DefaultStorage.TextureProvider.GetFromGameIcon(211104), (Effects)_values[07].On), // 밑밥
                    (Icons.DefaultStorage.TextureProvider.GetFromGameIcon(211119), (Effects)_values[08].On), // 대어 낚기
                    (Icons.DefaultStorage.TextureProvider.GetFromGameIcon(211116), (Effects)_values[09].On), // 같은 미끼 던지기
                    (Icons.DefaultStorage.TextureProvider.GetFromGameIcon(211115), (Effects)_values[10].On), // 수면 강타
                    (Icons.DefaultStorage.TextureProvider.GetFromGameIcon(211122), (Effects)_values[11].On), // 대물 낚시
                ];
                All상태 = Mask;
                _filter = All상태;
                Combo상태 |= ImGuiCombo상태.HeightLarge;
            }

            public override float Width
            {
                get
                {
                    if (_iconScale == 0)
                    {
                        var scale = _effects[0].Item1.TryGetWrap(out var wrap, out _) ? (float)wrap.Width / wrap.Height : 0;
                        if (scale == 0)
                        {
                            return 10 * (TextHeight + 1);
                        }

                        _iconScale = scale;
                    }

                    return 14 * (_iconScale * TextHeight + 1);
                }
            }

            public override bool FilterFunc(FishRecord item)
            {
                var enabled = (Effects)(_filter & Mask);
                var disabled = (Effects)(((ulong)_filter >> 32) & (ulong)Mask);
                var flags = item.상태 & (Effects)Mask;
                var inv상태 = ~flags & (Effects)Mask;
                return (flags & enabled) == flags && (inv상태 & disabled) == inv상태;
            }

            public override int Compare(FishRecord lhs, FishRecord rhs)
                => lhs.상태.CompareTo(rhs.상태);

            public override ColumnEffects FilterValue
                => _filter;

            private void DrawIcon(FishRecord item, ISharedImmediateTexture icon, Effects flag)
                => DrawIcon(icon, item.상태.HasFlag(flag), flag.ToString());

            private void DrawIcon(ISharedImmediateTexture icon, bool enabled, string tooltip)
            {
                var size = new Vector2(TextHeight * _iconScale, TextHeight);
                var tint = enabled ? Vector4.One : new Vector4(0.75f, 0.75f, 0.75f, 0.5f);
                if (!icon.TryGetWrap(out var wrap, out _))
                {
                    ImGui.Dummy(size);
                    return;
                }

                ImGui.Image(wrap.Handle, size, Vector2.Zero, Vector2.One, tint);
                if (!ImGui.IsItemHovered())
                {
                    return;
                }

                using var tt = ImRaii.Tooltip();
                ImGui.Image(wrap.Handle, new Vector2(wrap.Width, wrap.Height));
                ImGui.TextUnformatted(tooltip);
            }

            public override void DrawColumn(FishRecord item, int idx)
            {
                using var space = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.One);
                foreach (var (icon, flag) in _effects)
                {
                    DrawIcon(item, icon, flag);
                    ImGui.SameLine();
                }

                switch (item.상태.AmbitiousLure())
                {
                    case 0:
                        DrawIcon(Icons.DefaultStorage.TextureProvider.GetFromGameIcon(218905), false, "야심찬 미끼");
                        ImGui.SameLine();
                        switch (item.상태.ModestLure())
                        {
                            case 0:
                                DrawIcon(Icons.DefaultStorage.TextureProvider.GetFromGameIcon(218909), false, "소박한 미끼");
                                break;
                            case 1:
                                DrawIcon(Icons.DefaultStorage.TextureProvider.GetFromGameIcon(218909), true, "소박한 미끼");
                                break;
                            case 2:
                                DrawIcon(Icons.DefaultStorage.TextureProvider.GetFromGameIcon(218910), true, "소박한 미끼");
                                break;
                            case 3:
                                DrawIcon(Icons.DefaultStorage.TextureProvider.GetFromGameIcon(218911), true, "소박한 미끼");
                                break;
                        }

                        return;
                    case 1:
                        DrawIcon(Icons.DefaultStorage.TextureProvider.GetFromGameIcon(218905), true, "야심찬 미끼");
                        break;
                    case 2:
                        DrawIcon(Icons.DefaultStorage.TextureProvider.GetFromGameIcon(218906), true, "야심찬 미끼");
                        break;
                    case 3:
                        DrawIcon(Icons.DefaultStorage.TextureProvider.GetFromGameIcon(218907), true, "야심찬 미끼");
                        break;
                }

                ImGui.SameLine();
                DrawIcon(Icons.DefaultStorage.TextureProvider.GetFromGameIcon(218909), false, "소박한 미끼");
            }
        }

        public string CreateTsv()
        {
            var sb = new StringBuilder(Items.Count * 128);
            sb.Append(
                "Fish\tFishId\tBite\t미끼\t미끼Id\tSpot\tSpotId\t입질\t챔질\tTimestamp\tEorzea Time\tTransition\tWeather\tAmount\t일름\tGathering\tPerception\t인내\t인내2\t직감\t갈고리 낚기\t물고기의 눈\t밑밥\t대어 낚기\t같은 미끼 던지기\t수면 강타\t소장품\t대물 낚시\t야심찬 미끼\t소박한 미끼\n");
            var sortedRecords = new List<(FishRecord Record, int Index)>(Items.Count);
            foreach (var item in Items)
            {
                sortedRecords.Add((item, sortedRecords.Count));
            }

            sortedRecords.Sort(static (lhs, rhs) =>
            {
                var order = lhs.Record.시각.CompareTo(rhs.Record.시각);
                return order != 0 ? order : lhs.Index.CompareTo(rhs.Index);
            });
            foreach (var (record, _) in sortedRecords)
            {
                var (hour, minute) = record.시각.CurrentEorzeaTimeOfDay();
                var spot = record.FishingSpot;
                var (weather, transition) = ("알 수 없음", "알 수 없음");
                if (spot != null)
                {
                    var weathers = WeatherManager.GetForecast(spot.Territory, 2, record.시각.AddEorzeaHours(-8));
                    transition = weathers[0].Weather.Name;
                    weather = weathers[1].Weather.Name;
                }

                sb.Append(_catchHeader.ToName(record)).Append('\t')
                    .Append(record.CatchId).Append('\t')
                    .Append(_durationHeader.ToName(record)).Append('\t')
                    .Append(_baitHeader.ToName(record)).Append('\t')
                    .Append(record.미끼Id).Append('\t')
                    .Append(_spotHeader.ToName(record)).Append('\t')
                    .Append(record.SpotId).Append('\t')
                    .Append(record.입질.ToString()).Append('\t')
                    .Append(record.Hook.ToString()).Append('\t')
                    .Append(_castStartHeader.ToName(record)).Append('\t')
                    .Append($"{hour}:{minute:D2}").Append('\t')
                    .Append(transition).Append('\t')
                    .Append(weather).Append('\t')
                    .Append(_amountHeader.ToName(record)).Append('\t')
                    .Append(_sizeHeader.ToName(record)).Append('\t')
                    .Append(_gatheringHeader.ToName(record)).Append('\t')
                    .Append(_perceptionHeader.ToName(record)).Append('\t')
                    .Append(record.상태.HasFlag(Effects.인내) ? "x\t" : "\t")
                    .Append(record.상태.HasFlag(Effects.인내2) ? "x\t" : "\t")
                    .Append(record.상태.HasFlag(Effects.직감) ? "x\t" : "\t")
                    .Append(record.상태.HasFlag(Effects.갈고리 낚기) ? "x\t" : "\t")
                    .Append(record.상태.HasFlag(Effects.FishEyes) ? "x\t" : "\t")
                    .Append(record.상태.HasFlag(Effects.밑밥) ? "x\t" : "\t")
                    .Append(record.상태.HasFlag(Effects.PrizeCatch) ? "x\t" : "\t")
                    .Append(record.상태.HasFlag(Effects.IdenticalCast) ? "x\t" : "\t")
                    .Append(record.상태.HasFlag(Effects.SurfaceSlap) ? "x\t" : "\t")
                    .Append(record.상태.HasFlag(Effects.소장품) ? "x\t" : "\t")
                    .Append(record.상태.HasFlag(Effects.BigGameFishing) ? "x\t" : "\t")
                    .Append($"{record.상태.AmbitiousLure()}\t")
                    .Append($"{record.상태.ModestLure()}\t")
                    .Append('\n');
            }

            return sb.ToString();
        }
    }

    private readonly RecordTable _recordTable;
    private bool WriteTsv = false;
    private bool WriteJson = false;


    private const string Record내보내기DialogId = "##record내보내기Dialog";
    private string _record내보내기Path = string.Empty;

    private void DrawRecordPage()
    {
        using var id = ImRaii.PushId("낚시 기록");
        _recordTable.ExtraHeight = TableFooterHeight;
        _recordTable.Draw(ImGui.GetTextLineHeightWithSpacing());

        ImGui.Dummy(new Vector2(0, M3.Space1));
        var shown = _recordTable.CurrentItems;
        var total = _recordTable.TotalItems;
        var row = new Ui.Row(M3Widgets.ButtonHeight);
        row.Place(ImGui.GetFrameHeight());
        M3Badge.Draw(shown == total ? $"{total} records" : $"{shown} of {total} records", shown == total ? M3.Scheme.Secondary : M3.Scheme.Primary,
            shown == total ? null : "Some records are hidden by the column filters.");

        void NextButton()
            => row.Next(M3Widgets.ButtonHeight, M3.Space2);

        NextButton();
        if (M3Widgets.Button("##cleanup", "정리", M3ButtonStyle.Tonal, FontAwesomeIcon.Broom,
                tooltip: "Delete all entries that were marked as invalid for some reason, as well as all entries that have a duplicate "
                  + "(with the same content id and timestamp).\nUsually there are none.\nUse at your own risk, no backup is made."))
        {
            _plugin.FishRecorder.RemoveDuplicates();
            _plugin.FishRecorder.RemoveInvalid();
        }

        NextButton();
        if (M3Widgets.Button("##copy", "복사", M3ButtonStyle.Tonal, FontAwesomeIcon.복사,
                tooltip: "복사 all fish records to your clipboard, to share them with other people. This may be a lot."))
        {
            try
            {
                ImGui.SetClipboardText(_plugin.FishRecorder.내보내기Base64());
                M3Snackbar.Show($"Copied {total} fish records.");
            }
            catch (Exception e)
            {
                GatherBuddy.Log.Warning($"Could not copy fish records:\n{e}");
            }
        }

        NextButton();
        if (M3Widgets.Button("##import", "가져오기", M3ButtonStyle.Tonal, FontAwesomeIcon.Paste,
                tooltip: "가져오기 fish records shared with you from your clipboard. Duplicates are skipped."))
        {
            try
            {
                _plugin.FishRecorder.가져오기Base64(ImGui.GetClipboardText());
            }
            catch (Exception e)
            {
                GatherBuddy.Log.Warning($"Could not import fish records:\n{e}");
            }
        }

        NextButton();
        if (M3Widgets.Button("##json", "JSON 내보내기", M3ButtonStyle.Text, FontAwesomeIcon.File내보내기,
                tooltip: "내보내기 all records to a single JSON file."))
        {
            WriteJson = true;
            WriteTsv = false;
            M3Dialog.Open(Record내보내기DialogId);
        }

        NextButton();
        if (M3Widgets.Button("##tsv", "TSV 내보내기", M3ButtonStyle.Text, FontAwesomeIcon.FileCsv,
                tooltip: "내보내기 all records to a single tab-separated file."))
        {
            WriteTsv = true;
            WriteJson = false;
            M3Dialog.Open(Record내보내기DialogId);
        }

        NextButton();
        if (M3Widgets.Button("##caught", "복사 caught fish", M3ButtonStyle.Text, FontAwesomeIcon.ClipboardList,
                tooltip: "복사 the item IDs of every fish in your fish log that you have caught, as JSON."))
        {
            try
            {
                var logFishCount = 0;
                var ids = new List<uint>();
                foreach (var fish in GatherBuddy.GameData.Fishes.Values)
                {
                    if (!fish.InLog || fish.FishingSpots.Count == 0)
                    {
                        continue;
                    }

                    logFishCount++;
                    if (GatherBuddy.FishLog.IsUnlocked(fish))
                    {
                        ids.Add(fish.ItemId);
                    }
                }

                Communicator.PrintClipboardMessage("List of ", $"{ids.Count}/{logFishCount} caught fish ");
                ImGui.SetClipboardText(JsonConvert.SerializeObject(ids, Formatting.Indented));
            }
            catch (Exception e)
            {
                GatherBuddy.Log.Warning($"Could not copy the caught fish:\n{e}");
            }
        }

        DrawRecord내보내기Dialog();
    }

    private void DrawRecord내보내기Dialog()
    {
        using var dialog = M3Dialog.Begin(Record내보내기DialogId, WriteTsv ? "내보내기 fish records as TSV" : "내보내기 fish records as JSON",
            "The full path of the file to write. An existing file is overwritten.", FontAwesomeIcon.File내보내기, 420f);
        if (!dialog.IsOpen)
        {
            return;
        }

        M3Widgets.TextField("##path", "파일 경로", ref _record내보내기Path, ImGui.GetContentRegionAvail().X, 512);
        var pressed = M3Dialog.Actions(
        [
            new M3DialogAction("취소"),
            new M3DialogAction("내보내기", M3ButtonStyle.Filled, FontAwesomeIcon.Save, _record내보내기Path.Trim().Length > 0),
        ]);
        if (pressed != 1)
        {
            return;
        }

        var name = _record내보내기Path.Trim();
        if (WriteJson)
        {
            try
            {
                _plugin.FishRecorder.내보내기Json(new FileInfo(name));
                M3Snackbar.Show($"내보내기ed {_recordTable.TotalItems} fish records.");
            }
            catch (Exception e)
            {
                GatherBuddy.Log.Warning($"Could not export the json file to {name}:\n{e}");
                M3Snackbar.Show("Could not export the fish records.", severity: M3Severity.Error);
            }
        }
        else if (WriteTsv)
        {
            try
            {
                File.WriteAllText(name, _recordTable.CreateTsv());
                GatherBuddy.Log.Information($"내보내기ed {_recordTable.TotalItems} fish records to {name}.");
                M3Snackbar.Show($"내보내기ed {_recordTable.TotalItems} fish records.");
            }
            catch (Exception e)
            {
                GatherBuddy.Log.Warning($"Could not export tsv file to {name}:\n{e}");
                M3Snackbar.Show("Could not export the fish records.", severity: M3Severity.Error);
            }
        }

        WriteJson = false;
        WriteTsv = false;
    }
}
