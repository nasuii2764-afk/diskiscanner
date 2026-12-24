using System.Text.Json;

namespace ZZZScannerNext.Scanning;

internal sealed class DuplicateGuard
{
    private readonly int _threshold;
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly HashSet<VerifiedInventoryPosition> _seenPositions = new();
    private string? _previousFingerprint;
    private int _lastVerifiedIndex;
    private bool _verifiedInterveningSwitch;

    // Failed recognition can still prove a real selection change. Missing results cannot.
    public bool ObserveFailure(int index, TargetVerificationKind kind, VerifiedInventoryPosition? position)
    {
        _verifiedInterveningSwitch = false;
        if (position is not { Row: > 0, Column: > 0 } cell || !Enum.IsDefined(kind)) return true;
        if (!_seenPositions.Add(cell)) return false;
        _verifiedInterveningSwitch = _lastVerifiedIndex > 0 && index == _lastVerifiedIndex + 1;
        _lastVerifiedIndex = _verifiedInterveningSwitch ? index : 0;
        return true;
    }

    private int _consecutiveSeenDuplicateCount;

    public DuplicateGuard(int threshold)
    {
        _threshold = Math.Max(1, threshold);
    }

    public bool Observe(
        DriveDiscExport item,
        TargetVerificationKind targetVerificationKind,
        out string? reason,
        VerifiedInventoryPosition? position = null)
    {
        reason = null;
        var fingerprint = Fingerprint(item);
        bool intervening = _verifiedInterveningSwitch && item.Index == _lastVerifiedIndex + 1;
        _verifiedInterveningSwitch = false;
        _lastVerifiedIndex = 0;
        if (position is { } verified)
        {
            if (!Enum.IsDefined(targetVerificationKind) || verified.Row < 1 || verified.Column < 1)
            {
                reason = "목표 전환 또는 칸 위치 증거가 올바르지 않습니다.";
                return false;
            }
            if (_seenPositions.Contains(verified))
            {
                reason = $"이미 확인한 같은 칸을 다시 읽었습니다: 논리 행 {verified.Row}, 열 {verified.Column}.";
                return false;
            }

            // A verified position proves which cell was clicked, not that the detail panel
            // refreshed to it. Adjacent identical content still needs the neighbor round-trip.
            if (!intervening && _previousFingerprint is not null
                && string.Equals(_previousFingerprint, fingerprint, StringComparison.Ordinal)
                && !TargetVerificationPolicy.AllowsAdjacentIdentical(targetVerificationKind))
            {
                reason = "인접 디스크의 지문이 완전히 같지만 대상 칸의 이웃 왕복 확인 증거가 없어 스캔을 계속하지 않습니다.";
                return false;
            }

            _seenPositions.Add(verified);
            _previousFingerprint = fingerprint;
            _seen.Add(fingerprint);
            _lastVerifiedIndex = item.Index;
            _consecutiveSeenDuplicateCount = 0;
            return true;
        }
        var adjacentIdentical = _previousFingerprint is not null
            && string.Equals(_previousFingerprint, fingerprint, StringComparison.Ordinal);
        if (_seen.Contains(fingerprint))
        {
            _consecutiveSeenDuplicateCount++;
        }
        else
        {
            _consecutiveSeenDuplicateCount = 0;
        }

        _previousFingerprint = fingerprint;
        _seen.Add(fingerprint);

        if (adjacentIdentical)
        {
            if (TargetVerificationPolicy.AllowsAdjacentIdentical(targetVerificationKind))
            {
                _consecutiveSeenDuplicateCount = 0;
                return true;
            }

            reason = "인접 디스크의 지문이 완전히 같지만 대상 칸의 이웃 왕복 확인 증거가 없어 스캔을 계속하지 않습니다.";
            return false;
        }

        if (_consecutiveSeenDuplicateCount >= _threshold)
        {
            reason = $"연속 {_consecutiveSeenDuplicateCount}개가 이번 스캔에 이미 나타났습니다. 같은 행을 반복했거나 스크롤 이동을 잘못 판단했을 수 있습니다.";
            return false;
        }

        return true;
    }

    private static string Fingerprint(DriveDiscExport item)
    {
        static string FormatStat(Dictionary<string, object> values)
        {
            return string.Join("|", values.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}={FormatValue(kv.Value)}"));
        }

        static string FormatList(IEnumerable<Dictionary<string, object>> values)
        {
            return string.Join("||", values.Select(FormatStat));
        }

        static string FormatValue(object value)
        {
            return value is JsonElement element ? element.ToString() : value.ToString() ?? "";
        }

        return string.Join("::", [
            item.Name,
            item.Slot.ToString(),
            item.Rarity,
            item.Level.ToString(),
            item.MaxLevel.ToString(),
            FormatStat(item.MainStat),
            FormatList(item.SubStats)
        ]);
    }
}
