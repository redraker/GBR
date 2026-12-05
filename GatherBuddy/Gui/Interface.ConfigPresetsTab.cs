using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Utility;
using GatherBuddy.AutoGather;
using GatherBuddy.Interfaces;
using GatherBuddy.Plugin;
using GatherBuddy.RebornUI;
using GatherBuddy.RebornUI.Settings;
using Lumina.Excel.Sheets;
using Newtonsoft.Json;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using static GatherBuddy.AutoGather.AutoGather;

namespace GatherBuddy.Gui
{
    public partial class Interface
    {
        private static readonly (string name, uint id)[] CrystalTypes =
            [("속성 샤드", 2), ("속성 크리스탈", 8), ("속성 클러스터", 14)];

        private readonly ConfigPresetsSelector _configPresetsSelector = new();

        public IReadOnlyCollection<ConfigPreset> GatherActionsPresets
            => _configPresetsSelector.Presets;

        public class ConfigPresetsSelector : 아이템Selector<ConfigPreset>
        {
            private const string File이름 = "actions.json";

            public ConfigPresetsSelector()
                : base([], Flags.All ^ Flags.Drop)
            {
                Load();
            }

            public IReadOnlyCollection<ConfigPreset> Presets
                => 아이템s.AsReadOnly();

            protected override bool Filtered(int idx)
                => Filter.Length != 0 && !아이템s[idx].이름.Contains(Filter, StringComparison.InvariantCultureIgnoreCase);

            protected override bool OnDraw(int idx)
            {
                var isSelected = ListRow(확인Unnamed(아이템s[idx].이름), idx == CurrentIdx, !아이템s[idx].활성화);

                if (ImGui.Is아이템Hovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left) && idx != 아이템s.Count - 1)
                {
                    아이템s[idx].활성화 = !아이템s[idx].활성화;
                    Save();
                }

                return isSelected;
            }

            protected override string 이름Of(ConfigPreset item)
                => item.이름;

            protected override bool OnDelete(int idx)
            {
                if (idx == 아이템s.Count - 1)
                {
                    return false;
                }

                아이템s.RemoveAt(idx);
                Save();
                return true;
            }

            protected override bool OnAdd(string name)
            {
                아이템s.Insert(아이템s.Count - 1, new()
                {
                    이름 = name,
                });
                Save();
                return true;
            }

            protected override bool OnClipboardImport(string name, string data)
            {
                var preset = ConfigPreset.FromBase64String(data);
                if (preset == null)
                {
                    Communicator.PrintError("클립보드에서 설정 프리셋을 불러오지 못했습니다. 올바른 데이터인지 확인하세요.");
                    return false;
                }

                preset.이름 = name;

                아이템s.Insert(아이템s.Count - 1, preset);
                Save();
                Communicator.Print($"Imported config preset {preset.이름} from clipboard successfully.");
                return true;
            }

            protected override bool OnDuplicate(string name, int idx)
            {
                var preset = 아이템s[idx] with
                {
                    활성화 = false,
                    이름 = name
                };
                아이템s.Insert(Math.Min(idx + 1, 아이템s.Count - 1), preset);
                Save();
                return true;
            }

            protected override bool OnMove(int idx1, int idx2)
            {
                idx2 = Math.Min(idx2, 아이템s.Count - 2);
                if (idx1 >= 아이템s.Count - 1)
                {
                    return false;
                }

                if (idx1 < 0 || idx2 < 0)
                {
                    return false;
                }

                Plugin.Functions.Move(아이템s, idx1, idx2);
                Save();
                return true;
            }

            public void Save()
            {
                var file = Plugin.Functions.ObtainSaveFile(File이름);
                if (file == null)
                {
                    return;
                }

                try
                {
                    var text = JsonConvert.SerializeObject(아이템s, Formatting.Indented);
                    File.WriteAllText(file.Full이름, text);
                }
                catch (Exception e)
                {
                    GatherBuddy.Log.Error($"Error serializing config presets data:\n{e}");
                }
            }

            private void Load()
            {
                try
                {
                    List<ConfigPreset>? items = null;

                    var file = Plugin.Functions.ObtainSaveFile(File이름);
                    if (file != null && file.Exists)
                    {
                        var text = File.ReadAllText(file.Full이름);
                        items = JsonConvert.DeserializeObject<List<ConfigPreset>>(text);
                    }

                    if (items != null && items.Count > 0)
                    {
                        foreach (var item in items)
                        {
                            MigrateHQ아이템Ids(item);
                            아이템s.Add(item);
                        }

                        아이템s[아이템s.Count - 1] = 아이템s[아이템s.Count - 1].MakeDefault();
                    }
                    else
                    {
                        아이템s.Add(new ConfigPreset().MakeDefault());
                    }
                }
                catch (Exception ex)
                {
                    GatherBuddy.Log.Error($"Error loading config presets, creating default: {ex}");
                    아이템s.Clear();
                    try
                    {
                        아이템s.Add(new ConfigPreset().MakeDefault());
                    }
                    catch (Exception fallbackEx)
                    {
                        GatherBuddy.Log.Error($"Critical error creating default preset: {fallbackEx}");
                    }
                }
            }

            private static void MigrateHQ아이템Ids(ConfigPreset preset)
            {
                MigrateConsumable아이템Id(preset.소모품.강장제);
                MigrateConsumable아이템Id(preset.소모품.음식);
                MigrateConsumable아이템Id(preset.소모품.Potion);
                MigrateConsumable아이템Id(preset.소모품.수첩);
                MigrateConsumable아이템Id(preset.소모품.Squadron수첩);
                MigrateConsumable아이템Id(preset.소모품.SquadronPass);
            }

            private static void MigrateConsumable아이템Id(ConfigPreset.ActionConfigConsumable consumable)
            {
                if (consumable.아이템Id >= 100_000 && consumable.아이템Id < 1_000_000)
                {
                    consumable.아이템Id = consumable.아이템Id - 100_000 + 1_000_000;
                }
            }

            public ConfigPreset Match(IGatherable? item)
            {
                var defaultPreset = 아이템s[아이템s.Count - 1];
                if (item == null)
                {
                    return defaultPreset;
                }

                for (var i = 0; i < 아이템s.Count - 1; i++)
                {
                    if (아이템s[i].Match(item))
                    {
                        return 아이템s[i];
                    }
                }

                return defaultPreset;
            }
        }

        public ConfigPreset MatchConfigPreset(IGatherable? item)
            => _configPresetsSelector.Match(item);

        private const string Preset확인erDialogId = "설정 프리셋 검사기###gbr_preset_checker";

        private static readonly M3Segment[] LevelKindSegments =
        [
            new("아이템 레벨", Tooltip: "채집 수첩과 채집 창에 표시되는 레벨입니다."),
            new("채집 레벨", Tooltip: "숨겨진 채집 레벨(glv)입니다. 전설 채집 지점의 등급을 구분하는 데 사용합니다."),
        ];

        private bool _presetsDirty;

        private readonly Dictionary<string, (DateTime Built, List<(string 이름, uint RowId)> 아이템s)> _consumableChoices = [];

        private void MarkPresetsDirty()
            => _presetsDirty = true;

        internal void FlushConfigPresets()
        {
            if (!_presetsDirty)
            {
                return;
            }

            _presetsDirty = false;
            _configPresetsSelector.Save();
        }

        public void DrawConfigPresetsPage()
        {
            if (_presetsDirty && !ImGui.IsAny아이템Active())
            {
                FlushConfigPresets();
            }

            var selector = _configPresetsSelector;
            using (VulcanUiStyle.PushTheme())
            {
                selector.Draw(SelectorWidth);
            }

            ImGui.SameLine();
            using var details = ImRaii.Child("##config_preset_details", -Vector2.One, false);
            if (!details)
            {
                return;
            }

            var preset = selector.EnsureCurrent()!;
            var isDefault = selector.CurrentIdx == selector.Presets.Count - 1;
            using var id = ImRaii.PushId(selector.CurrentIdx);

            DrawPresetOverview(preset, isDefault);
            if (!isDefault)
            {
                DrawPresetFilters(preset);
            }

            DrawPreset일반(preset);
            DrawPresetActions(preset);
            DrawPreset소모품(preset);
            DrawPreset확인er();
        }

        private void DrawPresetOverview(ConfigPreset preset, bool isDefault)
        {
            using var card = M3Card.Begin("preset_overview", isDefault ? "기본 프리셋" : 확인Unnamed(preset.이름), FontAwesomeIcon.SlidersH,
                M3.AccentFor(0), M3CardStyle.Filled,
                "프리셋은 위에서 아래 순서로 채집 아이템과 비교하며, 처음 일치하는 프리셋만 사용합니다. "
              + "The 기본 프리셋 always comes last and covers every item no other preset matches.");

            if (!isDefault)
            {
                var name = preset.이름;
                if (M3Widgets.RowText("이름", ref name, "프리셋 이름", null, 64))
                {
                    preset.이름 = name;
                    MarkPresetsDirty();
                }

                var enabled = preset.활성화;
                if (M3Widgets.RowSwitch("활성화", ref enabled, "비활성화된 프리셋은 건너뜁니다. 목록에서 프리셋을 두 번 클릭해 상태를 전환할 수도 있습니다."))
                {
                    preset.활성화 = enabled;
                    MarkPresetsDirty();
                }
            }

            if (M3Widgets.RowButton("이 프리셋 공유", "복사", "Copies the preset to your clipboard, ready to import with the list's import button.",
                    M3ButtonStyle.Tonal, FontAwesomeIcon.복사))
            {
                ImGui.SetClipboardText(preset.ToBase64String());
                Communicator.Print($"Successfully copied {preset.이름} to clipboard.");
                M3Snackbar.Show($"Copied {확인Unnamed(preset.이름)} to the clipboard.", severity: M3Severity.Success);
            }

            if (M3Widgets.RowButton("아이템별 적용 프리셋 확인", "확인",
                    "활성화된 자동 채집 목록의 모든 아이템과 크리스탈에 적용될 프리셋을 표시합니다.", M3ButtonStyle.Tonal,
                    FontAwesomeIcon.Tasks))
            {
                M3Dialog.Open(Preset확인erDialogId);
            }
        }

        private void DrawPresetFilters(ConfigPreset preset)
        {
            using var card = M3Card.Begin("preset_filters", "적용 대상", FontAwesomeIcon.Filter, M3.AccentFor(1), M3CardStyle.Filled,
                "이 프리셋을 적용할 아이템입니다.");

            var kind = preset.아이템Level.UseGlv ? 1 : 0;
            if (M3Widgets.RowSegmented("레벨 유형", ref kind, LevelKindSegments))
            {
                SwitchLevelKind(preset, kind == 1);
            }

            var low = preset.아이템Level.Min;
            var high = preset.아이템Level.Max;
            var useGlv = preset.아이템Level.UseGlv;
            if (M3Widgets.RowIntRange(useGlv ? "채집 레벨 range" : "아이템 레벨 range", ref low, ref high, 1, useGlv ? ConfigPreset.MaxGvl : ConfigPreset.MaxLevel,
                    supporting: "이 프리셋을 적용할 최소 및 최대 레벨입니다."))
            {
                preset.아이템Level.Min = low;
                preset.아이템Level.Max = high;
                MarkPresetsDirty();
            }

            var nodes = preset.NodeType;
            DrawChipGroup("preset_nodes", "채집 지점 유형", null,
                ("일반", nodes.일반, v => nodes.일반 = v),
                ("미지", nodes.미지, v => nodes.미지 = v),
                ("전설", nodes.전설, v => nodes.전설 = v),
                ("휘발성", nodes.휘발성, v => nodes.휘발성 = v),
                ("구름 낀", nodes.구름 낀, v => nodes.구름 낀 = v));

            var items = preset.아이템Type;
            DrawChipGroup("preset_items", "아이템 유형", "물고기를 선택하면 기술 자동 결정 기능이 꺼집니다.",
                ("크리스탈", items.크리스탈, v => items.크리스탈 = v),
                ("소장품", items.소장품, v => items.소장품 = v),
                ("채집 아이템", items.Other, v => items.Other = v),
                ("물고기", items.물고기, v =>
                {
                    items.물고기 = v;
                    if (v)
                    {
                        preset.ChooseBestActionsAutomatically = false;
                    }
                }
            ));
        }

        private void SwitchLevelKind(ConfigPreset preset, bool useGlv)
        {
            if (useGlv == preset.아이템Level.UseGlv)
            {
                return;
            }

            var min = int.MaxValue;
            var max = int.MinValue;
            foreach (var item in GatherBuddy.GameData.채집 아이템.Values)
            {
                var glv = (int)item.GatheringData.Gathering아이템Level.RowId;
                var (oldLevel, newLevel) = useGlv ? (item.Level, glv) : (glv, item.Level);
                if (oldLevel >= preset.아이템Level.Min && newLevel < min)
                {
                    min = newLevel;
                }

                if (oldLevel <= preset.아이템Level.Max && newLevel > max)
                {
                    max = newLevel;
                }
            }

            if (min == int.MaxValue)
            {
                min = useGlv ? ConfigPreset.MaxGvl : ConfigPreset.MaxLevel;
            }

            if (max == int.MinValue)
            {
                max = 1;
            }

            preset.아이템Level.UseGlv = useGlv;
            preset.아이템Level.Min = min;
            preset.아이템Level.Max = max;
            MarkPresetsDirty();
        }

        private void DrawChipGroup(string id, string label, string? supporting, params (string Label, bool Value, System.Action<bool> Set)[] chips)
        {
            var row = M3SettingRow.Begin(label, supporting, Vector2.Zero);
            M3SettingRow.End(row);

            var indent = M3Style.Spacing(12f, 8f);
            ImGui.Indent(indent);
            var flow = new M3Flow(M3.Space1, MathF.Max(1f, ImGui.GetContentRegionAvail().X - M3Card.RightInset));
            foreach (var (chipLabel, value, set) in chips)
            {
                var icon = value ? FontAwesomeIcon.확인 : FontAwesomeIcon.없음;
                flow.Next(M3Widgets.ChipWidth(chipLabel, icon));
                if (M3Widgets.Chip($"##{id}_{chipLabel}", chipLabel, value, icon))
                {
                    set(!value);
                    MarkPresetsDirty();
                }
            }

            ImGui.Unindent(indent);
            ImGui.Dummy(new Vector2(0f, M3.Space2));
        }

        private void DrawPreset일반(ConfigPreset preset)
        {
            var types = preset.아이템Type;
            var show일반Settings = !types.물고기 || types.크리스탈 || types.Other || types.소장품;
            if (!show일반Settings)
            {
                return;
            }

            using var card = M3Card.Begin("preset_general", "일반", FontAwesomeIcon.Cog, M3.AccentFor(2));
            if (types.크리스탈 || types.Other)
            {
                var gp = preset.GatherableMinGP;
                if (M3Widgets.RowNumber("일반 아이템 및 크리스탈의 최소 GP", ref gp, 10, 0, ConfigPreset.MaxGP, "GP"))
                {
                    preset.GatherableMinGP = gp;
                    MarkPresetsDirty();
                }
            }

            if (types.소장품)
            {
                var gp = preset.CollectableMinGP;
                if (M3Widgets.RowNumber("소장품 최소 GP", ref gp, 10, 0, ConfigPreset.MaxGP, "GP"))
                {
                    preset.CollectableMinGP = gp;
                    MarkPresetsDirty();
                }

                gp = preset.CollectableActionsMinGP;
                if (M3Widgets.RowNumber("소장품 기술 사용 최소 GP", ref gp, 10, 0, ConfigPreset.MaxGP, "GP"))
                {
                    preset.CollectableActionsMinGP = gp;
                    MarkPresetsDirty();
                }

                var solidAge = Concat이름s(Actions.SolidAge);
                var alwaysSolidAge = preset.CollectableAlwaysUseSolidAge;
                if (M3Widgets.RowSwitch($"Always use {solidAge}", ref alwaysSolidAge,
                        $"Use {solidAge} regardless of starting GP once the target collectability is reached."))
                {
                    preset.CollectableAlwaysUseSolidAge = alwaysSolidAge;
                    MarkPresetsDirty();
                }

                var manual = preset.Collectable수첩Scores;
                if (M3Widgets.RowSwitch("소장 가치 수동 설정", ref manual,
                        "끄면 게임에서 점수를 가져옵니다. 켜면 목표 점수와 최소 점수를 직접 입력합니다."))
                {
                    preset.Collectable수첩Scores = manual;
                    MarkPresetsDirty();
                }

                if (preset.Collectable수첩Scores)
                {
                    using var sub = M3SubGroup.Begin();
                    var score = preset.CollectableTagetScore;
                    if (M3Widgets.RowNumber("목표 소장 가치", ref score, 10, 0, ConfigPreset.MaxCollectability, null,
                            "아이템의 소장 가치가 이 수치에 도달할 때까지 진행합니다."))
                    {
                        preset.CollectableTagetScore = score;
                        MarkPresetsDirty();
                    }

                    score = preset.CollectableMinScore;
                    if (M3Widgets.RowNumber("마지막 내구도에서의 최소 소장 가치", ref score, 10, 0, ConfigPreset.MaxCollectability, null,
                            $"Collect anyway at the last integrity point if the item has at least this much. {ConfigPreset.MaxCollectability} turns it off."))
                    {
                        preset.CollectableMinScore = score;
                        MarkPresetsDirty();
                    }
                }
            }

            var is물고기Exclusive = types.물고기 && !types.크리스탈 && !types.Other && !types.소장품;
            if (!is물고기Exclusive)
            {
                var automatic = preset.ChooseBestActionsAutomatically;
                if (M3Widgets.RowSwitch("사용할 기술 자동 결정", ref automatic,
                        "For collectables, the usual collectable rotation is used with every action. For unspoiled and legendary nodes, "
                      + "actions are chosen for the most yield. For regular nodes, actions are chosen for the most yield per GP spent."))
                {
                    preset.ChooseBestActionsAutomatically = automatic;
                    MarkPresetsDirty();
                }
            }

            if (!types.물고기 && preset.ChooseBestActionsAutomatically && preset.NodeType.일반)
            {
                var bestOnly = preset.SpendGPOnBestNodesOnly;
                if (M3Widgets.RowSwitch("Hold off spending GP until a node with the best bonuses", ref bestOnly,
                        "일반 nodes only. Keeps GP for nodes whose bonuses give the best yield per GP: make sure nodes with +2 integrity, "
                      + "+3 yield and +100% boon chance hidden bonuses exist and that you meet their requirements. "
                      + $"Ignored when {Concat이름s(Actions.Bountiful)} gives +3, since nothing beats that. Not recommended with the Revisit trait (level 91+)."))
                {
                    preset.SpendGPOnBestNodesOnly = bestOnly;
                    MarkPresetsDirty();
                }
            }
        }

        private void DrawPresetActions(ConfigPreset preset)
        {
            var types = preset.아이템Type;
            if ((types.크리스탈 || types.Other) && !preset.ChooseBestActionsAutomatically)
            {
                using var card = M3Card.Begin("preset_gathering_actions", "채집 기술", FontAwesomeIcon.Leaf, M3.AccentFor(0),
                    M3CardStyle.Filled, "기술을 켜면 사용 조건을 설정할 수 있습니다.");
                var actions = preset.GatherableActions;
                DrawActionRow(Concat이름s(Actions.Luck), actions.Luck);
                DrawActionRow(Concat이름s(Actions.Bountiful), actions.Bountiful);
                DrawActionRow(Concat이름s(Actions.Yield1), actions.Yield1);
                DrawActionRow(Concat이름s(Actions.Yield2), actions.Yield2);
                DrawActionRow(Concat이름s(Actions.SolidAge), actions.SolidAge);
                DrawActionRow(Concat이름s(Actions.Gift1), actions.Gift1);
                DrawActionRow(Concat이름s(Actions.Gift2), actions.Gift2);
                DrawActionRow(Concat이름s(Actions.Tidings), actions.Tidings);
                if (types.크리스탈)
                {
                    DrawActionRow(Actions.TwelvesBounty.이름s.Botanist, actions.TwelvesBounty);
                    DrawActionRow(Actions.GivingLand.이름s.Botanist, actions.GivingLand);
                }
            }

            if (types.소장품 && !preset.ChooseBestActionsAutomatically)
            {
                using var card = M3Card.Begin("preset_collectable_actions", "소장품 기술", FontAwesomeIcon.Gem, M3.AccentFor(1),
                    M3CardStyle.Filled, "기술을 켜면 사용 조건을 설정할 수 있습니다.");
                var actions = preset.CollectableActions;
                DrawActionRow(Actions.Scour.이름s.Botanist, actions.Scour);
                DrawActionRow(Actions.Brazen.이름s.Botanist, actions.Brazen);
                DrawActionRow(Actions.Meticulous.이름s.Botanist, actions.Meticulous);
                DrawActionRow(Actions.Scrutiny.이름s.Botanist, actions.Scrutiny);
                DrawActionRow(Concat이름s(Actions.SolidAge), actions.SolidAge);
            }

            if (types.물고기)
            {
                using var card = M3Card.Begin("preset_fishing_actions", "물고기ing actions", FontAwesomeIcon.물고기, M3.AccentFor(2),
                    M3CardStyle.Filled, "기술을 켜면 사용 조건을 설정할 수 있습니다.");
                var actions = preset.물고기ingActions;
                DrawToggleRow("Patience / Patience II", actions.Patience);
                Draw물고기ingActionRow(Actions.DoubleHook.이름, actions.DoubleHook, actions.TripleHook);
                Draw물고기ingActionRow(Actions.TripleHook.이름, actions.TripleHook, actions.DoubleHook);
                Draw물고기ingActionRow(Actions.PrizeCatch.이름, actions.PrizeCatch);
                Draw물고기ingActionRow(Actions.Chum.이름, actions.Chum);
                Draw물고기ingActionRow(Actions.SurfaceSlap.이름, actions.SurfaceSlap);
                Draw물고기ingActionRow(Actions.IdenticalCast.이름, actions.IdenticalCast);
                Draw물고기ingActionRow(Actions.AmbitiousLure.이름, actions.AmbitiousLure);
                Draw물고기ingActionRow(Actions.ModestLure.이름, actions.ModestLure);
            }
        }

        private void DrawPreset소모품(ConfigPreset preset)
        {
            using var card = M3Card.Begin("preset_consumables", "소모품", FontAwesomeIcon.Flask, M3.AccentFor(0), M3CardStyle.Filled,
                "인벤토리에 있는 아이템이 보유 수량과 함께 먼저 표시됩니다.");
            var consumables = preset.소모품;
            DrawActionRow("강장제", consumables.강장제, Possible강장제s);
            DrawActionRow("음식", consumables.음식, Possible음식s, true);
            DrawActionRow("약품", consumables.Potion, PossiblePotions, true);
            DrawActionRow("수첩", consumables.수첩, Possible수첩s, true);
            DrawActionRow("Squadron 수첩", consumables.Squadron수첩, PossibleSquadron수첩s, true);
            DrawActionRow("소대 출정 허가증", consumables.SquadronPass, PossibleSquadronPasses, true);
        }

        private void DrawActionRow(string name, ConfigPreset.ActionConfig action, IEnumerable<아이템>? items = null, bool hideGP = false)
        {
            using var id = ImRaii.PushId(name);
            var enabled = action.활성화;
            if (M3Widgets.RowSwitch(name, ref enabled))
            {
                action.활성화 = enabled;
                MarkPresetsDirty();
            }

            if (!action.활성화)
            {
                return;
            }

            using var sub = M3SubGroup.Begin();
            if (action is ConfigPreset.ActionConfigIntegrity firstStep)
            {
                var firstStepOnly = firstStep.FirstStepOnly;
                if (M3Widgets.RowSwitch("첫 단계에서만", ref firstStepOnly, "해당 채집 지점에서 아직 아무것도 채집하지 않았을 때만 사용합니다."))
                {
                    firstStep.FirstStepOnly = firstStepOnly;
                    MarkPresetsDirty();
                }
            }

            if (!hideGP)
            {
                var low = action.MinGP;
                var high = action.MaxGP;
                if (M3Widgets.RowIntRange("GP", ref low, ref high, 0, ConfigPreset.MaxGP, supporting: "Use it while your GP is in this range."))
                {
                    action.MinGP = low;
                    action.MaxGP = high;
                    MarkPresetsDirty();
                }
            }

            if (action is ConfigPreset.ActionConfigBoon boon)
            {
                var low = boon.MinBoonChance;
                var high = boon.MaxBoonChance;
                if (M3Widgets.RowIntRange("혜택 발동 확률", ref low, ref high, 0, 100, "%", "Use it while the boon chance is in this range."))
                {
                    boon.MinBoonChance = low;
                    boon.MaxBoonChance = high;
                    MarkPresetsDirty();
                }
            }

            if (action is ConfigPreset.ActionConfigIntegrity integrity)
            {
                var minIntegrity = integrity.MinIntegrity;
                if (M3Widgets.RowNumber("채집 지점 초기 내구도 최소값", ref minIntegrity, 1, 1, ConfigPreset.MaxIntegrity))
                {
                    integrity.MinIntegrity = minIntegrity;
                    MarkPresetsDirty();
                }
            }

            if (action is ConfigPreset.ActionConfigYieldBonus yieldBonus)
            {
                var minYieldBonus = yieldBonus.MinYieldBonus;
                if (M3Widgets.RowNumber("최소 획득량 보너스", ref minYieldBonus, 1, 1, 3))
                {
                    yieldBonus.MinYieldBonus = minYieldBonus;
                    MarkPresetsDirty();
                }
            }

            if (action is ConfigPreset.ActionConfigYieldTotal yieldTotal)
            {
                var minYieldTotal = yieldTotal.MinYieldTotal;
                if (M3Widgets.RowNumber("최소 총 획득량", ref minYieldTotal, 1, 1, 30))
                {
                    yieldTotal.MinYieldTotal = minYieldTotal;
                    MarkPresetsDirty();
                }
            }

            if (action is ConfigPreset.ActionConfigConsumable consumable && items != null)
            {
                var choices = ConsumableChoices(name, items);
                var index = Math.Max(0, choices.FindIndex(c => c.RowId == consumable.아이템Id));
                if (M3Widgets.RowCombo("아이템", ref index, choices.Count, i => choices[i].이름, null, search: true)
                 && index >= 0 && index < choices.Count && choices[index].RowId != consumable.아이템Id)
                {
                    consumable.아이템Id = choices[index].RowId;
                    MarkPresetsDirty();
                }
            }
        }

        private void DrawToggleRow(string name, ConfigPreset.ToggleConfig action)
        {
            using var id = ImRaii.PushId(name);
            var enabled = action.활성화;
            if (M3Widgets.RowSwitch(name, ref enabled))
            {
                action.활성화 = enabled;
                MarkPresetsDirty();
            }
        }

        private void Draw물고기ingActionRow(string name, ConfigPreset.물고기ingActionConfig action, ConfigPreset.물고기ingActionConfig? oppositeAction = null)
        {
            using var id = ImRaii.PushId(name);
            var enabled = action.활성화;
            var supporting = oppositeAction != null ? "Double Hook and Triple Hook can't both be on; turning one on turns the other off." : null;
            if (M3Widgets.RowSwitch(name, ref enabled, supporting))
            {
                action.활성화 = enabled;
                if (enabled && oppositeAction != null)
                {
                    oppositeAction.활성화 = false;
                }

                MarkPresetsDirty();
            }

            if (!action.활성화)
            {
                return;
            }

            using var sub = M3SubGroup.Begin();
            var above = action.GpThresholdAbove ? 0 : 1;
            if (M3Widgets.RowSegmented("Use when GP is", ref above, SettingRows.AboveBelowSegments))
            {
                action.GpThresholdAbove = above == 0;
                MarkPresetsDirty();
            }

            var threshold = action.GpThreshold;
            if (M3Widgets.RowNumber("GP 기준값", ref threshold, 10, 0, ConfigPreset.MaxGP, "GP"))
            {
                action.GpThreshold = threshold;
                MarkPresetsDirty();
            }
        }

        private List<(string 이름, uint RowId)> ConsumableChoices(string key, IEnumerable<아이템> items)
        {
            if (_consumableChoices.TryGetValue(key, out var cached) && (DateTime.UtcNow - cached.Built).TotalSeconds < 2)
            {
                return cached.아이템s;
            }

            var entries = new List<(string 이름, uint RowId, int Count, int Order)>();
            foreach (var item in items)
            {
                AddConsumableChoice(entries, item.RowId);
                if (item.CanBeHq)
                {
                    AddConsumableChoice(entries, item.RowId + 1_000_000);
                }
            }

            entries.Sort(static (a, b) =>
            {
                var order = (a.Count == 0).CompareTo(b.Count == 0);
                if (order != 0)
                {
                    return order;
                }

                order = string.Compare(a.이름, b.이름, StringComparison.CurrentCulture);
                return order != 0 ? order : a.Order.CompareTo(b.Order);
            });

            var list = new List<(string 이름, uint RowId)>(entries.Count + 1) { ("없음", 0u) };
            foreach (var (name, rowId, count, _) in entries)
            {
                list.Add(($"{name} ({count})", rowId));
            }

            _consumableChoices[key] = (DateTime.UtcNow, list);
            return list;
        }

        private static void AddConsumableChoice(List<(string 이름, uint RowId, int Count, int Order)> entries, uint rowId)
        {
            var name = 아이템Util.Get아이템이름(rowId, includeIcon: true).ExtractText();
            if (!string.IsNullOrEmpty(name))
            {
                entries.Add((name, rowId, GetInventory아이템Count(rowId), entries.Count));
            }
        }

        private void DrawPreset확인er()
        {
            using var dialog = M3Dialog.Begin(Preset확인erDialogId, "아이템별 적용 프리셋",
                "아이템s from your enabled auto-gather lists, and crystals, with the preset that matches each of them.", FontAwesomeIcon.Tasks, 640f);
            if (!dialog.IsOpen)
            {
                return;
            }

            var rows = new List<(string List, string 이름, IGatherable 아이템)>();
            foreach (var list in _plugin.AutoGatherListsManager.Lists)
            {
                if (!list.활성화 || list.Fallback)
                {
                    continue;
                }

                foreach (var item in list.아이템s)
                {
                    rows.Add((list.이름, item.이름[GatherBuddy.Language], item));
                }
            }

            foreach (var (name, id) in CrystalTypes)
            {
                if (GatherBuddy.GameData.채집 아이템.TryGetValue(id, out var crystal))
                {
                    rows.Add((string.Empty, name, crystal));
                }
            }

            var lineHeight = ImGui.GetTextLineHeightWithSpacing() + ImGui.GetStyle().CellPadding.Y * 2f;
            var height = MathF.Min(rows.Count + 1, 14) * lineHeight + ImGui.GetStyle().CellPadding.Y * 2f;
            using (var table = ImRaii.Table("##preset_checker", 3,
                       ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingStretchProp,
                       new Vector2(0f, height)))
            {
                if (table)
                {
                    ImGui.TableSetupScrollFreeze(0, 1);
                    ImGui.TableSetupColumn("채집 목록");
                    ImGui.TableSetupColumn("아이템");
                    ImGui.TableSetupColumn("설정 프리셋");
                    ImGui.TableHeadersRow();

                    foreach (var (list, name, item) in rows)
                    {
                        ImGui.TableNextRow();
                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted(list);
                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted(name);
                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted(MatchConfigPreset(item).이름);
                    }
                }
            }

            M3Dialog.Actions([new M3DialogAction("닫기", M3ButtonStyle.Filled)]);
        }

        private static string Concat이름s(Actions.BaseAction action)
            => $"{action.이름s.Miner} / {action.이름s.Botanist}";
    }
}
