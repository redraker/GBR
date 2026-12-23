using Dalamud.Plugin;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace GatherBuddy.Utility;

internal sealed record PluginToggleState(bool IsInstalled, bool IsLoaded, bool CanToggle, string? BlockedReason);

internal static class DalamudPluginToggleHelper
{
    private const BindingFlags AllFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    private sealed record PluginToggleContext(
        object LocalPlugin,
        Type LocalPluginType,
        Guid WorkingPluginId,
        bool IsLoaded,
        object? ApplicableProfile,
        string? BlockedReason);

    public static PluginToggleState GetPluginToggleState(string internalName)
    {
        try
        {
            if (!ReflectionHelpers.TryGetInstalledPluginEntry(internalName, out var localPlugin, false))
            {
                return new PluginToggleState(false, false, false, $"{internalName} 플러그인이 설치되어 있지 않습니다.");
            }

            var isLoaded = localPlugin.GetFoP("IsLoaded") is bool loaded && loaded;
            if (!TryBuildPluginToggleContext(localPlugin, internalName, out var context, out var failureReason))
            {
                return new PluginToggleState(true, isLoaded, false, failureReason ?? $"{internalName} 플러그인 상태를 확인할 수 없습니다.");
            }

            return new PluginToggleState(true, context.IsLoaded, context.BlockedReason == null, context.BlockedReason);
        }
        catch (Exception e)
        {
            GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] Failed to inspect toggle state for {internalName}: {e}");
            return new PluginToggleState(true, false, false, $"{internalName} 플러그인 상태를 확인할 수 없습니다.");
        }
    }

    public static bool TrySetPluginEnabled(string internalName, bool enable, out Task? operationTask, out string? failureReason)
    {
        operationTask = null;
        failureReason = null;

        try
        {
            if (!ReflectionHelpers.TryGetInstalledPluginEntry(internalName, out var localPlugin, true))
            {
                failureReason = $"{internalName} 플러그인이 설치되어 있지 않습니다.";
                return false;
            }

            if (!TryBuildPluginToggleContext(localPlugin, internalName, out var context, out failureReason))
            {
                return false;
            }

            GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] Plugin {internalName} loaded={context.IsLoaded}, requested={enable}, blocked={context.BlockedReason != null}.");

            if (context.BlockedReason != null)
            {
                failureReason = context.BlockedReason;
                GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] Refusing to toggle {internalName}: {failureReason}");
                return false;
            }

            if (context.IsLoaded == enable)
            {
                operationTask = Task.CompletedTask;
                return true;
            }

            if (context.ApplicableProfile == null)
            {
                failureReason = $"{internalName} 플러그인의 컬렉션 항목을 찾을 수 없습니다.";
                GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] {failureReason}");
                return false;
            }

            operationTask = enable
                ? EnablePluginAsync(context, internalName)
                : DisablePluginAsync(context, internalName);
            ReflectionHelpers.InvalidatePluginLoadedCache(internalName);
            return true;
        }
        catch (Exception e)
        {
            GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] Failed to {(enable ? "enable" : "disable")} {internalName}: {e}");
            failureReason = $"{internalName} 플러그인을 {(enable ? "활성화" : "비활성화")}하지 못했습니다.";
            operationTask = null;
            return false;
        }
    }

    private static async Task EnablePluginAsync(PluginToggleContext context, string internalName)
    {
        GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] Enabling {internalName} via profile-aware reflected toggle.");
        await InvokeProfileAddOrUpdateAsync(context.ApplicableProfile!, context.WorkingPluginId, internalName, true).ConfigureAwait(false);
        await InvokePluginLoadAsync(context.LocalPlugin, context.LocalPluginType, internalName).ConfigureAwait(false);
        ReflectionHelpers.InvalidatePluginLoadedCache(internalName);
        GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] Finished enabling {internalName}.");
    }

    private static async Task DisablePluginAsync(PluginToggleContext context, string internalName)
    {
        GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] Disabling {internalName} via profile-aware reflected toggle.");
        await InvokePluginUnloadAsync(context.LocalPlugin, context.LocalPluginType, internalName).ConfigureAwait(false);
        await InvokeProfileAddOrUpdateAsync(context.ApplicableProfile!, context.WorkingPluginId, internalName, false).ConfigureAwait(false);
        ReflectionHelpers.InvalidatePluginLoadedCache(internalName);
        GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] Finished disabling {internalName}.");
    }

    private static bool TryBuildPluginToggleContext(object localPlugin, string internalName, out PluginToggleContext context, out string? failureReason)
    {
        context = null!;
        failureReason = null;

        var pluginType = localPlugin.GetType();
        var isLoaded = localPlugin.GetFoP("IsLoaded") is bool loaded && loaded;
        if (localPlugin.GetFoP("EffectiveWorkingPluginId") is not Guid workingPluginId || workingPluginId == Guid.Empty)
        {
            failureReason = $"{internalName} 플러그인 ID를 확인할 수 없습니다.";
            GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] {failureReason}");
            return false;
        }

        var profileManager = ReflectionHelpers.GetDalamudService("Dalamud.Plugin.Internal.Profiles.ProfileManager");
        if (profileManager == null)
        {
            failureReason = "Dalamud 프로필 관리자를 찾을 수 없습니다.";
            GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] {failureReason}");
            return false;
        }

        if (profileManager.GetFoP("Profiles") is not IEnumerable profiles)
        {
            failureReason = "Dalamud 프로필 관리자에서 컬렉션 목록을 읽을 수 없습니다.";
            GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] {failureReason}");
            return false;
        }

        var matchingProfiles = new List<object>();
        foreach (var profile in profiles)
        {
            if (profile == null)
            {
                continue;
            }

            if (!TryProfileContainsPlugin(profile, workingPluginId, out var containsPlugin))
            {
                failureReason = "Dalamud 컬렉션 할당 상태를 확인할 수 없습니다.";
                GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] {failureReason}");
                return false;
            }

            if (containsPlugin)
            {
                matchingProfiles.Add(profile);
            }
        }

        var defaultProfile = profileManager.GetFoP("DefaultProfile");
        if (!TryInvokeBoolMethod(profileManager, "IsInDefaultProfile", [typeof(Guid)], [workingPluginId], out var isInDefaultProfile))
        {
            failureReason = "기본 컬렉션 상태를 확인할 수 없습니다.";
            GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] {failureReason}");
            return false;
        }

        object? applicableProfile = null;
        string? blockedReason = null;

        if (matchingProfiles.Count == 0)
        {
            applicableProfile = defaultProfile;
            GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] {internalName} was not declared in any collection; defaulting to the default collection.");
        }
        else if (isInDefaultProfile)
        {
            applicableProfile = defaultProfile;
        }
        else if (matchingProfiles.Count == 1)
        {
            applicableProfile = matchingProfiles[0];
        }
        else
        {
            blockedReason = $"{internalName} 플러그인이 여러 컬렉션에 지정되어 있습니다. 플러그인 설치 관리자에서 변경하세요.";
            GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] {blockedReason}");
        }

        if (blockedReason == null && applicableProfile == null)
        {
            failureReason = $"{internalName} 플러그인에 적용할 컬렉션을 찾을 수 없습니다.";
            GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] {failureReason}");
            return false;
        }

        if (blockedReason == null && applicableProfile != null)
        {
            var isDefaultProfileEntry = applicableProfile.GetFoP("IsDefaultProfile") is bool profileIsDefault && profileIsDefault;
            if (!isDefaultProfileEntry)
            {
                var profileName = applicableProfile.GetFoP<string>("Name") ?? "알 수 없음";
                var isProfileEnabled = applicableProfile.GetFoP("IsEnabled") is bool profileEnabled && profileEnabled;
                if (!isProfileEnabled)
                {
                    blockedReason = $"{internalName} 플러그인은 비활성화된 컬렉션 '{profileName}'에 속해 있습니다. 먼저 해당 컬렉션을 활성화하세요.";
                    GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] {blockedReason}");
                }
                else
                {
                    if (!TryInvokeBoolMethod(applicableProfile, "CheckWantsActiveFromGameState", [typeof(ulong)], [Dalamud.PlayerState.ContentId], out var wantsActive))
                    {
                        failureReason = $"컬렉션 '{profileName}'의 활성 상태를 확인할 수 없습니다.";
                        GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] {failureReason}");
                        return false;
                    }

                    if (!wantsActive)
                    {
                        blockedReason = $"{internalName} 플러그인은 컬렉션 '{profileName}'에 속해 있지만 현재 해당 컬렉션이 활성화되어 있지 않습니다.";
                        GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] {blockedReason}");
                    }
                }
            }
        }

        context = new PluginToggleContext(localPlugin, pluginType, workingPluginId, isLoaded, applicableProfile, blockedReason);
        return true;
    }

    private static bool TryProfileContainsPlugin(object profile, Guid workingPluginId, out bool containsPlugin)
    {
        containsPlugin = false;

        var wantsPluginMethod = profile.GetType().GetMethod("WantsPlugin", AllFlags, null, [typeof(Guid)], null);
        if (wantsPluginMethod == null)
        {
            GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] Could not find WantsPlugin on {profile.GetType().FullName}.");
            return false;
        }

        containsPlugin = wantsPluginMethod.Invoke(profile, [workingPluginId]) != null;
        return true;
    }

    private static async Task InvokeProfileAddOrUpdateAsync(object profile, Guid workingPluginId, string internalName, bool state)
    {
        if (!TryInvokeTaskMethod(profile, "AddOrUpdateAsync", [typeof(Guid), typeof(string), typeof(bool), typeof(bool)], [workingPluginId, internalName, state, false], out var operationTask))
        {
            throw new InvalidOperationException($"Could not update {internalName}'s collection state.");
        }

        await operationTask.ConfigureAwait(false);
    }

    private static async Task InvokePluginLoadAsync(object localPlugin, Type pluginType, string internalName)
    {
        var loadMethod = pluginType.GetMethod("LoadAsync", AllFlags, null, [typeof(PluginLoadReason), typeof(bool), typeof(CancellationToken)], null)
            ?? pluginType.GetMethod("LoadAsync", AllFlags, null, [typeof(PluginLoadReason), typeof(bool)], null);
        if (loadMethod == null)
        {
            GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] Could not find LoadAsync on {pluginType.FullName}.");
            throw new InvalidOperationException($"Could not load {internalName}.");
        }
        object?[] loadArguments = loadMethod.GetParameters().Length == 3
            ? [PluginLoadReason.Installer, false, CancellationToken.None]
            : [PluginLoadReason.Installer, false];

        if (loadMethod.Invoke(localPlugin, loadArguments) is not Task operationTask)
        {
            GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] LoadAsync for {internalName} did not return a task.");
            throw new InvalidOperationException($"Could not load {internalName}.");
        }

        await operationTask.ConfigureAwait(false);
    }

    private static async Task InvokePluginUnloadAsync(object localPlugin, Type pluginType, string internalName)
    {
        var dalamudAssembly = Dalamud.PluginInterface.GetType().Assembly;
        var disposalModeType = dalamudAssembly.GetType("Dalamud.Plugin.Internal.Types.PluginLoaderDisposalMode", true);
        if (disposalModeType == null)
        {
            GatherBuddy.Log.Debug("[DalamudPluginToggleHelper] Could not resolve PluginLoaderDisposalMode.");
            throw new InvalidOperationException($"Could not unload {internalName}.");
        }

        var unloadMethod = pluginType.GetMethod("UnloadAsync", AllFlags, null, [disposalModeType], null);
        if (unloadMethod == null)
        {
            GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] Could not find UnloadAsync on {pluginType.FullName}.");
            throw new InvalidOperationException($"Could not unload {internalName}.");
        }

        var disposalMode = Enum.Parse(disposalModeType, "WaitBeforeDispose");
        if (unloadMethod.Invoke(localPlugin, [disposalMode]) is not Task operationTask)
        {
            GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] UnloadAsync for {internalName} did not return a task.");
            throw new InvalidOperationException($"Could not unload {internalName}.");
        }

        await operationTask.ConfigureAwait(false);
    }

    private static object? InvokeMethod(object target, string name, Type[] parameterTypes, object?[] args)
    {
        var method = target.GetType().GetMethod(name, AllFlags, null, parameterTypes, null);
        if (method == null)
        {
            GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] Could not find {name} on {target.GetType().FullName}.");
            return null;
        }

        return method.Invoke(target, args);
    }

    private static bool TryInvokeBoolMethod(object target, string name, Type[] parameterTypes, object?[] args, out bool result)
    {
        result = false;
        var invocationResult = InvokeMethod(target, name, parameterTypes, args);
        if (invocationResult is bool boolResult)
        {
            result = boolResult;
            return true;
        }

        if (invocationResult != null)
        {
            GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] {name} on {target.GetType().FullName} did not return a boolean.");
        }

        return false;
    }

    private static bool TryInvokeTaskMethod(object target, string name, Type[] parameterTypes, object?[] args, [NotNullWhen(true)] out Task? operationTask)
    {
        operationTask = null;
        var invocationResult = InvokeMethod(target, name, parameterTypes, args);
        if (invocationResult is Task task)
        {
            operationTask = task;
            return true;
        }

        if (invocationResult != null)
        {
            GatherBuddy.Log.Debug($"[DalamudPluginToggleHelper] {name} on {target.GetType().FullName} did not return a task.");
        }

        return false;
    }
}
