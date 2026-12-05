using Dalamud.Game.ClientState.Conditions;
using GatherBuddy.Plugin;
using System;

namespace GatherBuddy.Helpers;

public static class HomeNavigationHelper
{
    public static bool ShouldReturnHomeAfterCollectables()
        => GatherBuddy.Config.AutoGatherConfig.GoHomeWhenIdle;

    public static bool TryStartReturnHome(out string? error)
    {
        error = null;
        if (Dalamud.Conditions[ConditionFlag.BoundByDuty])
        {
            error = "임무 수행 중에는 귀환할 수 없습니다.";
            return false;
        }

        if (!Lifestream.Enabled)
        {
            error = "Lifestream을 사용할 수 없습니다.";
            return false;
        }

        if (Lifestream.IsBusy())
        {
            return false;
        }

        var command = GatherBuddy.Config.AutoGatherConfig.LifestreamCommand;
        if (string.IsNullOrWhiteSpace(command))
        {
            command = "auto";
        }

        if (command.Contains("/li ", StringComparison.OrdinalIgnoreCase))
        {
            command = command.Replace("/li ", string.Empty, StringComparison.OrdinalIgnoreCase);
        }

        Lifestream.ExecuteCommand(command);
        return true;
    }

    public static bool IsReturnComplete()
        => !Lifestream.Enabled || !Lifestream.IsBusy();
}
