using System.Collections.Generic;

/// <summary>Display-only Korean labels. Enum names and stored preference values stay unchanged.</summary>
public static class KoreanUiText
{
    private static readonly Dictionary<string, string> EnumValues = new Dictionary<string, string>
    {
        ["Off"] = "끔", ["On"] = "켬", ["Small"] = "작게", ["Normal"] = "보통",
        ["Large"] = "크게", ["Custom"] = "사용자 지정", ["Sharp"] = "선명하게",
        ["Smooth"] = "부드럽게", ["VeryLow"] = "매우 낮음", ["Low"] = "낮음",
        ["Medium"] = "중간", ["High"] = "높음", ["Coarse"] = "넓게",
        ["Fine"] = "세밀하게", ["Fifty"] = "50%", ["SeventyFive"] = "75%",
        ["One"] = "100%", ["OneTwentyFive"] = "125%", ["OneHalf"] = "150%",
        ["OneSeventyFive"] = "175%", ["Two"] = "200%", ["_30"] = "30",
        ["_60"] = "60", ["InGameFPS"] = "게임 기본값",
    };

    public static string EnumValue(string value)
    {
        return EnumValues.TryGetValue(value, out var translated) ? translated : value;
    }
}
