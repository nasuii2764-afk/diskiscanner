using System.Globalization;
using System.Text.Json;
using ZZZScannerNext.Cleaning;
using ZZZScannerNext.Core;

namespace ZZZScannerNext.Scanning;

// Recovery has no original pixels. Validate stored values without applying OCR
// corrections or defaults and let the caller try the other source on failure.
internal static class RecoveredDisc
{
    private static readonly Lazy<StatRules> Rules = new(() => WikiData.Load().StatRules);
    private static readonly string[] Required = ["순번", "이름", "슬롯", "등급", "레벨", "최대 레벨", "주옵션", "부옵션"];

    internal static DriveDiscExport Read(JsonElement record, int previous)
    {
        var error = $"순번 {previous} 다음의 복구 기록이 올바르지 않습니다.";
        if (record.ValueKind != JsonValueKind.Object) throw new InvalidDataException(error);
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in record.EnumerateObject())
            if (!names.Add(field.Name)) throw new InvalidDataException(error);
        if (!names.IsSupersetOf(Required)) throw new InvalidDataException(error);

        var item = record.Deserialize<DriveDiscExport>(JsonDefaults.Read);
        if (item is null || item.Index <= previous || !DriveDiscCleaner.PlausibleName(item.Name)
            || !new DriveDiscLevel(item.Level, item.MaxLevel).Matches(item.Rarity)
            || item.Slot is < 1 or > 6 || item.SubStats is not { Count: <= 4 })
            throw new InvalidDataException(error);

        var rules = Rules.Value;
        StatKey(record.GetProperty("주옵션"), rules.MainStatValues[item.Rarity]);
        if (DriveDiscSlotSafety.Validate(item, rules).Count != 0)
            throw new InvalidDataException(error);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var stat in record.GetProperty("부옵션").EnumerateArray())
            if (!seen.Add(StatKey(stat, rules.SubStatValues[item.Rarity]))) throw new InvalidDataException(error);
        return item;
    }

    private static string StatKey(JsonElement stat, IReadOnlyDictionary<string, StatValueRange> ranges)
    {
        if (stat.ValueKind == JsonValueKind.Object)
        {
            var entries = stat.EnumerateObject();
            if (entries.MoveNext())
            {
                var property = entries.Current;
                var value = property.Value;
                var percent = value.ValueKind == JsonValueKind.String;
                var key = percent ? property.Name + "%" : property.Name;
                if (!entries.MoveNext() && !property.Name.EndsWith('%') && ranges.TryGetValue(key, out var range)
                    && range.IsPercent == percent)
                {
                    if (percent && range.All.Contains(value.GetString()!.Replace(',', '.'), StringComparer.Ordinal))
                        return key;
                    if (!percent && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int n)
                        && range.All.Contains(n.ToString(CultureInfo.InvariantCulture))) return key;
                }
            }
        }
        throw new InvalidDataException("복구 기록의 옵션 이름, 값 또는 단위가 올바르지 않습니다.");
    }
}
