using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace GatherBuddy.Enums;

[JsonConverter(typeof(StringEnumConverter))]
public enum HookSet : byte
{
    Unknown = 0,
    Precise = 1,
    Powerful = 2,
    Hook = 3,
    DoubleHook = 4,
    TripleHook = 5,
    Stellar = 6,
    None = 255,
}

public static class HookSetExtensions
{
    public static string ToName(this HookSet value)
        => value switch
        {
            HookSet.Unknown => "알 수 없음",
            HookSet.Precise => "정밀",
            HookSet.Powerful => "강력",
            HookSet.Hook => "일반",
            HookSet.DoubleHook => "더블",
            HookSet.TripleHook => "트리플",
            HookSet.Stellar => "별빛",
            HookSet.None => "없음",
            _ => "잘못된 값",
        };
}
