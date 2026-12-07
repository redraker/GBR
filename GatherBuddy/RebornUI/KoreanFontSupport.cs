using Dalamud.Bindings.ImGui;
using MonoMod.RuntimeDetour;
using RebornMaterial;
using System;
using System.Reflection;

namespace GatherBuddy.RebornUI;

/// <summary>
/// Replaces RebornMaterial's Axis game font with Dalamud's default font.
/// Axis does not contain Korean glyphs, so headings and navigation labels
/// were rendered as placeholder characters in Korean clients.
/// </summary>
internal static class KoreanFontSupport
{
    private delegate ImFontPtr GetFontDelegate(float size);

    private delegate ImFontPtr GetFontDetour(GetFontDelegate original, float size);

    private static Hook? _hook;

    private static readonly GetFontDetour Detour = UseDalamudDefaultFont;

    public static void Initialize()
    {
        if (_hook != null)
        {
            return;
        }

        try
        {
            var method = typeof(M3Fonts).GetMethod(
                nameof(M3Fonts.GetFont),
                BindingFlags.Public | BindingFlags.Static,
                binder: null,
                types: [typeof(float)],
                modifiers: null);

            if (method == null)
            {
                throw new MissingMethodException(typeof(M3Fonts).FullName, nameof(M3Fonts.GetFont));
            }

            _hook = new Hook(method, Detour);
        }
        catch (Exception ex)
        {
            _hook?.Dispose();
            _hook = null;
            GatherBuddy.Log.Warning($"[RebornUI] Korean font fallback could not be enabled: {ex}");
        }
    }

    private static ImFontPtr UseDalamudDefaultFont(GetFontDelegate original, float size)
    {
        var defaultFontSize = Dalamud.PluginInterface.UiBuilder.FontDefaultSizePx;
        if (defaultFontSize <= 0f)
        {
            return original(size);
        }

        return M3Fonts.GetDefaultFont(size / defaultFontSize);
    }

    public static void Dispose()
    {
        _hook?.Dispose();
        _hook = null;
    }
}
