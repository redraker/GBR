using System;
using System.Collections.Generic;
using System.IO;

namespace GatherBuddy.Vulcan.Vendors;

public sealed partial class VendorBuyListManager
{
    public readonly record struct TeamCraftImportResult(VendorBuyListDefinition? List, string? Error, string? Warning);
    private readonly record struct TeamCraftVendorImportLine(string ItemName, uint Quantity);

    public TeamCraftImportResult ImportTeamCraftList(string text, Guid? destinationListId = null, string? newListName = null)
    {
        if (IsBusy)
        {
            GatherBuddy.Log.Debug("[VendorBuyListManager] Ignoring TeamCraft vendor import because the manager is busy.");
            return new TeamCraftImportResult(null, "구매 작업이 실행 중일 때는 상인 구매 목록을 수정할 수 없습니다.", null);
        }

        EnsureVendorCachesAvailable();
        if (!VendorShopResolver.IsInitialized)
        {
            GatherBuddy.Log.Debug("[VendorBuyListManager] TeamCraft vendor import requested before vendor data finished loading.");
            return new TeamCraftImportResult(null, "상인 데이터를 불러오는 중입니다.", null);
        }

        VendorBuyListDefinition? destinationList = null;
        if (destinationListId.HasValue)
        {
            destinationList = GetList(destinationListId.Value);
            if (destinationList == null)
            {
                GatherBuddy.Log.Debug($@"[VendorBuyListManager] TeamCraft vendor import requested for missing vendor list {destinationListId.Value}.");
                return new TeamCraftImportResult(null, "선택한 상인 구매 목록이 더 이상 존재하지 않습니다.", null);
            }

            GatherBuddy.Log.Debug($@"[VendorBuyListManager] TeamCraft vendor import will update existing vendor list '{destinationList.Name}'.");
        }

        var parsedLines = ParseTeamCraftVendorImport(text);
        if (parsedLines.Count == 0)
        {
            GatherBuddy.Log.Debug("[VendorBuyListManager] TeamCraft vendor import contained no parsable vendor lines.");
            return new TeamCraftImportResult(null, "붙여 넣은 내용에서 TeamCraft 상인 아이템을 찾을 수 없습니다.", null);
        }

        var resolvedEntries = new List<(VendorShopEntry Entry, VendorNpc Vendor, uint TargetQuantity)>();
        var unresolvedItems = new List<string>();
        foreach (var line in parsedLines)
        {
            if (!TryResolveTeamCraftImportEntry(line.ItemName, out var entry, out var vendor))
            {
                unresolvedItems.Add(line.ItemName);
                GatherBuddy.Log.Debug($"[VendorBuyListManager] TeamCraft vendor import could not resolve '{line.ItemName}' to a supported vendor route.");
                continue;
            }

            var targetQuantity = line.Quantity;
            resolvedEntries.Add((entry, vendor, targetQuantity));
            GatherBuddy.Log.Debug(
                $"[VendorBuyListManager] TeamCraft vendor import resolved {line.Quantity:N0}x {line.ItemName} to {DescribeShopType(entry.ShopType)} vendor '{vendor.Name}' with target {targetQuantity:N0}.");
        }

        if (resolvedEntries.Count == 0)
        {
            var errorMessage = unresolvedItems.Count == 1
                ? $"상인 데이터에서 '{unresolvedItems[0]}'을(를) 찾을 수 없습니다."
                : $"붙여 넣은 아이템 {unresolvedItems.Count:N0}개를 상인 데이터에서 찾을 수 없습니다.";
            GatherBuddy.Log.Debug($"[VendorBuyListManager] TeamCraft vendor import failed: {errorMessage}");
            return new TeamCraftImportResult(null, errorMessage, null);
        }

        var createdList = false;
        var list = destinationList;
        if (list == null)
        {
            var listName = string.IsNullOrWhiteSpace(newListName)
                ? "TeamCraft에서 가져옴"
                : newListName.Trim();
            list = CreateList(listName, false);
            createdList = true;
            GatherBuddy.Log.Debug($@"[VendorBuyListManager] TeamCraft vendor import created destination list '{list.Name}'.");
        }
        var importedEntryCount = 0;
        foreach (var (Entry, Vendor, TargetQuantity) in resolvedEntries)
        {
            if (!TrySetResolvedTarget(list, Entry, Vendor, TargetQuantity))
            {
                unresolvedItems.Add(Entry.ItemName);
                GatherBuddy.Log.Debug(
                    $"[VendorBuyListManager] TeamCraft vendor import failed to add {Entry.ItemName} to '{list.Name}' after it was resolved.");
                continue;
            }

            importedEntryCount++;
        }

        if (importedEntryCount == 0)
        {
            if (createdList)
            {
                GatherBuddy.Config.VendorBuyLists.Remove(list);
                GatherBuddy.Config.Save();
            }
            GatherBuddy.Log.Debug("[VendorBuyListManager] TeamCraft vendor import produced no importable entries after resolution.");
            return new TeamCraftImportResult(null, "붙여 넣은 아이템을 구매할 수 있는 상인 경로가 없습니다.", null);
        }

        GatherBuddy.Config.ActiveVendorBuyListId = list.Id;
        GatherBuddy.Config.Save();

        var warning = BuildTeamCraftImportWarning(unresolvedItems);
        _statusText = warning == null
            ? $"TeamCraft 상인 아이템 {importedEntryCount:N0}개를 '{list.Name}'에 가져왔습니다."
            : $"TeamCraft 상인 아이템 {importedEntryCount:N0}개를 '{list.Name}'에 가져왔습니다. {warning}";
        GatherBuddy.Log.Information($"[VendorBuyListManager] {_statusText}");
        return new TeamCraftImportResult(list, null, warning);
    }

    private static List<TeamCraftVendorImportLine> ParseTeamCraftVendorImport(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var vendorLines = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        var otherLines = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        using var reader = new StringReader(text);
        var sawVendorSection = false;
        var inVendorSection = true;
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            var trimmedLine = line.Trim();
            if (trimmedLine.Length == 0)
            {
                continue;
            }

            if (TryGetTeamCraftSectionHeader(trimmedLine, out var sectionHeader))
            {
                inVendorSection = sectionHeader.Equals("Vendor", StringComparison.OrdinalIgnoreCase)
                    || sectionHeader.Equals("Vendors", StringComparison.OrdinalIgnoreCase);
                sawVendorSection |= inVendorSection;
                continue;
            }

            if (!TryParseTeamCraftVendorImportLine(trimmedLine, out var itemName, out var quantity))
            {
                continue;
            }

            var target = inVendorSection ? vendorLines : otherLines;
            if (target.TryGetValue(itemName, out var existingQuantity))
            {
                target[itemName] = SaturatingAdd(existingQuantity, quantity);
            }
            else
            {
                target[itemName] = quantity;
            }
        }

        var parsedLines = sawVendorSection || vendorLines.Count > 0 ? vendorLines : otherLines;
        var importLines = new List<TeamCraftVendorImportLine>(parsedLines.Count);
        foreach (var (name, total) in parsedLines)
        {
            importLines.Add(new TeamCraftVendorImportLine(name, total));
        }

        importLines.Sort(static (lhs, rhs) => StringComparer.OrdinalIgnoreCase.Compare(lhs.ItemName, rhs.ItemName));
        return importLines;
    }

    private static bool TryGetTeamCraftSectionHeader(string line, out string header)
    {
        header = string.Empty;
        var separatorIndex = line.LastIndexOf(':');
        if (separatorIndex < 0 || separatorIndex != line.Length - 1)
        {
            return false;
        }

        header = line[..separatorIndex].Trim();
        return header.Length > 0;
    }

    private static bool TryParseTeamCraftVendorImportLine(string line, out string itemName, out uint quantity)
    {
        itemName = string.Empty;
        quantity = 0;

        var quantitySeparatorIndex = line.IndexOf('x');
        if (quantitySeparatorIndex <= 0)
        {
            return false;
        }

        if (!uint.TryParse(line[..quantitySeparatorIndex].Trim(), out quantity) || quantity == 0)
        {
            return false;
        }

        itemName = line[(quantitySeparatorIndex + 1)..].Trim();
        return itemName.Length > 0;
    }

    private static bool TryResolveTeamCraftImportEntry(string itemName, out VendorShopEntry entry, out VendorNpc vendor)
    {
        foreach (var candidate in GetTeamCraftImportCandidates(itemName))
        {
            var supportedVendors = VendorDevExclusions.GetSelectableNpcs(
                GetPurchasableNpcs(candidate),
                "resolving a TeamCraft vendor import item",
                itemName);
            if (supportedVendors.Count == 0)
            {
                continue;
            }

            var preferredVendor = VendorPreferenceHelper.ResolvePreferredNpc(candidate, supportedVendors);
            if (preferredVendor == null)
            {
                continue;
            }

            entry = candidate;
            vendor = preferredVendor;
            return true;
        }

        entry = null!;
        vendor = null!;
        return false;
    }

    private static List<VendorShopEntry> GetTeamCraftImportCandidates(string itemName)
    {
        var candidates = new List<VendorShopEntry>();
        foreach (var entry in VendorShopResolver.GilShopEntries)
        {
            if (entry.ItemName.Equals(itemName, StringComparison.OrdinalIgnoreCase))
            {
                candidates.Add(entry);
            }
        }

        foreach (var entry in VendorShopResolver.GcShopEntries)
        {
            if (entry.ItemName.Equals(itemName, StringComparison.OrdinalIgnoreCase) && VendorShopResolver.MatchesCurrentGrandCompany(entry))
            {
                candidates.Add(entry);
            }
        }

        foreach (var entry in VendorShopResolver.SpecialShopEntries)
        {
            if (entry.ItemName.Equals(itemName, StringComparison.OrdinalIgnoreCase))
            {
                candidates.Add(entry);
            }
        }

        SortShopEntries(candidates, GetTeamCraftImportPriority);
        return candidates;
    }

    private static int GetTeamCraftImportPriority(VendorShopEntry entry)
        => entry.ShopType switch
        {
            VendorShopType.GilShop => 0,
            VendorShopType.GrandCompanySeals => 1,
            VendorShopType.SpecialCurrency => 2,
            _ => 3,
        };

    private static string? BuildTeamCraftImportWarning(IReadOnlyList<string> unresolvedItems)
    {
        if (unresolvedItems.Count == 0)
        {
            return null;
        }

        var seenItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var displayedItems = new List<string>(3);
        foreach (var unresolvedItem in unresolvedItems)
        {
            if (seenItems.Add(unresolvedItem) && displayedItems.Count < 3)
            {
                displayedItems.Add(unresolvedItem);
            }
        }

        var remainingCount = seenItems.Count - displayedItems.Count;
        var itemPreview = string.Join(", ", displayedItems);
        return remainingCount > 0
            ? $"Skipped {unresolvedItems.Count:N0} item(s): {itemPreview}, and {remainingCount:N0} more."
            : $"Skipped {unresolvedItems.Count:N0} item(s): {itemPreview}.";
    }
}
