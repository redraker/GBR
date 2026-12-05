using Dalamud.Game;
using GatherBuddy.RebornUI;
using Newtonsoft.Json;
using RebornMaterial;
using System.Numerics;

namespace GatherBuddy.Config;

public partial class Configuration : IM3Settings
{
    public Vector4 UiAccentColor { get; set; } = MaterialUI.DefaultAccent;
    public float UiTextScale { get; set; } = 1f;
    public float UiElementScale { get; set; } = 1f;
    public float UiPaddingScale { get; set; } = 1f;
    public float UiMotionScale { get; set; } = 1f;
    public bool UiCompactLayout { get; set; } = false;
    public bool UiInlineDescriptions { get; set; } = true;
    public bool UiIconSidebar { get; set; } = false;

    [JsonIgnore]
    public bool UiDescriptionTooltips
        // RebornMaterial's small Axis game font does not contain Korean glyphs.
        // Keep descriptions readable by displaying them in the default-font tooltip instead.
        => !UiInlineDescriptions || global::GatherBuddy.GatherBuddy.Language == ClientLanguage.Korean;
}
