namespace GatherBuddy.Enums;

public enum SpearfishSpeed : ushort
{
    Unknown = 0,
    SuperSlow = 100,
    ExtremelySlow = 150,
    VerySlow = 200,
    Slow = 250,
    Average = 300,
    Fast = 350,
    VeryFast = 400,
    ExtremelyFast = 450,
    SuperFast = 500,
    HyperFast = 550,
    LynFast = 600,

    None = ushort.MaxValue,
}

public static class SpearFishSpeedExtensions
{
    public static string ToName(this SpearfishSpeed speed)
        => speed switch
        {
            SpearfishSpeed.Unknown => "알 수 없는 속도",
            SpearfishSpeed.SuperSlow => "매우 매우 느림",
            SpearfishSpeed.ExtremelySlow => "극도로 느림",
            SpearfishSpeed.VerySlow => "매우 느림",
            SpearfishSpeed.Slow => "느림",
            SpearfishSpeed.Average => "보통",
            SpearfishSpeed.Fast => "빠름",
            SpearfishSpeed.VeryFast => "매우 빠름",
            SpearfishSpeed.ExtremelyFast => "극도로 빠름",
            SpearfishSpeed.SuperFast => "매우 매우 빠름",
            SpearfishSpeed.HyperFast => "초고속",
            SpearfishSpeed.LynFast => "메가 고속",
            SpearfishSpeed.None => "속도 없음",
            _ => $"{(ushort)speed}",
        };
}