using GatherBuddy.Plugin;

namespace GatherBuddy.Vulcan.Vendors;

internal static class VendorAutomationRequirements
{
    public const string AllaganItemSearchInternalName = "AllaganItemSearch";
    public const string UnavailableStatusText = "상인 자동화 기능을 사용하려면 Allagan Tools 또는 Allagan Item Search가 필요합니다.";
    public const string UnavailableHelpText = "상인 자동화 기능을 사용하려면 Allagan Tools 또는 Allagan Item Search를 불러오세요.";

    public static bool IsAvailable
        => AllaganTools.Enabled || IPCSubscriber.IsReady(AllaganItemSearchInternalName);
}
