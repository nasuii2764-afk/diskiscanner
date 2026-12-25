namespace Diskiscanner.Scanning;

// A requested boundary (max items or first non-15) may complete a task without covering the warehouse.
internal readonly record struct ScanOutcome(string Code, bool TraversalComplete, bool TaskComplete, bool CoverageVerified = false)
{
    // A CLI limit still writes the requested export. The web client must never
    // interpret that file's success as permission to remove unseen discs.
    public bool InventoryComplete => TaskComplete && TraversalComplete && CoverageVerified && Code == "";
    public bool Partial => !TaskComplete || Code == "non_level_15_stop";
    public int ExitCode => Code == "scan_cancelled" ? 130 : TaskComplete ? 0 : 1;
    public string Status => TaskComplete ? "completed" : Code switch
    {
        "scan_cancelled" => "canceled",
        "ocr_item_failed" => "completed_with_errors",
        _ => "failed"
    };

    public string Message(int items, int failed) => Code switch
    {
        "scan_cancelled" => failed > 0
            ? $"중지했습니다. {items}개를 저장했고, {failed}개는 인식하지 못했습니다."
            : $"중지했습니다. {items}개를 저장했습니다.",
        "traversal_incomplete" => failed > 0
            ? $"창고를 끝까지 훑었는지 확인하지 못했습니다. {items}개를 저장했고, {failed}개는 인식하지 못했습니다."
            : $"창고를 끝까지 훑었는지 확인하지 못했습니다. {items}개를 저장했습니다.",
        "duplicate_guard" => failed > 0
            ? $"중복으로 읽었는지 확인하지 못했습니다. {items}개를 저장했고, {failed}개는 인식하지 못했습니다."
            : $"중복으로 읽었는지 확인하지 못했습니다. {items}개를 저장했습니다.",
        "ocr_incomplete" => failed > 0
            ? $"일부 인식 작업이 끝나지 않았습니다. {items}개를 저장했고, {failed}개는 인식하지 못했습니다."
            : $"일부 인식 작업이 끝나지 않았습니다. {items}개를 저장했습니다.",
        "non_level_15_stop" when TaskComplete => failed > 0
            ? $"최대 레벨이 아닌 디스크를 만나 중지했습니다. {items}개를 저장했고, {failed}개는 인식하지 못했습니다."
            : $"최대 레벨이 아닌 디스크를 만나 중지했습니다. {items}개를 저장했습니다.",
        "item_limit_reached" => failed > 0
            ? $"읽기 한도에 도달했습니다. {items}개를 저장했고, {failed}개는 인식하지 못했습니다."
            : $"읽기 한도에 도달했습니다. {items}개를 저장했습니다.",
        _ when failed > 0 => $"{items}개를 저장했고, {failed}개는 인식하지 못했습니다.",
        _ when !TaskComplete => $"스캔이 중단되었습니다. {items}개를 저장했습니다.",
        _ => $"스캔을 마쳤습니다. 모두 {items}개를 내보냈습니다."
    };

    internal static ScanOutcome Decide(string? reason, bool cancelled, bool captureCompleted,
        bool traversalComplete, int queued, int completed, int failed, int maxItems,
        int stopIndex = 0, bool stopAtNon15 = false, bool coverageVerified = false)
    {
        if (cancelled) return new("scan_cancelled", traversalComplete, false);
        if (reason == "non_level_15_stop")
        {
            if (!stopAtNon15 || stopIndex != completed + failed + 1 || stopIndex > queued)
                return new("ocr_incomplete", traversalComplete, false);
            return new(reason, traversalComplete, failed == 0);
        }
        if (!string.IsNullOrEmpty(reason)) return new(reason, traversalComplete, false);
        if (!captureCompleted || completed + failed != queued || maxItems > 0 && queued > maxItems)
            return new("ocr_incomplete", traversalComplete, false);
        if (failed > 0) return new("ocr_item_failed", traversalComplete, false);
        if (maxItems > 0 && queued == maxItems) return new("item_limit_reached", traversalComplete, true);
        return traversalComplete ? new("", true, true, coverageVerified) : new("traversal_incomplete", false, false);
    }
}
