using System.Collections.Concurrent;
using System.Text.Json;
using Diskiscanner.Core;
using Diskiscanner.Cleaning;

namespace Diskiscanner.Scanning;

public sealed partial class ScanController
{
    internal sealed record OcrWorkResult(
        int Index,
        DriveDiscExport? Export,
        TargetVerificationKind TargetVerificationKind,
        string? ErrorDetail,
        string? ErrorMessage,
        VerifiedInventoryPosition? Position = null, byte[]? FailureImage = null, DriveDiscLevel? StopLevel = null, int? StopOrdinal = null)
    {
        public static OcrWorkResult Success(
            int index,
            DriveDiscExport export,
            TargetVerificationKind targetVerificationKind,
            string? detail = null,
            VerifiedInventoryPosition? position = null)
        {
            return new OcrWorkResult(index, export, targetVerificationKind, detail, null, position);
        }

        public static OcrWorkResult Failure(
            int index,
            TargetVerificationKind targetVerificationKind,
            string errorDetail,
            string errorMessage, VerifiedInventoryPosition? position = null)
        {
            return new OcrWorkResult(index, null, targetVerificationKind, errorDetail, errorMessage, position);
        }
    }

    internal sealed class Counters
    {
        // Producer-owned. A deferred row can revisit the same cell on the next viewport.
        public HashSet<(int Row, int Column)> VisitedPositions { get; } = [];
        // External cancellation also applies while draining. A navigation error
        // alone must still let workers finish already captured items.
        public CancellationToken UserCancellation { get; init; }
        // One permit spans capture, recognition and ordered commit. Only the
        // producer waits, so a late first result can always reach the sorter.
        public SemaphoreSlim? Outstanding { get; init; }
        public int ReserveIndex(CancellationToken token)
        {
            Outstanding?.Wait(token);
            return Interlocked.Increment(ref Queued);
        }
        public bool StopOcr => UserCancellation.IsCancellationRequested || Volatile.Read(ref StopAfterIndex) > 0;
        public bool CoversCount(int? expected) => expected is > 0 && Visited == expected && Visited == Queued + Filtered;
        public int Visited;
        public int Queued;
        public int Completed;
        public int Failed;
        public bool TraversalComplete;
        public InventoryCountState Inventory = new(null, null);
        public int Filtered;
        public int Retries;
        public int Recovered;
        public int ConsecutiveErrors;
        public int HealthEpoch;
        public int Missing;
        public int StopAfterIndex;
        public string? StopReason;
    }

    internal sealed class SlotInferenceGroup
    {
        public string? Name;
        public List<OcrWorkResult> Items { get; } = new();
        public void Clear() { Name = null; Items.Clear(); }
    }

    internal static void ConsumeOcrResults(
        BlockingCollection<OcrWorkResult> ocrResults,
        ConcurrentBag<DriveDiscExport> results,
        Counters counters,
        string outputDir,
        IProgress<ScanProgress> progress,
        ScanLog scanLog,
        DuplicateGuard duplicateGuard,
        ScanOptions options,
        CancellationTokenSource linked,
        StatRules? slotRules = null)
    {
        using var checkpoint = new ScanCheckpoint(outputDir, scanLog.WriteEvent);
        var pending = new SortedDictionary<int, OcrWorkResult>();
        var nextIndex = 1;
        var group = new SlotInferenceGroup();
        foreach (var result in ocrResults.GetConsumingEnumerable())
        {
            if (counters.StopOcr)
            {
                group.Clear();
                continue;
            }

            if (result.Index < nextIndex || !pending.TryAdd(result.Index, result))
            {
                Interlocked.CompareExchange(ref counters.StopReason, "ocr_incomplete", null);
                scanLog.WriteEvent("OCR_RESULT_DUPLICATED", $"index={result.Index}");
                continue;
            }
            var previous = nextIndex;
            nextIndex = FlushOcrResults(pending, nextIndex, allowGaps: false, checkpoint, results, counters, outputDir, progress, scanLog, duplicateGuard, options, linked, group, slotRules);
            if (nextIndex > previous) counters.Outstanding?.Release(nextIndex - previous);
        }

        nextIndex = FlushOcrResults(pending, nextIndex, allowGaps: true, checkpoint, results, counters, outputDir, progress, scanLog, duplicateGuard, options, linked, group, slotRules);
        if (!counters.StopOcr && nextIndex <= counters.Queued)
            RecordMissing(nextIndex, counters.Queued, counters, scanLog);
        checkpoint.Snapshot(results);
    }

    private static void RecordMissing(int from, int through, Counters counters, ScanLog log)
    {
        counters.Missing += through - from + 1;
        Interlocked.CompareExchange(ref counters.StopReason, "ocr_incomplete", null);
        log.WriteEvent("OCR_RESULT_MISSING", $"from={from}, through={through}");
    }

    private static void FinalizeSlotGroup(
        SlotInferenceGroup group,
        StatRules? slotRules,
        ScanCheckpoint checkpoint,
        ConcurrentBag<DriveDiscExport> results,
        Counters counters,
        string outputDir,
        IProgress<ScanProgress> progress,
        ScanLog scanLog)
    {
        if (group.Items.Count == 0)
        {
            group.Clear();
            return;
        }

        if (slotRules is not null)
        {
            try
            {
                InferSlotSequence(group, slotRules, scanLog);
            }
            catch (Exception ex)
            {
                scanLog.WriteEvent("SLOT_SEQUENCE_ERROR", $"error={ex.GetType().Name}");
            }
        }

        foreach (var result in group.Items)
        {
            if (result.Export is null) continue;
            results.Add(result.Export);
            checkpoint.Commit(result.Export, results);
            Interlocked.Increment(ref counters.Completed);
            var message = result.Export.Index % 25 == 0
                ? $"인식 #{result.Export.Index}: {result.Export.Name} {result.Export.Rarity} {result.Export.Level}/{result.Export.MaxLevel}"
                : "";
            Report(progress, counters, message, result.Export);
        }

        group.Clear();
    }

    private static void InferSlotSequence(SlotInferenceGroup group, StatRules rules, ScanLog scanLog)
    {
        var items = group.Items.Select(r => r.Export!).Where(e => e is not null).ToList();
        if (items.Count == 0) return;

        var n = items.Count;
        var fixedAnchor = new bool[n];
        var candidates = new HashSet<int>[n];
        for (var i = 0; i < n; i++)
        {
            var item = items[i];
            fixedAnchor[i] = !item.SlotInferred && item.Slot >= 1 && item.Slot <= 6;
            candidates[i] = fixedAnchor[i]
                ? new HashSet<int> { item.Slot }
                : new HashSet<int>(DriveDiscSlotSafety.SlotCandidates(item, rules));
            if (!fixedAnchor[i] && candidates[i].Count == 0)
            {
                // No candidate info: leave the item untouched.
                candidates[i] = new HashSet<int>();
            }
        }

        var L = new int[n];
        var U = new int[n];
        for (var i = 0; i < n; i++) { L[i] = 1; U[i] = 6; }

        bool changed = true;
        int guard = 0;
        while (changed && guard < 10)
        {
            changed = false;
            guard++;

            int Lprev = 0;
            for (var i = 0; i < n; i++)
            {
                int minD = candidates[i].Count > 0 ? candidates[i].Min() : Lprev + 1;
                int newL = Math.Max(minD, Lprev + 1);
                if (L[i] != newL) { L[i] = newL; changed = true; }
                Lprev = L[i];
            }

            int Unext = 7;
            for (var i = n - 1; i >= 0; i--)
            {
                int maxD = candidates[i].Count > 0 ? candidates[i].Max() : Unext - 1;
                int newU = Math.Min(maxD, Unext - 1);
                if (U[i] != newU) { U[i] = newU; changed = true; }
                Unext = U[i];
            }

            for (var i = 0; i < n; i++)
            {
                int lo = i > 0 ? L[i - 1] + 1 : 1;
                int hi = i < n - 1 ? U[i + 1] - 1 : 6;
                var newSet = candidates[i].Where(x => x >= L[i] && x <= U[i] && x >= lo && x <= hi).ToHashSet();
                if (!newSet.SetEquals(candidates[i]))
                {
                    candidates[i] = newSet;
                    changed = true;
                }
            }
        }

        // Conflict: any empty candidate set. Keep segment unchanged.
        if (candidates.Any(c => c.Count == 0))
        {
            scanLog.WriteEvent("SLOT_SEQUENCE_CONFLICT", $"group={group.Name ?? ""}, count={n}");
            return;
        }

        // Feasibility check: a strictly increasing assignment must exist.
        var usedSlots = new bool[7];
        for (var i = 0; i < n; i++)
        {
            if (fixedAnchor[i] && items[i].Slot >= 1 && items[i].Slot <= 6)
            {
                if (usedSlots[items[i].Slot])
                {
                    scanLog.WriteEvent("SLOT_SEQUENCE_CONFLICT", $"group={group.Name ?? ""}, count={n}");
                    return;
                }
                usedSlots[items[i].Slot] = true;
            }
        }
        Func<int, int, bool> dfs = null!;
        dfs = (i, prev) =>
        {
            if (i == n) return true;
            if (fixedAnchor[i]) return dfs(i + 1, items[i].Slot);
            foreach (var slot in candidates[i].OrderBy(x => x))
            {
                if (slot <= prev || usedSlots[slot]) continue;
                usedSlots[slot] = true;
                if (dfs(i + 1, slot)) return true;
                usedSlots[slot] = false;
            }
            return false;
        };
        if (!dfs(0, 0))
        {
            scanLog.WriteEvent("SLOT_SEQUENCE_CONFLICT", $"group={group.Name ?? ""}, count={n}");
            return;
        }

        int prevSlot = 0;
        for (var i = 0; i < n; i++)
        {
            if (fixedAnchor[i])
            {
                prevSlot = items[i].Slot;
                continue;
            }
            var item = items[i];
            var cands = candidates[i].OrderBy(x => x).ToList();
            int slot;
            if (cands.Count == 1)
            {
                slot = cands[0];
            }
            else
            {
                int existing = item.Slot;
                if (existing >= 1 && cands.Contains(existing) && existing > prevSlot)
                {
                    slot = existing;
                }
                else
                {
                    slot = cands.FirstOrDefault(x => x > prevSlot);
                    if (slot == 0) slot = cands.Min();
                }
            }
            if (slot <= prevSlot)
            {
                var fallback = cands.FirstOrDefault(x => x > prevSlot);
                if (fallback != 0) slot = fallback;
            }
            item.Slot = slot;
            item.SlotInferred = true;
            prevSlot = slot;
        }

        scanLog.WriteEvent("SLOT_SEQUENCE_INFER", $"group={group.Name ?? ""}, count={n}");
    }

    private static int FlushOcrResults(
        SortedDictionary<int, OcrWorkResult> pending,
        int nextIndex,
        bool allowGaps,
        ScanCheckpoint checkpoint,
        ConcurrentBag<DriveDiscExport> results,
        Counters counters,
        string outputDir,
        IProgress<ScanProgress> progress,
        ScanLog scanLog,
        DuplicateGuard duplicateGuard,
        ScanOptions options,
        CancellationTokenSource linked,
        SlotInferenceGroup group,
        StatRules? slotRules = null)
    {
        if (counters.StopOcr)
        {
            pending.Clear();
            group.Clear();
            return nextIndex;
        }

        while (pending.Count > 0 && !counters.StopOcr)
        {
            var index = nextIndex;
            if (!pending.TryGetValue(index, out var result))
            {
                if (!allowGaps)
                {
                    break;
                }

                index = pending.Keys.First();
                RecordMissing(nextIndex, index - 1, counters, scanLog);
                result = pending[index];
            }

            pending.Remove(index);
            nextIndex = Math.Max(nextIndex, index + 1);
            DriveDiscLevel? stopLevel = result.StopLevel;
            if (stopLevel is null && options.StopAtNonLevel15 && result.Export is { Level: not 15 } trigger)
                stopLevel = new DriveDiscLevel(trigger.Level, trigger.MaxLevel);
            if (stopLevel is { } level)
            {
                FinalizeSlotGroup(group, slotRules, checkpoint, results, counters, outputDir, progress, scanLog);
                // Boundary evidence is not an exported item. It must still be
                // a real switch to a new position before it can stop the scan.
                if ((result.StopOrdinal is int expected
                        && (result.Position is not { } pos || (pos.Row - 1) * 9 + pos.Column != expected))
                    || !duplicateGuard.ObserveFailure(result.Index, result.TargetVerificationKind, result.Position))
                {
                    Interlocked.CompareExchange(ref counters.StopReason, "duplicate_guard", null);
                    Interlocked.CompareExchange(ref counters.StopAfterIndex, result.Index, 0);
                    scanLog.WriteEvent("OCR_REPEATED_POSITION", $"index={result.Index}");
                    linked.Cancel();
                    return nextIndex;
                }
                Interlocked.CompareExchange(ref counters.StopAfterIndex, result.Index, 0);
                Interlocked.CompareExchange(ref counters.StopReason, "non_level_15_stop", null);
                pending.Clear();
                var detail = result.ErrorDetail ?? BuildExportDetail(result.Export!);
                scanLog.WriteEvent("LEVEL_STOP_CONFIRMED", $"index={result.Index}, level={level.Current}, max={level.Maximum}, logicalRow={result.Position?.Row}, column={result.Position?.Column}, kind={result.TargetVerificationKind}");
                try { File.WriteAllText(Path.Combine(outputDir, $"{result.Index:0000}.non15.txt"), detail); }
                catch (Exception error) when (ScanCheckpoint.StorageError(error))
                {
                    counters.StopReason = "stop_record_failed";
                    scanLog.WriteEvent("OCR_DIAGNOSTICS_ERROR", $"index={result.Index}, error={error.GetType().Name}");
                }
                scanLog.Write($"Stop at #{result.Index}: detected non-15 drive disc {level.Rarity} {level.Current}/{level.Maximum}.");
                Report(progress, counters, $"레벨 15가 아닌 드라이브 디스크를 찾았습니다 #{result.Index}: {level.Current}/{level.Maximum}, 스캔을 중지합니다.");
                linked.Cancel();
                return nextIndex;
            }

            if (result.Export is not null)
            {
                counters.ConsecutiveErrors = 0;
                if (!duplicateGuard.Observe(result.Export, result.TargetVerificationKind, out var duplicateReason, result.Position))
                {
                    FinalizeSlotGroup(group, slotRules, checkpoint, results, counters, outputDir, progress, scanLog);
                    Interlocked.CompareExchange(ref counters.StopAfterIndex, result.Index, 0);
                    Interlocked.CompareExchange(ref counters.StopReason, "duplicate_guard", null);
                    scanLog.Write($"Duplicate guard canceled scan at #{result.Index}: {duplicateReason}");
                    Report(progress, counters, $"중복 보호 작동: {duplicateReason}");
                    linked.Cancel();
                    return nextIndex;
                }

                scanLog.WriteEvent(
                    "ITEM_TARGET_VERIFICATION",
                    $"index={result.Index}, kind={result.TargetVerificationKind}");
                if (result.Position is { } position)
                    scanLog.WriteEvent("ITEM_POSITION_VERIFIED", $"index={result.Index}, logicalRow={position.Row}, column={position.Column}, kind={result.TargetVerificationKind}");

                // Buffer into the current same-name group; commit is deferred
                // until the group boundary so slot inference can use neighbors.
                if (group.Name is not null && !string.Equals(group.Name, result.Export.Name, StringComparison.Ordinal))
                {
                    FinalizeSlotGroup(group, slotRules, checkpoint, results, counters, outputDir, progress, scanLog);
                }
                if (group.Items.Count == 0)
                {
                    group.Name = result.Export.Name;
                }
                group.Items.Add(result);
            }
            else
            {
                FinalizeSlotGroup(group, slotRules, checkpoint, results, counters, outputDir, progress, scanLog);
                if (!duplicateGuard.ObserveFailure(result.Index, result.TargetVerificationKind, result.Position))
                {
                    Interlocked.CompareExchange(ref counters.StopReason, "duplicate_guard", null);
                    Interlocked.CompareExchange(ref counters.StopAfterIndex, result.Index, 0);
                    scanLog.WriteEvent("OCR_REPEATED_POSITION", $"index={result.Index}");
                    linked.Cancel();
                    return nextIndex;
                }
                Interlocked.Increment(ref counters.Failed);
                if (++counters.ConsecutiveErrors % 3 == 0)
                {
                    Interlocked.Increment(ref counters.HealthEpoch);
                    scanLog.WriteEvent("OCR_HEALTH_CHECK", $"index={result.Index}, consecutiveFailures={counters.ConsecutiveErrors}, action=full_panel_without_templates");
                }
                scanLog.WriteEvent("OCR_ITEM_SKIPPED",
                    $"index={result.Index}, logicalRow={result.Position?.Row}, column={result.Position?.Column}, kind={result.TargetVerificationKind}");
                try
                {
                    File.WriteAllText(Path.Combine(outputDir, $"{result.Index:0000}.error.txt"), result.ErrorDetail ?? result.ErrorMessage ?? "Unknown OCR error");
                    var path = Path.Combine(Directory.CreateDirectory(Path.Combine(outputDir, "failed-items")).FullName, $"{result.Index:0000}");
                    File.WriteAllText(path + ".json", JsonSerializer.Serialize(new
                    {
                        result.Index, result.Position, verification = result.TargetVerificationKind.ToString(),
                        result.ErrorMessage, result.ErrorDetail
                    }, JsonDefaults.Write));
                    if (result.FailureImage is not null) File.WriteAllBytes(path + ".png", result.FailureImage);
                }
                catch (Exception ex) when (ScanCheckpoint.StorageError(ex))
                {
                    scanLog.WriteEvent("OCR_DIAGNOSTICS_ERROR", $"index={result.Index}, error={ex.GetType().Name}");
                }
                scanLog.Write($"OCR item failed #{result.Index}: {result.ErrorMessage}");
                Report(progress, counters, $"{result.Index}번 항목을 인식하지 못해 건너뛰고 스캔을 계속합니다.");
            }
        }

        // Final drain: commit any buffered group.
        if (allowGaps)
        {
            FinalizeSlotGroup(group, slotRules, checkpoint, results, counters, outputDir, progress, scanLog);
        }

        return nextIndex;
    }
}
