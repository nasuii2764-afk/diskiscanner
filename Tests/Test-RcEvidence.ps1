#requires -Version 7.0
# Offline corruption tests. Keep the inputs unmodified and retain the test copies for diagnosis.
param(
    [Parameter(Mandatory)][string] $Candidate,
    [Parameter(Mandatory)][string] $EvidenceDirectory,
    [Parameter(Mandatory)][string] $ReferenceExport,
    [Parameter(Mandatory)][string] $OutputDirectory
)
$ErrorActionPreference = 'Stop'
$verify = Join-Path $PSScriptRoot '../scripts/verify-rc-scan.ps1'
$out = New-Item -ItemType Directory -Path $OutputDirectory
$source = Get-Item -LiteralPath $EvidenceDirectory
$expectFailure = @{
    missingVersion = '후보 버전이 없거나 중복되었습니다'
    duplicateVersion = '후보 버전이 없거나 중복되었습니다'
    wrongCoverage = '재고 완전성 또는 요약 수량이 일치하지 않습니다'
    wrongItems = '재고 완전성 또는 요약 수량이 일치하지 않습니다'
    emptyJournal = '항목별 로그 기록 수가 일치하지 않습니다'
    malformedJournal = '복구 실패 verified-items.jsonl'
    brokenSnapshot = '스냅샷과 내보내기가 일치하지 않습니다'
    wrongSummary = '스캔 요약과 종료 로그가 일치하지 않습니다'
    wrongLimit = '시작 인수와 실제 스캔 시나리오가 일치하지 않습니다'
    wrongMask = '시작 인수와 실제 스캔 시나리오가 일치하지 않습니다'
    wrongCapture = '시작 인수와 실제 스캔 시나리오가 일치하지 않습니다'
    wrongMode = '시작 인수와 실제 스캔 시나리오가 일치하지 않습니다'
    wrongPosition = '기준 검수를 통과하지 못했습니다|원래 위치 또는 선택 근거가 일치하지 않습니다'
    missingProof = '기준 검수를 통과하지 못했습니다|항목별 검증 기록이 없습니다'
    invalidDetail = '기준 검수를 통과하지 못했습니다|부분 문자 검수 근거가 불완전합니다'
    wrongStop = '중지 레벨이 참조 기록과 일치하지 않습니다'
    wrongStopPosition = '기준 검수를 통과하지 못했습니다|중지 레벨이 참조 기록과 일치하지 않습니다'
    missingStopPosition = '기준 검수를 통과하지 못했습니다|중지 레벨이 참조 기록과 일치하지 않습니다'
}
$tests = [ordered]@{
    valid = {}
    missingVersion = { $log.Value = $log.Value.Replace(' SCAN_PROCESS:', ' LOST:') }
    duplicateVersion = { $log.Value += "`n$(@($log.Value -split "`n" -match ' SCAN_PROCESS:')[0])`n" }
    wrongCoverage = {
        $file = Join-Path $run 'scan-summary.json'
        $summary = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
        $summary | Add-Member -Force -NotePropertyName InventoryComplete -NotePropertyValue ($summary.terminationCode -notin '','scan_complete')
        $summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $file
    }
    wrongItems = {
        $file = Join-Path $run 'scan-summary.json'
        $summary = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
        $summary.items++
        $summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $file
    }
    emptyJournal = { Set-Content -LiteralPath $journal -Value '' -NoNewline }
    malformedJournal = {
        $rows = Get-Content -LiteralPath $journal
        $rows[0] = 'invalid'
        Set-Content -LiteralPath $journal -Value $rows
    }
    brokenSnapshot = { Set-Content -LiteralPath $snapshot -Value '[]' }
    wrongSummary = {
        $file = Join-Path $run 'scan-summary.json'
        $summary = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
        $summary.Visited++
        $summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $file
    }
    wrongLimit = {
        $i = [array]::IndexOf($arguments,'--max-items') + 1
        $arguments[$i] = ([int]$arguments[$i] + 1).ToString()
    }
    wrongMask = {
        if ($meta.arguments -contains '--debug-unknown-count') {
            $meta.arguments = @($meta.arguments | Where-Object { $_ -ne '--debug-unknown-count' })
        } else { $meta.arguments += '--debug-unknown-count' }
    }
    wrongMode = {
        if ($meta.arguments -contains '--include-non15') {
            $meta.arguments = @($meta.arguments | Where-Object { $_ -ne '--include-non15' })
        } else { $meta.arguments += '--include-non15' }
    }
    wrongCapture = {
        $i = [array]::IndexOf($arguments,'--capture-mode') + 1
        $arguments[$i] = if ($arguments[$i] -eq 'gdi') { 'dxgi' } else { 'gdi' }
    }
    missingProof = { $log.Value = $log.Value.Replace('ITEM_TARGET_VERIFICATION:', 'LOST:') }
    wrongPosition = {
        $log.Value = $log.Value.Replace('ITEM_POSITION_VERIFIED: index=8, logicalRow=1, column=8',
            'ITEM_POSITION_VERIFIED: index=8, logicalRow=1, column=7')
    }
    invalidDetail = { $log.Value += "[2026-12-22T00:00:04Z] EVENT #999999 PANEL_DETAIL_CHECK: changedFields=1, distance=6, fields=12, onTarget=False, accepted=True" }
}
$original = (Get-ChildItem -LiteralPath (Join-Path $source.FullName 'scans') -Directory | Select-Object -First 1).FullName
if ((Get-Content -LiteralPath (Join-Path $original 'scan-summary.json') -Raw | ConvertFrom-Json).Completed -lt 8) {
    throw '반례 테스트에는 내보낸 항목이 8개 이상 필요합니다.'
}
if (Select-String -LiteralPath (Join-Path $original 'scan.log') -Pattern 'LEVEL_STOP_CONFIRMED:' -Quiet) {
    if (Select-String -LiteralPath (Join-Path $original 'scan.log') -Pattern 'LEVEL_STOP_CONFIRMED: .*logicalRow=\d+, column=\d+' -Quiet) {
        $tests['wrongStopPosition'] = {
            $log.Value = $log.Value -replace '(LEVEL_STOP_CONFIRMED: .*?column=)\d+', '${1}0'
        }
        $tests['missingStopPosition'] = {
            $log.Value = $log.Value -replace '(LEVEL_STOP_CONFIRMED: .*?max=\d+), logicalRow=[^\r\n]*', '$1'
        }
    }
    $tests['wrongStop'] = {
        $log.Value = $log.Value -replace '(LEVEL_STOP_CONFIRMED: index=\d+, level=)(\d+)', {
            $_.Groups[1].Value + (([int]$_.Groups[2].Value + 1) % 15)
        }
    }
}
if (Select-String -LiteralPath (Join-Path $original 'scan.log') -Pattern 'VIEWPORT_CONFIRMED: phase=entry' -Quiet) {
    $expectFailure['missingEntry'] = '뷰포트 검증이 불완전합니다|뷰포트 순서가 비정상입니다'
    $tests['missingEntry'] = { $log.Value = $log.Value.Replace('VIEWPORT_CONFIRMED: phase=entry','MISSING: phase=entry') }
    $expectFailure['unresolved'] = '뷰포트 검증이 불완전합니다'
    $tests['unresolved'] = { $log.Value += "`n[2026-12-22T00:00:04Z] EVENT #999999 VIEWPORT_CONFLICT: phase=cell, top=1, expected=1" }
    $summary = Get-Content -LiteralPath (Join-Path $original 'scan-summary.json') -Raw | ConvertFrom-Json
    if ($summary.terminationCode -eq 'item_limit_reached') {
        $expectFailure['extraClick'] = '한도에 도달한 뒤에도 입력이 있었습니다|기준 검수를 통과하지 못했습니다'
        $tests['extraClick'] = { $log.Value += "`n[2026-12-22T00:00:04Z] EVENT #999999 CELL_CLICK: pass=1" }
        $expectFailure['extraWheel'] = '한도에 도달한 뒤에도 스크롤이 있었습니다|기준 검수를 통과하지 못했습니다'
        $tests['extraWheel'] = { $log.Value += "`n[2026-12-22T00:00:04Z] EVENT #999999 ROW_SCROLL_TICK: direction=down" }
    } elseif ($summary.InventoryComplete -and $summary.items -gt 36) {
        $expectFailure['lateEntry'] = '뷰포트 검증이 불완전합니다'
        $tests['lateEntry'] = {
            $entry = [regex]::Matches($log.Value, '(?m)^.* VIEWPORT_CONFIRMED: phase=entry, .*$')[-1].Value
            $log.Value = $log.Value.Replace($entry,'')
            $log.Value = $log.Value -replace '(?m)^(.* VIEWPORT_CONFIRMED: phase=complete, .*)$', ($entry + "`n" + '$1')
        }
        $expectFailure['downgrade'] = '로그 버전이 수집 DLL과 일치하지 않습니다'
        $tests['downgrade'] = {
            $log.Value = $log.Value -replace 'candidate=1\.0\.54(?:-rc\S+)?(?=\s|,|$)', 'candidate=1.0.54-rc3.2-c'
            $log.Value = $log.Value.Replace('VIEWPORT_CONFIRMED:', 'LOST:')
        }
        $expectFailure['missingBottom'] = '뷰포트 검증이 불완전합니다'
        $tests['missingBottom'] = { $log.Value = $log.Value.Replace('VIEWPORT_CONFIRMED: phase=bottom','MISSING: phase=bottom') }
        $expectFailure['wrongOrder'] = '뷰포트 검증이 불완전합니다'
        $tests['wrongOrder'] = { $log.Value = $log.Value.Replace('VIEWPORT_CONFIRMED: phase=tail','VIEWPORT_CONFIRMED: phase=complete') }
        $expectFailure['missingWheel'] = '스크롤 결정이 없거나 순서가 잘못되었습니다|뷰포트 순서가 비정상입니다|기준 검수를 통과하지 못했습니다'
        $tests['missingWheel'] = { $log.Value = $log.Value.Replace(' ROW_SCROLL_TICK:', ' LOST:') }
        $expectFailure['missingTail'] = '뷰포트 검증이 불완전합니다'
        $tests['missingTail'] = { $log.Value = $log.Value.Replace('VIEWPORT_CONFIRMED: phase=tail','MISSING: phase=tail') }
        $expectFailure['missingEnd'] = '뷰포트 검증이 불완전합니다'
        $tests['missingEnd'] = { $log.Value = $log.Value.Replace('VIEWPORT_CONFIRMED: phase=complete','MISSING: phase=complete') }
    }
}
foreach ($test in $tests.GetEnumerator()) {
    $dir = (New-Item -ItemType Directory -Path (Join-Path $out.FullName $test.Key)).FullName
    $meta = Get-Content -LiteralPath (Join-Path $source.FullName 'exit.json') -Raw | ConvertFrom-Json
    $arguments = $meta.arguments
    Copy-Item -LiteralPath (Join-Path $source.FullName 'scans') -Destination $dir -Recurse
    $run = (Get-ChildItem -LiteralPath (Join-Path $dir 'scans') -Directory | Select-Object -First 1).FullName
    $journal = Join-Path $run 'verified-items.jsonl'
    $snapshot = Join-Path $run 'checkpoint.partial.json'
    $path = Join-Path $run 'scan.log'
    $content = Get-Content -LiteralPath $path -Raw
    $log = [ref]$content
    & $test.Value
    $meta | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $dir 'exit.json')
    Set-Content -LiteralPath $path -Value $log.Value -NoNewline
    $rejected = $false
    try { $null = & $verify -Candidate $Candidate -EvidenceDirectory $dir -ReferenceExport $ReferenceExport }
    catch {
        if ($test.Key -eq 'valid' -or $_.Exception.Message -notmatch $expectFailure[$test.Key]) { throw }
        Write-Output "$($test.Key) $($_.Exception.Message)"
        $rejected = $true
    }
    if (!$rejected -and $test.Key -ne 'valid') { throw "예외 기록을 거부하지 않았습니다: $($test.Key)" }
    Write-Output "PASS $($test.Key)"
}
