#requires -Version 7.0
# Strict unfiltered success by default. Other outcomes require explicit expectations.
param(
    [Parameter(Mandatory)][string] $Candidate,
    [Parameter(Mandatory)][string] $EvidenceDirectory,
    [Parameter(Mandatory)][string] $ReferenceExport,
    [ValidateSet('Success','Filtered','ItemFailure','FailureThenLevel','Cancelled','Interrupted')]
    [string] $Scenario = 'Success',
    [string] $ExpectedReason,
    [switch] $RequireTiming
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. "$PSScriptRoot/rc-evidence.ps1"
$exceptional = $Scenario -in 'ItemFailure','FailureThenLevel','Cancelled','Interrupted'
$contract = switch ($Scenario) {
    'ItemFailure' { @(1, 'completed_with_errors', 'ocr_item_failed') }
    'FailureThenLevel' { @(1, 'failed', 'non_level_15_stop') }
    'Cancelled' { @(130, 'canceled', 'scan_cancelled') }
    'Interrupted' {
        if (!$ExpectedReason -or $ExpectedReason -in 'scan_complete','item_limit_reached','non_level_15_stop','ocr_item_failed','scan_cancelled') {
            throw '중단 샘플에는 비정상 종료 사유를 지정해야 합니다.'
        }
        @(1, 'failed', $ExpectedReason)
    }
    default { @(0,'completed','') }
}
$binary = (Resolve-Path -LiteralPath $Candidate).Path
$root = (Resolve-Path -LiteralPath $EvidenceDirectory).Path
$exitRecord = Get-Content -LiteralPath (Join-Path $root 'exit.json') -Raw | ConvertFrom-Json
if ($exitRecord.exitCode -isnot [long] -or $exitRecord.exitCode -ne $contract[0]) { throw '종료 코드가 예상 시나리오와 일치하지 않습니다.' }
if ($exitRecord.sha256 -ne (Get-FileHash -LiteralPath $binary).Hash) { throw '후보 파일이 스캔 기록과 일치하지 않습니다.' }
$dirs = @(Get-ChildItem -LiteralPath (Join-Path $root 'scans') -Directory)
if ($dirs.Count -ne 1) { throw '독립적인 스캔 기록 1건이 필요합니다.' }
$dir = $dirs[0].FullName
$lines = Get-Content -LiteralPath (Join-Path $dir 'scan.log')
$start = @($lines -match 'Start scan\.')
$arguments = @($exitRecord.arguments)
function Read-RecordedArgument([string] $Key) {
    $i = [array]::IndexOf($arguments, $Key)
    if ($i -lt 0 -or $i + 1 -ge $arguments.Count -or $i -ne [array]::LastIndexOf($arguments,$Key)) {
        throw "시작 인수가 없거나 중복되었습니다: $Key"
    }
    return $arguments[$i + 1]
}
$limit = [int](Read-RecordedArgument '--max-items')
$capture = Read-RecordedArgument '--capture-mode'
$onlyLevel = $arguments -notcontains '--include-non15'
$mask = $arguments -contains '--debug-unknown-count'
$delta = if ($arguments -contains '--debug-inventory-count-delta') {
    [int](Read-RecordedArgument '--debug-inventory-count-delta')
} else { 0 }
$rarities = Read-RecordedArgument '--rarities'
$selected = $rarities.Split(',')
if ($rarities -cnotmatch '^[SAB](,[SAB])*$' -or @($selected | Sort-Object -Unique).Count -ne $selected.Count -or
    ($Scenario -eq 'Success' -and $rarities -cne 'S,A,B') -or
    ($Scenario -eq 'Filtered' -and $selected.Count -eq 3)) {
    throw '등급 범위가 예상 시나리오와 일치하지 않습니다.'
}
if ($start.Count -ne 1 -or $capture -notin 'dxgi','gdi' -or $limit -lt 0 -or
    (Read-RecordedArgument '--selection-anchor') -ne 'verify' -or (Read-RecordedArgument '--row-advance-mode') -ne 'wheel' -or
    (Read-RecordedArgument '--profile-routing') -ne 'strict' -or
    $arguments -notcontains '--fast-mode' -or $start[0] -notmatch "MaxItems=$limit," -or
    $start[0] -notmatch "CaptureModeRequested=$capture," -or $start[0] -notmatch "StopAtNonLevel15=$onlyLevel," -or
    $start[0] -notmatch "Rarities=$rarities, " -or $start[0] -notmatch 'RowAdvanceMode=WheelVerified,' -or
    $start[0] -notmatch 'FastModeRequested=True,' -or $start[0] -notmatch 'ProfileRouting=Strict,' -or
    !($lines -match 'SelectionAnchorMode=Verify\b') -or
    $mask -ne [bool]($lines -match 'INVENTORY_COUNT_UNKNOWN: .*simulated=True') -or
    ($delta -ne 0) -ne [bool]($lines -match 'DEBUG_INVENTORY_COUNT_DELTA:') -or
    ($delta -ne 0 -and !($lines -match "DEBUG_INVENTORY_COUNT_DELTA: delta=$delta,"))) {
    throw '시작 인수와 실제 스캔 시나리오가 일치하지 않습니다.'
}
$version = Get-RcEvidenceVersion $lines
if ((Get-RcProducerStamp $binary) -cne $version.Stamp) { throw '로그 버전이 수집 DLL과 일치하지 않습니다.' }
if (@($lines -match 'Traversal:').Count -ne 1 -or !($lines -match 'Traversal: overlap-signature-page\.') -or
    @($lines -match 'SelectionAnchorMode=').Count -ne 1) { throw '순회 모드가 없거나 충돌합니다.' }
$PSNativeCommandUseErrorActionPreference = $false
$bench = & dotnet $binary --scan-benchmark $dir
$benchExit = $LASTEXITCODE
if ((!$exceptional -and $benchExit -ne 0) -or ($exceptional -and $benchExit -ne 1)) { throw '기준 검수를 통과하지 못했습니다.' }
$summary = Get-Content -LiteralPath (Join-Path $dir 'scan-summary.json') -Raw | ConvertFrom-Json
if ($summary.Missing -or (!$exceptional -and (!$summary.TaskComplete -or $summary.Failed)) -or
    ($Scenario -eq 'Success' -and $summary.Filtered)) {
    throw '작업이 미완료이거나 항목 누락 또는 등급 필터가 포함되었습니다.'
}
# A valid terminal log must agree with the independent summary. A successful
# fallback is allowed, but must not appear as a pure DXGI timing sample.
$metrics = @{}
foreach ($entry in $bench) {
    if ($entry -match '^current\.([a-z_]+)=(.*)$') { $metrics[$Matches[1]] = $Matches[2] }
}
if ($metrics['termination_code'] -ne $summary.terminationCode -or
    $metrics['export_file'] -ne $summary.exportFile -or
    $metrics['partial'] -ne [string]$summary.partial -or
    $metrics['last_visited'] -ne [string]$summary.Visited -or
    $metrics['last_queued'] -ne [string]$summary.Queued -or
    $metrics['last_completed'] -ne [string]$summary.Completed -or
    $metrics['last_failed'] -ne [string]$summary.Failed) {
    throw '스캔 요약과 종료 로그가 일치하지 않습니다.'
}
$measurement = Get-RcMeasurement $lines $summary $capture (!$exceptional -and !$mask -and !$delta)
if ($RequireTiming -and !$measurement.Eligible) { throw "성능 비교에 부적합: $($measurement.Reasons -join ',')" }
$reference = Get-Content -LiteralPath $ReferenceExport -Raw | ConvertFrom-Json -NoEnumerate
if ($reference -isnot [array]) { throw '참조 파일은 전체 창고 내보내기 배열이어야 합니다.' }
$total = $reference.Count
$expected = $total
$included = [Collections.Generic.List[int]]::new()
for ($i = 0; $i -lt $total; $i++) {
    if ($reference[$i].순번 -ne $i+1 -or $reference[$i].등급 -cnotin 'S','A','B') { throw '전체 창고 참조의 원래 순번 또는 등급이 잘못되었습니다.' }
    if ($reference[$i].등급 -cin $rarities.Split(',')) { $included.Add($i) }
}
if ($delta -ne 0 -and ($summary.estimatedCount -ne [math]::Max(1,[int]$summary.initialCount + $delta) -or
    ($summary.TraversalComplete -and $summary.confirmedCount -ne $expected))) { throw '수량 편차 실험이 계획대로 실행되지 않았습니다.' }
if ($mask) {
    # Null fields are omitted by the scanner's JSON serializer.
    foreach ($key in 'initialCount','estimatedCount') {
        $field = $summary.PSObject.Properties[$key]
        if ($null -ne $field -and $null -ne $field.Value) { throw '초기 창고 수량이 마스킹되지 않았습니다.' }
    }
    if ($summary.TraversalComplete -and $summary.confirmedCount -ne $expected) { throw '총량 마스킹 후 실제 수량을 확인하지 못했습니다.' }
}
$expected = $included.Count
$mode = 'full'
if ($exceptional) {
    $mode = $Scenario
    if (!$version.Coverage -or $summary.TaskComplete -or !$summary.partial -or
        $summary.terminationCode -cne $contract[2] -or $summary.InventoryComplete) { throw '비정상 종료 상태가 일치하지 않습니다.' }
    if ($Scenario -eq 'ItemFailure' -and (!$summary.Failed -or $summary.uncommitted -or
        (!$summary.TraversalComplete -and (!$limit -or $summary.Queued -ne $limit)))) { throw '단일 항목 실패가 예상대로 계속되지 않았습니다.' }
    $expected = $summary.Completed
}
if ($summary.terminationCode -eq 'non_level_15_stop') {
    $mode = 'level'
    $prefix = 0
    while ($prefix -lt $included.Count -and $reference[$included[$prefix]].레벨 -eq 15) { $prefix++ }
    $expected = $prefix - $summary.Failed
    if (!$onlyLevel -or $prefix -eq $included.Count -or $summary.StopAfterIndex -ne $prefix+1 -or
        $summary.Queued -lt $prefix+1 -or ($exceptional -and !$summary.Failed) -or
        !(Test-Path -LiteralPath (Join-Path $dir ('{0:0000}.non15.txt' -f ($prefix+1))))) {
        throw '레벨 중지 위치가 일치하지 않습니다.'
    }
    $physical = $included[$prefix]
    $stop = $reference[$physical]
    $proofLines = @($lines -match 'LEVEL_STOP_CONFIRMED:')
    $suffix = ''
    if ($version.LevelPosition) {
        $suffix = ", logicalRow=$([Math]::Floor($physical / 9)+1), column=$($physical % 9 + 1), kind=(ChangedText|SingleDisc|IdenticalNeighborRoundTrip)"
    }
    if ($proofLines.Count -ne 1 -or $proofLines[0] -notmatch "index=$($prefix+1), level=$($stop.레벨), max=$($stop.'최대 레벨')$suffix$") {
        throw '중지 레벨이 참조 기록과 일치하지 않습니다.'
    }
} elseif ($exceptional) {
    if ($lines -match ' LEVEL_STOP_CONFIRMED:') { throw '예상하지 않은 레벨 중지입니다.' }
} elseif ($summary.terminationCode -eq 'item_limit_reached') {
    $mode = 'limit'
    $expected = $limit
    if ($limit -le 0 -or $limit -gt $included.Count) { throw '상한이 참조 창고와 일치하지 않습니다.' }
} elseif ($summary.terminationCode -notin '','scan_complete' -or !$summary.TraversalComplete -or
    ($limit -gt 0 -and $limit -le $expected)) { throw '전체 창고 끝을 확인하지 못했거나 지정 상한을 초과했습니다.' }

$coverage = $summary.PSObject.Properties['InventoryComplete']
if (($version.Coverage -and !$coverage) -or ($coverage -and
    ($coverage.Value -isnot [bool] -or $coverage.Value -ne ($mode -eq 'full') -or !$version.Coverage)) -or
    $summary.status -cne $contract[1] -or $summary.items -ne $expected -or
    (!$exceptional -and $summary.partial -ne ($mode -eq 'level')) -or
    ($summary.TraversalComplete -and ($summary.confirmedCount -ne $total -or $summary.Visited -ne $total -or
        $summary.Queued -ne $included.Count)) -or ($limit -and $summary.Queued -gt $limit) -or
    (!$exceptional -and $mode -ne 'level' -and ($summary.Queued -ne $expected -or $summary.uncommitted))) {
    throw '재고 완전성 또는 요약 수량이 일치하지 않습니다.'
}
$cli = Get-Content -LiteralPath "$dir/scan-once-result.json" -Raw | ConvertFrom-Json
Assert-RcTerminal $summary $cli $lines
$queue = Get-RcQueue $reference $rarities.Split(',') $lines $summary $dir
if ($exceptional) { Assert-RcRetainedEvidence $lines $bench $version $summary }
$closed = $summary.TraversalComplete
$partialStop = $mode -in 'level','Cancelled','Interrupted'
if (!$partialStop -and $summary.Visited -ne $summary.Queued+$summary.Filtered) { throw '방문 위치와 대기열 수가 일치하지 않습니다.' }

# Each confirmed viewport must follow the last released step. Track retries
# in log order so a previous successful check cannot mask a later conflict.
if ($version.Viewport) {
    $top = 1
    $entered = $complete = $atLimit = $false
    $conflict = $null
    $wheel = 'idle'
    $endPhase = 'scanning'
    $needsProbe = $false
    $produced = 0
    $tailSeen = $false
    $physicalCount = 0
    $advance = 0
    foreach ($line in ($lines -match ' (INVENTORY_END_OBSERVED:|ITEM_FILTERED:|VIEWPORT_|WHEEL_ANCHOR_BOTTOM_CONFIRMED:|WHEEL_ANCHOR_DECISION:|ROW_SCROLL_DONE:|OVERLAP_SCROLL_TWO_ROW_COVERAGE_ACCEPTED:|OVERLAP_SCROLL_ACCEPTED:|CELL_TIMING:|FIRST_PAIR_COMMIT:|ROW_SCROLL_START:|ROW_SCROLL_TICK:|CELL_MOVE:|CELL_CLICK:)')) {
        if ($complete) { throw '뷰포트 검증이 불완전합니다.' }
        if ($line -match ' INVENTORY_END_OBSERVED:') {
            if ($tailSeen -or ($total -gt 36 -and $endPhase -ne 'counted') -or
                $line -notmatch 'totalRows=(\d+), lastRowColumns=(\d+), count=(\d+)(,|$)' -or
                [int]$Matches[1] -ne [math]::Ceiling($total/9) -or [int]$Matches[2] -ne (($total-1)%9+1) -or
                [int]$Matches[3] -ne $total) { throw '뷰포트 검증이 불완전합니다.' }
            $tailSeen = $true
        } elseif ($line -match ' VIEWPORT_CONFLICT: phase=(\w+), top=(\d+),') {
            $key = "$($Matches[1])/$($Matches[2])"
            if ($conflict -and $conflict -ne $key) { throw '뷰포트 검증이 불완전합니다.' }
            $conflict = $key
        } elseif ($line -match ' VIEWPORT_CONFIRMED: phase=(\w+), top=(\d+),') {
            $phase = $Matches[1]
            if ([int]$Matches[2] -ne $top) { throw '뷰포트 순서가 비정상입니다.' }
            if ($conflict -and $conflict -ne "$phase/$top") { throw '뷰포트 검증이 불완전합니다.' }
            $conflict = $null
            switch ($phase) {
                'entry' {
                    if ($wheel -ne 'idle') { throw '뷰포트 순서가 비정상입니다.' }
                    $entered = $true
                    if ($endPhase -eq 'counted') {
                        if (!$tailSeen) { throw '뷰포트 검증이 불완전합니다.' }
                        $endPhase = 'last-row'
                    }
                }
                'bottom' {
                    if ($endPhase -ne 'stopped') { throw '뷰포트 검증이 불완전합니다.' }
                    $endPhase = 'confirmed'
                }
                'tail' {
                    if ($endPhase -notin 'confirmed','counted') { throw '뷰포트 검증이 불완전합니다.' }
                    $endPhase = 'counted'
                }
                'complete' {
                    if (!$entered -or !$closed -or !$tailSeen -or $physicalCount -ne $total -or ($total -gt 36 -and $endPhase -ne 'last-row')) { throw '뷰포트 검증이 불완전합니다.' }
                    $complete = $true
                }
            }
        } elseif ($line -match ' WHEEL_ANCHOR_BOTTOM_CONFIRMED: fromTop=(\d+),') {
            if ([int]$Matches[1] -ne $top -or $wheel -ne 'moved') { throw '뷰포트 순서가 비정상입니다.' }
            $wheel = 'idle'
            $entered = $false
            $endPhase = 'stopped'
        } elseif ($line -match ' VIEWPORT_RESAMPLE:') {
            if ($line -notmatch 'phase=(quality|panel),') { $needsProbe = $true }
        } elseif ($line -match ' WHEEL_ANCHOR_DECISION:') {
            if ($wheel -ne 'moved' -or $line -notmatch "fromTop=$top, mode=Verify, rowsAdvanced=([12]), source=(anchor|fallback),") {
                throw '스크롤 결정이 없거나 순서가 잘못되었습니다.'
            }
            $advance = [int]$Matches[1]
            if (($Matches[2] -eq 'fallback' -and $line -notmatch 'reason=verified_overlap_one_row') -or
                ($advance -eq 2 -and $line -notmatch 'reason=verified_two_row_recovery')) { throw '잘못된 스크롤 복구입니다.' }
            $wheel = 'decided'
        } elseif ($line -match ' ROW_SCROLL_DONE:') {
            if ($wheel -ne 'decided' -or $line -notmatch "fromTop=$top, .*rowsAdvanced=$advance,") { throw '스크롤 결정이 없거나 순서가 잘못되었습니다.' }
            $wheel = if ($advance -eq 2) { 'needCoverage' } else { 'done' }
        } elseif ($line -match ' OVERLAP_SCROLL_TWO_ROW_COVERAGE_ACCEPTED:') {
            if ($wheel -ne 'needCoverage' -or $line -notmatch "fromTop=$top, .*coveredThrough=$($top+2)\b") { throw '두 행 복구에 커버리지 근거가 없습니다.' }
            $wheel = 'done'
        } elseif ($line -match ' OVERLAP_SCROLL_ACCEPTED: .*fromTop=(\d+), toTop=(\d+), rowsAdvanced=(\d+),') {
            if ($wheel -ne 'done' -or !$entered -or [int]$Matches[1] -ne $top -or [int]$Matches[3] -ne $advance -or
                [int]$Matches[2] -ne $top + [int]$Matches[3]) { throw '뷰포트 순서가 비정상입니다.' }
            $top = [int]$Matches[2]
            $wheel = 'idle'
            $entered = $false
        } elseif ($line -match ' ROW_SCROLL_(START|TICK):') {
            if ($atLimit) { throw '한도에 도달한 뒤에도 스크롤이 있었습니다.' }
            if (!$entered -or $conflict -or $needsProbe) { throw '뷰포트 검증이 불완전합니다.' }
            if ($Matches[1] -eq 'START') {
                if ($wheel -ne 'idle') { throw '뷰포트 순서가 비정상입니다.' }
                $wheel = 'started'
            } else {
                if ($wheel -notin 'started','moved') { throw '뷰포트 순서가 비정상입니다.' }
                $wheel = 'moved'
            }
        } elseif ($line -match ' CELL_(MOVE|CLICK):') {
            if ($atLimit) { throw '한도에 도달한 뒤에도 입력이 있었습니다.' }
            if (!$entered) { throw '뷰포트 검증이 불완전합니다.' }
            if ($Matches[1] -eq 'MOVE') { $needsProbe = $false }
        } elseif ($line -match ' (CELL_TIMING|FIRST_PAIR_COMMIT|ITEM_FILTERED):') {
            if (!$entered -or $conflict -or $needsProbe) { throw '뷰포트 검증이 불완전합니다.' }
            if ($atLimit -or $wheel -ne 'idle') { throw '수집 타이밍이 비정상입니다.' }
            $count = 1
            if ($line -match ' ITEM_FILTERED: logicalRow=(\d+), column=([1-9]),') {
                $row = [int]$Matches[1]; $col = [int]$Matches[2]
            } elseif ($line -match ' CELL_TIMING: index=(\d+), .*logicalRow=(\d+), visualRow=(\d+), col=([1-9])/') {
                if ([int]$Matches[1] -ne ++$produced) { throw '수집 순번이 비정상입니다.' }
                $row = [int]$Matches[2]; $col = [int]$Matches[4]
                if ([int]$Matches[3] -ne $row-$top+1) { throw '수집 행/열이 비정상입니다.' }
            } elseif ($line -match ' FIRST_PAIR_COMMIT: .*logicalRow=(\d+), visualRow=(\d+), firstCol=(\d+), secondCol=(\d+), committed=([12]), queued=(\d+),') {
                $row = [int]$Matches[1]; $col = [int]$Matches[3]; $count = [int]$Matches[5]
                if ($produced -or [int]$Matches[2] -ne $row-$top+1 -or [int]$Matches[4] -ne $col+1 -or
                    $col -notin 1..8 -or [int]$Matches[6] -ne $count -or ($count -eq 1 -and $limit -ne 1)) {
                    throw '첫 쌍 커밋이 비정상입니다.'
                }
                $produced = $count
            } else { throw '수집 기록 형식이 비정상입니다.' }
            if ($row -lt $top -or $row -gt $top+3 -or ($row -eq $top+3 -and !$tailSeen) -or
                ($row-1)*9+$col -ne $physicalCount+1) { throw '수집 행/열이 비정상입니다.' }
            $physicalCount += $count
            if ($mode -eq 'limit' -and $produced -eq $limit) { $atLimit = $true }
        }
    }
    if ($produced -gt $summary.Queued -or $produced -lt $summary.Completed+$summary.Failed -or
        (!$partialStop -and $produced -ne $summary.Queued)) { throw '수집 타이밍 또는 첫 쌍 커밋 기록이 없습니다.' }
    if ((!$partialStop -and ($conflict -or $needsProbe -or ($summary.Visited -gt 0 -and (!$entered -or $wheel -ne 'idle')))) -or
        ($mode -eq 'limit' -and !$atLimit) -or ($closed -and (!$tailSeen -or ($total -gt 0 -and !$complete))) -or
        ($closed -and $total -gt 36 -and $top -ne [Math]::Ceiling($total / 9) - 3)) {
        throw '뷰포트 검증이 불완전합니다.'
    }
}

# Check the complete exported prefix even when the original binary predates RC3.1.
$positions = @($lines -match ' ITEM_POSITION_VERIFIED:')
$targets = @($lines -match ' ITEM_TARGET_VERIFICATION:')
if ($positions.Count -ne $expected -or $targets.Count -ne $expected) { throw '항목별 검증 기록이 없습니다.' }
$commits = @()
for ($n=1; $n -le $expected+$summary.Failed; $n++) {
    if ($queue.Skipped.ContainsKey($n)) { continue }
    $i = $commits.Count
    $commits += $n
    $slot = $queue.Slots[$n-1]
    $row = [int][math]::Floor($slot / 9) + 1
    $col = $slot % 9 + 1
    if ($targets[$i] -notmatch "index=$n, kind=(ChangedText|IdenticalNeighborRoundTrip|SingleDisc)$") {
        throw "$n번 항목에 유효한 선택 근거가 없습니다."
    }
    $kind = $Matches[1]
    if ($positions[$i] -notmatch "index=$n, logicalRow=$row, column=$col, kind=$kind$") {
        throw "$n번 항목의 원래 위치 또는 선택 근거가 일치하지 않습니다."
    }
}
if ($commits.Count -ne $expected) { throw '성공 순번과 실패 누락이 일치하지 않습니다.' }
foreach ($line in ($lines -match 'PANEL_DETAIL_CHECK: .*accepted=True')) {
    if ($line -notmatch 'onTarget=True,' -or $line -notmatch 'changedFields=[1-9]\d*,') {
        throw '부분 문자 검수 근거가 불완전합니다.'
    }
}
$file = if ($summary.partial) { 'export.partial.json' } else { 'export.json' }
if ($summary.exportFile -ne $file) { throw '종료 유형이 실제 내보내기와 일치하지 않습니다.' }
$other = if ($summary.partial) { 'export.json' } else { 'export.partial.json' }
if (Test-Path -LiteralPath "$dir/$other") { throw '충돌하는 내보내기 파일 2개가 있습니다.' }
$export = Join-Path $dir $file
$items = Get-Content -LiteralPath $export -Raw | ConvertFrom-Json -NoEnumerate
if ($items -isnot [array] -or $items.Count -ne $expected -or $summary.Completed -ne $expected) {
    throw "내보내기 수량이 일치하지 않습니다. 예상 $expected건."
}
for ($i = 0; $i -lt $expected; $i++) {
    $n = $commits[$i]
    $original = $reference[$queue.Slots[$n-1]].PSObject.Copy()
    $original.순번 = $n
    if ($onlyLevel -and $original.레벨 -ne 15) { throw '만렙 스캔에 만렙이 아닌 항목이 포함되었습니다.' }
    if ($items[$i].순번 -ne $n -or ($items[$i] | ConvertTo-Json -Compress -Depth 16) -cne
        ($original | ConvertTo-Json -Compress -Depth 16)) { throw "$($i + 1)번 항목이 참조 데이터와 일치하지 않습니다." }
}

# Never run recovery in the original directory. Keep independent evidence, also on failure.
$proof = New-Item -ItemType Directory -Path (Join-Path $root ("verify-" + [guid]::NewGuid().ToString('N')))
$bench | Set-Content -LiteralPath (Join-Path $proof.FullName 'benchmark.log')
if ($expected -eq 0) {
    foreach ($name in 'checkpoint.partial.json','verified-items.jsonl') {
        if (Test-Path -LiteralPath (Join-Path $dir $name)) { throw '커밋 0건인데 복구 기록이 존재합니다.' }
    }
} else {
    $hash = (Get-FileHash -LiteralPath $export).Hash
    $snapshot = 'checkpoint.partial.json'
    $journal = 'verified-items.jsonl'
    if ((Get-FileHash -LiteralPath (Join-Path $dir $snapshot)).Hash -ne $hash) { throw '스냅샷과 내보내기가 일치하지 않습니다.' }
    $records = @(Get-Content -LiteralPath (Join-Path $dir $journal))
    if ($records.Count -ne $expected) { throw '항목별 로그 기록 수가 일치하지 않습니다.' }
    foreach ($source in $journal,$snapshot,'combined') {
        $testDir = (New-Item -ItemType Directory -Path (Join-Path $proof.FullName $source)).FullName
        foreach ($name in $journal,$snapshot) {
            if ($source -eq 'combined' -or $source -eq $name) {
                Copy-Item -LiteralPath (Join-Path $dir $name) -Destination $testDir
            }
        }
        $recovery = & dotnet $binary --recover-scan $testDir
        if ($LASTEXITCODE -ne 0) { throw "복구 실패 $source" }
        $recovery | Set-Content -LiteralPath (Join-Path $testDir 'recovery.log')
        if ((Get-FileHash -LiteralPath (Join-Path $testDir 'export.recovered.partial.json')).Hash -ne $hash) {
            throw "복구 내용이 내보내기와 일치하지 않습니다: $source"
        }
    }
}
[pscustomobject]@{
    Run = Split-Path $root -Leaf
    Mode = $mode
    Scenario = $Scenario
    Version = $version.Stamp
    TaskComplete = $summary.TaskComplete
    InventoryComplete = if ($coverage) { $coverage.Value }
    Filtered = $summary.Filtered
    Failed = $summary.Failed
    Backend = $measurement.Backend
    TimingEligible = $measurement.Eligible
    TimingExclusions = $measurement.Reasons
    LogMilliseconds = $measurement.LogMilliseconds
    Verified = $expected
    DurationSeconds = $measurement.Seconds
    Proof = $proof.Name
}
