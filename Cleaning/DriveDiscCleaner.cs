using Diskiscanner.Ocr;
using Diskiscanner.Scanning;

namespace Diskiscanner.Cleaning;

public sealed class DriveDiscCleaner
{
    private readonly WikiData _wikiData;
    public DriveDiscCleaner(WikiData wikiData) => _wikiData = wikiData;

    public DriveDiscExport Clean(int index, string rarity, IReadOnlyList<OcrResult> result)
    {
        // Support both old layout (no slotBadge, even count) and new layout (with slotBadge, odd count).
        var hasSlotBadge = result.Count % 2 != 0;
        if (hasSlotBadge)
        {
            if (result.Count is < 5 or > 13 || (result.Count - 5) % 2 != 0)
                throw new InvalidDataException($"인식한 필드 수가 올바르지 않습니다: {result.Count}.");
        }
        else
        {
            if (result.Count is < 4 or > 12 || result.Count % 2 != 0)
                throw new InvalidDataException($"인식한 필드 수가 올바르지 않습니다: {result.Count}.");
        }

        // Only visible rows are submitted to OCR. Empty fields in these
        // rows are failed reads, not evidence that the stat is absent.
        if (DriveDiscLevel.Parse(result[1].Text) is not { } level || !level.Matches(rarity))
            throw new InvalidDataException($"레벨과 등급을 확인할 수 없습니다: {result[1].Text} ({rarity}).");
        if (string.IsNullOrWhiteSpace(result[2].Text) || string.IsNullOrWhiteSpace(result[3].Text))
            throw new InvalidDataException("주옵션 인식 결과가 불완전합니다.");

        var slotBadgeText = hasSlotBadge ? result[4].Text : "";
        var subStatStart = hasSlotBadge ? 5 : 4;
        var (name, slot) = CleanName(result[0].Text, slotBadgeText);
        var export = new DriveDiscExport
        {
            Index = index, Rarity = rarity, Name = name, Slot = slot,
            Level = level.Current, MaxLevel = level.Maximum,
            RawOcr = string.Join(" | ", result.Select(r => r.Text))
        };
        var main = CleanMainStat(result[2].Text, slot);
        export.MainStat[main] = CleanStatValue(result[3].Text, main, rarity, slot, level.Current);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = subStatStart; i < result.Count; i += 2)
        {
            var label = result[i].Text;
            var value = result[i + 1].Text;
            if (IsSetEffectText(label))
            {
                if (value.Any(char.IsDigit))
                    throw new InvalidDataException("세트 효과 제목 옆에 숫자가 있어 부옵션을 구분할 수 없습니다.");
                // A heading cannot silently hide later readable stat rows.
                for (int next = i + 2; next < result.Count; next += 2)
                {
                    var later = CleanSubStat(result[next].Text);
                    if (_wikiData.StatRules.SubStats.Contains(later)
                        && result[next + 1].Text.Any(char.IsDigit))
                        throw new InvalidDataException("세트 효과 아래에 읽을 수 있는 부옵션이 남아 있습니다. 다시 인식해 주세요.");
                }
                break;
            }
            if (string.IsNullOrWhiteSpace(label) || string.IsNullOrWhiteSpace(value) || IsSetEffectText(value))
                throw new InvalidDataException($"{(i - 2) / 2}번째 부옵션을 완전히 인식하지 못했습니다.");

            var stat = CleanSubStat(label);
            var statValue = CleanStatValue(value, stat, rarity);
            // Flat and percentage stats of the same name can coexist.
            if (!seen.Add(statValue is string ? stat + "%" : stat))
                throw new InvalidDataException($"부옵션이 중복됩니다: {stat}.");
            export.SubStats.Add(new Dictionary<string, object> { [stat] = statValue });
        }

        return ValidateSlotSafety(export);
    }

    private DriveDiscExport ValidateSlotSafety(DriveDiscExport export)
    {
        var issues = DriveDiscSlotSafety.ValidateAndRepair(export, _wikiData.StatRules);
        if (issues.Count > 0)
        {
            throw new InvalidDataException($"슬롯 안전성 검사 실패: {DriveDiscSlotSafety.FormatIssues(issues)} OCR={export.RawOcr}");
        }

        return export;
    }

    private static char? TrailingSlot(string name)
    {
        // OCR may drop the closing bracket or the digit. Handle partial
        // recognition: "name[3", "name[3]", "name [3" are all accepted.
        var trimmed = name.TrimEnd();
        // Full pattern: [..., '[', digit, ']'
        if (trimmed is [.., '[', >= '1' and <= '6', ']'])
            return trimmed[^2];
        // Partial: trailing '[' followed by a digit without closing bracket
        if (trimmed.Length >= 2 && trimmed[^2] == '[' && trimmed[^1] is >= '1' and <= '6')
            return trimmed[^1];
        // Partial: trailing '[' only — digit was lost; leave slot to inference
        return null;
    }

    private (string Name, int Slot) CleanName(string name, string slotBadgeText = "")
    {
        name = name.Normalize(System.Text.NormalizationForm.FormKC).Trim();
        // OCR frequently drops or splits double consonants (ㄲ, ㄸ, ㅃ, ㅆ, ㅉ).
        // Normalize common confusions before matching.
        name = NormalizeOcrConfusions(name);
        // A complete trailing slot tag outranks digits picked up inside the name.
        var digits = TrailingSlot(name)?.ToString() ?? string.Concat(name.Where(char.IsDigit));
        // If no slot number found in name, try the hexagonal badge OCR.
        if (string.IsNullOrEmpty(digits))
        {
            var badgeDigits = new string(slotBadgeText.Where(char.IsDigit).ToArray());
            if (badgeDigits.Length > 1)
                throw new InvalidDataException("슬롯 배지에 숫자가 여러 개 있습니다.");
            digits = badgeDigits;
        }
        if (digits.Length > 1) throw new InvalidDataException("디스크 슬롯 번호에 숫자가 여러 개 있습니다.");
        var slot = digits.FirstOrDefault(c => c is >= '1' and <= '6');
        var normalized = StringMatcher.NormalizeText(name, lettersAndDigitsOnly: true);
        var textOnly = string.Concat(normalized.Where(c => !char.IsDigit(c)));
        if (!textOnly.Any(c => c is >= '가' and <= '힣'))
            throw new InvalidDataException("디스크 세트 이름을 인식하지 못했습니다.");
        var match = StringMatcher.BestMatch(_wikiData.NameCandidates(), textOnly);
        if (!PlausibleName(match.Text) || match.Score < 0.3f)
        {
            // Fallback: try substring matching for partially recognized names.
            // Prefer longer candidates that contain the OCR text.
            var substringMatch = _wikiData.NameCandidates()
                .Where(c => c.Contains(textOnly, StringComparison.Ordinal)
                    || (textOnly.Length >= 3 && textOnly.Contains(c, StringComparison.Ordinal)))
                .OrderByDescending(c => c.Length)
                .FirstOrDefault();
            if (substringMatch is not null)
            {
                match = new MatchResult(substringMatch, 1f);
            }
            else
            {
                throw new InvalidDataException("디스크 세트 이름을 인식하지 못했습니다.");
            }
        }
        return (match.Text, slot == default ? 0 : slot - '0');
    }

    internal static bool PlausibleName(string? name) => !string.IsNullOrWhiteSpace(name)
        && (name.Length < 4 || name.Any(c => c != name[0]));

    private static string NormalizeOcrConfusions(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        // Collapse doubled single consonants that OCR produces instead of
        // the double consonant (e.g. "ㄱㄱ" -> "ㄲ").
        var sb = new System.Text.StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (i + 1 < text.Length && text[i] == text[i + 1])
            {
                var doubled = text[i] switch
                {
                    '\u3131' => '\u3132', // ㄱㄱ -> ㄲ
                    '\u3137' => '\u3138', // ㄷㄷ -> ㄸ
                    '\u3142' => '\u3143', // ㅂㅂ -> ㅃ
                    '\u3145' => '\u3146', // ㅅㅅ -> ㅆ
                    '\u314A' => '\u314B', // ㅈㅈ -> ㅉ
                    _ => '\0'
                };
                if (doubled != '\0')
                {
                    sb.Append(doubled);
                    i++;
                    continue;
                }
            }
            sb.Append(text[i]);
        }
        return sb.ToString();
    }

    // A stop item does not need readable substats or a readable name. Only
    // veto the stop for a known main stat with a legible, contradictory value.
    internal static bool ConflictsWithLevel(IReadOnlyList<OcrResult> text, string rarity,
        DriveDiscLevel level, StatRules rules)
    {
        if (text.Count < 4 || !rules.MainStatValues.TryGetValue(rarity, out var values)) return false;
        var main = NormalizeStatName(text[2].Text, rules.MainStatAliases);
        if (NormalizedValue(text[3].Text) is not { Length: > 0 } shown) return false;
        var key = shown.EndsWith('%') ? main + "%" : main;
        var name = text[0].Text.Normalize(System.Text.NormalizationForm.FormKC).TrimEnd();
        if (!shown.EndsWith('%') && TrailingSlot(name) is char slot && slot >= '4'
            && rules.SlotMainStats.TryGetValue(slot.ToString(), out var allowed) && allowed.Contains(main)
            && values.TryGetValue(main + "%", out var variable) && variable.All.Contains(shown + "%"))
        {
            key = main + "%";
            shown += "%";
        }
        if (!values.TryGetValue(key, out var range) || level.Current >= range.All.Length) return false;
        if (int.TryParse(shown, out var number) && number == Math.Floor(range.Start + level.Current * range.Step))
            return false;
        return range.All.Contains(shown) && range.All[level.Current] != shown;
    }

    private string CleanMainStat(string stat, int slot)
    {
        stat = NormalizeStatName(stat, _wikiData.StatRules.MainStatAliases);
        var candidates = _wikiData.StatRules.SlotMainStats.TryGetValue(slot.ToString(), out var slotStats)
            ? slotStats
            : _wikiData.StatRules.SlotMainStats.Values.SelectMany(x => x).Distinct().ToList();

        if (stat is "피해보너스" or "속성피해보너스")
            throw new InvalidDataException("피해 보너스 종류를 확인하지 못했습니다.");
        var match = StringMatcher.BestMatch(candidates, stat, requireUnique: true);
        return match.Text;
    }

    private string CleanSubStat(string stat)
    {
        stat = NormalizeStatName(stat, _wikiData.StatRules.SubStatAliases);
        return StringMatcher.BestMatch(_wikiData.StatRules.SubStats, stat, requireUnique: true).Text;
    }

    private object CleanStatValue(string value, string stat, string rarity, int? slot = null, int level = 0)
    {
        var source = slot.HasValue
            ? _wikiData.StatRules.MainStatValues[rarity]
            : _wikiData.StatRules.SubStatValues[rarity];

        if (NormalizedValue(value) is not { Length: > 0 } token)
            throw new InvalidDataException($"{stat}의 올바른 값을 읽지 못했습니다.");

        // An OCR miss can remove a percent sign. Never repair it by changing digits
        // or by treating an explicitly percent-valued field as a flat stat.
        bool explicitPercent = token.EndsWith('%');
        if (!explicitPercent && source.TryGetValue(stat, out var flat))
        {
            if (flat.All.Contains(token)) return flat.ToExportValue(token);
            // Fixed slots sometimes display the truncated value (e.g. 82.8 as 82).
            // Both the slot and the verified level must support this correction.
            if (slot is 1 or 2 or 3 && level < flat.All.Length
                && int.TryParse(token, out var shown) && shown == Math.Floor(flat.Start + level * flat.Step))
                return flat.ToExportValue(flat.All[level]);
        }
        if (slot is not (1 or 2 or 3) && source.TryGetValue(stat + "%", out var ratio))
        {
            var percent = explicitPercent ? token : token + "%";
            if (ratio.All.Contains(percent)) return ratio.ToExportValue(percent);
        }
        throw new InvalidDataException($"{rarity} 등급 {stat} 값을 확인할 수 없습니다: {value}.");
    }

    private static string? NormalizedValue(string value)
    {
        var raw = value.Normalize(System.Text.NormalizationForm.FormKC).Replace(',', '.').Trim();
        // OCR can include one field separator before a stat value. Keep this
        // rule identical for main stats, substats and the level-stop cross-check.
        if (raw is [':', >= '0' and <= '9', ..]) raw = raw[1..];
        var token = StringMatcher.NumericToken(raw);
        if (token != raw.Replace('O','0').Replace('o','0')) return null;
        if (token.StartsWith('+')) token = token[1..];
        bool percent = token.EndsWith('%');
        if (token.Contains('.') && decimal.TryParse(percent ? token[..^1] : token,
            System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var numeric))
            return numeric.ToString("0.############################", System.Globalization.CultureInfo.InvariantCulture)
                + (percent ? "%" : "");
        return token;
    }

    private static string NormalizeStatName(string stat, IReadOnlyDictionary<string, string> aliases)
    {
        stat = StringMatcher.NormalizeText(stat, lettersAndDigitsOnly: true);
        stat = stat.Replace("퍼센트", string.Empty, StringComparison.Ordinal)
            .Replace("%", string.Empty, StringComparison.Ordinal)
            .Replace("％", string.Empty, StringComparison.Ordinal);
        return aliases.TryGetValue(stat, out var alias) ? alias : stat;
    }

    private static bool IsSetEffectText(string text)
    {
        var normalized = StringMatcher.NormalizeText(text, lettersAndDigitsOnly: true);
        return normalized.Contains("세트", StringComparison.Ordinal)
            || normalized.Contains("효과", StringComparison.Ordinal);
    }
}
