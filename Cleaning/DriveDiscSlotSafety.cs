using System.Globalization;
using System.Text.Json;
using Diskiscanner.Scanning;

namespace Diskiscanner.Cleaning;

public static class DriveDiscSlotSafety
{
    public const string SlotOutOfRange = "slot_out_of_range";
    public const string SlotMainStatViolation = "slot_mainstat_violation";
    public const string SlotFixedValueViolation = "slot_fixed_value_violation";
    public const string MissingMainStat = "missing_main_stat";

    public static IReadOnlyList<DriveDiscSlotSafetyIssue> ValidateAndRepair(DriveDiscExport item, StatRules rules)
    {
        if (item.Slot == 0 && TryInferSlot(item, rules, out var inferredSlot))
        {
            item.Slot = inferredSlot;
            item.SlotInferred = true;
        }

        return Validate(item, rules);
    }

    public static IReadOnlyList<DriveDiscSlotSafetyIssue> Validate(DriveDiscExport item, StatRules rules)
    {
        var issues = new List<DriveDiscSlotSafetyIssue>();
        var (mainStat, mainValue) = MainStat(item);
        if (string.IsNullOrWhiteSpace(mainStat))
        {
            issues.Add(new DriveDiscSlotSafetyIssue(MissingMainStat, "주옵션이 없습니다."));
            return issues;
        }

        if (item.Slot < 1 || item.Slot > 6)
        {
            // Slot number was not recognized by OCR. Accept the item if the
            // main stat value is valid for the level, skipping slot-specific checks.
            var (ms, mv) = MainStat(item);
            if (string.IsNullOrWhiteSpace(ms))
            {
                issues.Add(new DriveDiscSlotSafetyIssue(SlotOutOfRange, $"슬롯 번호가 범위를 벗어났습니다: {item.Slot}."));
                return issues;
            }
            // Check if the main stat value matches the level in any slot.
            var k = IsPercentValue(mv) ? ms + "%" : ms;
            if (rules.MainStatValues.TryGetValue(item.Rarity, out var vals) && vals.TryGetValue(k, out var rng)
                && item.Level >= 0 && item.Level < rng.All.Length
                && rng.All[item.Level] == ValueText(mv).Replace(',', '.'))
            {
                // Value is valid for the level; accept without slot verification.
                return issues;
            }
            issues.Add(new DriveDiscSlotSafetyIssue(SlotOutOfRange, $"슬롯 번호가 범위를 벗어났습니다: {item.Slot}."));
            return issues;
        }

        if (!rules.SlotMainStats.TryGetValue(item.Slot.ToString(CultureInfo.InvariantCulture), out var allowedStats)
            || !allowedStats.Contains(mainStat, StringComparer.OrdinalIgnoreCase))
        {
            issues.Add(new DriveDiscSlotSafetyIssue(SlotMainStatViolation, $"{item.Slot}번 슬롯에는 주옵션 {mainStat}을 쓸 수 없습니다."));
        }

        if (item.Slot is 1 or 2 or 3)
        {
            ValidateFixedSlotValue(item, mainStat, mainValue, issues);
        }
        else if (item.Slot is >= 4 and <= 6 && mainStat is "HP" or "공격력" or "방어력"
            && !IsPercentValue(mainValue))
        {
            issues.Add(new DriveDiscSlotSafetyIssue(SlotMainStatViolation, $"{item.Slot}번 슬롯의 {mainStat}은(는) 퍼센트여야 합니다."));
        }

        var key = IsPercentValue(mainValue) ? mainStat + "%" : mainStat;
        if (rules.MainStatValues.TryGetValue(item.Rarity, out var values) && values.TryGetValue(key, out var range)
            && (item.Level < 0 || item.Level >= range.All.Length ||
                range.All[item.Level] != ValueText(mainValue).Replace(',', '.')))
        {
            issues.Add(new DriveDiscSlotSafetyIssue(item.Slot <= 3 ? SlotFixedValueViolation : SlotMainStatViolation,
                $"{item.Slot}번 슬롯의 {mainStat}이(가) 현재 레벨과 맞지 않습니다."));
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
            issues.Add(new DriveDiscSlotSafetyIssue(SlotFixedValueViolation, $"{item.Slot}번 슬롯의 고정 주옵션은 {expectedStat}이어야 하지만 실제 값은 {mainStat}입니다."));
            return;
        }

        if (IsPercentValue(mainValue))
        {
            issues.Add(new DriveDiscSlotSafetyIssue(SlotFixedValueViolation, $"{item.Slot}번 슬롯의 고정 주옵션은 퍼센트 값일 수 없습니다: {ValueText(mainValue)}."));
            return;
        }
    }

    public static IReadOnlySet<int> SlotCandidates(DriveDiscExport item, StatRules rules)
    {
        var result = new HashSet<int>();
        var (mainStat, mainValue) = MainStat(item);
        if (string.IsNullOrWhiteSpace(mainStat))
        {
            return result;
        }

        var percent = IsPercentValue(mainValue);
        for (var slot = 1; slot <= 6; slot++)
        {
            if (!rules.SlotMainStats.TryGetValue(slot.ToString(CultureInfo.InvariantCulture), out var allowed)
                || !allowed.Contains(mainStat, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (slot <= 3)
            {
                if (percent) continue;
                if (slot == 1 && mainStat != "HP") continue;
                if (slot == 2 && mainStat != "공격력") continue;
                if (slot == 3 && mainStat != "방어력") continue;
            }
            else if ((mainStat is "HP" or "공격력" or "방어력") && !percent)
            {
                continue;
            }

            result.Add(slot);
        }

        return result;
    }

    private static bool TryInferSlot(DriveDiscExport item, StatRules rules, out int slot)
    {
        slot = 0;
        var candidates = SlotCandidates(item, rules);
        if (candidates.Count != 1)
        {
            return false;
        }

        slot = candidates.First();
        return true;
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
