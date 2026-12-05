using GatherBuddy.Plugin;

namespace GatherBuddy.AutoGather.Collectables;

internal static class CollectableTurnInRequirements
{
    public const string AllaganItemSearchInternalName = "AllaganItemSearch";
    public const string UnavailableStatusText = "소장품 납품 기능을 사용하려면 Allagan Tools 또는 Allagan Item Search가 필요합니다.";
    public const string UnavailableHelpText = "소장품 납품 기능을 사용하려면 Allagan Tools 또는 Allagan Item Search를 설치하고 활성화하세요.";

    public static bool IsAvailable
        => AllaganTools.Enabled || IPCSubscriber.IsReady(AllaganItemSearchInternalName);
}
