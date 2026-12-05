using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using GatherBuddy.Vulcan.Vendors;
using RebornMaterial;
using System;
using System.Numerics;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public sealed partial class VendorBuyListWindow
{
    private string _teamCraft가져오기ListName = string.Empty;
    private string _teamCraft가져오기Text = string.Empty;
    private string? _teamCraft가져오기Error;
    private bool _teamCraft가져오기IntoExistingList;
    private Guid? _teamCraft가져오기TargetListId;
    private bool _focusTeamCraft가져오기ListName;

    internal static RebornUI.HostedPanelWindow CreateTeamCraft가져오기Window()
        => new("GatherBuddyVendorTeamCraft가져오기", "상인 TeamCraft 가져오기", new Vector2(540f, 480f), new Vector2(420f, 380f), bodyScrolls: false);

    private void OpenTeamCraft가져오기Window(VendorBuyListManager manager)
    {
        _teamCraft가져오기ListName = "가져오기ed from TeamCraft";
        _teamCraft가져오기Text = string.Empty;
        _teamCraft가져오기Error = null;
        _teamCraft가져오기IntoExistingList = false;
        _teamCraft가져오기TargetListId = GetDefaultTeamCraft가져오기TargetListId(manager);
        _focusTeamCraft가져오기ListName = true;
        GatherBuddy.VendorTeamCraft가져오기Window?.Show(this, DrawTeamCraft가져오기);
    }

    private void ResetTeamCraft가져오기WindowState()
    {
        _teamCraft가져오기ListName = string.Empty;
        _teamCraft가져오기Text = string.Empty;
        _teamCraft가져오기Error = null;
        _teamCraft가져오기IntoExistingList = false;
        _teamCraft가져오기TargetListId = null;
        _focusTeamCraft가져오기ListName = false;
        GatherBuddy.VendorTeamCraft가져오기Window?.Hide(this);
    }

    private void DrawTeamCraft가져오기()
    {
        var manager = GatherBuddy.VendorBuyListManager;
        if (manager == null)
        {
            return;
        }

        M3Text.Draw("아래에 TeamCraft 또는 Allagan Tools 목록을 붙여 넣으세요. 목록에 '상인' 항목이 있으면 해당 항목만 사용합니다.", M3TextStyle.Muted, true);
        ImGui.Dummy(new Vector2(0f, M3.Space1));
        NormalizeTeamCraft가져오기TargetListId(manager);
        var footerHeight = M3Widgets.ButtonHeight + M3.Space3 + ImGui.GetStyle().ItemSpacing.Y;
        using (var content = ImRaii.Child("##vendorTeamCraft가져오기Content", new Vector2(0, -footerHeight), false))
        {
            if (content)
            {
                DrawTeamCraft가져오기Form(manager);
            }
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
        var selectedTargetList = _teamCraft가져오기IntoExistingList
            ? GetTeamCraft가져오기TargetList(manager)
            : null;
        var can가져오기 = !string.IsNullOrWhiteSpace(_teamCraft가져오기Text) && !(_teamCraft가져오기IntoExistingList && selectedTargetList == null);
        if (M3Widgets.Button("##vendorTeamCraft가져오기", "가져오기", M3ButtonStyle.Filled, FontAwesomeIcon.File가져오기, enabled: can가져오기))
        {
            var result = manager.가져오기TeamCraftList(
                _teamCraft가져오기Text,
                _teamCraft가져오기IntoExistingList ? _teamCraft가져오기TargetListId : null,
                _teamCraft가져오기ListName);
            if (result.List != null)
            {
                ResetTeamCraft가져오기WindowState();
            }
            else
            {
                _teamCraft가져오기Error = result.Error;
            }
        }

        ImGui.SameLine();
        if (M3Widgets.Button("##vendorTeamCraft취소", "취소", M3ButtonStyle.Text))
        {
            ResetTeamCraft가져오기WindowState();
        }
    }

    private static readonly M3Segment[] TeamCraft대상Segments =
    [
        new("새 목록", FontAwesomeIcon.Plus),
        new("기존 목록", FontAwesomeIcon.ListUl),
    ];

    private void DrawTeamCraft가져오기Form(VendorBuyListManager manager)
    {
        var width = ImGui.GetContentRegionAvail().X;
        if (VendorBuyListManager.Lists.Count > 0)
        {
            M3Text.Draw("대상", M3TextStyle.Label);
            var destination = _teamCraft가져오기IntoExistingList ? 1 : 0;
            var clicked = M3Widgets.SegmentedButtons("##vendorTeamCraft대상", TeamCraft대상Segments, destination);
            if (clicked >= 0 && clicked != destination)
            {
                _teamCraft가져오기IntoExistingList = clicked == 1;
                _teamCraft가져오기Error = null;
                _focusTeamCraft가져오기ListName = clicked == 0;
            }

            ImGui.Dummy(new Vector2(0f, M3.Space1));
        }

        if (_teamCraft가져오기IntoExistingList)
        {
            var selectedList = GetTeamCraft가져오기TargetList(manager);
            var lists = VendorBuyListManager.Lists;
            var index = -1;
            for (var i = 0; selectedList != null && i < lists.Count; ++i)
            {
                if (lists[i].Id == selectedList.Id)
                {
                    index = i;
                    break;
                }
            }

            M3Text.Draw("대상 목록", M3TextStyle.Label);
            if (M3Widgets.Combo("##vendorTeamCraft가져오기TargetList", ref index, lists.Count, i => lists[i].Name, width, "목록 선택",
                    lists.Count > 8)
             && index >= 0 && index < lists.Count)
            {
                _teamCraft가져오기TargetListId = lists[index].Id;
                _teamCraft가져오기Error = null;
            }
        }
        else
        {
            M3Text.Draw("목록 이름", M3TextStyle.Label);
            if (_focusTeamCraft가져오기ListName)
            {
                ImGui.SetKeyboardFocusHere();
                _focusTeamCraft가져오기ListName = false;
            }

            M3TextField.Draw("##vendorTeamCraft가져오기ListName", "가져오기ed from TeamCraft", ref _teamCraft가져오기ListName, width, 128);
        }

        ImGui.Dummy(new Vector2(0f, M3.Space1));
        M3Text.Draw("상인 아이템", M3TextStyle.Label);
        var errorHeight = _teamCraft가져오기Error != null ? ImGui.GetTextLineHeight() * 2f + 32f * M3.Scale : 0f;
        var vendorItemsHeight = Math.Max(VulcanUiScaling.Scaled(150f), ImGui.GetContentRegionAvail().Y - errorHeight);
        ImGui.InputTextMultiline("##vendorTeamCraft가져오기Text", ref _teamCraft가져오기Text, 500000, new Vector2(-1, vendorItemsHeight));

        if (_teamCraft가져오기Error != null)
        {
            ImGui.Dummy(new Vector2(0f, M3.Space1));
            M3Widgets.Banner("##vendorTeamCraft가져오기Error", _teamCraft가져오기Error, M3Severity.Error, FontAwesomeIcon.ExclamationCircle);
        }
    }

    private static Guid? GetDefaultTeamCraft가져오기TargetListId(VendorBuyListManager manager)
    {
        var activeListId = VendorBuyListManager.ActiveList?.Id;
        if (activeListId.HasValue)
        {
            return activeListId.Value;
        }

        return VendorBuyListManager.Lists.Count > 0
            ? global::GatherBuddy.Vulcan.Vendors.VendorBuyListManager.Lists[0].Id
            : null;
    }

    private void NormalizeTeamCraft가져오기TargetListId(VendorBuyListManager manager)
    {
        if (VendorBuyListManager.Lists.Count == 0)
        {
            _teamCraft가져오기IntoExistingList = false;
            _teamCraft가져오기TargetListId = null;
            return;
        }

        if (_teamCraft가져오기TargetListId.HasValue)
        {
            foreach (var list in VendorBuyListManager.Lists)
            {
                if (list.Id == _teamCraft가져오기TargetListId.Value)
                {
                    return;
                }
            }
        }

        _teamCraft가져오기TargetListId = GetDefaultTeamCraft가져오기TargetListId(manager);
    }

    private VendorBuyListDefinition? GetTeamCraft가져오기TargetList(VendorBuyListManager manager)
    {
        NormalizeTeamCraft가져오기TargetListId(manager);
        if (!_teamCraft가져오기TargetListId.HasValue)
        {
            return null;
        }

        foreach (var list in VendorBuyListManager.Lists)
        {
            if (list.Id == _teamCraft가져오기TargetListId.Value)
            {
                return list;
            }
        }

        return null;
    }
}
