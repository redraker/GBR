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
        // The embedded Axis game font lacks Korean glyphs. Always use the default-font tooltip
        // for setting descriptions so Korean translations remain readable.
        => true;
}
