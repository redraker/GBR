using System;

namespace GatherBuddy.Enums;

public enum SpearfishSize : byte
{
    Unknown = 0,
    Small = 1,
    Average = 2,
    Large = 3,
    None = 255,
}

public static class SpearFishSizeExtensions
{
    public static string ToName(this SpearfishSize size)
        => size switch
        {
            SpearfishSize.Unknown => "알 수 없는 크기",
            SpearfishSize.Small => "작음",
            SpearfishSize.Average => "보통",
            SpearfishSize.Large => "큼",
            SpearfishSize.None => "크기 없음",
            _ => throw new ArgumentOutOfRangeException(nameof(size), size, null),
        };
}