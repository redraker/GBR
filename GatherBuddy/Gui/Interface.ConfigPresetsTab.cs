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

        public class ConfigPresetsSelector : ItemSelector<ConfigPreset>
        {
            private const string FileName = "actions.json";

            public ConfigPresetsSelector()
                : base([], Flags.All ^ Flags.Drop)
            {
                Load();
            }

            public IReadOnlyCollection<ConfigPreset> Presets
                => Items.AsReadOnly();

            protected override bool Filtered(int idx)
                => Filter.Length != 0 && !Items[idx].Name.Contains(Filter, StringComparison.InvariantCultureIgnoreCase);

            protected override bool OnDraw(int idx)
            {
                var isSelected = ListRow(CheckUnnamed(Items[idx].Name), idx == CurrentIdx, !Items[idx].Enabled);

                if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left) && idx != Items.Count - 1)
                {
                    Items[idx].Enabled = !Items[idx].Enabled;
                    Save();
                }

                return isSelected;
            }

            protected override string NameOf(ConfigPreset item)
                => item.Name;

            protected override bool OnDelete(int idx)
            {
                if (idx == Items.Count - 1)
                {
                    return false;
                }

                Items.RemoveAt(idx);
                Save();
                return true;
            }

            protected override bool OnAdd(string name)
            {
                Items.Insert(Items.Count - 1, new()
                {
                    Name = name,
                });
                Save();
                return true;
            }

            protected override bool OnClipboardImport(string name, string data)
            {
                var preset = ConfigPreset.FromBase64String(data);
                if (preset == null)
                {
                    Communicator.PrintError("클립보드에서 설정 프리셋을 불러오지 못했습니다. 올바른 형식인지 확인하세요.");
                    return false;
                }

                preset.Name = name;

                Items.Insert(Items.Count - 1, preset);
                Save();
                Communicator.Print($"클립보드에서 설정 프리셋 {preset.Name}을(를) 성공적으로 가져왔습니다.");
                return true;
            }

            protected override bool OnDuplicate(string name, int idx)
            {
                var preset = Items[idx] with
                {
                    Enabled = false,
                    Name = name
                };
                Items.Insert(Math.Min(idx + 1, Items.Count - 1), preset);
                Save();
                return true;
            }

            protected override bool OnMove(int idx1, int idx2)
            {
                idx2 = Math.Min(idx2, Items.Count - 2);
                if (idx1 >= Items.Count - 1)
                {
                    return false;
                }

                if (idx1 < 0 || idx2 < 0)
                {
                    return false;
                }

                Plugin.Functions.Move(Items, idx1, idx2);
                Save();
                return true;
            }

            public void Save()
            {
                var file = Plugin.Functions.ObtainSaveFile(FileName);
                if (file == null)
                {
                    return;
                }

                try
                {
                    var text = JsonConvert.SerializeObject(Items, Formatting.Indented);
                    File.WriteAllText(file.FullName, text);
                }
                catch (Exception e)
                {
                    GatherBuddy.Log.Error($"설정 프리셋 데이터를 직렬화하지 못했습니다:\n{e}");
                }
            }

            private void Load()
            {
                try
                {
                    List<ConfigPreset>? items = null;

                    var file = Plugin.Functions.ObtainSaveFile(FileName);
                    if (file != null && file.Exists)
                    {
                        var text = File.ReadAllText(file.FullName);
                        items = JsonConvert.DeserializeObject<List<ConfigPreset>>(text);
                    }

                    if (items != null && items.Count > 0)
                    {
                        foreach (var item in items)
                        {
                            MigrateHQItemIds(item);
                            Items.Add(item);
                        }

                        Items[Items.Count - 1] = Items[Items.Count - 1].MakeDefault();
                    }
                    else
                    {
                        Items.Add(new ConfigPreset().MakeDefault());
                    }
                }
                catch (Exception ex)
                {
                    GatherBuddy.Log.Error($"설정 프리셋을 불러오지 못해 기본값을 생성합니다: {ex}");
                    Items.Clear();
                    try
                    {
                        Items.Add(new ConfigPreset().MakeDefault());
                    }
                    catch (Exception fallbackEx)
                    {
                        GatherBuddy.Log.Error($"기본 프리셋 생성 중 치명적인 오류가 발생했습니다: {fallbackEx}");
                    }
                }
            }

            private static void MigrateHQItemIds(ConfigPreset preset)
            {
                MigrateConsumableItemId(preset.Consumables.Cordial);
                MigrateConsumableItemId(preset.Consumables.Food);
                MigrateConsumableItemId(preset.Consumables.Potion);
                MigrateConsumableItemId(preset.Consumables.Manual);
                MigrateConsumableItemId(preset.Consumables.SquadronManual);
                MigrateConsumableItemId(preset.Consumables.SquadronPass);
            }

            private static void MigrateConsumableItemId(ConfigPreset.ActionConfigConsumable consumable)
            {
                if (consumable.ItemId >= 100_000 && consumable.ItemId < 1_000_000)
                {
                    consumable.ItemId = consumable.ItemId - 100_000 + 1_000_000;
                }

                if (consumable is ConfigPreset.ActionConfigCordial cordial)
                {
                    for (var i = 0; i < cordial.PriorityItemIds.Count; i++)
                    {
                        var id = cordial.PriorityItemIds[i];
                        if (id >= 100_000 && id < 1_000_000)
                        {
                            cordial.PriorityItemIds[i] = id - 100_000 + 1_000_000;
                        }
                    }

                    if (cordial.PriorityItemIds.Count == 0 && cordial.ItemId > 0)
                    {
                        cordial.PriorityItemIds.Add(cordial.ItemId);
                    }

                    cordial.ItemId = cordial.PriorityItemIds.Count > 0 ? cordial.PriorityItemIds[0] : 0u;
                }
            }

            public ConfigPreset Match(IGatherable? item)
            {
                var defaultPreset = Items[Items.Count - 1];
                if (item == null)
                {
                    return defaultPreset;
                }

                for (var i = 0; i < Items.Count - 1; i++)
                {
                    if (Items[i].Match(item))
                    {
                        return Items[i];
                    }
                }

                return defaultPreset;
            }
        }

        public ConfigPreset MatchConfigPreset(IGatherable? item)
            => _configPresetsSelector.Match(item);

        private const string PresetCheckerDialogId = "설정 프리셋 검사기###gbr_preset_checker";

        private static readonly M3Segment[] LevelKindSegments =
        [
            new("아이템 레벨", Tooltip: "채집 수첩 및 채집 창에 표시되는 레벨입니다."),
            new("채집 레벨", Tooltip: "숨겨진 채집 레벨(glv)입니다. 전설 채집 지점의 등급을 구분할 때 사용합니다."),
        ];

        private bool _presetsDirty;

        private readonly Dictionary<string, (DateTime Built, List<(string Name, uint RowId)> Items)> _consumableChoices = [];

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
            if (_presetsDirty && !ImGui.IsAnyItemActive())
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

            DrawPresetGeneral(preset);
            DrawPresetActions(preset);
            DrawPresetConsumables(preset);
            DrawPresetChecker();
        }

        private void DrawPresetOverview(ConfigPreset preset, bool isDefault)
        {
            using var card = M3Card.Begin("preset_overview", isDefault ? "기본 프리셋" : CheckUnnamed(preset.Name), FontAwesomeIcon.SlidersH,
                M3.AccentFor(0), M3CardStyle.Filled,
                "프리셋은 위에서 아래 순서로 채집 아이템과 비교하며, 처음 일치하는 프리셋만 사용합니다. "
              + "기본 프리셋은 항상 마지막에 적용되며 다른 프리셋과 일치하지 않는 모든 아이템에 적용됩니다.");

            if (!isDefault)
            {
                var name = preset.Name;
                if (M3Widgets.RowText("이름", ref name, "프리셋 이름", null, 64))
                {
                    preset.Name = name;
                    MarkPresetsDirty();
                }

                var enabled = preset.Enabled;
                if (M3Widgets.RowSwitch("활성화", ref enabled, "비활성화된 프리셋은 건너뜁니다. 목록에서 프리셋을 더블 클릭해 활성화 여부를 전환할 수도 있습니다."))
                {
                    preset.Enabled = enabled;
                    MarkPresetsDirty();
                }
            }

            if (M3Widgets.RowButton("이 프리셋 공유", "복사", "프리셋을 클립보드에 복사합니다. 목록의 가져오기 버튼으로 불러올 수 있습니다.",
                    M3ButtonStyle.Tonal, FontAwesomeIcon.Copy))
            {
                ImGui.SetClipboardText(preset.ToBase64String());
                Communicator.Print($"{preset.Name}을(를) 클립보드에 복사했습니다.");
                M3Snackbar.Show($"{CheckUnnamed(preset.Name)}을(를) 클립보드에 복사했습니다.", severity: M3Severity.Success);
            }

            if (M3Widgets.RowButton("아이템별 적용 프리셋 확인", "확인",
                    "활성화된 자동 채집 목록의 모든 아이템과 크리스탈에 적용될 프리셋을 표시합니다.", M3ButtonStyle.Tonal,
                    FontAwesomeIcon.Tasks))
            {
                M3Dialog.Open(PresetCheckerDialogId);
            }
        }

        private void DrawPresetFilters(ConfigPreset preset)
        {
            using var card = M3Card.Begin("preset_filters", "적용 대상", FontAwesomeIcon.Filter, M3.AccentFor(1), M3CardStyle.Filled,
                "이 프리셋이 적용되는 아이템입니다.");

            var kind = preset.ItemLevel.UseGlv ? 1 : 0;
            if (M3Widgets.RowSegmented("레벨 유형", ref kind, LevelKindSegments))
            {
                SwitchLevelKind(preset, kind == 1);
            }

            var low = preset.ItemLevel.Min;
            var high = preset.ItemLevel.Max;
            var useGlv = preset.ItemLevel.UseGlv;
            if (M3Widgets.RowIntRange(useGlv ? "채집 레벨 범위" : "아이템 레벨 범위", ref low, ref high, 1, useGlv ? ConfigPreset.MaxGvl : ConfigPreset.MaxLevel,
                    supporting: "이 프리셋이 적용될 최저 및 최고 레벨입니다."))
            {
                preset.ItemLevel.Min = low;
                preset.ItemLevel.Max = high;
                MarkPresetsDirty();
            }

            var nodes = preset.NodeType;
            DrawChipGroup("preset_nodes", "채집 지점 유형", null,
                ("일반", nodes.Regular, v => nodes.Regular = v),
                ("미지의", nodes.Unspoiled, v => nodes.Unspoiled = v),
                ("전설", nodes.Legendary, v => nodes.Legendary = v),
                ("일시적", nodes.Ephemeral, v => nodes.Ephemeral = v),
                ("구름 낀", nodes.Clouded, v => nodes.Clouded = v));

            var items = preset.ItemType;
            DrawChipGroup("preset_items", "아이템 유형", "물고기를 선택하면 기술 자동 결정 기능이 비활성화됩니다.",
                ("크리스탈", items.Crystals, v => items.Crystals = v),
                ("소장품", items.Collectables, v => items.Collectables = v),
                ("채집 아이템", items.Other, v => items.Other = v),
                ("물고기", items.Fish, v =>
                {
                    items.Fish = v;
                    if (v)
                    {
                        preset.ChooseBestActionsAutomatically = false;
                    }
                }
            ));
        }

        private void SwitchLevelKind(ConfigPreset preset, bool useGlv)
        {
            if (useGlv == preset.ItemLevel.UseGlv)
            {
                return;
            }

            var min = int.MaxValue;
            var max = int.MinValue;
            foreach (var item in GatherBuddy.GameData.Gatherables.Values)
            {
                var glv = (int)item.GatheringData.GatheringItemLevel.RowId;
                var (oldLevel, newLevel) = useGlv ? (item.Level, glv) : (glv, item.Level);
                if (oldLevel >= preset.ItemLevel.Min && newLevel < min)
                {
                    min = newLevel;
                }

                if (oldLevel <= preset.ItemLevel.Max && newLevel > max)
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

            preset.ItemLevel.UseGlv = useGlv;
            preset.ItemLevel.Min = min;
            preset.ItemLevel.Max = max;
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
                var icon = value ? FontAwesomeIcon.Check : FontAwesomeIcon.None;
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

        private void DrawPresetGeneral(ConfigPreset preset)
        {
            var types = preset.ItemType;
            var showGeneralSettings = !types.Fish || types.Crystals || types.Other || types.Collectables;
            if (!showGeneralSettings)
            {
                return;
            }

            using var card = M3Card.Begin("preset_general", "일반", FontAwesomeIcon.Cog, M3.AccentFor(2));
            if (types.Crystals || types.Other)
            {
                var gp = preset.GatherableMinGP;
                if (M3Widgets.RowNumber("일반 아이템 및 크리스탈 최소 GP", ref gp, 10, 0, ConfigPreset.MaxGP, "GP"))
                {
                    preset.GatherableMinGP = gp;
                    MarkPresetsDirty();
                }
            }

            if (types.Collectables)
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

                var solidAge = ConcatNames(Actions.SolidAge);
                var alwaysSolidAge = preset.CollectableAlwaysUseSolidAge;
                if (M3Widgets.RowSwitch($"항상 {solidAge} 사용", ref alwaysSolidAge,
                        $"목표 소장 가치에 도달하면 시작 GP와 관계없이 {solidAge}를 사용합니다."))
                {
                    preset.CollectableAlwaysUseSolidAge = alwaysSolidAge;
                    MarkPresetsDirty();
                }

                var manual = preset.CollectableManualScores;
                if (M3Widgets.RowSwitch("소장 가치 점수 수동 설정", ref manual,
                        "끄면 게임에서 점수를 읽어옵니다. 켜면 목표 점수와 최소 점수를 직접 입력합니다."))
                {
                    preset.CollectableManualScores = manual;
                    MarkPresetsDirty();
                }

                if (preset.CollectableManualScores)
                {
                    using var sub = M3SubGroup.Begin();
                    var score = preset.CollectableTagetScore;
                    if (M3Widgets.RowNumber("목표 소장 가치", ref score, 10, 0, ConfigPreset.MaxCollectability, null,
                            "아이템의 소장 가치가 이 값에 도달할 때까지 채집합니다."))
                    {
                        preset.CollectableTagetScore = score;
                        MarkPresetsDirty();
                    }

                    score = preset.CollectableMinScore;
                    if (M3Widgets.RowNumber("내구도 마지막 1회 시점의 최소 소장 가치", ref score, 10, 0, ConfigPreset.MaxCollectability, null,
                            $"채집 지점의 내구도가 마지막 1회 남았을 때 아이템의 소장 가치가 이 값 이상이면 계속 채집합니다. {ConfigPreset.MaxCollectability}로 설정하면 비활성화됩니다."))
                    {
                        preset.CollectableMinScore = score;
                        MarkPresetsDirty();
                    }
                }
            }

            var isFishExclusive = types.Fish && !types.Crystals && !types.Other && !types.Collectables;
            if (!isFishExclusive)
            {
                var automatic = preset.ChooseBestActionsAutomatically;
                if (M3Widgets.RowSwitch("사용할 기술 자동 결정", ref automatic,
                        "소장품은 일반적인 소장품 기술 순서를 사용합니다. 미지 및 전설 채집 지점에서는 "
                      + "획득량이 최대가 되도록 기술을 선택합니다. 일반 채집 지점에서는 GP 소비량 대비 획득량이 최대가 되도록 기술을 선택합니다."))
                {
                    preset.ChooseBestActionsAutomatically = automatic;
                    MarkPresetsDirty();
                }
            }

            if (!types.Fish && preset.ChooseBestActionsAutomatically && preset.NodeType.Regular)
            {
                var bestOnly = preset.SpendGPOnBestNodesOnly;
                if (M3Widgets.RowSwitch("가장 좋은 보너스가 있는 채집 지점까지 GP 사용 보류", ref bestOnly,
                        "일반 채집 지점에만 적용됩니다. GP당 획득량이 가장 좋은 보너스를 제공하는 지점을 위해 GP를 아낍니다. 내구도 +2, "
                      + "획득량 +3 및 추가 획득 확률 +100%의 숨겨진 보너스가 있는 지점이 존재하고 조건을 충족하는지 확인하세요. "
                      + $"{ConcatNames(Actions.Bountiful)}이 +3을 제공하면 더 좋은 보너스가 없으므로 무시됩니다. 재방문 특성(레벨 91 이상)과 함께 사용하는 것은 권장하지 않습니다."))
                {
                    preset.SpendGPOnBestNodesOnly = bestOnly;
                    MarkPresetsDirty();
                }
            }
        }

        private void DrawPresetActions(ConfigPreset preset)
        {
            var types = preset.ItemType;
            if ((types.Crystals || types.Other) && !preset.ChooseBestActionsAutomatically)
            {
                using var card = M3Card.Begin("preset_gathering_actions", "채집 기술", FontAwesomeIcon.Leaf, M3.AccentFor(0),
                    M3CardStyle.Filled, "기술을 활성화하면 사용 조건을 설정할 수 있습니다.");
                var actions = preset.GatherableActions;
                DrawActionRow(ConcatNames(Actions.Luck), actions.Luck);
                DrawActionRow(ConcatNames(Actions.Bountiful), actions.Bountiful);
                DrawActionRow(ConcatNames(Actions.Yield1), actions.Yield1);
                DrawActionRow(ConcatNames(Actions.Yield2), actions.Yield2);
                DrawActionRow(ConcatNames(Actions.SolidAge), actions.SolidAge);
                DrawActionRow(ConcatNames(Actions.Gift1), actions.Gift1);
                DrawActionRow(ConcatNames(Actions.Gift2), actions.Gift2);
                DrawActionRow(ConcatNames(Actions.Tidings), actions.Tidings);
                if (types.Crystals)
                {
                    DrawActionRow(Actions.TwelvesBounty.Names.Botanist, actions.TwelvesBounty);
                    DrawActionRow(Actions.GivingLand.Names.Botanist, actions.GivingLand);
                }
            }

            if (types.Collectables && !preset.ChooseBestActionsAutomatically)
            {
                using var card = M3Card.Begin("preset_collectable_actions", "소장품 기술", FontAwesomeIcon.Gem, M3.AccentFor(1),
                    M3CardStyle.Filled, "기술을 활성화하면 사용 조건을 설정할 수 있습니다.");
                var actions = preset.CollectableActions;
                DrawActionRow(Actions.Scour.Names.Botanist, actions.Scour);
                DrawActionRow(Actions.Brazen.Names.Botanist, actions.Brazen);
                DrawActionRow(Actions.Meticulous.Names.Botanist, actions.Meticulous);
                DrawActionRow(Actions.Scrutiny.Names.Botanist, actions.Scrutiny);
                DrawActionRow(ConcatNames(Actions.SolidAge), actions.SolidAge);
            }

            if (types.Fish)
            {
                using var card = M3Card.Begin("preset_fishing_actions", "낚시 기술", FontAwesomeIcon.Fish, M3.AccentFor(2),
                    M3CardStyle.Filled, "기술을 활성화하면 사용 조건을 설정할 수 있습니다.");
                var actions = preset.FishingActions;
                DrawToggleRow("인내 / 인내 II", actions.Patience);
                DrawFishingActionRow(Actions.DoubleHook.Name, actions.DoubleHook, actions.TripleHook);
                DrawFishingActionRow(Actions.TripleHook.Name, actions.TripleHook, actions.DoubleHook);
                DrawFishingActionRow(Actions.PrizeCatch.Name, actions.PrizeCatch);
                DrawFishingActionRow(Actions.Chum.Name, actions.Chum);
                DrawFishingActionRow(Actions.SurfaceSlap.Name, actions.SurfaceSlap);
                DrawFishingActionRow(Actions.IdenticalCast.Name, actions.IdenticalCast);
                DrawFishingActionRow(Actions.AmbitiousLure.Name, actions.AmbitiousLure);
                DrawFishingActionRow(Actions.ModestLure.Name, actions.ModestLure);
            }
        }

        private void DrawPresetConsumables(ConfigPreset preset)
        {
            using var card = M3Card.Begin("preset_consumables", "소모품", FontAwesomeIcon.Flask, M3.AccentFor(0), M3CardStyle.Filled,
                "인벤토리의 아이템이 먼저 표시되며 보유 수량도 함께 표시됩니다.");
            var consumables = preset.Consumables;
            DrawCordialRow(consumables.Cordial);
            DrawActionRow("음식", consumables.Food, PossibleFoods, true);
            DrawActionRow("약품", consumables.Potion, PossiblePotions, true);
            DrawActionRow("수첩", consumables.Manual, PossibleManuals, true);
            DrawActionRow("소대 수첩", consumables.SquadronManual, PossibleSquadronManuals, true);
            DrawActionRow("소대 출입증", consumables.SquadronPass, PossibleSquadronPasses, true);
        }

        private void DrawCordialRow(ConfigPreset.ActionConfigCordial cordial)
        {
            using var id = ImRaii.PushId("Cordial");
            var enabled = cordial.Enabled;
            if (M3Widgets.RowSwitch("Cordial", ref enabled))
            {
                cordial.Enabled = enabled;
                MarkPresetsDirty();
            }

            if (!cordial.Enabled)
            {
                return;
            }

            using var sub = M3SubGroup.Begin();
            var low = cordial.MinGP;
            var high = cordial.MaxGP;
            if (M3Widgets.RowIntRange("GP", ref low, ref high, 0, ConfigPreset.MaxGP, supporting: "Use it while your GP is in this range."))
            {
                cordial.MinGP = low;
                cordial.MaxGP = high;
                MarkPresetsDirty();
            }

            if (cordial.PriorityItemIds.Count == 0 && cordial.ItemId > 0)
            {
                cordial.PriorityItemIds.Add(cordial.ItemId);
            }

            M3Text.SectionHeader("Cordial priority", "Uses the first available cordial in order.");

            var moveFrom = -1;
            var moveTo = -1;
            var removeAt = -1;
            if (cordial.PriorityItemIds.Count > 0)
            {
                var labels = new string[cordial.PriorityItemIds.Count];
                var maxLabelWidth = 0f;
                for (var i = 0; i < cordial.PriorityItemIds.Count; i++)
                {
                    var itemId = cordial.PriorityItemIds[i];
                    var itemName = ItemUtil.GetItemName(itemId, includeIcon: true).ExtractText();
                    var count = GetInventoryItemCount(itemId);
                    labels[i] = $"{i + 1}. {itemName} ({count})";
                    maxLabelWidth = MathF.Max(maxLabelWidth, ImGui.CalcTextSize(labels[i]).X);
                }

                maxLabelWidth += M3.Space2;

                using var cellPad = ImRaii.PushStyle(ImGuiStyleVar.CellPadding, new Vector2(M3.Space1, M3.Space1 * 0.5f));
                using var table = ImRaii.Table("##cordialPriority", 4,
                    ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX);
                if (table)
                {
                    ImGui.TableSetupColumn("##cordial", ImGuiTableColumnFlags.WidthFixed, maxLabelWidth);
                    ImGui.TableSetupColumn("##up", ImGuiTableColumnFlags.WidthFixed, M3Widgets.IconButtonSize);
                    ImGui.TableSetupColumn("##down", ImGuiTableColumnFlags.WidthFixed, M3Widgets.IconButtonSize);
                    ImGui.TableSetupColumn("##remove", ImGuiTableColumnFlags.WidthFixed, M3Widgets.IconButtonSize);

                    var btnOffsetY = MathF.Max(0f, (M3Widgets.ButtonHeight - M3Widgets.IconButtonSize) * 0.5f);
                    for (var i = 0; i < cordial.PriorityItemIds.Count; i++)
                    {
                        ImGui.TableNextRow(ImGuiTableRowFlags.None, M3Widgets.ButtonHeight);
                        using var rowId = ImRaii.PushId(i);

                        ImGui.TableSetColumnIndex(0);
                        Ui.RowText(labels[i], M3Widgets.ButtonHeight);

                        ImGui.TableSetColumnIndex(1);
                        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + btnOffsetY);
                        if (M3Widgets.IconButton("##up", FontAwesomeIcon.ArrowUp, "Move up", diameter: M3Widgets.IconButtonSize, enabled: i > 0))
                        {
                            moveFrom = i;
                            moveTo = i - 1;
                        }

                        ImGui.TableSetColumnIndex(2);
                        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + btnOffsetY);
                        if (M3Widgets.IconButton("##down", FontAwesomeIcon.ArrowDown, "Move down", diameter: M3Widgets.IconButtonSize,
                                enabled: i < cordial.PriorityItemIds.Count - 1))
                        {
                            moveFrom = i;
                            moveTo = i + 1;
                        }

                        ImGui.TableSetColumnIndex(3);
                        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + btnOffsetY);
                        if (M3Widgets.IconButton("##remove", FontAwesomeIcon.Trash, "Remove", diameter: M3Widgets.IconButtonSize))
                        {
                            removeAt = i;
                        }
                    }
                }
            }

            var changed = false;
            if (moveFrom >= 0 && moveTo >= 0)
            {
                (cordial.PriorityItemIds[moveFrom], cordial.PriorityItemIds[moveTo]) = (cordial.PriorityItemIds[moveTo], cordial.PriorityItemIds[moveFrom]);
                changed = true;
            }
            else if (removeAt >= 0)
            {
                cordial.PriorityItemIds.RemoveAt(removeAt);
                changed = true;
            }

            var allChoices = ConsumableChoices("Cordial", PossibleCordials);
            var available = new List<(string Name, uint RowId)>();
            foreach (var choice in allChoices)
            {
                if (choice.RowId != 0 && !cordial.PriorityItemIds.Contains(choice.RowId))
                {
                    available.Add(choice);
                }
            }

            if (available.Count > 0)
            {
                var addIndex = -1;
                if (M3Widgets.RowCombo("Add cordial", ref addIndex, available.Count, i => available[i].Name, "Select a cordial to add", search: true)
                 && addIndex >= 0 && addIndex < available.Count)
                {
                    cordial.PriorityItemIds.Add(available[addIndex].RowId);
                    changed = true;
                }
            }

            if (changed)
            {
                cordial.ItemId = cordial.PriorityItemIds.Count > 0 ? cordial.PriorityItemIds[0] : 0u;
                MarkPresetsDirty();
            }
        }

        private void DrawActionRow(string name, ConfigPreset.ActionConfig action, IEnumerable<Item>? items = null, bool hideGP = false)
        {
            using var id = ImRaii.PushId(name);
            var enabled = action.Enabled;
            if (M3Widgets.RowSwitch(name, ref enabled))
            {
                action.Enabled = enabled;
                MarkPresetsDirty();
            }

            if (!action.Enabled)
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
                if (M3Widgets.RowIntRange("GP", ref low, ref high, 0, ConfigPreset.MaxGP, supporting: "GP가 이 범위에 있을 때 사용합니다."))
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
                if (M3Widgets.RowIntRange("추가 획득 확률", ref low, ref high, 0, 100, "%", "추가 획득 확률이 이 범위에 있을 때 사용합니다."))
                {
                    boon.MinBoonChance = low;
                    boon.MaxBoonChance = high;
                    MarkPresetsDirty();
                }
            }

            if (action is ConfigPreset.ActionConfigIntegrity integrity)
            {
                var minIntegrity = integrity.MinIntegrity;
                if (M3Widgets.RowNumber("최소 초기 채집 지점 내구도", ref minIntegrity, 1, 1, ConfigPreset.MaxIntegrity))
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
                var index = Math.Max(0, choices.FindIndex(c => c.RowId == consumable.ItemId));
                if (M3Widgets.RowCombo("아이템", ref index, choices.Count, i => choices[i].Name, null, search: true)
                 && index >= 0 && index < choices.Count && choices[index].RowId != consumable.ItemId)
                {
                    consumable.ItemId = choices[index].RowId;
                    MarkPresetsDirty();
                }
            }
        }

        private void DrawToggleRow(string name, ConfigPreset.ToggleConfig action)
        {
            using var id = ImRaii.PushId(name);
            var enabled = action.Enabled;
            if (M3Widgets.RowSwitch(name, ref enabled))
            {
                action.Enabled = enabled;
                MarkPresetsDirty();
            }
        }

        private void DrawFishingActionRow(string name, ConfigPreset.FishingActionConfig action, ConfigPreset.FishingActionConfig? oppositeAction = null)
        {
            using var id = ImRaii.PushId(name);
            var enabled = action.Enabled;
            var supporting = oppositeAction != null ? "이중 갈고리 낚기와 삼중 갈고리 낚기는 동시에 활성화할 수 없습니다. 하나를 켜면 다른 하나는 꺼집니다." : null;
            if (M3Widgets.RowSwitch(name, ref enabled, supporting))
            {
                action.Enabled = enabled;
                if (enabled && oppositeAction != null)
                {
                    oppositeAction.Enabled = false;
                }

                MarkPresetsDirty();
            }

            if (!action.Enabled)
            {
                return;
            }

            using var sub = M3SubGroup.Begin();
            var above = action.GpThresholdAbove ? 0 : 1;
            if (M3Widgets.RowSegmented("GP가 다음 조건일 때 사용", ref above, SettingRows.AboveBelowSegments))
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

        private List<(string Name, uint RowId)> ConsumableChoices(string key, IEnumerable<Item> items)
        {
            if (_consumableChoices.TryGetValue(key, out var cached) && (DateTime.UtcNow - cached.Built).TotalSeconds < 2)
            {
                return cached.Items;
            }

            var entries = new List<(string Name, uint RowId, int Count, int Order)>();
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

                order = string.Compare(a.Name, b.Name, StringComparison.CurrentCulture);
                return order != 0 ? order : a.Order.CompareTo(b.Order);
            });

            var list = new List<(string Name, uint RowId)>(entries.Count + 1) { ("없음", 0u) };
            foreach (var (name, rowId, count, _) in entries)
            {
                list.Add(($"{name} ({count})", rowId));
            }

            _consumableChoices[key] = (DateTime.UtcNow, list);
            return list;
        }

        private static void AddConsumableChoice(List<(string Name, uint RowId, int Count, int Order)> entries, uint rowId)
        {
            var name = ItemUtil.GetItemName(rowId, includeIcon: true).ExtractText();
            if (!string.IsNullOrEmpty(name))
            {
                entries.Add((name, rowId, GetInventoryItemCount(rowId), entries.Count));
            }
        }

        private void DrawPresetChecker()
        {
            using var dialog = M3Dialog.Begin(PresetCheckerDialogId, "아이템별 적용 프리셋",
                "활성화된 자동 채집 목록의 아이템과 크리스탈에 적용되는 프리셋을 표시합니다.", FontAwesomeIcon.Tasks, 640f);
            if (!dialog.IsOpen)
            {
                return;
            }

            var rows = new List<(string List, string Name, IGatherable Item)>();
            foreach (var list in _plugin.AutoGatherListsManager.Lists)
            {
                if (!list.Enabled || list.Fallback)
                {
                    continue;
                }

                foreach (var item in list.Items)
                {
                    rows.Add((list.Name, item.Name[GatherBuddy.Language], item));
                }
            }

            foreach (var (name, id) in CrystalTypes)
            {
                if (GatherBuddy.GameData.Gatherables.TryGetValue(id, out var crystal))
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
                        ImGui.TextUnformatted(MatchConfigPreset(item).Name);
                    }
                }
            }

            M3Dialog.Actions([new M3DialogAction("닫기", M3ButtonStyle.Filled)]);
        }

        private static string ConcatNames(Actions.BaseAction action)
            => $"{action.Names.Miner} / {action.Names.Botanist}";
    }
}
