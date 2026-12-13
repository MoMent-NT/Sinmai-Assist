using System.Globalization;

namespace SinmaiAssist.Cheat;

internal enum Medal { Any, None, FC, FCPlus, AP, APPlus }

internal readonly struct AdvancedTarget
{
    // 达成率以万分之一个百分点为单位。
    public const int Tolerance = 10;
    public readonly int? Achievement;
    public readonly int? DxScore;
    public readonly int? DxEnd;
    public readonly Medal Combo;
    public readonly int? MaxCombo;

    private AdvancedTarget(int? achievement, int? dxScore, int? dxEnd, Medal combo, int? maxCombo)
    {
        Achievement = achievement;
        DxScore = dxScore;
        DxEnd = dxEnd;
        Combo = combo;
        MaxCombo = maxCombo;
    }

    public string ChartError(int notes)
    {
        if (MaxCombo > notes) return $"Max Combo exceeds {notes}";
        if (MaxCombo == notes && Combo == Medal.None) return "None requires a Miss";
        if (MaxCombo < notes && Combo >= Medal.FC) return $"{Label(Combo)} requires Max Combo {notes}";
        if (MaxCombo < notes && Achievement == 1010000) return $"101% requires Max Combo {notes}";
        return null;
    }

    public string DxError(int maxDx)
    {
        if (DxScore > maxDx) return $"DX {DxScore} exceeds max {maxDx}";
        if (DxEnd > maxDx) return $"DX {DxEnd} exceeds max {maxDx}";
        int misses = MaxCombo.HasValue && MaxCombo < maxDx / 3 ? maxDx / 3 / (MaxCombo.Value + 1) : 0;
        if (Combo == Medal.None && misses == 0) misses = 1;
        if (DxScore > maxDx - 3 * misses) return $"Miss requires DX <= {maxDx - 3 * misses}";
        return null;
    }

    public static string Label(Medal value) => value switch
    {
        Medal.FCPlus => "FC+",
        Medal.APPlus => "AP+",
        Medal.Any => "-",
        _ => value.ToString()
    };

    public static bool TryParse(string achievement, string dxScore, Medal combo,
        out AdvancedTarget target, out string error, string maxCombo = null, string dxEnd = null, bool boundsOnly = false)
    {
        target = default;
        error = null;
        if (!boundsOnly && achievement == null && dxScore == null && combo == Medal.Any && maxCombo == null && dxEnd == null)
            error = "No target selected";
        else if (!ReadAchievement(achievement, out decimal? ach))
            error = "Achievement: 0 - 101.0000%";
        else if (!ReadNumber(maxCombo, out int? longest))
            error = "Max Combo: enter a whole number";
        else if (!ReadNumber(dxScore, out int? dx) || !ReadNumber(dxEnd, out int? end) || dxEnd != null && dx == null)
            error = "DX Score: enter a whole number";
        else if (end < dx)
            error = "DX Range: minimum exceeds maximum";
        else if (combo == Medal.None && ach == 101m)
            error = "None requires a Miss: no full score";
        else if (combo == Medal.APPlus && ach.HasValue && ach != 101m)
            error = "AP+ requires 101.0000%";
        else
            target = new AdvancedTarget((int?)(ach * 10000m), dx, end, combo, longest);
        return error == null;
    }

    private static bool ReadNumber(string text, out int? value)
    {
        value = null;
        if (text == null) return true;
        if (!int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int number)) return false;
        value = number;
        return true;
    }

    public static string FormatAchievement(string input) =>
        ReadAchievement(input, out var value) && value.HasValue
            ? value.Value.ToString("F4", CultureInfo.InvariantCulture) : input;

    private static bool ReadAchievement(string input, out decimal? value)
    {
        value = null;
        if (input == null) return true;
        string text = input.Trim();
        int point = text.IndexOf('.');
        if (point >= 0 && text.Length - point - 1 > 4) return false;
        if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
            || number < 0 || number > 101m) return false;
        value = number;
        return true;
    }
}
