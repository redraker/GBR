using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.GamePad;
using Dalamud.Interface;
using GatherBuddy.Crafting;
using GatherBuddy.Vulcan.Vendors;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public partial class VulcanWindow
{
    private static readonly uint[] DebugJobIds = [8, 9, 10, 11, 12, 13, 14, 15];

    private static readonly M3Segment[] VendorLocationSegments =
    [
        new("DataShare 우선", FontAwesomeIcon.Database, "Prefer AllaganTools DataShare locations, then fill gaps from the Level sheet, ENpcPlace supplemental data, and planevent.lgb."),
        new("LGB 우선", FontAwesomeIcon.Map, "Prefer planevent.lgb locations, then fill gaps from the Level sheet, ENpcPlace supplemental data, and AllaganTools DataShare."),
    ];

    private void DrawDebugPage()
    {
        using var child = ImRaii.Child("##vulcanDebug", Vector2.Zero);
        if (!child)
        {
            return;
        }

        using (M3Card.Begin("##debugMenus", "우클릭 메뉴", FontAwesomeIcon.Bars, M3.AccentFor(0)))
        {
            var maxRecentLists = GatherBuddy.Config.MaxRecentCraftingListsInContextMenu;
            if (M3Widgets.RowNumber("메뉴에 표시할 최근 목록", ref maxRecentLists, 1, 1, 50, supporting: "How many recent crafting lists context menus offer."))
            {
                GatherBuddy.Config.MaxRecentCraftingListsInContextMenu = Math.Clamp(maxRecentLists, 1, 50);
                GatherBuddy.Config.Save();
            }
        }

        DrawVendorNpcLocationDebug();

        using (M3Card.Begin("##debug수리", "수리", FontAwesomeIcon.Wrench, M3.AccentFor(2)))
        {
            M3Widgets.RowValue("장착 장비 최저 내구도", $"{Crafting.RepairManager.GetMinEquippedPercent()}%");
            M3Widgets.RowValue("직접 수리 가능", Crafting.RepairManager.CanRepairAny() ? "예" : "No");
            var npcNearby = Crafting.RepairManager.RepairNPCNearby(out _);
            M3Widgets.RowValue("수리 NPC nearby", npcNearby ? "예" : "No");
            if (npcNearby)
            {
                M3Widgets.RowValue("NPC 수리 비용", $"{Crafting.RepairManager.GetNPCRepairPrice():N0} gil");
            }
        }

        using (M3Card.Begin("##debugMateria", "마테리아 추출", FontAwesomeIcon.Gem, M3.AccentFor(3)))
        {
            M3Widgets.RowValue("추출 해금", Crafting.MateriaManager.IsExtractionUnlocked() ? "예" : "No");
            M3Widgets.RowValue("준비된 아이템", Crafting.MateriaManager.ReadySpiritbondItemCount().ToString());
            M3Widgets.RowValue("빈 인벤토리 슬롯", Crafting.MateriaManager.HasFreeInventorySlots() ? "예" : "No");
        }

        using (M3Card.Begin("##debugGearset", "장비 세트 능력치", FontAwesomeIcon.UserCog, M3.AccentFor(4)))
        {
            var jobIndex = Math.Max(0, Array.IndexOf(DebugJobIds, _debugSelectedJobId));
            if (M3Widgets.RowCombo("직업", ref jobIndex, DebugJobIds.Length, i => GetDebugJobName(DebugJobIds[i])))
            {
                _debugSelectedJobId = DebugJobIds[jobIndex];
                _debugLastTestResult = null;
            }

            if (M3Widgets.Button("##readStats", "능력치 읽기", M3ButtonStyle.Tonal, FontAwesomeIcon.Search))
            {
                var stats = GearsetStatsReader.ReadGearsetStatsForJob(_debugSelectedJobId);
                _debugLastTestResult = stats != null
                    ? $"Success: Craftsmanship={stats.Craftsmanship}, Control={stats.Control}, CP={stats.CP}, Manipulation={stats.Manipulation}"
                    : "실패: 이 직업의 장비 세트 능력치를 읽을 수 없습니다";
            }

            ImGui.SameLine(0, M3.Space2);
            if (M3Widgets.Button("##updateGearset", "저장된 장비 세트 업데이트", M3ButtonStyle.Text, FontAwesomeIcon.Save,
                    tooltip: "Updates the selected job's saved gearset from your currently equipped items. You must be on that job."))
            {
                var refreshResult = GearsetStatsReader.RefreshGearsetFromCurrentEquipped(_debugSelectedJobId);
                var stats = GearsetStatsReader.ReadGearsetStatsForJob(_debugSelectedJobId);
                _debugLastTestResult = stats != null
                    ? $"{refreshResult} Current read: Craftsmanship={stats.Craftsmanship}, Control={stats.Control}, CP={stats.CP}, Manipulation={stats.Manipulation}"
                    : refreshResult;
            }

            if (_debugLastTestResult != null)
            {
                M3Text.Draw(_debugLastTestResult, M3TextStyle.Muted, true);
            }
        }

        DrawGamepadInputTest();
    }

    private static void DrawVendorNpcLocationDebug()
    {
        using var card = M3Card.Begin("##debugVendorLocations", "상인 NPC 위치", FontAwesomeIcon.MapMarkerAlt, M3.AccentFor(1));
        var dataShareFirst = GatherBuddy.Config.VendorNpcLocationsDataShareFirst;
        var index = dataShareFirst ? 0 : 1;
        if (M3Widgets.RowSegmented("우선할 데이터 출처", ref index, VendorLocationSegments))
        {
            SetVendorNpcLocationSourcePreference(index == 0);
        }

        M3Widgets.RowValue("데이터 출처 순서", dataShareFirst ? "DataShare, Level, supplemental, LGB" : "LGB, Level, supplemental, DataShare");
        M3Widgets.RowValue("캐시", GetVendorNpcLocationCacheStatus());
    }

    private static string PressedButtons(params (GamepadButtons Button, string Name)[] buttons)
    {
        var gamepad = Dalamud.GamepadState;
        var pressed = new List<string>(buttons.Length);
        foreach (var (button, name) in buttons)
        {
            if (gamepad.Pressed(button) > 0)
            {
                pressed.Add(name);
            }
        }

        return pressed.Count > 0 ? string.Join(", ", pressed) : "없음";
    }

    private static void DrawGamepadInputTest()
    {
        using var card = M3Card.Begin("##debugGamepad", "게임패드 입력", FontAwesomeIcon.Gamepad, M3.AccentFor(5));
        var gamepad = Dalamud.GamepadState;
        M3Widgets.RowValue("왼쪽 스틱", $"X {gamepad.LeftStick.X:F3}, Y {gamepad.LeftStick.Y:F3}");
        M3Widgets.RowValue("오른쪽 스틱", $"X {gamepad.RightStick.X:F3}, Y {gamepad.RightStick.Y:F3}");
        M3Widgets.RowValue("방향 패드", PressedButtons((GamepadButtons.DpadUp, "Up"), (GamepadButtons.DpadDown, "아래"), (GamepadButtons.DpadLeft, "왼쪽"),
            (GamepadButtons.DpadRight, "오른쪽")));
        M3Widgets.RowValue("전면 버튼", PressedButtons((GamepadButtons.South, "A/Cross"), (GamepadButtons.East, "B/Circle"),
            (GamepadButtons.West, "X/Square"), (GamepadButtons.North, "Y/Triangle")));
        M3Widgets.RowValue("숄더 버튼", PressedButtons((GamepadButtons.L1, "L1"), (GamepadButtons.R1, "R1"), (GamepadButtons.L2, "L2"),
            (GamepadButtons.R2, "R2")));

        var io = ImGui.GetIO();
        M3Widgets.RowValue("탐색 활성화", io.NavActive ? "예" : "No");
        M3Widgets.RowValue("탐색 표시", io.NavVisible ? "예" : "No");
        M3Widgets.RowValue("설정 플래그", io.ConfigFlags.ToString());

        var navKeyboardEnabled = (io.ConfigFlags & ImGuiConfigFlags.NavEnableKeyboard) != 0;
        var navGamepadEnabled = (io.ConfigFlags & ImGuiConfigFlags.NavEnableGamepad) != 0;
        if (M3Widgets.Button("##gamepadNav", navGamepadEnabled ? "게임패드 탐색 끄기" : "게임패드 탐색 켜기", M3ButtonStyle.Tonal,
                FontAwesomeIcon.Gamepad))
        {
            io = ImGui.GetIO();
            io.ConfigFlags ^= ImGuiConfigFlags.NavEnableGamepad;
            GatherBuddy.Log.Information($"[VulcanWindow] {(navGamepadEnabled ? "Disabled" : "Enabled")} ImGui gamepad navigation");
        }

        ImGui.SameLine(0, M3.Space2);
        if (M3Widgets.Button("##keyboardNav", navKeyboardEnabled ? "키보드 탐색 끄기" : "키보드 탐색 켜기", M3ButtonStyle.Tonal,
                FontAwesomeIcon.Keyboard))
        {
            io = ImGui.GetIO();
            io.ConfigFlags ^= ImGuiConfigFlags.NavEnableKeyboard;
            GatherBuddy.Log.Information($"[VulcanWindow] {(navKeyboardEnabled ? "Disabled" : "Enabled")} ImGui keyboard navigation");
        }

        M3Text.Draw("Press Tab or use the 방향 패드 to start navigating.", M3TextStyle.Muted);
    }
    private static string GetDebugJobName(uint jobId) => jobId switch
    {
        8 => "Carpenter (CRP)",
        9 => "Blacksmith (BSM)",
        10 => "Armorer (ARM)",
        11 => "Goldsmith (GSM)",
        12 => "Leatherworker (LTW)",
        13 => "Weaver (WVR)",
        14 => "Alchemist (ALC)",
        15 => "Culinarian (CUL)",
        _ => "Unknown"
    };

    private static string GetTerritoryName(uint territoryId)
    {
        var territorySheet = Dalamud.GameData.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>();
        if (territorySheet?.TryGetRow(territoryId, out var territory) == true)
        {
            return territory.PlaceName.ValueNullable?.Name.ExtractText() ?? "Unknown";
        }
        return "Unknown";
    }

    private static void SetVendorNpcLocationSourcePreference(bool dataShareFirst)
    {
        if (GatherBuddy.Config.VendorNpcLocationsDataShareFirst == dataShareFirst)
        {
            return;
        }

        GatherBuddy.Config.VendorNpcLocationsDataShareFirst = dataShareFirst;
        GatherBuddy.Config.Save();
        GatherBuddy.Log.Debug($"[VulcanWindow] Vendor NPC location source order set to {(dataShareFirst ? "DataShare -> Level -> Supplemental -> LGB" : "LGB -> Level -> Supplemental -> DataShare")}");
        VendorNpcLocationCache.ReloadAsync();
    }

    private static string GetVendorNpcLocationCacheStatus()
    {
        if (VendorNpcLocationCache.IsInitializing)
        {
            return $"Rebuilding ({VendorNpcLocationCache.ResolvedNpcCount}/{VendorNpcLocationCache.RequestedNpcCount})";
        }

        if (VendorNpcLocationCache.IsInitialized)
        {
            return $"Ready ({VendorNpcLocationCache.ResolvedNpcCount}/{VendorNpcLocationCache.RequestedNpcCount})";
        }

        if (VendorShopResolver.IsInitializing)
        {
            return "상인 데이터 대기 중";
        }

        if (!VendorShopResolver.IsInitialized)
        {
            return "상인 데이터가 초기화되지 않았습니다";
        }

        return "위치 캐시가 초기화되지 않았습니다";
    }
}
