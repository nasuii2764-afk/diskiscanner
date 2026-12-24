using System.Globalization;
using System.Text.Json;
using ZZZScannerNext.Scanning;

namespace ZZZScannerNext.Cleaning;

public static class DriveDiscSlotSafety
{
    public const string SlotOutOfRange = "slot_out_of_range";
    public const string SlotMainStatViolation = "slot_mainstat_violation";
    public const string SlotFixedValueViolation = "slot_fixed_value_violation";
    public const string MissingMainStat = "missing_main_stat";

    public static IReadOnlyList<DriveDiscSlotSafetyIssue> ValidateAndRepair(DriveDiscExport item, StatRules rules)
    {
        if (item.Slot == 0 && TryInferSlot(item, out var inferredSlot))
        {
            item.Slot = inferredSlot;
        }

        return Validate(item, rules);
    }

    public static IReadOnlyList<DriveDiscSlotSafetyIssue> Validate(DriveDiscExport item, StatRules rules)
    {
        var issues = new List<DriveDiscSlotSafetyIssue>();
        var (mainStat, mainValue) = MainStat(item);
        if (string.IsNullOrWhiteSpace(mainStat))
        {
            issues.Add(new DriveDiscSlotSafetyIssue(MissingMainStat, "主属性缺失。"));
            return issues;
        }

        if (item.Slot < 1 || item.Slot > 6)
        {
            issues.Add(new DriveDiscSlotSafetyIssue(SlotOutOfRange, $"槽位超出范围：{item.Slot}。"));
            return issues;
        }

        if (!rules.SlotMainStats.TryGetValue(item.Slot.ToString(CultureInfo.InvariantCulture), out var allowedStats)
            || !allowedStats.Contains(mainStat, StringComparer.OrdinalIgnoreCase))
        {
            issues.Add(new DriveDiscSlotSafetyIssue(SlotMainStatViolation, $"{item.Slot}号位不允许主属性 {mainStat}。"));
        }

        if (item.Slot is 1 or 2 or 3)
        {
            ValidateFixedSlotValue(item, mainStat, mainValue, issues);
        }
        else if (item.Slot is >= 4 and <= 6 && mainStat is "HP" or "공격력" or "방어력"
            && !IsPercentValue(mainValue))
        {
            issues.Add(new DriveDiscSlotSafetyIssue(SlotMainStatViolation, $"{item.Slot}号位的{mainStat}应为百分比。"));
        }

        var key = IsPercentValue(mainValue) ? mainStat + "%" : mainStat;
        if (rules.MainStatValues.TryGetValue(item.Rarity, out var values) && values.TryGetValue(key, out var range)
            && (item.Level < 0 || item.Level >= range.All.Length ||
                range.All[item.Level] != ValueText(mainValue).Replace(',', '.')))
        {
            issues.Add(new DriveDiscSlotSafetyIssue(item.Slot <= 3 ? SlotFixedValueViolation : SlotMainStatViolation,
                $"{item.Slot}号位的{mainStat}与当前等级不符。"));
        }
        return issues;
    }

    public static string FormatIssues(IEnumerable<DriveDiscSlotSafetyIssue> issues)
    {
        return string.Join("; ", issues.Select(issue => $"{issue.Code}:{issue.Message}"));
    }

    private static void ValidateFixedSlotValue(
        DriveDiscExport item,
        string mainStat,
        object? mainValue,
        ICollection<DriveDiscSlotSafetyIssue> issues)
    {
        var expectedStat = item.Slot switch
        {
            1 => "HP",
            2 => "공격력",
            3 => "방어력",
            _ => ""
        };
        if (!string.Equals(mainStat, expectedStat, StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(new DriveDiscSlotSafetyIssue(SlotFixedValueViolation, $"{item.Slot}号位固定主属性应为 {expectedStat}，实际为 {mainStat}。"));
            return;
        }

        if (IsPercentValue(mainValue))
        {
            issues.Add(new DriveDiscSlotSafetyIssue(SlotFixedValueViolation, $"{item.Slot}号位固定主属性不应为百分比值：{ValueText(mainValue)}。"));
            return;
        }
    }

    private static bool TryInferSlot(DriveDiscExport item, out int slot)
    {
        slot = 0;
        var (mainStat, mainValue) = MainStat(item);
        if (string.IsNullOrWhiteSpace(mainStat))
        {
            return false;
        }

        var percent = IsPercentValue(mainValue);
        slot = mainStat switch
        {
            "HP" when !percent => 1,
            "공격력" when !percent => 2,
            "방어력" when !percent => 3,
            "치명타 확률" or "치명타 피해" or "이상 마스터리" => 4,
            "관통률" or "물리 피해 보너스" or "불 속성 피해 보너스" or "얼음 속성 피해 보너스" or "전기 속성 피해 보너스" or "에테르 피해 보너스" or "바람 속성 피해 보너스" => 5,
            "에너지 자동 회복" or "이상 장악력" or "충격력" => 6,
            _ => 0
        };

        return slot is >= 1 and <= 6;
    }

    private static (string Stat, object? Value) MainStat(DriveDiscExport item)
    {
        if (item.MainStat.Count == 0)
        {
            return ("", null);
        }

        var pair = item.MainStat.First();
        return (pair.Key, pair.Value);
    }

    private static bool IsPercentValue(object? value)
    {
        return ValueText(value).Contains('%', StringComparison.Ordinal);
    }

    private static string ValueText(object? value)
    {
        return value switch
        {
            null => "",
            JsonElement { ValueKind: JsonValueKind.String } element => element.GetString() ?? "",
            JsonElement { ValueKind: JsonValueKind.Number } element => element.GetRawText(),
            JsonElement element => element.ToString(),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? ""
        };
    }
}

public sealed record DriveDiscSlotSafetyIssue(string Code, string Message);
