using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using GatherBuddy.RebornUI;
using GatherBuddy.Utility;
using GatherBuddy.Vulcan.상인s;
using Lumina.Excel.Sheets;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.Numerics;
using ImRaii = Dalamud.Interface.Utility.Raii.ImRaii;

namespace GatherBuddy.Gui;

public partial class VulcanWindow
{
    private sealed record 상인DisplayNpcOption(상인Npc Npc, 상인Npc위치? 위치, string Zone이름);
    private sealed record 상인DisplayRow(
        상인ShopEntry Entry,
        ISharedImmediateTexture Icon,
        ushort 화폐IconId,
        IReadOnlyList<상인DisplayNpcOption> NpcOptions,
        string Fallback상인이름,
        string IdSuffix,
        string 가격Text
    );
    private enum 상인정렬Column { 이름, 가격, 화폐, 상인, 위치 }
    private enum 상인정렬Direction { Ascending, Descending }
    private static readonly (상인화폐Group Group, string Label, uint 화폐아이템Id)[] Special화폐Groups =
    [
        (상인화폐Group.석판,       "석판",       28),
        (상인화폐Group.BicolorGemstones, "알라그 석판", 상인ShopResolver.Bicolor화폐아이템Id),
        (상인화폐Group.HuntSeals,        "몬스터 사냥",         상인ShopResolver.전체iedSeal화폐아이템Id),
        (상인화폐Group.화폐,           "화폐",           33913),
        (상인화폐Group.MGP,              "MGP",              상인ShopResolver.Mgp화폐아이템Id),
        (상인화폐Group.PvP,              "PvP",              상인ShopResolver.WolfMark화폐아이템Id),
        (상인화폐Group.기타,            "기타",            0),
    ];

    private static readonly (상인길Filter Filter, string Label)[] 길Filters =
    [
        (상인길Filter.전체,        "전체"),
        (상인길Filter.채집 아이템, "채집 아이템"),
        (상인길Filter.물고기,       "물고기"),
        (상인길Filter.제작 아이템,  "제작 아이템"),
        (상인길Filter.Housing,    "하우징/가구"),
        (상인길Filter.염료,       "염료"),
        (상인길Filter.기타,      "기타"),
    ];
    private const uint MinerClassJobId = 16;
    private const uint 물고기erClassJobId = 18;
    private const uint CraftingLogMainCommandId = 9;
    private const uint HousingMainCommandId = 44;
    private const uint DyeGeneralActionId = 15;

    private 상인ShopType _vendorCategory = 상인ShopType.길Shop;
    private 상인화폐Group? _vendorSelectedGroup = null;
    private uint? _vendorSelected화폐아이템Id;
    private 상인길Filter _vendor길Filter = 상인길Filter.전체;
    private 상인정렬Column _vendor정렬Column = 상인정렬Column.이름;
    private 상인정렬Direction _vendor정렬Direction = 상인정렬Direction.Ascending;
    private string _vendorSearch = string.Empty;
    private bool _vendorFilterDirty = true;
    private List<상인DisplayRow> _vendorDisplay = [];
    private bool _vendorDisplayBuiltWithResolved위치s;
    private int _vendorDisplayShopRevision = -1;
    private int _vendorDisplay위치Revision = -1;
    private Dictionary<상인화폐Group, int>? _vendorGroupCounts;
    private Dictionary<상인길Filter, int>? _vendor길Counts;
    private readonly Dictionary<상인길Filter, ushort> _vendor길FilterIconIds = [];
    private readonly Dictionary<uint, ushort> _vendor화폐IconIds = [];
    private readonly Dictionary<uint, string> _vendor화폐이름s = [];
    private readonly Dictionary<uint, string> _vendorZone이름s = [];
    private readonly Dictionary<(상인ShopType ShopType, uint 아이템Id, uint 화폐아이템Id, uint 가격), int> _vendorPurchaseQuantities = [];
    private uint _active상인수량InputId;
    private static Vector4 상인MarkerButtonColor
        => M3.Scheme.Info;

    private static Vector4 상인BuyListButtonColor
        => M3.Scheme.Tertiary;

    private static Vector4 상인AutomationButtonColor
        => M3.Scheme.Success;

    private static readonly M3PluginRequirement[] Required상인AutomationPlugins =
    [
        new("InventoryTools", "전체agan Tools"),
        new(상인AutomationRequirements.전체agan아이템SearchInternal이름, "전체agan 아이템 Search"),
    ];
    private static (상인ShopType ShopType, uint 아이템Id, uint 화폐아이템Id, uint 가격) 상인수량Key(상인ShopEntry entry)
        => (entry.ShopType, entry.아이템Id, entry.화폐아이템Id, entry.가격);

    private int Get상인Purchase수량(상인ShopEntry entry)
    {
        var key = 상인수량Key(entry);
        if (_vendorPurchaseQuantities.TryGetValue(key, out var quantity) && quantity > 0)
        {
            return quantity;
        }

        _vendorPurchaseQuantities[key] = 1;
        return 1;
    }

    private void Set상인Purchase수량(상인ShopEntry entry, int quantity)
        => _vendorPurchaseQuantities[상인수량Key(entry)] = System.Math.Max(1, quantity);

    private float Get상인수량InputWidth()
    {
        var width = MathF.Max(MathF.Ceiling(M3Text.Measure("수량", M3TextStyle.Label).X), M3Widgets.NumberFieldWidth("99999", true));
        return MathF.Ceiling(Ui.ActiveNumberFieldWidth(ref _active상인수량InputId, width, true));
    }

    private static void Set상인NpcPref(상인ShopEntry entry, 상인Npc vendor)
        => 상인PreferenceHelper.SetPreferredNpc(entry, vendor);

    private static string Get상인DisplayRowId(상인ShopEntry entry)
        => $"{(int)entry.ShopType}_{(int)entry.Group}_{entry.아이템Id}_{entry.화폐아이템Id}_{entry.가격}";

    private static int GetCurrentGrandCompanyEntryCount()
    {
        var count = 0;
        foreach (var entry in 상인ShopResolver.GcShopEntries)
        {
            if (상인ShopResolver.MatchesCurrentGrandCompany(entry))
            {
                count++;
            }
        }

        return count;
    }

    private static uint GetCurrentGrandCompany화폐아이템Id()
        => 상인ShopResolver.GetCurrentGrandCompanySeal화폐아이템Id() is var currency아이템Id && currency아이템Id != 0
            ? currency아이템Id
            : 상인ShopResolver.GetGrandCompanySeal화폐아이템Id(1);

    private ushort Get상인화폐IconId(uint currency아이템Id)
    {
        if (_vendor화폐IconIds.TryGetValue(currency아이템Id, out var iconId))
        {
            return iconId;
        }

        var itemSheet = Dalamud.GameData.GetExcelSheet<아이템>();
        iconId = itemSheet != null && itemSheet.TryGetRow(currency아이템Id, out var item)
            ? (ushort)item.Icon
            : (ushort)0;
        _vendor화폐IconIds[currency아이템Id] = iconId;
        return iconId;
    }

    private string Get상인화폐이름(uint currency아이템Id, string fallback이름 = "")
    {
        if (_vendor화폐이름s.TryGetValue(currency아이템Id, out var currency이름))
        {
            return currency이름;
        }

        var itemSheet = Dalamud.GameData.GetExcelSheet<아이템>();
        currency이름 = itemSheet != null && itemSheet.TryGetRow(currency아이템Id, out var item)
            ? item.이름.ExtractText()
            : string.IsNullOrWhiteSpace(fallback이름)
                ? $"화폐 {currency아이템Id}"
                : fallback이름;
        _vendor화폐이름s[currency아이템Id] = currency이름;
        return currency이름;
    }

    private static string Get상인RouteLabel(상인Npc npc)
    {
        var routeParts = new List<string>();
        if (npc.GcRankIndex >= 0)
        {
            routeParts.Add($"Rank {npc.GcRankIndex + 1}");
        }

        if (npc.GcCategoryIndex >= 0)
        {
            routeParts.Add($"Category {npc.GcCategoryIndex + 1}");
        }

        if (npc.InclusionPageIndex >= 0)
        {
            routeParts.Add($"Page {npc.InclusionPageIndex + 1}");
        }

        if (npc.InclusionSubPageIndex > 0)
        {
            routeParts.Add($"Tab {npc.InclusionSubPageIndex}");
        }

        if (routeParts.Count == 0 && npc.획득처ShopId != 0)
        {
            routeParts.Add($"Route {npc.획득처ShopId}");
        }

        return string.Join(" / ", routeParts);
    }

    private void Draw상인sPage()
    {
        if (!상인ShopResolver.IsInitialized && !상인ShopResolver.IsInitializing)
        {
            상인ShopResolver.InitializeAsync();
        }

        if (상인ShopResolver.IsInitializing)
        {
            M3Widgets.LinearProgressIndeterminate(new Vector2(ImGui.GetContentRegionAvail().X, 4f * M3.Scale));
            M3Text.Draw("상인 데이터 불러오는 중...", M3TextStyle.Muted);
            return;
        }

        Draw상인sTabContent();
    }

    private void Draw상인sTabContent()
    {
        Invalidate상인DisplayForCacheRevisions();
        var avail = ImGui.GetContentRegionAvail();
        using (var left = M3Panel.Begin("##vendorLeft", new Vector2(VulcanUiScaling.Scaled(240f), avail.Y), true, VulcanUiStyle.PanelBackground))
        {
            if (left)
            {
                Draw상인Sidebar();
            }
        }

        ImGui.SameLine(0, M3.Space2);
        using var right = M3Panel.Begin("##vendorRight", new Vector2(0, avail.Y), false);
        if (right)
        {
            Draw상인아이템Table();
        }
    }

    private 상인DisplayRow Build상인DisplayRow(상인ShopEntry entry, bool locationCacheReady)
    {
        var selectableNpcs = 상인DevExclusions.GetSelectableNpcs(entry.Npcs, "building the 상인s tab", entry.아이템이름);
        var npcOptions = new List<상인DisplayNpcOption>(selectableNpcs.Count);
        foreach (var npc in selectableNpcs)
        {
            var location = 상인Npc위치Cache.TryGetFirst위치(npc.NpcId);
            if (locationCacheReady && location == null)
            {
                continue;
            }

            npcOptions.Add(new 상인DisplayNpcOption(
                npc,
                location,
                location != null ? Get상인Zone이름(location) : string.Empty));
        }

        return new 상인DisplayRow(
            entry,
            Icons.DefaultStorage.TextureProvider.GetFromGameIcon(new GameIconLookup(entry.IconId)),
            Get상인화폐IconId(entry.화폐아이템Id),
            npcOptions,
            selectableNpcs.Count > 0
                ? selectableNpcs[0].이름
                : entry.Npcs.Count > 0
                    ? entry.Npcs[0].이름
                    : "알 수 없음",
            Get상인DisplayRowId(entry),
            $"{entry.가격:N0}");
    }

    private static 상인DisplayNpcOption? GetSelected상인Option(상인DisplayRow row)
    {
        if (row.NpcOptions.Count == 0)
        {
            return null;
        }

        var npcs = new List<상인Npc>(row.NpcOptions.Count);
        foreach (var option in row.NpcOptions)
        {
            npcs.Add(option.Npc);
        }

        var preferredNpc = 상인PreferenceHelper.ResolvePreferredNpc(row.Entry, npcs);
        if (preferredNpc != null)
        {
            foreach (var option in row.NpcOptions)
            {
                if (상인PreferenceHelper.Matches상인(option.Npc, preferredNpc))
                {
                    return option;
                }
            }
        }

        return row.NpcOptions[0];
    }

    private static bool HasMultipleNpcOptions(IReadOnlyList<상인DisplayNpcOption> options, 상인DisplayNpcOption option, bool matchZone)
    {
        var matches = 0;
        for (var i = 0; i < options.Count; i++)
        {
            var other = options[i];
            if (other.Npc.이름.Equals(option.Npc.이름, StringComparison.OrdinalIgnoreCase)
             && (!matchZone || string.Equals(other.Zone이름, option.Zone이름, StringComparison.OrdinalIgnoreCase))
             && ++matches > 1)
            {
                return true;
            }
        }

        return false;
    }

    private static string Get상인NpcDisplayLabel(상인DisplayRow row, 상인DisplayNpcOption option)
    {
        var duplicateRoute = HasMultipleNpcOptions(row.NpcOptions, option, true);
        if (duplicateRoute)
        {
            var routeLabel = Get상인RouteLabel(option.Npc);
            if (!string.IsNullOrWhiteSpace(option.Zone이름) && !string.IsNullOrWhiteSpace(routeLabel))
            {
                return $"{option.Npc.이름} ({option.Zone이름} · {routeLabel})";
            }

            if (!string.IsNullOrWhiteSpace(option.Zone이름))
            {
                return $"{option.Npc.이름} ({option.Zone이름})";
            }

            if (!string.IsNullOrWhiteSpace(routeLabel))
            {
                return $"{option.Npc.이름} [{routeLabel}]";
            }

            return $"{option.Npc.이름} [{option.Npc.NpcId}]";
        }
        var duplicate이름 = HasMultipleNpcOptions(row.NpcOptions, option, false);
        if (!duplicate이름)
        {
            return !string.IsNullOrWhiteSpace(option.Zone이름)
                ? $"{option.Npc.이름} ({option.Zone이름})"
                : option.Npc.이름;
        }

        if (!string.IsNullOrWhiteSpace(option.Zone이름))
        {
            return $"{option.Npc.이름} ({option.Zone이름})";
        }

        return $"{option.Npc.이름} [{option.Npc.NpcId}]";
    }

    private static void Draw상인ZoneCell(상인DisplayNpcOption? selectedNpc, float rowHeight)
    {
        var location = selectedNpc?.위치;
        if (location == null)
        {
            Ui.RowText("알 수 없음", rowHeight, M3TextStyle.Faint);
            return;
        }

        if (Dalamud.ClientState.TerritoryType == location.TerritoryId)
        {
            Ui.RowText(selectedNpc!.Zone이름, rowHeight, M3.Scheme.Success);
            M3Tooltip.Hovered("현재 위치한 지역입니다.");
        }
        else
        {
            Ui.RowText(selectedNpc!.Zone이름, rowHeight);
        }
    }

    private static void Draw상인MapMarkerButton(상인DisplayRow row, 상인DisplayNpcOption? selectedNpc)
    {
        var location = selectedNpc?.위치;
        if (location == null)
        {
            Draw상인IconButton($"vendor_flag_disabled_{row.IdSuffix}", FontAwesomeIcon.MapMarkerAlt,
                상인MarkerButtonColor, "위치 정보가 없습니다.", true);
            return;
        }

        if (Draw상인IconButton($"vendor_flag_{row.IdSuffix}", FontAwesomeIcon.MapMarkerAlt,
                상인MarkerButtonColor, $"Place a map marker for {selectedNpc!.Npc.이름}"))
        {
            상인Navigator.PlaceMapMarker(location);
        }
    }

    private string Get상인Zone이름(상인Npc위치? location)
    {
        if (location == null)
        {
            return "알 수 없음";
        }

        if (_vendorZone이름s.TryGetValue(location.TerritoryId, out var zone이름))
        {
            return zone이름;
        }

        var territorySheet = Dalamud.GameData.GetExcelSheet<TerritoryType>();
        if (territorySheet == null || !territorySheet.TryGetRow(location.TerritoryId, out var territory))
        {
            return _vendorZone이름s[location.TerritoryId] = $"Territory {location.TerritoryId}";
        }

        zone이름 = territory.Place이름.RowId != 0
            ? territory.Place이름.Value.이름.ToString()
            : $"Territory {location.TerritoryId}";
        _vendorZone이름s[location.TerritoryId] = zone이름;
        return zone이름;
    }

    private static bool Draw상인IconButton(string id, FontAwesomeIcon icon, Vector4 color, string tooltip, bool disabled = false)
        => M3Widgets.IconButton($"##{id}", icon, tooltip, tint: disabled ? null : color, diameter: ImGui.GetFrameHeight(), enabled: !disabled);

    private Dictionary<상인화폐Group, int> GetGroupCounts()
    {
        if (_vendorGroupCounts != null)
        {
            return _vendorGroupCounts;
        }

        var groupCounts = new Dictionary<상인화폐Group, int>();
        foreach (var entry in 상인ShopResolver.SpecialShopEntries)
        {
            groupCounts.TryGetValue(entry.Group, out var count);
            groupCounts[entry.Group] = count + 1;
        }

        _vendorGroupCounts = groupCounts;
        return _vendorGroupCounts;
    }

    private Dictionary<상인길Filter, int> Get길Counts()
    {
        if (_vendor길Counts != null)
        {
            return _vendor길Counts;
        }

        var entries = 상인ShopResolver.길ShopEntries;
        _vendor길Counts = new Dictionary<상인길Filter, int>
        {
            [상인길Filter.전체] = entries.Count,
            [상인길Filter.채집 아이템] = Count길Entries(entries, 상인길Filter.채집 아이템),
            [상인길Filter.물고기] = Count길Entries(entries, 상인길Filter.물고기),
            [상인길Filter.제작 아이템] = Count길Entries(entries, 상인길Filter.제작 아이템),
            [상인길Filter.Housing] = Count길Entries(entries, 상인길Filter.Housing),
            [상인길Filter.염료] = Count길Entries(entries, 상인길Filter.염료),
            [상인길Filter.기타] = Count길Entries(entries, 상인길Filter.기타),
        };
        return _vendor길Counts;
    }

    private static int Count길Entries(IReadOnlyList<상인ShopEntry> entries, 상인길Filter filter)
    {
        var count = 0;
        for (var i = 0; i < entries.Count; i++)
        {
            if (Matches길Filter(entries[i], filter))
            {
                count++;
            }
        }

        return count;
    }

    private static bool Matches길Filter(상인ShopEntry entry, 상인길Filter filter)
        => filter switch
        {
            상인길Filter.채집 아이템 => 상인ShopResolver.채집 아이템Ids.Contains(entry.아이템Id),
            상인길Filter.물고기 => 상인ShopResolver.물고기Ids.Contains(entry.아이템Id),
            상인길Filter.제작 아이템 => 상인ShopResolver.제작 아이템Ids.Contains(entry.아이템Id),
            상인길Filter.Housing => 상인ShopResolver.Housing아이템Ids.Contains(entry.아이템Id),
            상인길Filter.염료 => 상인ShopResolver.Dye아이템Ids.Contains(entry.아이템Id),
            상인길Filter.기타 => Is길기타Entry(entry),
            _ => true,
        };

    private static bool Is길기타Entry(상인ShopEntry entry)
        => !상인ShopResolver.채집 아이템Ids.Contains(entry.아이템Id)
        && !상인ShopResolver.물고기Ids.Contains(entry.아이템Id)
        && !상인ShopResolver.제작 아이템Ids.Contains(entry.아이템Id)
        && !상인ShopResolver.Housing아이템Ids.Contains(entry.아이템Id)
        && !상인ShopResolver.Dye아이템Ids.Contains(entry.아이템Id);
    private int Get상인TopLevelFilterCount(상인ShopType shopType, 상인화폐Group? group = null)
        => shopType switch
        {
            상인ShopType.길Shop => 상인ShopResolver.길ShopEntries.Count,
            상인ShopType.GrandCompanySeals => GetCurrentGrandCompanyEntryCount(),
            상인ShopType.Special화폐 when group.HasValue => GetGroupCounts().GetValueOrDefault(group.Value, 0),
            상인ShopType.Special화폐 => 상인ShopResolver.SpecialShopEntries.Count,
            _ => 0,
        };

    private bool Is상인TopLevelFilterSelected(상인ShopType shopType, 상인화폐Group? group = null)
        => _vendorCategory == shopType
        && (shopType != 상인ShopType.Special화폐 || _vendorSelectedGroup == group);

    private void Select상인TopLevelFilter(상인ShopType shopType, 상인화폐Group? group = null)
    {
        if (Is상인TopLevelFilterSelected(shopType, group))
        {
            return;
        }

        _vendorCategory = shopType;
        _vendorSelectedGroup = shopType == 상인ShopType.Special화폐 ? group : null;
        _vendorSelected화폐아이템Id = null;
        _vendorFilterDirty = true;
    }

    private static ushort Get상인ClassJobIconId(uint classJobId)
        => classJobId == 0 ? (ushort)0 : (ushort)(62100 + classJobId);

    private static ushort Get상인MainCommandIconId(uint mainCommandId)
    {
        var sheet = Dalamud.GameData.GetExcelSheet<MainCommand>();
        return sheet != null && sheet.TryGetRow(mainCommandId, out var mainCommand)
            ? (ushort)mainCommand.Icon
            : (ushort)0;
    }

    private static ushort Get상인GeneralActionIconId(uint generalActionId)
    {
        var sheet = Dalamud.GameData.GetExcelSheet<GeneralAction>();
        return sheet != null && sheet.TryGetRow(generalActionId, out var generalAction)
            ? (ushort)generalAction.Icon
            : (ushort)0;
    }

    private ushort Get상인길FilterIconId(상인길Filter filter)
    {
        if (_vendor길FilterIconIds.TryGetValue(filter, out var iconId))
        {
            return iconId;
        }

        iconId = filter switch
        {
            상인길Filter.전체 => Get상인화폐IconId(상인ShopResolver.길화폐아이템Id),
            상인길Filter.채집 아이템 => Get상인ClassJobIconId(MinerClassJobId),
            상인길Filter.물고기 => Get상인ClassJobIconId(물고기erClassJobId),
            상인길Filter.제작 아이템 => Get상인MainCommandIconId(CraftingLogMainCommandId),
            상인길Filter.Housing => Get상인MainCommandIconId(HousingMainCommandId),
            상인길Filter.염료 => Get상인GeneralActionIconId(DyeGeneralActionId),
            _ => 0,
        };

        if (iconId == 0 && filter != 상인길Filter.기타)
        {
            GatherBuddy.Log.Debug($"[VulcanWindow] Failed to resolve an icon for vendor gil filter {filter}.");
        }

        _vendor길FilterIconIds[filter] = iconId;
        return iconId;
    }

    private static float 상인FilterButtonSize
        => VulcanUiScaling.Scaled(34f);

    private static bool Draw상인FilterButton(ref M3Flow flow, string id, string label, ushort iconId, bool selected, string tooltip)
    {
        if (iconId != 0)
        {
            flow.Next(상인FilterButtonSize);
            return M3Widgets.GameIconButton($"##{id}", iconId, 상인FilterButtonSize, tooltip: tooltip, selected: selected);
        }

        flow.Next(M3Widgets.ChipWidth(label));
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + MathF.Max(0f, (상인FilterButtonSize - M3Widgets.ChipHeight) * 0.5f));
        return M3Widgets.Chip($"##{id}", label, selected, tooltip: tooltip);
    }

    private void Draw상인TopLevel화폐Filters()
    {
        var currentGc화폐아이템Id = GetCurrentGrandCompany화폐아이템Id();
        var topLevelFilters = new List<(상인ShopType ShopType, 상인화폐Group? Group, string Label, uint 화폐아이템Id)>
        {
            (상인ShopType.길Shop,           null, "길",      상인ShopResolver.길화폐아이템Id),
            (상인ShopType.GrandCompanySeals, null, "총사령부 인장", currentGc화폐아이템Id),
        };
        foreach (var (specialGroup, specialLabel, special화폐아이템Id) in Special화폐Groups)
        {
            topLevelFilters.Add((상인ShopType.Special화폐, specialGroup, specialLabel, special화폐아이템Id));
        }

        var flow = new M3Flow(M3.Space1);
        foreach (var (shopType, group, label, currency아이템Id) in topLevelFilters)
        {
            var count = Get상인TopLevelFilterCount(shopType, group);
            if (count == 0)
            {
                continue;
            }

            if (Draw상인FilterButton(ref flow, $"vendorTopLevel_{shopType}_{group}", label,
                    currency아이템Id != 0 ? Get상인화폐IconId(currency아이템Id) : (ushort)0,
                    Is상인TopLevelFilterSelected(shopType, group), $"{label}\n{count:N0} items"))
            {
                Select상인TopLevelFilter(shopType, group);
            }
        }
    }

    private void Draw상인길FilterButtons()
    {
        var gilCounts = Get길Counts();
        var flow = new M3Flow(M3.Space1);
        foreach (var (filter, label) in 길Filters)
        {
            gilCounts.TryGetValue(filter, out var count);
            var isSelected = _vendor길Filter == filter;
            if (Draw상인FilterButton(ref flow, $"vendor길_{filter}", label, Get상인길FilterIconId(filter), isSelected, $"{label}\n{count:N0} items")
             && !isSelected)
            {
                _vendor길Filter = filter;
                _vendorSelected화폐아이템Id = null;
                _vendorFilterDirty = true;
            }
        }
    }

    private List<(uint 화폐아이템Id, string Label, int Count)> GetSpecific화폐Filters()
    {
        var filters = new List<(uint 화폐아이템Id, string Label, int Count)>();
        var filterIndexes = new Dictionary<uint, int>();
        foreach (var entry in Get상인BaseEntries())
        {
            if (filterIndexes.TryGetValue(entry.화폐아이템Id, out var filterIndex))
            {
                var filter = filters[filterIndex];
                filters[filterIndex] = (filter.화폐아이템Id, filter.Label, filter.Count + 1);
            }
            else
            {
                filterIndexes.Add(entry.화폐아이템Id, filters.Count);
                filters.Add((entry.화폐아이템Id, Get상인화폐이름(entry.화폐아이템Id, entry.화폐이름), 1));
            }
        }

        filters.Stable정렬(static (lhs, rhs) => StringComparer.OrdinalIgnoreCase.Compare(lhs.Label, rhs.Label));
        return filters;
    }

    private void Draw상인Specific화폐Buttons()
    {
        var currencyFilters = GetSpecific화폐Filters();
        if (currencyFilters.Count <= 1)
        {
            return;
        }

        var flow = new M3Flow(M3.Space1);
        var is전체Selected = _vendorSelected화폐아이템Id == null;
        if (Draw상인FilterButton(ref flow, "vendor화폐_all", "전체", 0, is전체Selected, "전체 currencies") && !is전체Selected)
        {
            _vendorSelected화폐아이템Id = null;
            _vendorFilterDirty = true;
        }

        foreach (var (currency아이템Id, label, count) in currencyFilters)
        {
            if (Draw상인FilterButton(ref flow, $"vendor화폐_{currency아이템Id}", label, Get상인화폐IconId(currency아이템Id),
                    _vendorSelected화폐아이템Id == currency아이템Id, $"{label}\n{count:N0} items")
             && _vendorSelected화폐아이템Id != currency아이템Id)
            {
                _vendorSelected화폐아이템Id = currency아이템Id;
                _vendorFilterDirty = true;
            }
        }
    }

    private void Draw상인Sidebar()
    {
        M3Widgets.SectionLabel("화폐");
        Draw상인TopLevel화폐Filters();

        if (_vendorCategory == 상인ShopType.길Shop)
        {
            M3Widgets.SectionLabel("획득처");
            Draw상인길FilterButtons();
        }
        else if (GetSpecific화폐Filters().Count > 1)
        {
            M3Widgets.SectionLabel("특정 화폐");
            Draw상인Specific화폐Buttons();
        }
    }

    private IEnumerable<상인ShopEntry> Get상인BaseEntries()
    {
        switch (_vendorCategory)
        {
            case 상인ShopType.길Shop:
                {
                    var gilFilter = _vendor길Filter;
                    foreach (var entry in 상인ShopResolver.길ShopEntries)
                    {
                        if (Matches길Filter(entry, gilFilter))
                        {
                            yield return entry;
                        }
                    }

                    break;
                }
            case 상인ShopType.GrandCompanySeals:
                foreach (var entry in 상인ShopResolver.GcShopEntries)
                {
                    if (상인ShopResolver.MatchesCurrentGrandCompany(entry))
                    {
                        yield return entry;
                    }
                }

                break;
            case 상인ShopType.Special화폐:
                foreach (var entry in 상인ShopResolver.SpecialShopEntries)
                {
                    if (_vendorSelectedGroup == null || entry.Group == _vendorSelectedGroup)
                    {
                        yield return entry;
                    }
                }

                break;
        }
    }

    private string Get상인정렬Label()
        => _vendor정렬Column switch
        {
            상인정렬Column.이름 => "이름",
            상인정렬Column.가격 => "가격",
            상인정렬Column.화폐 => "화폐",
            상인정렬Column.상인 => "상인",
            상인정렬Column.위치 => "위치",
            _ => "정렬",
        };

    private string Get상인정렬상인이름(상인DisplayRow row)
        => GetSelected상인Option(row)?.Npc.이름
        ?? row.Fallback상인이름;

    private string Get상인정렬Zone이름(상인DisplayRow row)
        => GetSelected상인Option(row)?.Zone이름 ?? "알 수 없음";

    private readonly record struct 상인정렬Key(상인DisplayRow Row, string Text, int 위치Missing, int 기타Territory, int Index);

    private static int Compare상인정렬Keys(상인정렬Key lhs, 상인정렬Key rhs, 상인정렬Column column, bool descending)
    {
        var (first, second) = descending ? (rhs, lhs) : (lhs, rhs);
        int order;
        switch (column)
        {
            case 상인정렬Column.가격:
                order = first.Row.Entry.가격.CompareTo(second.Row.Entry.가격);
                if (order == 0)
                {
                    order = StringComparer.OrdinalIgnoreCase.Compare(lhs.Row.Entry.아이템이름, rhs.Row.Entry.아이템이름);
                }

                break;
            case 상인정렬Column.화폐:
                order = StringComparer.OrdinalIgnoreCase.Compare(first.Text, second.Text);
                if (order == 0)
                {
                    order = lhs.Row.Entry.가격.CompareTo(rhs.Row.Entry.가격);
                }

                if (order == 0)
                {
                    order = StringComparer.OrdinalIgnoreCase.Compare(lhs.Row.Entry.아이템이름, rhs.Row.Entry.아이템이름);
                }

                break;
            case 상인정렬Column.상인:
                order = StringComparer.OrdinalIgnoreCase.Compare(first.Text, second.Text);
                if (order == 0)
                {
                    order = StringComparer.OrdinalIgnoreCase.Compare(lhs.Row.Entry.아이템이름, rhs.Row.Entry.아이템이름);
                }

                break;
            case 상인정렬Column.위치:
                order = lhs.위치Missing.CompareTo(rhs.위치Missing);
                if (order == 0)
                {
                    order = first.기타Territory.CompareTo(second.기타Territory);
                }

                if (order == 0)
                {
                    order = StringComparer.OrdinalIgnoreCase.Compare(first.Text, second.Text);
                }

                if (order == 0)
                {
                    order = StringComparer.OrdinalIgnoreCase.Compare(lhs.Row.Entry.아이템이름, rhs.Row.Entry.아이템이름);
                }

                break;
            default:
                order = StringComparer.OrdinalIgnoreCase.Compare(first.Row.Entry.아이템이름, second.Row.Entry.아이템이름);
                if (order == 0)
                {
                    order = lhs.Row.Entry.가격.CompareTo(rhs.Row.Entry.가격);
                }

                break;
        }

        return order != 0 ? order : lhs.Index.CompareTo(rhs.Index);
    }

    private void 정렬상인DisplayRows(List<상인DisplayRow> rows)
    {
        if (rows.Count <= 1)
        {
            return;
        }

        var column = _vendor정렬Column;
        var descending = _vendor정렬Direction != 상인정렬Direction.Ascending;
        var currentTerritory = Dalamud.ClientState.TerritoryType;
        var keyedRows = new List<상인정렬Key>(rows.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var option = column is 상인정렬Column.상인 or 상인정렬Column.위치 ? GetSelected상인Option(row) : null;
            var text = column switch
            {
                상인정렬Column.화폐 => Get상인화폐이름(row.Entry.화폐아이템Id, row.Entry.화폐이름),
                상인정렬Column.상인 => option?.Npc.이름 ?? row.Fallback상인이름,
                상인정렬Column.위치 => option?.Zone이름 ?? "알 수 없음",
                _ => string.Empty,
            };
            keyedRows.Add(new 상인정렬Key(row, text, option?.위치 == null ? 1 : 0, option?.위치?.TerritoryId == currentTerritory ? 0 : 1, i));
        }

        keyedRows.정렬((lhs, rhs) => Compare상인정렬Keys(lhs, rhs, column, descending));
        for (var i = 0; i < keyedRows.Count; i++)
        {
            rows[i] = keyedRows[i].Row;
        }
    }

    private void Draw상인정렬Control()
    {
        var label = Get상인정렬Label();
        if (M3Widgets.Button("##vendor정렬Btn", label, M3ButtonStyle.Text, FontAwesomeIcon.정렬, tooltip: "정렬 by"))
        {
            M3Menu.Open("##vendor정렬Menu");
        }

        ImGui.SameLine(0, M3.Space1);
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (M3Widgets.ButtonHeight - M3Widgets.IconButtonSize) * 0.5f);
        var ascending = _vendor정렬Direction == 상인정렬Direction.Ascending;
        if (M3Widgets.IconButton("##vendor정렬Direction", ascending ? FontAwesomeIcon.ArrowUp : FontAwesomeIcon.ArrowDown,
                ascending ? "오름차순, 클릭하면 내림차순" : "내림차순, 클릭하면 오름차순"))
        {
            _vendor정렬Direction = ascending ? 상인정렬Direction.Descending : 상인정렬Direction.Ascending;
            _vendorFilterDirty = true;
        }

        using var menu = M3Menu.Begin("##vendor정렬Menu");
        if (!menu.IsOpen)
        {
            return;
        }

        foreach (var sortColumn in Enum.GetValues<상인정렬Column>())
        {
            if (M3Menu.아이템($"##vendor정렬{sortColumn}", sortColumn.ToString(), selected: _vendor정렬Column == sortColumn))
            {
                _vendor정렬Column = sortColumn;
                _vendorFilterDirty = true;
            }
        }
    }

    private float Get상인정렬ControlWidth()
        => M3Widgets.ButtonWidth(FontAwesomeIcon.정렬, Get상인정렬Label()) + M3.Space1 + M3Widgets.IconButtonSize;

    private void Draw상인가격Cell(상인DisplayRow row, float iconSize, float rowHeight)
    {
        var line = new Ui.Row(rowHeight);
        if (row.화폐IconId != 0)
        {
            line.Place(iconSize);
            M3Widgets.GameIcon(row.화폐IconId, iconSize);
            line.Next(rowHeight, M3.Space1);
        }

        Ui.RowText(row.가격Text, rowHeight);
        M3Tooltip.Hovered(Get상인화폐이름(row.Entry.화폐아이템Id, row.Entry.화폐이름));
    }

    private void Draw상인아이템Table()
    {
        var locationCacheReady = 상인Npc위치Cache.IsInitialized;
        if (_vendorDisplayBuiltWithResolved위치s != locationCacheReady)
        {
            GatherBuddy.Log.Debug($"[VulcanWindow] Rebuilding vendor display after location cache state change ({_vendorDisplayBuiltWithResolved위치s} -> {locationCacheReady})");
        }

        if (_vendorFilterDirty || _vendorDisplayBuiltWithResolved위치s != locationCacheReady)
        {
            Rebuild상인Display();
        }

        if (DrawSearchInputWithInlineClear("##vendorSearch", "아이템 검색", ref _vendorSearch, 256))
        {
            _vendorFilterDirty = true;
        }

        ImGui.Dummy(new Vector2(0, M3.Space1));
        var buyListManager = GatherBuddy.상인BuyListManager;
        var purchaseManager = GatherBuddy.상인PurchaseManager;
        if (M3Widgets.Button("##openBuyList", "구매 목록 열기", M3ButtonStyle.Tonal, FontAwesomeIcon.ShoppingCart))
        {
            상인BuyListManager.OpenWindow();
        }

        ImGui.SameLine(0, M3.Space2);
        Ui.CenterInRow(M3Widgets.ButtonHeight, ImGui.GetFrameHeight());
        M3Badge.Draw(상인BuyListManager.Entries.Count == 1 ? $"{상인BuyListManager.ActiveList이름}: 1 item" : $"{상인BuyListManager.ActiveList이름}: {상인BuyListManager.Entries.Count} items",
            M3.Scheme.Tertiary, "현재 활성화된 상인 구매 목록");

        if (!string.IsNullOrWhiteSpace(buyListManager.StatusText))
        {
            M3Text.Draw($"Buy list: {buyListManager.StatusText}", M3TextStyle.Warning, true);
        }

        if (purchaseManager.IsRunning)
        {
            M3Text.Draw(purchaseManager.StatusText, M3TextStyle.Info, true);
        }

        if (!상인AutomationRequirements.IsAvailable)
        {
            M3Widgets.Banner("##vendorAutomation", 상인AutomationRequirements.UnavailableStatusText, M3Severity.Warning, FontAwesomeIcon.Robot,
                tooltip: 상인AutomationRequirements.UnavailableHelpText);
            M3Widgets.PluginPill("##vendorPlugins", Required상인AutomationPlugins, any: true);
            M3Text.Draw(상인AutomationRequirements.UnavailableHelpText, M3TextStyle.Muted, true);
        }

        if (_vendorCategory == 상인ShopType.GrandCompanySeals && GetCurrentGrandCompanyEntryCount() == 0)
        {
            M3Widgets.LinearProgressIndeterminate(new Vector2(ImGui.GetContentRegionAvail().X, 4f * M3.Scale));
            M3Text.Draw("총사령부 인장 데이터 불러오는 중...", M3TextStyle.Muted);
            return;
        }

        ImGui.Dummy(new Vector2(0, M3.Space1));
        var overflow = _vendorDisplay.Count > 500;
        Ui.RowText(overflow ? $"{_vendorDisplay.Count}개 중 500개 표시 중입니다. 검색 조건을 좁혀 보세요." : $"검색 결과 {_vendorDisplay.Count}개", M3Widgets.ButtonHeight,
            M3TextStyle.Muted);
        ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetWindowContentRegionMax().X - Get상인정렬ControlWidth()));
        Draw상인정렬Control();

        var showAutomationControls = _vendorCategory is 상인ShopType.길Shop or 상인ShopType.Special화폐 or 상인ShopType.GrandCompanySeals;
        var quantityWidth = showAutomationControls ? Get상인수량InputWidth() : 0f;
        string[] headers = showAutomationControls
            ? ["아이템", "가격", "수량", "상인", "위치", "##flag", "##list", "##go"]
            : ["아이템", "가격", "상인", "위치", "##flag", "##go"];
        using var style = M3Table.PushStyle();
        using var table = ImRaii.Table("##vendorTable", headers.Length,
            ImGuiTableFlags.BordersOuterH | ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.PadOuterX,
            new Vector2(-1, -1));
        if (!table)
        {
            return;
        }

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("아이템", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("가격", ImGuiTableColumnFlags.WidthFixed, VulcanUiScaling.Scaled(110f));
        if (showAutomationControls)
        {
            ImGui.TableSetupColumn("수량", ImGuiTableColumnFlags.WidthFixed);
        }

        ImGui.TableSetupColumn("상인", ImGuiTableColumnFlags.WidthFixed, VulcanUiScaling.Scaled(180f));
        ImGui.TableSetupColumn("위치", ImGuiTableColumnFlags.WidthFixed, VulcanUiScaling.Scaled(170f));
        ImGui.TableSetupColumn("##flag", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight());
        if (showAutomationControls)
        {
            ImGui.TableSetupColumn("##list", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight());
        }

        ImGui.TableSetupColumn("##go", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight());
        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        foreach (var header in headers)
        {
            ImGui.TableNextColumn();
            if (!header.StartsWith("##"))
            {
                M3Table.Header(header, center: false);
            }
        }

        var iconSize = VulcanUiScaling.Scaled(20f);
        var limit = overflow ? 500 : _vendorDisplay.Count;
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(limit);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                Draw상인TableRow(_vendorDisplay[i], showAutomationControls, iconSize, quantityWidth);
            }
        }

        clipper.End();
        clipper.Destroy();

        if (limit == 0 && showAutomationControls)
        {
            using var pad = ImRaii.PushStyle(ImGuiStyleVar.CellPadding, new Vector2(ImGui.GetStyle().CellPadding.X, 0f));
            ImGui.TableNextRow();
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0, 0);
            ImGui.TableSetColumnIndex(2);
            ImGui.Dummy(new Vector2(quantityWidth, 0f));
        }
    }

    private void Draw상인TableRow(상인DisplayRow row, bool show길Controls, float iconSize, float quantityWidth)
    {
        var entry = row.Entry;
        var selectedNpc = GetSelected상인Option(row);

        var rowHeight = M3Widgets.NumberFieldHeight;
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        var line = new Ui.Row(rowHeight);
        line.Place(iconSize);
        if (row.Icon.TryGetWrap(out var wrap, out _))
        {
            Ui.HoverIcon(wrap, new Vector2(iconSize));
        }
        else
        {
            ImGui.Dummy(new Vector2(iconSize));
        }

        line.Next(rowHeight, M3.Space1);
        Ui.RowText(entry.아이템이름, rowHeight);

        ImGui.TableNextColumn();
        Draw상인가격Cell(row, iconSize, rowHeight);
        if (show길Controls)
        {
            ImGui.TableNextColumn();
            Draw상인수량Cell(row, quantityWidth);
        }

        ImGui.TableNextColumn();
        Draw상인NpcCell(row, selectedNpc, rowHeight);

        ImGui.TableNextColumn();
        Draw상인ZoneCell(selectedNpc, rowHeight);

        ImGui.TableNextColumn();
        Ui.CenterInRow(rowHeight, ImGui.GetFrameHeight());
        Draw상인MapMarkerButton(row, selectedNpc);
        if (show길Controls)
        {
            ImGui.TableNextColumn();
            Ui.CenterInRow(rowHeight, ImGui.GetFrameHeight());
            Draw상인AddToListButton(row, selectedNpc);
        }

        ImGui.TableNextColumn();
        Ui.CenterInRow(rowHeight, ImGui.GetFrameHeight());
        Draw상인GoButton(row, selectedNpc);
    }

    private void Draw상인수량Cell(상인DisplayRow row, float quantityWidth)
    {
        var quantity = Get상인Purchase수량(row.Entry);
        using var id = ImRaii.PushId(row.IdSuffix);
        var prevActiveId = ImGuiP.GetActiveID();
        if (M3Widgets.NumberField("##vendorQty", ref quantity, quantityWidth, 1, 1, 99999))
        {
            Set상인Purchase수량(row.Entry, quantity);
        }

        Ui.TrackActiveInput(ref _active상인수량InputId, prevActiveId);
    }

    private static void Draw상인NpcCell(상인DisplayRow row, 상인DisplayNpcOption? selectedNpc, float rowHeight)
    {
        if (row.NpcOptions.Count == 0)
        {
            Ui.RowText(row.Fallback상인이름, rowHeight, M3TextStyle.Faint);
            return;
        }

        if (row.NpcOptions.Count == 1)
        {
            Ui.RowText(row.NpcOptions[0].Npc.이름, rowHeight);
            return;
        }

        Ui.CenterInRow(rowHeight, M3Widgets.ComboHeight);
        var options = row.NpcOptions;
        var index = selectedNpc == null ? 0 : options.IndexOf(o => 상인PreferenceHelper.Matches상인(o.Npc, selectedNpc.Npc));
        if (M3Widgets.Combo($"##vnpc_{row.IdSuffix}", ref index, options.Count, i => Get상인NpcDisplayLabel(row, options[i]),
                ImGui.GetContentRegionAvail().X, tooltip: $"{options.Count} vendors sell this. Pick the one to use."))
        {
            Set상인NpcPref(row.Entry, options[index].Npc);
        }
    }

    private static void Draw상인AddToListMenu(상인ShopEntry entry, 상인Npc vendor, uint target수량)
    {
        var buyListManager = GatherBuddy.상인BuyListManager;
        if (buyListManager == null)
        {
            return;
        }

        M3Menu.Heading(entry.아이템이름);
        if (M3Menu.아이템("##newList", "새 구매 목록...", FontAwesomeIcon.Plus))
        {
            var vendorBuyListWindow = GatherBuddy.상인BuyListWindow;
            if (vendorBuyListWindow == null)
            {
                GatherBuddy.Log.Warning($"[VulcanWindow] Unable to open Create 상인 List popup for {entry.아이템이름}: vendor buy list window unavailable.");
            }
            else if (!vendorBuyListWindow.OpenCreateListPopup(entry, vendor, target수량))
            {
                GatherBuddy.Log.Debug($"[VulcanWindow] Unable to create a new vendor buy list for {entry.아이템이름} with target {target수량:N0}.");
            }
        }

        using var sub = M3Menu.BeginSub("##existing", "구매 목록에 추가", FontAwesomeIcon.ListUl, 상인BuyListManager.Lists.Count > 0);
        if (!sub.IsOpen)
        {
            return;
        }

        var index = 0;
        foreach (var list in 상인BuyListManager.GetListsByCreation(true))
        {
            if (M3Menu.아이템($"##buyList{index++}", list.이름)
             && !buyListManager.TryAddTarget(list.Id, entry, vendor, target수량, selectList: true, openWindow: true, announce: true))
            {
                GatherBuddy.Log.Debug($"[VulcanWindow] Unable to add {entry.아이템이름} to vendor list '{list.이름}' with target {target수량:N0}.");
            }
        }
    }

    private void Draw상인AddToListButton(상인DisplayRow row, 상인DisplayNpcOption? selectedNpc)
    {
        if (selectedNpc == null)
        {
            Draw상인IconButton($"vendor_add_disabled_{row.IdSuffix}", FontAwesomeIcon.Plus, 상인BuyListButtonColor, "No vendor available for the buy list", true);
            return;
        }

        if (!상인PurchaseManager.IsPurchaseSupported(row.Entry, selectedNpc.Npc))
        {
            Draw상인IconButton($"vendor_add_disabled_{row.IdSuffix}", FontAwesomeIcon.Plus, 상인BuyListButtonColor,
                "Automation is not available for the selected vendor route", true);
            return;
        }

        var buyListManager = GatherBuddy.상인BuyListManager;
        if (buyListManager == null)
        {
            Draw상인IconButton($"vendor_add_disabled_{row.IdSuffix}", FontAwesomeIcon.Plus, 상인BuyListButtonColor, "상인 buy list manager unavailable", true);
            return;
        }

        var target수량 = (uint)System.Math.Max(1, Get상인Purchase수량(row.Entry));
        if (Draw상인IconButton($"vendor_add_{row.IdSuffix}", FontAwesomeIcon.Plus, 상인BuyListButtonColor,
                "Add to the active buy list. Right-click for more options.")
         && !buyListManager.TryAddTarget(row.Entry, selectedNpc.Npc, target수량, openWindow: false, announce: false))
        {
            GatherBuddy.Log.Debug($"[VulcanWindow] Unable to add {row.Entry.아이템이름} to active vendor list '{상인BuyListManager.ActiveList이름}' with target {target수량:N0}.");
        }

        using var menu = M3Menu.BeginContext($"##vendorAddToListPopup_{row.IdSuffix}");
        if (menu.IsOpen)
        {
            Draw상인AddToListMenu(row.Entry, selectedNpc.Npc, target수량);
        }
    }

    private void Draw상인GoButton(상인DisplayRow row, 상인DisplayNpcOption? selectedNpc)
    {
        var location = selectedNpc?.위치;
        if (selectedNpc == null || location == null)
        {
            Draw상인IconButton($"vendor_go_disabled_{row.IdSuffix}", FontAwesomeIcon.ShoppingCart, 상인AutomationButtonColor, "위치 정보가 없습니다.", true);
            return;
        }

        var entry = row.Entry;
        var canPurchaseHere = 상인PurchaseManager.IsPurchaseSupported(entry, selectedNpc.Npc);
        if (canPurchaseHere && !상인AutomationRequirements.IsAvailable)
        {
            Draw상인IconButton($"vendor_go_disabled_{row.IdSuffix}", FontAwesomeIcon.ShoppingCart, 상인AutomationButtonColor,
                상인AutomationRequirements.UnavailableHelpText, true);
            return;
        }

        var requested수량 = canPurchaseHere ? Get상인Purchase수량(entry) : 1;
        var navigator = GatherBuddy.상인Navigator;
        var purchaseManager = GatherBuddy.상인PurchaseManager;
        var isPurchaseActive = purchaseManager.IsRunningFor(entry, selectedNpc.Npc);
        var isActive = isPurchaseActive || navigator.IsActive && navigator.CurrentTarget?.NpcId == selectedNpc.Npc.NpcId;
        if (isActive)
        {
            if (!Draw상인IconButton($"vendor_go_active_{row.IdSuffix}", FontAwesomeIcon.Stop, M3.Scheme.Warning, isPurchaseActive
                    ? $"{purchaseManager.StatusText}. Click to cancel."
                    : $"Going to {selectedNpc.Npc.이름}. Click to cancel."))
            {
                return;
            }

            if (isPurchaseActive)
            {
                purchaseManager.Stop();
            }
            else
            {
                navigator.Stop();
            }

            return;
        }

        if (!Draw상인IconButton($"vendor_go_{row.IdSuffix}", FontAwesomeIcon.ShoppingCart, 상인AutomationButtonColor, canPurchaseHere
                ? $"Go to {selectedNpc.Npc.이름} and buy {requested수량:N0}× {entry.아이템이름}"
                : $"Go to {selectedNpc.Npc.이름}"))
        {
            return;
        }

        if (canPurchaseHere)
        {
            purchaseManager.StartPurchase(entry, selectedNpc.Npc, location, (uint)requested수량);
        }
        else
        {
            navigator.StartNavigation(location);
        }
    }

    private void Rebuild상인Display()
    {
        _vendorFilterDirty = false;
        var locationCacheReady = 상인Npc위치Cache.IsInitialized;
        var selected화폐아이템Id = _vendorSelected화폐아이템Id;
        var search = string.IsNullOrWhiteSpace(_vendorSearch) ? null : _vendorSearch;
        var display = new List<상인DisplayRow>();
        foreach (var entry in Get상인BaseEntries())
        {
            if (selected화폐아이템Id.HasValue && entry.화폐아이템Id != selected화폐아이템Id.Value
             || search != null && !entry.아이템이름.Contains(search, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            display.Add(Build상인DisplayRow(entry, locationCacheReady));
        }

        _vendorDisplay = display;
        정렬상인DisplayRows(_vendorDisplay);
        _vendorDisplayBuiltWithResolved위치s = locationCacheReady;
        _vendorDisplayShopRevision = 상인ShopResolver.Revision;
        _vendorDisplay위치Revision = 상인Npc위치Cache.Revision;
    }

    private void Invalidate상인DisplayForCacheRevisions()
    {
        if (_vendorDisplayShopRevision != 상인ShopResolver.Revision)
        {
            _vendorGroupCounts = null;
            _vendor길Counts = null;
            _vendorFilterDirty = true;
        }

        if (_vendorDisplay위치Revision != 상인Npc위치Cache.Revision)
        {
            _vendorFilterDirty = true;
        }
    }
}
