# Changelog

## 2026-12-24 1.0.54

- 슬롯, 5번 위치의 속성 데미지, 값 앞의 콜론으로 인한 인식 이상 현상이 수정되었습니다. 단일 항목의 부옵션을 완전히 읽지 못한 경우 자동으로 재시도하고, 여전히 확인할 수 없는 경우 해당 항목을 건너뛰고 나머지 결과를 유지합니다.
- 상단 복귀, 스크롤 및 창고 종료 판단 강화, 보조 화면의 스크롤바 인식 개선, 화면 변동으로 인한 우발적인 정지 및 디스크 누락, 일시적인 초점 이탈 또는 상세 새로 고침 지연 등을 줄이고, 드라이브 디스크를 동일한 속성으로 유지합니다.
- 상한값에 도달하면 최대 레벨이 아닌 드라이브 디스크가 중지되거나 적극적으로 취소되거나 중간에 중단되고 인식된 결과 중 일부가 안전하게 유지되며 스캔하지 않은 예전 디스크는 정리되지 않습니다. 예상치 못한 중단 이후에도 로컬 기록에서 결과를 복원할 수 있습니다.
- 여러 스캐너가 동시에 게임을 작동하는 것을 방지합니다. 게임 창이 감지되지 않으면 웹 페이지에 게임을 열고 재시도하기 전에 드라이브 디스크 창고에 들어가라는 메시지가 표시됩니다.
- 이 버전에는 Helper `1.4.0` 이상이 필요합니다. 이전 버전의 Helper는 웹 페이지 메시지에 따라 업데이트될 수 있습니다.

자세한 기술 설명 및 테스트 기록은 [1.0.54 릴리스 노트](design/1.0.54-release.md) 및 [테스트 기록](TESTING.md)을 참조하세요.

## 2026-12-11 Helper 1.4.0 (프로토콜 v5 패킷 캡처 오케스트레이션 및 콜드 스타트 시간 초과 완화)

- `1.4.0`(WebSocket 프로토콜 v5, `capabilities`에 `packet-capture` 추가)로 업그레이드된 Helper, `capture-manifest.json`(스키마 v1) 풀, SHA-256 및 볼륨 확인, 관리형 설치, `zzz-capture-engine.exe` 시작을 위한 일회성 UAC 권한 에스컬레이션, 상태/스냅샷 전달, 작업 취소 정리, OCR 및 패킷 캡처의 전역 상호 배제가 추가되었습니다.
- 자체 포함 OCR 하위 프로세스가 고정 폴링 20초에서 벽시계 45초 예산(`Stopwatch`)으로 시작된 후 내부 WebSocket 핸드셰이크 대기를 조정하여 .NET Desktop Runtime 없이 깨끗한 Win11의 첫 번째 콜드 스타트에서 간헐적으로 발생하는 `child_handshake_timeout` 문제를 해결합니다.
- 기존 OCR 스캔 프로세스, 프로토콜 v4 클라이언트 호환성, NativeAOT 단일 파일 배포 및 내보내기 형식은 변경되지 않습니다.

## 2026-12-02 1.0.53 3.4 드라이브 디스크 이름 카탈로그 추가

- 스캐너 1.0.52(`29aedf08`)를 기반으로 출시되었으며, 드라이브 디스크 OCR 이름 수정 디렉터리 `Data/drive_discs.json`에 버전 3.4용 드라이브 디스크 두 세트만 추가되었습니다: **Star Monument**(`34300`) 및 **Red Wing Nocturne**(`34400`), 해당 `DriveDiscCleaner` 회귀 사용 사례가 추가되었습니다.
- 스캔 탐색, 선택 프레임 벤치마크 확인, 스크린샷 백엔드, OCR 추론, Helper 1.3.1, WebSocket 프로토콜 v4 및 내보내기 구조는 동작 변경 없이 1.0.52와 완전히 동일합니다.
- 당초 계획된 스크롤 속도 향상 작업은 고도화를 위해 2.0.1 브랜치로 이전됩니다.

## 2026-11-28 1.0.52 스크롤 전 벤치마크 확인 선택 프레임

- 일부 높은 DPI/느린 다시 그리기 환경에서 1.0.51에서 스크롤하기 전 기본 프레임 지연 문제를 수정했습니다. 스캐너는 마지막 프로그램 클릭의 그리드 및 스크롤 휠 대수를 기록하고 스크롤 휠을 보내기 전에 선택 프레임가 그리드로 돌아왔는지 지속적으로 확인합니다.
- 벤치마크 확인에 실패하면 안전벨트 그리드를 다시 클릭하고 진단 스크린샷을 저장하세요. 여전히 확인되지 않으면 잘못된 벤치마크가 보조 롤을 트리거한 후 자동 누락 행을 방지하기 위해 중지되고 스크롤 휠이 전송되지 않습니다.
- 완화된 임계값 또는 외부 재시도를 통해 위치 오류를 마스킹하지 않고 스크롤 임계값, 500ms 정산 창, 단일 행 전진 및 1.0.51의 `anchor_grid_movement_conflict` 결정을 보존합니다.
- 게임 다시 그리기 지연과 스크린샷 프레임 지연을 구별하기 위해 새로운 `LastPresentTime` / `AccumulatedFrames` 진단 필드가 DXGI 벤치마크 확인 로그에 추가되었습니다. Helper 1.3.1, WebSocket 프로토콜 및 내보내기 구조는 변경되지 않았습니다.
- 원래 스크롤 속도 향상 작업이 1.0.53으로 연기되었습니다. `docs/design/1.0.53-scroll-speed.md`를 참조하세요.

## 2026-11-26 1.0.51 선택 프레임 앵커포인트 확인을 위한 스크롤 휠 고급화

- Scanner 1.0.49를 기반으로 개발되었습니다. 출시되지 않은 1.0.50 위상 프로브 실험은 별도의 분기에 남아 있으며 병합되지 않습니다.
- 게임 업데이트 후 마지막 행을 클릭해도 더 이상 목록이 스크롤되지 않습니다. 두 개의 내장 프로필은 기본적으로 다시 `WheelVerified`로 변경되고 선택 프레임 앵커 `verify`가 활성화됩니다. 선택한 디스크의 화면 행 번호는 각 스크롤 후에 추적됩니다. 커서가 제거된 후 두 개의 연속 프레임이 일관되고 행이 제출되기 전에 그리드가 안정적입니다. 경계를 넘나드는 두 행과 안정적인 구조적 충돌이 무사히 멈출 것이다.
- 선택된 박스는 좌우 수직 모서리의 기하학과 고유성을 통해 인식되며, 동일한 확장 그리드 프레임이 재사용됩니다. 구조적 검토에서는 대신 카드의 실제 간격 내부 영역을 사용합니다. 이전 분기 시그니처은 `off` 및 폴백 트랜잭션에만 예약되어 있습니다. 신뢰할 수 있는 앵커가 있으면 슬라이더의 작은 변위로 인해 더 이상 행 수가 결정되지 않습니다.
- `--selection-anchor off|shadow|verify|strict`, `--selection-anchor-capture`, `--selection-anchor-eval`, `--wheel-anchor-probe`가 추가되었으며 환경 변수 `ZZZ_SCANNER_SELECTION_ANCHOR`가 우선 순위가 가장 높습니다.
- 벤치마크 정확성 및 종료 코드를 계산하는 앵커 기반 조정 게이트. 제로 변위 자체는 끝을 증명할 수 없으며 슬라이더가 트랙 끝에 도달했다는 독립적인 이중 프레임 증거도 필요합니다. 스캔이 끝나면 마지막 행이 보이고, 숫자가 일치하지 않는 경우 부분은 `inventory_count_mismatch_at_observed_bottom`로 출력됩니다.
- 서로 다른 검증된 셀는 정확히 동일한 속성을 내보낼 수 있습니다. 두 개의 인접한 항목이 정확히 동일한 경우에도 인접 셀 간의 왕복에 대한 증거가 있어야 합니다(위치 증거는 상세 정보 패널이 새로 고쳐졌음을 증명하지 않습니다). 셀 위치는 스크린샷과 함께 변경할 수 없는 값으로 비동기 OCR에 전달되며 같은 셀를 두 번 읽으면 계속 중지됩니다. 벤치마크에서는 동일한 콘텐츠 그룹의 중복 항목과 확인되지 않은 중복 항목, 서로 다른 위치에서 확인된 항목, 확인되지 않은 중복 항목을 각각 계산합니다.
- 다음 번에는 검증/엄격이 "슬라이더 러프 판단 + 2행 앵커 독립 확인"으로 변경되며, 딥 리스트 러프 복구는 최대 2라운드까지 진행됩니다. 확인 전에는 스캔 결과가 생성되지 않습니다.
- 웹 페이지가 이전 `native-edge-click`로 전달되면 스크롤 휠이 대신 사용되며 덮어쓰기 이벤트가 기록됩니다. CLI는 비교를 위해서만 이전 모드를 유지합니다. Helper 1.3.1은 프로토콜 v4에서 변경되지 않았습니다.

## 2026-08-01 1.0.49

- 두 개의 행 고급 모드 `WheelVerified`, `NativeEdgeClick` 및 CLI `--row-advance-mode wheel|native-edge-click`를 추가했습니다. 내장된 2개의 16:9 프로필은 기본적으로 `NativeEdgeClick`를 사용하며 `wheel`는 명시적인 폴백으로 예약되어 있습니다.
- `NativeEdgeClick`는 Adepti 스타일의 맨 아래 행 클릭을 채택합니다. 시각적 행 4를 클릭한 후 목록이 안정적으로 변경되고 게임의 기본 동작에 따라 행이 제출됩니다. 이는 더 이상 `rowsAdvanced == 1`를 증명하지 않습니다. 시각적 행 3 지문이 안정적이고 변경되지 않은 경우 시각적 행 3 지문을 사용하여 목록 하단과 시그니처 충돌을 구별합니다. 선택한 등급은 상세 ROI의 회색 양자화 SHA-256을 사용하고 필터 건너뛰기 등급은 그리드 중심 구조 해싱을 사용하며 상세 캡처를 켜지 않습니다.
- 행 해싱은 버퍼링을 사용하여 제출되며, 판정 전에 카운트가 증가되거나 OCR 대기열에 입력되지 않습니다. 중복된 행은 해제되고 삭제됩니다. 바닥이 관찰되었으나 재고 OCR과 개수가 일치하지 않는 경우 보이는 마지막 행을 스캔한 후 부분적으로 `inventory_count_mismatch_at_observed_bottom`로 출력됩니다.
- 하단 행을 클릭하여 판단을 완료한 후 먼저 선택 상태를 스캔된 시각적 행 2로 이동한 다음 새 시각적 행 3을 읽어 클릭하여 새 행으로 밀려나는 강조 표시된 개체의 상세 정보를 피하거나 등급 프로브에서 A 수준 하이라이트를 S 수준으로 잘못 판단합니다.
- `--edge-scroll-probe --runs 30`, `EDGE_CLICK_*` 진단 및 벤치마크 카운팅을 추가했습니다. `ROW_SCROLL_TICK`는 기본 클릭 진행 중에 생성되지 않으며 자동으로 스크롤 휠 모드로 다시 전환되지도 않습니다.
- `1920x1080` 및 `1280x720`는 모두 GDI/DXGI 첫 번째 푸시 액세스 제어를 각각 30회 완료했습니다. 두 해상도 모두에서 806개의 DXGI 전체 스캔이 액세스 `806/806`, S 레벨 내보내기 `766/766`, 논리 행 `90/90`에 도달했으며 실패, 부분, 중복 및 누락이 0개였습니다.

## 2026-07-30 1.0.48

- 스캔 최종 상태에 첨부 시 권한 예외가 `scan_failed`로 다운그레이드된 경우 1.0.47에서 회귀를 수정했습니다. 세션 진단에 의해 예외가 패키지된 경우에도 `elevation_required` 및 `restart_elevated`는 계속 반환되며 Helper는 요청 시 스캐너의 일회성 UAC 권한 에스컬레이션 다시 시작을 다시 트리거할 수 있습니다.
- Helper는 1.3.1로 계속 동결되며, 브라우저와 Helper 프로토콜은 v4를 계속 사용합니다. 스캔, OCR 및 내보내기 동작은 변경되지 않습니다.

## 2026-07-30 1.0.47

- 공식 버전이 미공개 1.0.46 로컬 후보에서 1.0.47로 업그레이드되었습니다. Helper는 1.3.1로 계속 동결되며 브라우저와 Helper 프로토콜은 v4를 계속 사용합니다.
- 고속 모드는 `Safe + TextCore`를 고정적으로 사용하고, 최소 허용 시간은 120ms이며, 자세한 텍스트와 대상 선택은 각각 2개의 연속 프레임에 대해 안정적입니다. 동일한 지문을 가진 인접한 물체는 인접 셀 왕복 검증을 완료한 후에만 허용될 수 있습니다.
- DXGI는 기본적으로 원시 BGRA 프레임을 직접 사용하고, `ZZZ_SCANNER_DXGI_RAW=0`는 비트맵 경로를 강제로 적용할 수 있으며, `1`는 원시 BGRA 프레임을 강제로 적용할 수 있습니다. 로그에는 정책, 실제 프레임 백엔드 및 대체 이유도 기록되며 GDI 대체 계약은 변경되지 않습니다.
- 원시 프레임은 더 이상 고정 폴링 지연을 중첩하지 않으며, 대상 선택 증거는 두 프레임에 도달한 후 래치되고, 상세 사항은 강력한 변경이 확인된 후 래치되며, TextCore는 더 이상 관련 없는 패널 프로브를 다시 계산하지 않습니다. 이러한 최적화는 120ms, 안정적인 프레임 또는 상세 변경 임계값을 줄이지 않습니다.
- 하향 탐색은 최종 `rowsAdvanced=1`만 허용합니다. 강력한 두 행의 구조적 증거는 항상 차단됩니다. 스크롤 막대가 정확히 한 줄이고 구조적 충돌이 강력한 증거 임계값에 도달하지 않는 경우에만 스크롤 막대가 약한 구조 오판을 덮도록 허용됩니다.
- 벤치마크는 단일 행이 아닌 완성, 2행 적용 범위, 검증되지 않은 인접 중복, 실패한 최종 상태 및 OCR 드레인 불일치를 정확성에 통합하고 정확성 게이트 중 하나라도 실패하면 종료 코드 1을 반환합니다.
- 공식 릴리스 보고서는 소스 코드 제출 시간을 사용하고 OCR 연기의 런타임 시간을 제외하여 동일한 제출, 모델 및 도구 체인이 바이트 단위로 일관된 보고서를 생성하는지 확인합니다.

- 입력 없음 안정화 단계가 만료되면 마지막 프레임이 여전히 엄격한 점수/리드 임계값을 충족하지만 호버 애니메이션으로 인해 안정적인 프레임 차이에 도달하지 못하는 증거의 1/2 행만 목록에서 제거된 후 최종 이중 프레임 확인 기회를 얻습니다. 약한 증거는 여전히 직접 중지되며 최종 릴리스 증거는 여전히 재분류될 수 있으며 확인 전에 논리적 커서가 제출되지 않습니다.
- 상단은 새 버전의 스크롤 막대의 수평 너지와 호환된다는 것을 확인합니다. 5픽셀 감지 밴드는 실제 감지 밴드를 유지합니다.
- 딥 목록의 상단을 재설정하는 최종 솔루션은 실제 스크롤 막대 슬라이더를 감지하여 트랙 상단으로 드래그하는 것입니다. 드래그한 후에도 상단 색상 이중 프레임을 확인해야 합니다. 슬라이더를 인식할 수 없는 경우에만 새 버전의 UI가 트랙 클릭을 단일 페이지 넘기기로 해석하고 모든 깊이에서 0으로 돌아갈 수 없는 것을 방지하기 위해 트랙 클릭으로 다운그레이드됩니다.
- 스크롤 막대 위치에 지정된 행 수는 목록 밖으로 이동하기 전 임시 결과로만 사용됩니다. 또한 고속 모드에서는 안정성을 유지하기 위해 최소 2개의 프레임이 필요합니다. 릴리스 단계에서는 임시 행을 지속적이고 안정적인 증거에 따라 마지막 두 행으로 재분류할 수 있습니다. 논리적 커서는 새 버전의 부드러운 스크롤이 잠시 멈춘 후에도 계속 완료될 때 실수로 중지되는 것을 방지하기 위해 릴리스 후에 최종 결론만 제출합니다.
- 게임이 업데이트된 후 한 줄씩 아래로 스크롤하는 것이 표준 스크롤 휠 스케일 `scrollWheelDelta=-120`를 전송하도록 변경되며, 부드러운 스크롤의 새 버전이 안정적인 증거 수집을 완료할 때까지 포인터가 목록에 유지됩니다. 포인터를 이동한 후 논리적 커서를 제출하기 전에 연속된 두 프레임에 대해 증거의 동일한 1/2 행 구조를 유지해야 합니다. 더 이상 튕김 애니메이션만 트리거하고 새 버전 목록의 흡착 임계값을 넘을 수 없는 단일 `-30` 점수 척도에 의존하지 않습니다.
- 1.0.39의 `scrollBarTop` 단일 픽셀 RGB 결정은 프로필의 `scrollBar=#808080`와 각 채널 26의 허용 오차를 사용하여 목록의 맨 위로 복원됩니다. 지속적인 스크폴백 애니메이션으로 인해 방해를 받는 상단/트랙 밝기 블록은 더 이상 성공의 기초로 사용되지 않습니다.
- 상단 재설정이 제한된 입력으로 변경되었습니다. 입력 전에 최대 3개의 샘플을 가져오고 2개의 연속 일치가 필요합니다. 확인되지 않은 경우 배치당 4개의 위쪽 스크롤 틱을 수행하고 160ms 동안 입력을 완전히 중지하고 각 배치 후에 최대 120틱까지 다시 샘플링합니다. 상단에 도달한 후 즉시 중지하고 하단 스크롤만 수행하고 캡핑 후 강제 재확인을 수행합니다.
- 상단 재설정 시 표준 스크롤은 여전히 엄격하게 제한되어 있지만 상한은 약 9행만 포함하는 12배에서 전체 84행 목록을 포함하는 120배로 늘어났습니다. 4개의 입력마다 중지되고 슬라이더 형상/색상을 사용하는 이중 프레임 포렌식은 상단에 도달하자마자 종료됩니다. Capping 후에도 아직 확인되지 않은 경우 기존 `scan_navigation_failed`를 반환하고, 확인되지 않은 위치에서 `scan_item`가 생성되지 않도록 `visited/queued/completed=0`를 유지합니다. `RESET_TOP_COLOR_PROBE`, `RESET_TOP_SETTLE`, `RESET_TOP_CONFIRMED` 및 `RESET_TOP_FAILED` 로컬 진단이 추가되었습니다.
- 아래로 스크롤하여 `NoMove`, `OneRow`, `TwoRows` 및 `Ambiguous`의 통합 4상태 결정으로 변경합니다. 0 행 변위는 이제 논리적 진행을 반박하는 공식적인 증거이며 `noMove=8 / oneRow=40 / twoRows=60`를 행으로 잘못 분류할 수 있는 느슨한 추정 및 외부 2차 추측을 제거합니다.
- 행 시그니처는 `24x8` 중간 밝기 정규화 구조 샘플링으로 업그레이드되고 국부적 비정상 차이는 최대 10% 제거됩니다. 전역 밝기 변경 및 호버 강조 표시가 더 이상 왼쪽 및 오른쪽 결론을 별도로 스크롤하지 않습니다. 각 휠 틱은 최대 3개 프레임에 대한 증거를 신속하게 수집하고 최대 6개의 작은 틱을 보낼 수 있습니다. 애니메이션 기간 동안 모호성이 발생하면 즉시 입력을 중단하고, 최대 500ms 동안 입력이 없는 안정적인 증거 수집으로 변경되며, 안정화 후 0/1/2 행이 확정됩니다.
- 논리적 상단이 트랜잭션 제출로 변경됩니다. 통합 코디네이터만 한 행 또는 두 행의 변위를 확인한 후 앞으로 이동할 수 있으며, 가장 낮은 전달 행의 하단 행은 삭제됩니다. `ROW_SCROLL_SETTLE_START`, `ROW_SCROLL_SETTLE_ACCEPT`, `ROW_SCROLL_SETTLE_TIMEOUT`가 추가되었으며 벤치마크에는 안정 위상, 이동되지 않음, 모호함 및 오류 전달 카운트와 `no_false_scroll_advance` 게이트 제어가 추가되었습니다.
- 인접한 디스크의 상세 사항이 매우 유사한 경우 더 이상 패널 변경 임계값을 낮추는 데 의존하지 않습니다. 일반 동일한 순위 항목은 대상 선택 변경 안정적인 이중 프레임과 전체 상세 ROI의 결합된 증거를 사용합니다. 첫 번째 항목, 스크롤 후 첫 번째 항목 및 재시도는 먼저 호버 격리된 인접 셀 왕복을 수행한 다음 시각적으로 동등한 안정적인 패널을 허용합니다. `PANEL_TARGET_EVIDENCE` 및 `PANEL_NEIGHBOR_ROUNDTRIP`를 추가했습니다.
- 선택된 변경 프로브는 그리드의 외부 밴드를 샘플링하도록 변경되며, 전체 그리드의 저밀도 샘플링이 새 UI의 선택된 테두리를 놓치는 것을 방지하기 위해 안정적인 로컬 테두리 변경에 가장 높은 차이 분위수 통계가 사용됩니다. 변경 임계값은 변경되지 않고 유지됩니다. Safe/GDI는 최소 180ms를 기다리며 패널 전환 기간 동안 비트맵 폴백이 이전 스크린샷을 재사용하는 것을 방지하기 위해 두 개의 프레임이 안정적이어야 합니다.
- 취소되지 않은 탐색 또는 패널 포렌식 실패로 인해 OCR 대기열에 들어간 스크린샷이 더 이상 삭제되지 않습니다. 스캐너는 대기열을 비우고 `export.partial.json`를 쓰고 `scan-once-result.json`의 기존 필드에 실제 개수가 전달되도록 합니다. `OCR_DRAIN_START/DONE` 및 `ocr_drain_consistency` 액세스 제어가 추가되었으며 브라우저 프로토콜 및 성공 구조는 변경되지 않았습니다.
- 드라이브 디스크의 OCR 이름 수정 디렉터리에 "가시 장미" 및 "예언 깃털 맹세"를 추가했습니다. 이름은 여전히 PP-OCR에서 인식되고 통합 디렉터리를 통해 수정되며 위험도가 높은 Fast OCR 이름 템플릿은 활성화되지 않습니다.
- 1.0.45의 처음 두 가지인 트랜잭션 인식, 창고 사전 비행, 프로토콜 v4 및 내보내기 구조는 변경되지 않습니다.

## 2026-07-22 1.0.45

- 첫 번째 라운드의 처음 두 드라이브 디스크는 트랜잭션 수집으로 변경됩니다. 스캐너는 먼저 A-B-A 엄격한 패널 검증을 수행하고 OCR 대기열에 들어가지 않으며 확인이 완료되기 전에 `scan_item`를 보내지 않습니다. 검증 성공 후 A, B 순서로 항목을 한번에 제출하면 3번째 항목부터 정규 순회가 이어집니다.
- 처음 두 작품의 상세 사항이 너무 유사하면 두 번째 작품이 더 이상 첫 번째 작품을 증명하는 데 의존하지 않습니다. 스캐너는 현재 뷰포트에서 추가 감시 디스크를 찾고 각각 `C -> A` 및 `A -> C -> B`를 통해 처음 두 디스크를 증명합니다. 모든 후보자가 사용할 수 없는 경우 `panel_capture_timeout`를 계속 사용하고 `first_pair_witness_unavailable`로 최종 액세스 제어 이유를 기록합니다.
- `FIRST_PAIR_BOOTSTRAP_START`, `FIRST_PAIR_CAPTURED`, `FIRST_PAIR_WITNESS_ATTEMPT`, `FIRST_PAIR_WITNESS_READY`, `FIRST_PAIR_RECOVERED`, `FIRST_PAIR_COMMIT` 및 `FIRST_PAIR_FAILED` 로컬 진단이 추가되었습니다. 첫 번째 쌍의 대기 시간은 독립적으로 1200ms로 제한되며 일반 패널 재시도는 여전히 600ms를 유지합니다.
- 스캐너 버전이 1.0.45로 업그레이드되었습니다. `scan_item`, `scan_complete`, JSON 내보내기, Helper 프로토콜 v4 및 Helper 1.3.1은 모두 변경되지 않았습니다.
- Windows 스캐너 릴리스에는 `-ScannerOnly` 모드가 추가됩니다. 릴리스 파이프라인은 먼저 고정된 Helper 1.3.1 릴리스 자산의 기존 크기와 SHA-256을 확인하고 SDK 드리프트를 방지하고 다른 바이트를 사용하여 동일한 버전의 Helper를 생성하기 위해 스캐너 이중 패키지, 스캐너 매니페스트 및 보고서만 빌드 및 업로드합니다.

## 2026-07-22 1.0.44

- 스캐너의 5번 위치 주옵션 후보에 '바람 속성 피해 보너스'가 추가되어 S/A/B 등급의 원소 피해 값 범위를 완성하고, 슬롯 이름으로 인식되지 않을 때 항목을 기준으로 5번 위치 추론을 지원합니다. 위치 4와 6은 여전히 슬롯 안전 거부를 트리거합니다.
- 이제 빠른 OCR 지원이 실제 시각적 구성 라우팅에 대해 마스터 속성 템플릿 태그 적용 범위를 확인합니다. 현재 공식 템플릿에는 실제 바람 속성 샘플이 포함되어 있지 않으므로 `mainStat`만 PP-OCR로 대체되고 다른 필드는 계속해서 빠른 인식을 사용합니다. 이후에 경로의 실제 템플릿이 완료된 후 자동으로 복원됩니다.
- 스캐너 버전이 1.0.44로 업그레이드되었습니다. WebSocket, JSON 내보내기 및 Helper 프로토콜은 변경되지 않고 그대로 유지되며 Helper는 계속 1.3.1을 사용합니다.
- 리포지토리 유지 관리는 이제 풀 요청 및 `main` 푸시에 대해 기본 회귀 및 두 개의 릴리스 빌드를 자동으로 수행합니다. 향후 매니페스트에서는 이 저장소 릴리스를 GitHub 대체 버전으로 사용할 것입니다. 이미 출시된 1.0.43/1.3.1 매니페스트와 바이너리는 변경되지 않은 상태로 유지됩니다.

## 2026-07-22 1.0.43 / Helper 1.3.1

- 스캐너 1.0.43에서는 전체 라운드의 첫 번째 항목이 이전 상세 정보 패널을 대상 디스크로 간주할 수 있는 문제를 수정합니다. 첫 번째 항목은 이제 "대상 그리드, 인접 셀 안정, 대상 그리드로 복귀"라는 고정된 검증 루프를 수행하며, 수용 프레임 자체는 계속해서 인접 셀 기준선과 크게 달라야 합니다. 즉각적인 클릭 애니메이션은 더 이상 유효한 스위치로 래치되지 않습니다. 새로운 `FIRST_CELL_BASELINE_CAPTURED`, `FIRST_CELL_REFRESH_REQUIRED` 및 `FIRST_CELL_REFRESH_READY` 진단, 프로토콜 v4 및 스트리밍 필드는 변경되지 않습니다.
- 각 내보내기 라운드 후에 `SCAN_TERMINAL` 최종 개수, 부분, 종료 코드 및 내보내기 파일을 기록합니다. 벤치마크는 이 최종 상태 사용에 우선순위를 두고 CLI 사이드카 및 이전 진행 로그와 호환되며 `export.partial.json`를 읽을 수 있습니다. `non_level_15_stop`는 부분적인 사실을 유지하면서 전체 유효량으로 통계를 정상적으로 종료합니다.
- 릴리스 스크립트는 고정된 Helper 1.3.1의 원래 `SourceRevisionId`를 수정하여 .NET이 자동으로 새 창고 SHA를 작성하고 스캐너를 제출할 때 Helper NativeAOT 바이트를 변경하는 것을 방지합니다. 후보 Helper는 기존 1.3.1 크기 및 SHA-256과 완전히 일치해야 합니다.
- 스캐너 1.0.43은 1.0.42 사전 릴리스 패키지가 이전 앱 로컬 VC 런타임에 혼합된 후 PP-OCRv5 초기화 단계 중에 트리거되는 `0xC0000005`의 릴리스 문제를 수정합니다. 이제 릴리스 스크립트는 동일한 제어 레이아웃에서 14.44.35211 이상의 런타임만 허용합니다. 릴리스는 System32 폴백을 비활성화하고 FDD 및 자체 포함 최종 디렉터리에서 실제 OCR 런타임 스모크를 한 번 실행한 후 패키징을 허용합니다.
- 스캐너 1.0.42는 상세 정보 패널을 4개의 필수 핵심 ROI와 0~4개의 연속 부옵션 ROI 그룹으로 나눕니다. 일반 4개 항목 디스크는 계속해서 단일 프레임 빠른 경로를 사용하고 더 짧은 유효한 꼬리를 안정적으로 확인해야 하며 누락된 중간 오류 쌍의 절반이 거부됩니다. 낮은 계층 S 드라이브는 고정된 12/12 ROI 임계값으로 인해 더 이상 실패하지 않습니다.
- 공식 웹 페이지와 WinForms 스캔 포털이 S 레벨로 고정되었습니다. "비레벨 15 중지 발생" 유지: 결과를 추가하기 전에 트리거 디스크가 중지되고 완료된 디스크는 `export.partial.json`를 씁니다. 예외 및 활성 취소도 취소할 수 없는 엔딩을 사용하여 부분 파일을 작성합니다.
- Scanner WebSocket에 `stream-items-v1` 추가: 항목별 `scan_item`는 변경되지 않고 요약 및 `itemCount`만 최종 상태로 전송되며 이전 클라이언트는 여전히 전체 배열을 얻을 수 있습니다. 온라인 WebSocket 메시지는 압축 JSON으로 변경되고 로컬 내보내기 형식은 계속 유지됩니다.
- Helper 1.3.1은 기존 검사기의 단일 메시지 호환성 제한을 8MiB로 늘리고, `scanner_message_too_large`와 `scanner_transport_failed`를 구별하며, 메시지 펌프, 프로세스 및 중지 경로는 고유한 최종 액세스 제어를 공유하여 이후의 반복되는 추가 프로세스 종료 또는 중지 시간 초과를 방지합니다.
- 스캐너 1.0.41에는 모든 DXGI/GDI 스크린샷, 직렬 보호 프레임 획득, 캡처 소스 전환 및 릴리스를 위한 통합 코디네이터가 추가되었습니다. 기본 스캔 및 입력 가드는 우선 순위가 높은 항목 차단을 사용하며 DXGI에서 GDI로의 다운그레이드도 동일한 중요 섹션에서 원자적으로 완료됩니다.
- 목록 상단은 더 이상 애니메이션으로 인해 방해되는 전체 페이지 이미지의 시그니처로 판단되지 않습니다. 스캐너는 스크롤 막대의 위쪽 슬라이더를 직접 감지하고 처음에 위쪽에 있을 때는 스크롤하지 않습니다. 그렇지 않으면 스크롤 휠 눈금 4개마다 다시 확인하고 최대 눈금이 아직 확인되지 않은 경우에만 명시적인 상단 클릭을 사용하여 첫 페이지에서 위로 180번 반복 스크롤하는 것을 방지합니다.
- Helper 1.3.0은 Scanner WebSocket을 모니터링하고 PID를 동시에 처리합니다. 프로세스가 종료되면 먼저 고유한 `scanner_process_exited` 최종 상태를 반환한 다음 메시지 펌프를 정리합니다. 스캔 활동 상태는 준비를 시작하기 전에 자동으로 설정되며, 스캐너가 더 이상 존재하지 않을 때의 중지 요청이 더 이상 자동으로 삭제되지 않습니다. NativeAOT 오류 수신이 등록된 `HelperErrorMessage`로 변경되어 "로그에 종료가 기록되었지만 웹 페이지가 최종 상태를 수신할 수 없습니다."라는 직렬화 실패를 수정합니다.
- 스캐너 WebSocket 진행이 동기 전달로 변경되고, `Progress<T>`는 취소 후 더 이상 남아 있지 않습니다. 스레드 풀 콜백으로 인해 처리되지 않은 `TaskCanceledException`입니다. 업데이트 패키지 다운로드 후 파일 잠금으로 인한 설치 실패를 방지하기 위해 `.download` 파일을 이동하기 전에 Helper 다운로드 스트림이 명시적으로 해제됩니다.
- 스캐너 1.0.41은 창고 사전 확인을 "`디스크 창고` 제목 의미 + 회색조 그리드/상세 레이아웃" 이중 액세스 제어로 변경하여 청록색 분해 버튼과 S/A/B 등급 색상의 첫 번째 행이 페이지 ID에 미치는 영향을 완전히 제거합니다. 제목과 구조는 연속된 두 프레임 동안 안정적이어야 하며, 창고 번호는 최대 3개의 독립적인 화면에서 두 번 일관된 결과를 얻어야 합니다. 모든 작업이 완료될 때까지 클릭이나 스크롤이 없습니다.
- 스캔하는 동안 스크린샷을 계속 찍던 백그라운드 창고 모니터링을 제거했습니다. 클릭, 스크롤 및 드래그하기 전에 입력 가드는 먼저 정적 제목/카운트 영역을 비교합니다. 빠른 시그니처이 일치하지 않는 경우에만 "제목 OCR + 그리드/상세 구조" 강력 확인을 수행하고, 지속적인 강력 확인 실패 시 `warehouse_context_lost`를 반환합니다. 상세 정보 패널, 선택 및 스크롤 애니메이션이 더 이상 종료 판단에 포함되지 않으며 오류 제목이 "드라이브 디스크 창고 인터페이스를 확인할 수 없습니다"로 변경되었습니다.
- 둔감화 `warehouseHeaderDetected/headerScore/gridStructureScore/layoutScore/countConsensusFrames` 진단이 추가되었습니다. `anchorScore/gridScore/color_profile_unsupported`의 이전 버전은 웹 페이지와 서버에서 여전히 허용되며 이 변경으로 인해 Helper 프로토콜이 업그레이드되지 않습니다.
- `neutral/highlight_clipped/warm_shifted/saturation_shifted/contrast_shifted/unknown` 캡처 공간 분류가 추가되었습니다. 일반적인 HDR 하이라이트 자르기, 야간 모드 및 가벼운 그래픽 색상 조정이 자동으로 호환됩니다. 검정색 프레임, 반전된 색상, 극단적인 필터 또는 인식되지 않은 레이아웃은 여전히 보수적으로 비활성화됩니다.
- 중립적이지 않은 색상 환경에서는 빠른 OCR 지원이 자동으로 꺼지고 PP-OCR이 정식 인식으로 사용됩니다. 원본 인식이 비어 있거나 신뢰도가 낮고 정리가 실패하는 경우 P2-P98 밝기 정규화 재시도만 수행되며 재시도 결과는 여전히 완전한 필드 및 슬롯 검증을 거칩니다.
- 스크롤 끝점은 목록 이미지 시그니처의 연속 비변위 판단을 사용하도록 변경되고, 부옵션 행은 상대적인 배경 밝기 및 텍스트 가장자리 판단을 사용하도록 변경됩니다. `scan_complete` 및 모든 스캔 실패는 비행 전 상태, 색상 분류, 둔감도 점수, 창 크기, DPI, 캡처 백엔드 및 시각적 구성을 반환합니다.
- 로컬 로그는 전체 HSV 및 결정 프로세스를 유지합니다. 웹 원격 측정에는 스크린샷, OCR 텍스트, 창고 번호, 원시 RGB, 기본 경로 또는 예외 스택이 포함되지 않습니다. 기본 회귀는 일반적인 색상 변환, HDR 자르기, 등급 모호성, 실행 전 상태 머신, 상대선 감지 및 밝기 정규화에 대한 적용 범위를 추가합니다.
- 상세 정보 패널 재시도는 더 이상 고정된 80ms 후에 인접 항목에서 대상 항목으로 즉시 클릭하지 않지만, 인접 항목이 대상에 비해 강하게 변경되고 최대 600ms까지 두 개의 연속 프레임 동안 안정화될 때까지 기다립니다. 시간 초과 시 대상 스냅샷은 보수적인 기준으로 사용되며 `PANEL_SELECTION_REFRESH_TIMEOUT`가 기록됩니다.
- 패널의 최종 시간 초과에는 첫 번째 누락된 ROI, 참조/후보 밝기 차이, 허용된 밝기 차이 및 텍스트 가장자리 밀도와 같은 정수 진단이 추가됩니다. 필드는 동일한 행 감지 샘플을 재사용하고 최종 상태에서만 작성하며 원본 색상, 스크린샷 또는 OCR 텍스트를 수집하지 않습니다.

- 스캐너 1.0.39는 상세 패널 시간 초과에 대한 구조적 진단을 추가합니다. 마지막 `visibleRois/totalRois`, 허용 임계값, 패널/선택 변경 상태, 안정적인 프레임, 3번의 재시도, 캡처된 프레임 수, 창 클라이언트 영역, DPI, 실제 캡처 백엔드 및 시각적 구성 ID가 동시에 `PANEL_CAPTURE_TIMEOUT` 로컬 로그에 기록되고 기존 `scan_error.details`를 통해 기본 웹 페이지로 전송됩니다.
- `scan_complete` 새로운 기능은 `queued`, `completed` 및 보안 세션 진단을 집계합니다. 기존 필드는 계속 호환됩니다. 웹 페이지는 이러한 마스크된 필드만 업로드할 수 있으며 스캐너에서 드라이브 배열, 스크린샷, OCR 텍스트, 로컬 디렉터리, 전체 로그 또는 예외 스택을 읽을 필요가 없습니다.
- 새로운 구조화된 패널 시간 초과 진단 계약이 회귀 프로젝트에 추가되었습니다. 현재 17개의 Helper/Scanner 회귀 테스트가 모두 통과되었습니다. 공식 Windows CI는 `-RequireVCRedistLayout`를 사용하여 구축되었으며 이중 패킷 볼륨(FDD `21756850` 바이트, SHA-256 `6488a032b22c9cf907ea3637927b3c8df3b9bd7a04162818c3244cec80d57ea0`)을 통해 제어됩니다. 자체 포함 패킷 `84775658` 바이트, SHA-256 `cc1552a38536b764373c24821af003b7e85adb097f3611653a86783c2a06b037`. 빌드 보고서에서 `vcRuntimeSource=vc-redist-layout`가 확인되었습니다. System32 대체 아티팩트는 공식적으로 출시된 자산으로 허용되지 않습니다. Helper는 이미 출시된 1.2.1을 계속 사용하므로 이 파이프라인에서 동일한 버전의 반복 빌드로 다룰 필요가 없습니다.

- Helper 1.2.1은 1.1.x 업그레이드 막다른 골목을 수정합니다. 부트로더를 다운로드하고 먼저 포트 22355가 실제로 ZZZ Scanner Helper인지 확인한 다음 상태 확인 버전과 일치하도록 고유 프로세스의 이름과 파일 버전을 요구합니다. 이전 프로세스는 사용자 확인, 포트 해제를 기다리고, 고정 경로 복사본을 설치 및 확인하고, 프로토콜을 등록하고, 관리형 Helper를 시작한 후에만 닫힙니다. 알 수 없는 서비스, 여러 후보, 버전 불일치, 취소, 종료 실패 또는 포트 릴리스 시간 초과로 인해 프로세스가 종료되지 않습니다.
- 웹 페이지는 Helper 버전 및 프로토콜을 읽은 후 스캐너 매니페스트를 요청할 수 있습니다. 1.1.x에서는 "다운로드 및 업데이트 Helper"와 "재감지"만 표시합니다. 이전 버전의 프로토콜 v3은 자동으로 `update_helper`를 호출하고 연결이 끊어진 동안 스캔 프로세스를 유지하며 다시 연결한 후에도 OCR을 계속 준비합니다. 자동 업데이트 실패 시 재시도와 수동 다운로드가 모두 제공됩니다.
- 릴리스 스크립트는 헬퍼 프로젝트 버전에서 `launcherMinVersion`를 생성하고, 헬퍼 릴리스 태그는 스캐너 태그에서 분리되며, 헬퍼 자산만 생성하도록 `-HelperOnly`를 지원합니다. Helper 1.2.1은 `8137728` 바이트, SHA-256 `d3c88f1f7556e9bab15f7129e253d2c5527b0f5009a84d52a7a0acd354f326ae`입니다. Scanner 1.0.38 두 개의 기존 패키지는 재구축되거나 교체되지 않았으며 해시는 변경되지 않은 상태로 유지됩니다.

- 1.0.38/Helper 1.2.0 장기 상주 파일을 관리형 Helper 및 핸드셰이크를 완료한 활성 OCR 런타임으로 통합했습니다. Helper는 첫 번째 확인 후 `%LOCALAPPDATA%\ZZZScannerNext\helper`에 설치되며 프로토콜 등록은 호스팅 경로에 고정됩니다. 다운로드한 부트 복사본은 해시가 일관되고 관리 프로세스가 인계된 후에 삭제됩니다.
- 헬퍼 프로토콜이 v3으로 업그레이드되어 `requestId`와 함께 `get_storage_info`, `cleanup_storage` 및 `update_helper`가 추가되었습니다. 저장소 통계는 Helper, 런타임, 설치 패키지, 검색 제품, 로그 및 여유 공간으로 구분됩니다. 정리 실패 경로는 영수증에 기록되어 다음 시작 시 정리 및 재시도됩니다.
- 스캐너 매니페스트가 스키마 v3으로 업그레이드되어 패키지당 파일별 경로, 크기 및 SHA-256이 추가되었습니다. Helper는 ZIP, 임시 추출 디렉터리 및 파일 목록을 확인한 후 ZIP을 삭제합니다. 이후에 아카이브를 유지하지 않고도 누락, 변조 및 예상치 못한 파일을 확인할 수 있습니다.
- 활성 버전은 스캐너 하위 프로세스가 WebSocket 핸드셰이크를 완료한 후에만 원자 영수증을 작성합니다. 다운로드, 압축 해제 또는 시작에 실패하면 이전 활성 버전이 유지됩니다. 다른 버전과 패키지 ID는 업그레이드 실패로 인해 사용할 수 없게 되는 것을 방지하기 위해 새 버전이 인계된 후에만 삭제됩니다.
- 웹 호스팅 스캔은 출력 루트 디렉터리를 `%LOCALAPPDATA%\ZZZScannerNext\outputs`로 마이그레이션합니다. 첫 번째 정리에서는 기록 `runtime/**/Scans`에서 최근에 성공한 제품과 실패한 최신 제품을 마이그레이션하고 나머지 기록 런타임인 ZIP, `.tmp` 및 `.download`를 삭제합니다.
- 독립적인 `helper-manifest.json` 및 트랜잭션 Helper 자체 업데이트가 추가되었습니다. HTTPS, 크기 및 SHA-256 확인을 통과한 후 수정된 파일이 새 프로세스로 교체되고, 시작에 성공하면 백업이 삭제되고, 시작에 실패하면 이전 버전이 복원됩니다. Helper 1.1.0은 수동 전환이 필요하며 EXE를 다시 다운로드하지 않습니다.
- 1.0.38 최종 로컬 릴리스 게이트 패스: FDD `21785760` 바이트, SHA-256 `d63b89fbe07fba77fe641daa33b2aa8f5427f4b93fc95003fefe8c9750f7b78d`; 독립형 패키지 `84835665` 바이트, SHA-256 `39be4d44d2b756db66f36b8308b055495e59ce4174cdb615399ceba293613bf4`; Helper 1.2.0 `8096768` 바이트, SHA-256 `249e2fc2a6226e096ba8094cce5f984d7ff1130344431ced0a74155465937d9b`.

- 루트 디렉터리 사용자 매뉴얼 재작성: `README.md`는 완전한 영어 지침을 제공하고 새로운 `README.zh-CN.md`는 완전한 중국어 지침을 제공합니다. 두 버전 모두 지원되는 시스템과 지원되지 않는 범위를 포괄하며 Helper는 FDD/자체 포함 패키지, 수동 설치, 스캔 작업, 권한 및 UAC, 출력 파일, 구조적 문제 해결, 알려진 제한 사항, 명령줄 및 릴리스 액세스를 자동으로 선택합니다.
- 1.0.37 OpenCvSharp 제거: 모든 ROI에 `System.Drawing.Rectangle` 사용, PP-OCR 전처리가 `Bitmap.LockBits` 기반 자르기, 절반 픽셀 이중 선형 스케일링 및 BGR/NCHW 텐서 쓰기로 변경되었습니다. PP-OCRv5 모델, ONNX 런타임, Fast OCR, DXGI 및 GDI 폴백을 유지합니다.
- 1.0.37 릴리스 스크립트는 프레임워크 종속 및 자체 포함 x64 패키지를 모두 생성하고 스키마 v2 매니페스트, SHA-256, 확장 크기 및 볼륨 보고서를 생성합니다. 릴리스 게이트는 FDD 25MiB, 독립형 90MiB 및 NativeAOT Helper 10MiB입니다.
- 두 패키지 모두 ONNX Runtime에 필요한 VC143 로컬 종속성과 함께 제공됩니다. CI를 사용하려면 제어된 Visual Studio 재배포 가능 레이아웃에서 복사해야 합니다. 이 레이아웃이 누락되면 릴리스가 실패하므로 공식 빌드에서 자동 누락이나 알 수 없는 소스의 DLL 사용을 방지합니다.
- Helper 1.1.0/Protocol v2는 Win10 Build 17763+ 및 Win11 x64 환경 검사, .NET 8 Desktop Runtime 다중 소스 감지, 이중 패키지 자동 선택, 패키지 ID별 캐시 격리, 공간 프리플라이트, FDD 일회성 자체 포함 폴백 및 스크롤 진단 로그를 지원합니다. 스키마 v1은 계속 호환됩니다.
- Helper는 구조적 오류와 `repair_scanner`, `restart_scanner_elevated`, `open_log_folder`, `get_diagnostics` 명령을 추가합니다. 스캐너는 `asInvoker`로 변경되며 대상 게임에 더 높은 권한이 있는 경우에만 `elevation_required`를 반환합니다. 사용자가 UAC를 취소하면 Windows 오류 1223으로 인식됩니다.
- 1.0.37 최종 제품: FDD `21785638` 바이트, SHA-256 `6ead4f1401ea057c706b4ec94ab41d66499240f95c8d6a9051fe71027d9e5404`; 독립형 `84835543` 바이트, SHA-256 `bdef1a3d3d0ecf9917b2618fb46cd04cea6443dbd8b399d9793c6f375a993129`; Helper `7823872` 바이트, SHA-256 `8735147fb1d3061ad410ba162cebf841be815834699faa341aae342e422f2186`. ZIP은 두 개의 연속된 전체 릴리스 SHA와 일치하는 고정 타임스탬프의 경로 순서를 사용합니다.
- Helper 업데이트 신뢰 경계 수정: 공용 네트워크 HTTP/IP 폴백 제거, 원격 매니페스트, 패키지 주소 및 리디렉션은 HTTPS를 사용해야 합니다. 루프백 HTTP는 로컬 개발에만 사용됩니다. 매니페스트에는 스키마, 최소 Helper 버전, 버전 번호, SHA-256, 패키지 크기 및 항목 파일 확인이 추가됩니다.
- 매니페스트 경로 이탈 위험 수정: 스캐너 버전, 항목, 설치 디렉터리, 임시 디렉터리 및 캐시 패키지 경로가 모두 루트 디렉터리 포함 확인을 수행합니다. 알 수 없거나 불유효한인 필드는 다운로드, 삭제 및 권한 상승이 시작되기 전에 실패합니다.
- Helper는 더 이상 EXE 존재 여부에만 기반하여 런타임을 재사용하지 않습니다. 캐시된 ZIP은 크기/SHA-256 확인을 다시 통과해야 하며, 설치된 파일은 파일별로 ZIP과 일치해야 합니다. 출력 디렉터리가 아닌 파일이 손상되거나 변조되었거나 추가 파일이 있으면 자동 복구가 실행됩니다.
- 레거시 스캐너 WebSocket이 모든 웹 페이지에서 연결될 수 있는 문제를 수정했습니다. 토큰 없이 직접 연결은 허용 목록 Origin에서 이루어져야 하며 CORS는 더 이상 와일드카드를 반환하지 않습니다. WebSocket 메시지는 256KiB로 제한되며 교차 연결 전역 스캔 상호 배제가 추가됩니다.
- 브라우저 연결이 끊어진 후 스캐너 하위 프로세스의 나머지 권한을 수정했습니다. `BrowserSession`가 종료되면 내부 WebSocket이 해제되고 하위 프로세스가 종료됩니다. 하위 프로세스의 연결 실패 경로도 완전히 지워집니다.
- WebSocket 닫기를 수신한 후 스캐너 호스트와 Helper는 클라이언트 `CloseAsync` 중단 및 세션/하위 프로세스 정리 지연을 방지하기 위해 표준 닫기 확인을 반환합니다.
- 통합 고속 모드 기본값: GUI, CLI 및 WebSocket은 `ScanModeDefaults`를 공유하고 고속 모드는 `early-one-row + adaptive-early-full-roi + recover`를 사용하며 종료 후 `safe + safe + recheck`를 복원합니다.
- 릴리스 버전 드리프트 수정: `publish-slim.ps1 -Version`는 어셈블리/파일 버전을 작성하고 생성된 EXE를 확인합니다. csproj에서 기본 버전 읽기 및 `-OutputRoot` 격리 확인 릴리스 사용을 지원합니다. `AppInfo.Version`는 대신 어셈블리 버전을 읽습니다.
- 프로필 조회가 대소문자를 구분하지 않는 엄격한 일치로 변경되었습니다. 알 수 없는 프로필 또는 빈 프로필 파일은 명시적으로 실패하며 첫 번째 프로필은 더 이상 게임 창을 작동하는 데 자동으로 사용되지 않습니다.
- 다운로드 프로토콜, 매니페스트/경로 탐색, 런타임 무결성, 실제 WebSocket 원본/토큰 핸드셰이크, 빠른 모드, 프로필 및 어셈블리 버전 회귀를 다루는 타사 테스트 종속성 없이 `Tests/ZZZ-Scanner.Next.RegressionTests.csproj`를 추가했습니다.
- 1.0.36 슬롯 안전 핫픽스: Fast OCR 지원이 실행 중일 때 `name` 필드가 강제로 비활성화됩니다. `name`는 여전히 섀도우/평가/훈련을 유지하지만 공식 내보내기는 항상 PP-OCR로 대체됩니다. 캘리브레이터는 패키지 이름 템플릿의 잘못된 수용으로 인해 발생하는 슬롯 오염을 방지하기 위해 더 이상 `name`가 자동으로 지원에 들어가는 것을 허용하지 않습니다.
- 1.0.36 내보내기 전에 슬롯 하드 검증 및 벤치마크 허용 표시기를 추가했습니다: `slot_out_of_range_count`, `slot_mainstat_violation_count`, `slot_fixed_value_violation_count`, `slot_safety_pass`. 이전 불량 샘플 `runtime\1.0.34\Scans\2026-07-02-18-34-09-134-pf38-77d5`를 재생하면 `slot_safety_pass=false`(`slot_mainstat_violation_count=18`, `slot_fixed_value_violation_count=19` 포함)가 올바르게 결정됩니다.
- 1.0.36 템플릿 `Data\ocr_fast_templates.json`는 모든 `name` 정책의 `AssistEnabled`를 false로 설정하여 8275 v6 템플릿 샘플을 남겼습니다. 템플릿 SHA-256은 `814e28114378756e7c541c0efe6cfa2469e1e723d0498ba8e73edea58266a076`입니다.
- 1.0.36은 `publish 1.0.36`로 출시되었으며 웹 페이지용 `Scans` 없이 재생성된 배포 패키지 `dist\ZZZ-Scanner.Next-win-x64-1.0.36-web.zip`, 크기 `47231570` 바이트, SHA-256 ~ `d885c0aef6da61cfcbf994ad2b4e712a31efe8bd87631260fe4f87ea8711c63d`; `dotnet build ZZZ-Scanner.Next.csproj -c Release` 통과, 경고 0 / 오류 0. 로컬 스캔 `publish 1.0.36\Scans\2026-07-09-16-07-11-507-p2784-e284` 120개가 수용을 통과했습니다: `Completed=120`, `Failed=0`, 중복 내보내기 0, `IncompleteRoi=0`, `slot_safety_pass=true`, `profile_route=exact:7`.
- 1.0.35에는 WebSocket `scan_req.processName` 지원이 추가되었습니다. 웹 페이지에서 "Cloud Zero"를 선택하면 `Zenless Zone Zero Cloud`를 전달할 수 있습니다. 스캐너는 기본 `ZenlessZoneZero` 프로세스 이름을 덮어쓰고 `visualProfileClient=cloud`와 함께 1.0.34에 내장된 클라우드 정확한 프로필을 적중합니다. `processName`가 전달되지 않으면 로컬 기본 동작이 유지됩니다.
- 1.0.35에서는 프레임워크 종속 게시를 사용하여 `publish 1.0.35`를 재생성하고, `Scans`를 제외하고 이를 `47228425` 바이트 크기와 `2a10aa3dc92e50c7ea930d75eda82fef741eff16e8c39f2839240b6fc36b0255`의 SHA-256 크기로 웹 배포 패키지로 압축했습니다. `dotnet build ZZZ-Scanner.Next.csproj -c Release` 통과, 경고 0개/오류 0개.
- 1.0.34 "로컬 세 번째 기어 + 윤주 영역 제로 대형 창 + 윤주 영역 제로 일반 창 + 윤주 영역 제로 전체 화면"의 v6 Fast OCR 병합 템플릿을 `local-1280x720-current`, `local-1600x900-current`, `local-1920x1080-current`, `cloud-1592x896-current`, `cloud-1440x808-current`, `cloud-1920x1080-current`를 포함하는 공식 `Data/ocr_fast_templates.json`로 업그레이드합니다. 템플릿 `Version=6`, `Feature=canonical-ahash-dhash-vhash-edge-16x16-v6`, `templates=8275`, `ProfileFieldPolicies=42`, `FamilyFieldPolicies=14`. 공식 템플릿에서는 훈련을 위해 `SourceImage`의 로컬 경로를 지웠으며 SHA-256은 `481a7d08e02c514bce3188f6cf04a6126404417e3c1788ed940df8f6ad12c26a`입니다.
- 윤주 디스트릭트제로 전체화면의 실제 클라이언트 영역은 `1920x1080`, DPI 96으로 감지되며, 프로필은 `cloud-1920x1080-current`입니다. 이 프로필은 3라운드의 클린 섀도우 수집 훈련(모두 `Completed=120`, `Failed=0`, 반복 내보내기 0, `IncompleteRoi=0`, `overlap_hard_stop_count=0`, `row_scroll_overshot_count=0`)을 사용합니다.
- 클라우드 전체 화면 v6 보정 `false_accepts=0`; `level/mainStat/subStat1/subStat2/subStat3/subStat4`는 기본적으로 활성화되어 있으며, `name`는 `85.000%` 수용률로 인해 PP-OCR을 계속 비활성화하고 폴백합니다.
- 클라우드 전체 화면 별도 v6 인덱스 120개 항목 지원 허용 디렉터리 `publish 1.0.34\Scans\2026-07-02-17-15-45-213-pd14-db93`: `completed_per_sec=3.780`, `Completed=120`, `Failed=0`, 반복 내보내기 0, `IncompleteRoi=0`, `ocr_backlog_max=1`, `profile_route=exact:7`, `fast_accepted_per_item_avg=5.992`, `ppocr_roi_per_item_avg=6.008`.
- 클라우드 전체 화면 게시 카탈로그 내장 템플릿 120개 수용 카탈로그 `publish 1.0.34\Scans\2026-07-02-17-21-34-514-p6c68-5211`: `completed_per_sec=3.728`, `Completed=120`, `Failed=0`, 반복 내보내기 0, `IncompleteRoi=0`, `profile_route=exact:7`, `fast_accepted_per_item_avg=5.992`, `ppocr_roi_per_item_avg=6.008`.
- 클라우드 전체 화면 기본 유효 전체 허용 디렉터리 `publish 1.0.34\Scans\2026-07-02-17-22-33-432-pb00-a556`: 내장된 릴리스 패키지 `Data\ocr_fast_templates.json`, `Completed=466`, `Failed=0`, `completed_per_sec=4.048` 및 반복 내보내기 0을 사용합니다. `IncompleteRoi=0`, `overlap_hard_stop_count=0`, `row_scroll_overshot_count=0`, `profile_route=exact:7`, `fast_accepted_per_item_avg=5.961`, `ppocr_roi_per_item_avg=6.039` `ocr_backlog_max=1`; 467번은 레벨 15가 아닌 `구름 세트 S 12/15`로 감지되어 웹 페이지 가져오기 규칙에 따라 중지됩니다.
- 윤주존 일반창의 실제 클라이언트 영역 감지는 `1440x808`, DPI 96 이고, 프로필은 `cloud-1440x808-current` 입니다. 이 프로필은 `MaxItems=120 --collect-visual-profile` 섀도우 컬렉션의 3라운드를 완료했으며, 3라운드는 모두 `Completed=120`, `Failed=0`였으며 0, `IncompleteRoi=0`, `overlap_hard_stop_count=0` 및 `row_scroll_overshot_count=0`를 반복적으로 내보냈습니다.
- 클라우드 일반 창 v6 보정 `false_accepts=0`; `level/mainStat/subStat1/subStat2/subStat3/subStat4`는 기본적으로 활성화되어 있으며, `name`는 `82.778%` 수용률로 인해 PP-OCR을 계속 비활성화하고 폴백합니다.
- 클라우드 공통 창 별도 v6 인덱스 120개 항목 지원 허용 디렉터리 `publish 1.0.34\Scans\2026-07-02-16-44-59-913-p738-b64c`: `completed_per_sec=3.868`, `Completed=120`, `Failed=0`, 반복 내보내기 0, `IncompleteRoi=0`, `ocr_backlog_max=1`, `profile_route=exact:7`, `fast_accepted_per_item_avg=5.900`, `ppocr_roi_per_item_avg=6.100`.
- 템플릿 클라우드 일반 창 연기 디렉터리 `publish 1.0.34\Scans\2026-07-02-16-48-24-860-p2d00-835f`에 120개의 내장 템플릿을 병합합니다: `completed_per_sec=3.646`, `Completed=120`, `Failed=0`, 반복 내보내기 0, `IncompleteRoi=0`, `profile_route=exact:7`, `fast_accepted_per_item_avg=5.917`, `ppocr_roi_per_item_avg=6.083`, 게시된 디렉터리의 내장 템플릿이 엄격한 라우팅 하에서 클라우드 일반 창에 직접 도달할 수 있는지 확인합니다.
- 클라우드 공통 창의 기본 유효 전체 수용 디렉터리는 `publish 1.0.34\Scans\2026-07-02-16-57-32-843-p3224-e657`입니다. 내장된 릴리스 패키지 `Data\ocr_fast_templates.json`, `Completed=466`, `Failed=0`, `completed_per_sec=4.036`를 사용하고 내보내기 0을 반복합니다. `ocr_backlog_max=1`; 467번은 레벨 15가 아닌 `구름 세트 S 12/15`로 감지되어 웹 페이지 가져오기 규칙에 따라 중지됩니다.
- 윤주구 영대창의 실제 클라이언트 영역 검출은 `1592x896`, DPI 96이고, 프로파일은 `cloud-1592x896-current`입니다. 이 프로필은 `MaxItems=120 --collect-visual-profile` 섀도우 컬렉션의 3라운드를 완료했으며, 3라운드는 모두 `Completed=120`, `Failed=0`였으며 0, `IncompleteRoi=0`, `overlap_hard_stop_count=0` 및 `row_scroll_overshot_count=0`를 반복적으로 내보냈습니다.
- Cloud Big Window v6은 휠 `false_accepts=0` 전반에 걸쳐 보정됩니다. `level/mainStat/subStat1/subStat2/subStat3/subStat4`는 기본적으로 활성화되어 있으며, `name`는 `85.556%` 수용률로 인해 PP-OCR을 계속 비활성화하고 폴백합니다.
- 클라우드 대형 창 별도의 v6 인덱스 120개 항목 지원 허용 디렉터리 `publish 1.0.33\Scans\2026-07-02-15-55-50-424-p64ec-f3d4`: `completed_per_sec=3.864`, `Completed=120`, `Failed=0`, 반복 내보내기 0, `IncompleteRoi=0`, `ocr_backlog_max=1`, `profile_route=exact:7`, `fast_accepted_per_item_avg=5.958`, `ppocr_roi_per_item_avg=6.042`.
- 30개의 연기 디렉터리 `publish 1.0.33\Scans\2026-07-02-16-00-24-632-p2bac-9906`: `Completed=30`, `Failed=0`, 중복 내보내기 0, `IncompleteRoi=0`, `profile_route=exact:7`, `fast_accepted_per_item_avg=6.000`, `ppocr_roi_per_item_avg=6.000`가 있는 템플릿 클라우드 큰 창을 병합하고 클라우드 프로필이 엄격하고 정확한 라우팅을 따르고 로컬 템플릿을 오용하지 않는지 확인합니다.
- 이번 라운드에서 필요에 따라 `publish 1.0.34`를 덮고 풀어줍니다. 릴리스 빌드 및 프레임워크 종속 게시 통과 모두 경고 0/오류 0입니다. 릴리스 패키지의 내장 템플릿 해시는 공식 `Data`, exe `FileVersion=1.0.34.0`와 일치합니다.
- `scripts/publish-slim.ps1 -Version 1.0.34`는 웹 배포 패키지 `dist\ZZZ-Scanner.Next-win-x64-1.0.34.zip`를 재생성했으며 크기는 `115521420`바이트이고 SHA-256은 `7956191c3894b875851e27199545311703d0cc8a1a141568e9101929ab1db7c0`입니다. zip에는 정리된 `Data/ocr_fast_templates.json`가 포함되어 있습니다.
- 1.0.34 클라우드 대형 창 기본 유효 완전 수용 디렉터리 `publish 1.0.34\Scans\2026-07-02-16-12-06-487-p4320-ff38`: 내장된 릴리스 패키지 사용 `Data\ocr_fast_templates.json`, `Completed=466`, `Failed=0`, `completed_per_sec=3.963`, 반복 내보내기 0, `IncompleteRoi=0`, `overlap_hard_stop_count=0`, `row_scroll_overshot_count=0`, `quick_accept_count=0`, `profile_route=exact:7`, `fast_accepted_per_item_avg=5.726`, `ppocr_roi_per_item_avg=6.274`, `ocr_backlog_max=2`; 467번은 레벨 15가 아닌 것으로 감지되어 웹 페이지 가져오기 규칙에 따라 중지됩니다.
- 1.0.33 `local-1280x720-current`, `local-1600x900-current`, `local-1920x1080-current`를 포함하는 3단 로컬 해상도 v6 Fast OCR 후보 템플릿을 공식 `Data/ocr_fast_templates.json`로 업그레이드했습니다. 템플릿 `Version=6`, `Feature=canonical-ahash-dhash-vhash-edge-16x16-v6`, `templates=719`, `ProfileFieldPolicies=21`, SHA-256은 `c5b18d4abcd612a4a406f10fc3214e9746f685f403b81c2303cb018b21890a0a`입니다.
- 세 가지 해상도 수준 모두 120개의 지원과 기본 유효 전체 스캔 수용을 완료했습니다. 기본 유효 전체 용량은 웹 페이지의 공식 가져오기 경로와 일치하는 첫 번째 비레벨 15 드라이브 디스크가 발견될 때 `StopAtNonLevel15=true`가 유지되고 중지됨을 의미합니다. `--include-non15` 전체 위치 판독에는 여전히 후속 부분 ROI 설계가 필요하며 이번 기본 수용 라운드에는 포함되지 않습니다.
- 세 가지 기어의 기본 유효 최고 속도: 1280x720 `4.096/s`, 1600x900 `4.201/s`, 1920x1080 `4.052/s`; 세 휠는 모두 `Failed=0`, 반복 내보내기 0, `IncompleteRoi=0`, `overlap_hard_stop_count=0`, `row_scroll_overshot_count=0`, `quick_accept_count=0`, `profile_route=exact:7`입니다.
- 대신 `.gitignore`는 실험 템플릿 `Data/ocr_fast_templates*.json`를 계속 무시하지만 검증된 공식 `Data/ocr_fast_templates.json` 제출을 허용합니다.
- 1.0.32 `strict`에 대한 빠른 OCR 지원의 기본 경로를 강화합니다. 정확한 프로필 템플릿만 내보내기에 참여합니다. `family/compatible/auto`는 알 수 없는 해상도에 대한 유사한 템플릿의 오용을 방지하기 위해 명시적인 실험 경로로 유지됩니다.
- 여러 v6 정식 인덱스를 병합하는 데 사용되는 `--ocr-fast-merge-indexes <output.json> <index1.json> <index2.json> [...]`가 추가되었습니다. 프로필별 정책은 병합 중에 유지되며 글로벌/패밀리 정책은 더 엄격한 임계값을 채택합니다.
- `selection_changed_stable_full_roi` 커버를 조입니다. 스크롤, 재시도/대체/복구 장면 또는 선택 변경 시간 후 첫 번째 프레임에 명확한 양수 값이 없으면 `PANEL_SELECTION_ONLY_BLOCKED`가 기록되고 오래된 재시도가 수행되며 이전 패널은 더 이상 대기열에 추가되지 않습니다.
- 약한 패널 변경 및 조기 패널 변경 보호 추가: 동일한 행의 인접한 셀에 약한 프로브 변경만 있거나 클릭 후 25ms 이내에 신뢰할 수 없는 변경이 있는 경우 `PANEL_WEAK_CHANGE_BLOCKED`가 기록되고 오래된 재시도가 트리거되어 인접한 셀에 이전 패널이 반복적으로 입력되는 것을 방지합니다.
- `--scan-benchmark`에는 선택 전용/약한 변경 위험을 찾아내고 Fast OCR이 정확한 프로파일을 사용하는지 확인하는 데 사용되는 `selection_only_accept_count`, `post_scroll_selection_only_blocked_count`, `weak_panel_change_blocked_count` 및 `fast_exact_profile_accept_count`가 추가되었습니다.
- 1.0.31에는 Fast OCR v6 템플릿 기능이 도입되었습니다. `--feature v6`는 ROI 텍스트 코어에서 표준 자르기를 수행한 다음 회색조, 가로 차이, 세로 차이 및 가장자리 그라데이션 해시를 생성합니다. v3/v4 인덱스는 여전히 읽기 호환성을 유지합니다.
- 빠른 OCR 프로필 라우팅은 `family` 모드를 기본값으로 추가합니다. 정확한 프로필에 우선순위가 부여됩니다. 정확하지 않으면 동일한 `client + aspect bucket + dpi bucket + quality` suite 템플릿만 허용됩니다. `compatible/auto`는 알 수 없는 환경에서 직접적인 전역 폴백을 피하기 위해 명시적인 탐색 경로로 예약되어 있습니다.
- `--ocr-fast-calibrate-visual-profiles`는 인덱스에 `ocr_fast_family_calibration.csv` 및 `FamilyFieldPolicies`를 씁니다. 프로필/패밀리 필드 활성화에는 여전히 크로스 휠/크로스 프로필 제로 오류 수용이 필요합니다.
- `visual_profile.json`는 `ProfileFamilyId`를 추가합니다. `scan.log`는 `FAST_OCR_PROFILE_FAMILY_ROUTE`를 추가합니다. `ocr_fast_assist.csv`, `ocr_fast_shadow.csv` 및 `ocr_fast_eval.csv`는 소스 suite, 표준 자르기 및 시간이 많이 걸리는 필드 기능을 추가합니다.
- `--collect-visual-profile`의 요청된 프로필 형상이 실제 창 클라이언트 영역과 일치하지 않는 경우 요청된 레이블은 런타임 중에 유지되지만 교육/지원은 감지된 프로필을 사용하고 `ProfileGeometryStatus=requested_mismatch_detected_fallback:*`를 기록하여 샘플이 잘못된 해상도 템플릿에 기록되는 것을 방지합니다.
- `--scan-benchmark`는 `profile_family_id`, `fast_accept_by_profile_family`, `canonical_crop_fallback_rate` 및 `v6_feature_ms_*`를 추가합니다. 이는 v6이 실제로 너무 많은 정식 폴백 없이 현재 suite을 포괄하는지 여부를 결정하는 데 사용됩니다.
- 1.0.31은 이 연기 라운드에 의해 생성된 v6 템플릿을 `Data/ocr_fast_templates.json`에 복사하지 않습니다. 공식 템플릿에는 여전히 각 시각적 프로필에 대해 최소 3라운드의 섀도우 데이터가 필요하며 릴리스 데이터를 입력하기 전에 교차 검증을 통과합니다.
- 1.0.30에는 다중 환경 비전 프로필이 도입되었습니다. `--collect-visual-profile`, `--visual-profile-client`, `--visual-profile-quality` 및 `--profile-routing strict|family|compatible|auto`가 추가되었습니다. `visual_profile.json`는 요청/감지된 형상, DPI를 기록하고 백엔드 및 라우팅 결정을 캡처합니다.
- 빠른 OCR 템플릿 인덱스는 프로필 라우팅을 지원하여 동일한 프로필 템플릿에 우선 순위를 부여합니다. 호환 모드는 동일한 클라이언트/유사한 종횡비 템플릿을 시도하고 자동은 전역으로 대체됩니다. `scan.log` 및 벤치마크에는 `PROFILE_HEALTH_*`, `FAST_OCR_PROFILE_ROUTE`, `profile_detected_geometry`, `profile_route` 및 `health_fallback_count`가 추가되었습니다.
- `--collect-visual-profile`는 기본적으로 빠른 OCR 지원을 끄고 그림자 데이터 세트 및 보수적인 패널/스크롤 전략을 켭니다. 각 수집 라운드 전 보안 프로토콜 항목으로 적합합니다.
- Helper 릴리스가 NativeAOT + 소스 생성 JSON으로 변경되었으며, `ZZZ-Scanner-Helper.exe`는 ~67.6MB에서 7.4MB로 감소되었으며 로컬 HTTP `/` 및 `/token`를 통해 감지되었습니다.
- 슬리밍 Helper 및 스캐너 zip을 균일하게 생성하기 위해 `scripts/publish-slim.ps1`를 추가했습니다.
- 자체 포함된 스캐너는 출시 후 사용되지 않는 FFmpeg 비디오 DLL, PDB, 디버그/진단 파일, 기본 가져오기 lib 및 `Scans`/`StabilitySuites` 출력 디렉터리를 자동으로 제거합니다. `1.0.28` OCR zip이 ~129.9MB에서 115.2MB로 줄었습니다.
- 동일한 OCR 모델, 입력 프로그램 및 1.0.28 매니페스트 프로토콜을 유지합니다. .NET 런타임 추가를 방지하거나 사용자에게 호환성 위험을 제거하기 위해 WinForms 트리밍은 활성화되지 않습니다.

## 2026-07-01 1.0.28 전체 스캔 스크롤 충돌 자가 치유

- `OverlapConflictMode=strict|recheck|recover`가 추가되었으며, CLI 매개변수는 `--overlap-conflict-mode strict|recheck|recover`입니다. 일반 모드의 기본값은 `recheck`이고, `--fast-mode`의 기본값은 `recover`입니다.
- 중복된 시그니처 스캔에서 `scrollRows`와 `signatureRows` 사이에 불일치가 발생하는 경우 약한 두 행 시그니처은 더 이상 심각한 오류로 직접 간주되지 않습니다. 이제 `RowAdvanceEvidence`는 최대 3프레임까지 녹화 및 검토됩니다. 약한 증거는 스크롤 검증을 계속할 수 있으며, 강력한 2차 증거는 수용되기 전에 스캔된 논리적 행 범위 확인을 통과해야 합니다.
- `scan.log` 시작 부분에 `AppVersion`, 어셈블리/파일 버전, exe 경로, exe 수정 시간 및 런타임 디렉터리를 추가했습니다. WebSocket `hello/pong/scan_complete/scan_error`는 동일한 스캐너 진단 정보를 반환합니다.
- `--scan-benchmark` `overlap_conflict_*`, `overlap_hard_stop_count`, `full_scan_expected`, `full_scan_complete`, `missing_logical_rows_count`, `scanned_logical_rows_count` 및 `total_rows`가 추가되었습니다.
- 이전 게시 디렉터리를 덮어쓰지 않고 `publish 1.0.28`에 게시합니다. `dotnet build -c Release`, 독립형 게시, `npm run test:scanner-bridge` 및 `npm run build:pages`가 모두 통과되었습니다.
- 1.0.28 벤치마크를 사용하여 1.0.26 웹 페이지 오류 디렉터리 `C:\Users\ZZT\AppData\Local\ZZZScannerNext\runtime\1.0.26\Scans\2026-07-01-00-22-11-662-p904c-c955`를 검토합니다. `overlap_conflict_count=1`, `full_scan_expected=true`, `full_scan_complete=false`, `missing_logical_rows_count=41`로 인식되며 전체 스크롤 충돌 중단으로 명확하게 위치할 수 있습니다.
- `zzz_calculator` 매니페스트와 브리지가 스캐너 `1.0.28`에 동기화되었습니다. 웹 페이지의 기본 페이로드에는 `overlapConflictMode="recover"`가 추가되고 스캔 실패 팝업 창에는 스캐너 버전과 런타임 디렉터리가 표시됩니다.

## 2026-06-29 1.0.27 시나리오 패널 하한 및 스크롤 틱 매트릭스

- `PanelFloorMode=static|scene-adaptive`, CLI 사용 가능 `--panel-floor-mode static|scene-adaptive`가 추가되었습니다. `scene-adaptive`는 동일한 행의 일반 클릭만 허용하여 패널의 최소 대기 시간을 줄입니다. 워밍업, 스크롤 후 첫 번째 프레임, 시각적 두 번째 행 스캔, 재시도/대체 장면은 계속해서 보수적입니다.
- 공동 행 클릭, 스크롤 후 첫 번째 프레임 및 스크롤 틱 대기의 명시적인 테스트를 위해 `--same-row-panel-min-accept-floor <100..120>`, `--post-scroll-panel-min-accept-floor <100..120>` 및 `--scroll-tick-delay-ms <50..80>`를 추가했습니다. 90ms의 하한은 계속해서 후보 행렬에 입력되지 않습니다.
- `--capture-stability-suite`는 DXGI 기본값인 DXGI `floor110 + postscroll adaptive`, `scene-adaptive same-row105 postscroll110 + scroll60`, `scene-adaptive same-row100 postscroll110 + scroll60`, `scene-adaptive same-row105 postscroll110 + scroll50`를 실행하도록 수정된 `--suite-profile speed-1.0.27`를 추가합니다.
- `CELL_TIMING` 및 `--scan-benchmark`는 `panel_floor_mode`, `same_row_panel_floor_ms`, `post_scroll_panel_floor_ms`, `floor_wait_limited_count/ms`, `panel_accept_elapsed_vs_floor_ms` 및 `scroll_tick_delay_ms`를 추가하여 실제로 최소 대기 시간으로 제한되는지 확인합니다.
- 이전 게시 디렉터리를 덮어쓰지 않고 `publish 1.0.27`에 게시합니다. 자체 포함 게시 패스가 있는 `dotnet build -c Release`, 경고 0개/오류 0개.
- 일반 모드 30개 카탈로그 `publish 1.0.27\Scans\2026-06-29-21-30-56-768-p3474-58f7`: 실패 0, 중복 0, `IncompleteRoi=0`, `quick_accept_count=0`, `row_scroll_overshot_count=0`, 모두 검수.
- 30피스 스모크 스위트 `publish 1.0.27\StabilitySuites\capture-dxgi-20260629-213240`: 5명의 후보자가 모두 정답에 검수했습니다.
- 완전한 5라운드 세트 `publish 1.0.27\StabilitySuites\capture-dxgi-20260629-213516`: 5명의 후보자 모두 5/5 정확성 통과, 0 실패, 0 반복, `IncompleteRoi=0`, `quick_accept_sum=0`, `row_scroll_overshot_sum=0`를 가졌습니다. 5라운드 최고의 후보는 `scene105/post110/scroll50`, `completed_per_sec_min=3.615`, `avg=3.641`, `p90=3.674`로 3.8/s 목표에 도달하지 못했습니다.
- 최고의 후보 10라운드 모음 `publish 1.0.27\StabilitySuites\dxgi-scene105-post110-scroll50-final10-20260629-215153`: 10/10 라운드 정확성 통과, `completed_per_sec_min=3.574`, `p10=3.589`, `avg=3.624`, `p90=3.685`. 1.0.26 이하의 가장 안정적인 후보인 `3.719/s`이므로 기본 고속 모드는 업그레이드되지 않습니다.
- 느린 OCR 압력 디렉터리 `publish 1.0.27\Scans\2026-06-29-21-59-48-046-p7310-fe07`: `adaptiveThrottleMs_avg=194.167ms`, `adaptiveThrottleMs_max=300ms`, 실패 0, 반복 0, `IncompleteRoi=0`; 자동 배압은 대기열 압력이 작은 경우에도 여전히 적용됩니다.
- 상호 배제 보호 강한 연기 테스트: 먼저 120개 고속 DXGI 스캔을 시작한 다음 스캔에서 두 번째 `--scan-once --max-items 1`를 시작합니다. 스캔된 디렉터리 수는 증가하지 않습니다. 첫 번째 디렉터리 `publish 1.0.27\Scans\2026-06-29-22-07-32-729-p1c2c-c8cf`가 정상적으로 완료되고 완전히 통과되었습니다.
- 결론: 1.0.27에 추가된 새로운 장면 하한 및 스크롤 틱 진단은 안정적이고 사용 가능하지만 순 속도 증가를 가져오지는 않습니다. 기본 권장 사항은 여전히 장면 적응형으로 전환하지 않는 것입니다. 속도를 쫓고 싶다면 1.0.26의 DXGI `--panel-min-accept-floor 110 --post-scroll-panel-accept-mode adaptive-after-scroll`가 여전히 명시적으로 재테스트할 가치가 있는 가장 안전한 후보입니다.

## 2026-06-29 1.0.26 백엔드 검토 및 결합된 속도 향상 매트릭스

- 백엔드/매개변수 후보를 자동으로 순차적으로 실행하고 안정성을 요약할 수 있는 `--capture-stability-suite gdi|dxgi|both --max-items <n> --rounds <n>`가 추가되었습니다. `both` 기본값에는 DXGI 기본값, DXGI `--panel-min-accept-floor 110`, DXGI `--panel-min-accept-floor 110 --post-scroll-panel-accept-mode adaptive-after-scroll`, GDI 기본값 및 GDI `--post-scroll-panel-accept-mode adaptive-after-scroll`가 포함됩니다.
- `--scan-stability-suite` `recommended_candidate`, `reject_reason` 및 `speed_vs_baseline_percent`가 추가되었습니다. 권장 임계값은 1.0.25 DXGI의 기본 3라운드 평균 `3.593/s`를 기반으로 하며, 이는 완전한 정확성, `completed_per_sec_p10 >= 3.65` 및 최소 5%의 평균 속도 증가를 요구합니다.
- 이전 게시 디렉터리를 덮어쓰지 않고 `publish 1.0.26`에 게시합니다. `dotnet build -c Release`가 통과되었습니다. 경고 0개/오류 0개입니다.
- 일반 모드 30개 카탈로그 `publish 1.0.26\Scans\2026-06-29-20-08-20-763-p82f8-8577`: 실패 0, 중복 0, `IncompleteRoi=0`, `quick_accept_count=0`, `row_scroll_overshot_count=0`, 모두 검수.
- 완전한 5라운드 캡처 백엔드 suite 루트 디렉터리: `publish 1.0.26\StabilitySuites\capture-both-20260629-200949`. DXGI는 불충분한 p10 및 평균 게인 `recommended_candidate=false`로 인해 기본적으로 5/5 정확성 패스 `completed_per_sec_min=3.388`, `p10=3.388`, `avg=3.599`로 설정됩니다.
- DXGI `--panel-min-accept-floor 110` 5/5 정확성 통과, `completed_per_sec_min=3.572`, `p10=3.572`, `avg=3.655`, p10 및 평균 게인이 부족하여 여전히 기본값으로 권장되지 않습니다.
- DXGI `--panel-min-accept-floor 110 --post-scroll-panel-accept-mode adaptive-after-scroll`는 이번 라운드에서 가장 안정적인 조합입니다: 5/5 정확성 통과, 0 실패, 0 반복, `IncompleteRoi=0`, `quick_accept_sum=0`, `row_scroll_overshot_sum=0`, `completed_per_sec_min=3.669`, `p10=3.669`, `avg=3.719`, `p90=3.784`. 하지만 기준치 대비 평균 개선은 `3.504%`뿐인데, 이는 5% 기준치 이하이므로 자동으로 기본값으로 업그레이드되지는 않습니다.
- GDI는 기본적으로 5라운드 중 4번의 정확성 통과, 1번의 라운드 실패, `export_duplicate_items_sum=2`로 설정되어 있으며 심지어 `completed_per_sec_avg=3.671`도 권장 사항을 직접 거부합니다. GDI `--post-scroll-panel-accept-mode adaptive-after-scroll` 5/5 정확성 통과, `completed_per_sec_avg=3.651`, 그러나 p10 및 평균 게인이 부족합니다.
- 느린 OCR 스트레스 카탈로그 `publish 1.0.26\Scans\2026-06-29-20-30-22-188-p8774-eb9d`: `adaptiveThrottleMs_avg=185ms`, `adaptiveThrottleMs_max=300ms`, `ocr_backlog_max=5`, 실패 0, 중복 0, `IncompleteRoi=0`; `backlog_not_saturated=risk`는 대기열 압력이 작을 때 예상대로입니다.
- 상호 배제 보호 연기 테스트: 먼저 30개 스캔을 시작한 후 즉시 두 번째 `--scan-once --max-items 1`를 시작합니다. 두 번째 인스턴스는 새 스캔 디렉터리를 생성하지 않으며 첫 번째 디렉터리 `publish 1.0.26\Scans\2026-06-29-20-31-25-162-p7694-cb77`는 정상적으로 완료되고 모두 통과됩니다.
- 결론: 1.0.26에서는 GDI 단일 휠 고속이 신뢰할 수 없음을 확인했으며 기본적으로 GDI로 전환하지 않는 것이 좋습니다. 속도를 수동으로 추적하려는 경우 현재 가장 가치 있는 재테스트는 DXGI `--panel-min-accept-floor 110 --post-scroll-panel-accept-mode adaptive-after-scroll`입니다. 공식 기본값은 여전히 1.0.25/1.0.24의 안전 경계를 유지하고, 90ms를 활성화하지 않으며, 빠른 수용을 복원하지 않고, 이전 패널을 완화하지 않으며, 단선 스크롤 수용을 완화하지 않습니다.

## 2026-06-29 1.0.25 안정성 검토 및 스크롤 후 첫 번째 프레임 실험

- 여러 라운드의 스캔, 정확성 통과, 실패, 중복 내보내기, ROI 무결성, 오버슈트, 폴백 및 빠른 수용의 `completed_per_sec_min/p10/avg/p90`를 요약할 수 있는 `--scan-stability-suite <scan-parent>`가 추가되었습니다.
- `PostScrollPanelAcceptMode=safe|adaptive-after-scroll`, CLI 사용 가능 `--post-scroll-panel-accept-mode safe|adaptive-after-scroll` 추가; GUI 고급 설정과 WebSocket 페이로드에 동일한 이름 구성이 추가되었습니다. 기본값은 여전히 `safe`이며 스크롤 후 첫 번째 프레임에 대한 실험적 스위치로만 사용됩니다.
- `--panel-min-accept-floor <ms>`가 추가되었으며, 범위는 `90..120`로 제한됩니다. 기본 고속 모드는 여전히 `120ms`입니다. `110ms/100ms/90ms`는 명시적으로 전달되어야 하며 단일 라운드 고속 결과는 기본값으로 직접 작성되지 않습니다.
- `CELL_TIMING`는 `postScrollAcceptMode` 및 `panelMinFloorMs`를 추가합니다. `--scan-benchmark`는 `post_scroll_adaptive_accept_count`, `post_scroll_safe_accept_count`, `panel_min_floor_ms_*` 및 `before_min_accept_count`를 추가합니다.
- `--scan-once` 교차 프로세스 상호 배제 보호가 추가되었습니다. 게임 창을 제어하는 스캔이 이미 있는 경우 두 번째 스캔 인스턴스가 직접 시작을 거부하여 두 프로세스가 동시에 클릭하여 오래된 패널이나 반복 읽기가 발생하는 것을 방지합니다.
- 이전 게시 디렉터리를 덮어쓰지 않고 `publish 1.0.25`에 게시합니다. `dotnet build -c Release`가 통과되었습니다. 경고 0개/오류 0개입니다.
- DXGI 빠른 기본 3라운드 안정성 suite: `publish 1.0.25\StabilitySuites\dxgi-default-20260629-193815`, 3/3 정확성 통과, `completed_per_sec_min=3.576`, `completed_per_sec_avg=3.593`, 실패 0, 반복 내보내기 0, `IncompleteRoi=0`, `quick_accept_sum=0`, `row_scroll_overshot_sum=0`.
- DXGI 고속 `--panel-min-accept-floor 110` 3회차 suite: `publish 1.0.25\StabilitySuites\dxgi-floor110-20260629-194751`, 3/3 정확성 패스, `completed_per_sec_min=3.628`, `completed_per_sec_avg=3.675`, 가장 빠른 단일 휠 `3.704/s`. 가장 낮은 라운드는 여전히 1.0.24 단일 라운드 `3.656/s`보다 낮기 때문에 현재로서는 기본값으로 변경되지 않습니다.
- DXGI `--post-scroll-panel-accept-mode adaptive-after-scroll` 120개 디렉터리: `publish 1.0.25\Scans\2026-06-29-19-42-42-327-p84ec-3b1f`, 모든 수용 패스, `post_scroll_first_panel_wait_ms_avg=172.064ms`, 그러나 `completed_per_sec=3.634`는 기본적으로 활성화하기에 충분하지 않습니다.
- GDI 고속 단일 휠 카탈로그: `publish 1.0.25\Scans\2026-06-29-19-41-11-805-p143c-bdf2`, 120개 전체 수용 통과, `completed_per_sec=3.772`. 이 결과는 현재 머신 상태에서는 GDI가 더 빠를 수 있지만 권장 백엔드로 사용하려면 여전히 여러 차례의 검토가 필요함을 나타냅니다.
- `--panel-min-accept-floor 90` 30개 항목은 통과하지만 120개 카탈로그 `publish 1.0.25\Scans\2026-06-29-19-45-37-847-p5a5c-644f`는 행 7: `signatureRows=2` 근처에서 시그니처 일관성 보호 중지를 트리거합니다. 90ms는 후보가 아닙니다.
- 느린 OCR 압력 디렉터리: `ocr-workers=1`, `ocr-queue=4`, `ocr-intra-op=1`, 실패 0, 반복 0, `IncompleteRoi=0` 아래의 `publish 1.0.25\Scans\2026-06-29-19-49-35-812-p74b4-8766`, `adaptiveThrottleMs_avg=204.167ms`, `adaptiveThrottleMs_max=300ms`; 대기열 압력이 작은 `backlog_not_saturated=risk`는 기대에 부합합니다.
- 결론: 1.0.25는 "안정성 검토 및 실험 도구 버전"에 가깝습니다. 기본 고속 모드는 1.0.24의 안전한 조합을 유지합니다. 속도를 쫓고 싶다면 `--panel-min-accept-floor 110` 또는 GDI를 빠르게 다시 테스트할 수 있지만 현재 기본값은 90ms 또는 스크롤 후 첫 번째 프레임 적응을 허용하지 않습니다.

## 2026-06-29 1.0.24 패널 대기 프레임 감소 및 고속 모드 기본 속도 증가

- `PanelAcceptMode=safe|adaptive-early-full-roi`, CLI 사용 가능 `--panel-accept-mode safe|adaptive-early-full-roi` 추가; GUI 고급 설정에 "패널 수용 정책"을 추가하고 WebSocket 페이로드에 `PanelAcceptMode`를 추가했습니다.
- `adaptive-early-full-roi`는 워밍업 및 비스크롤 후 첫 번째 프레임에서만 활성화됩니다. 상세 사항 변경 사항을 계속 확인해야 하며 12개의 OCR ROI가 모두 표시되고 이 적응 라운드에 대한 최소 대기 시간에 도달했으며 `quick_accept_count`는 0으로 유지됩니다. ROI 전체 프레임을 사용하는 초기 전체 ROI로 신호를 받아들이고 이전 패널 보호를 건너뛰지 않습니다.
- `--fast-mode`는 `PanelAcceptMode=AdaptiveEarlyFullRoi` 및 `ScrollAcceptMode=EarlyOneRow`로 전환하기 위한 기본 권장 조합입니다. `--panel-accept-mode safe` 또는 `--scroll-accept-mode safe`를 명시적으로 전달하면 보수적인 경로로 대체될 수 있습니다.
- `CELL_TIMING`는 `panelAcceptMode`, `roiCompleteFrames`, `selectedStableFrames` 및 `acceptGateReason`를 추가합니다. `--scan-benchmark`는 `roi_complete_frames_*`, `selected_stable_frames_*`, `panel_frames_after_warmup_*` 및 `accept_gate_reason_*_count`를 추가합니다.
- 이전 게시 디렉터리를 덮어쓰지 않고 `publish 1.0.24`에 게시합니다. `dotnet build -c Release`가 통과되었습니다. 경고 0개/오류 0개입니다.
- DXGI 빠르고 명시적인 새로운 조합 디렉터리: `publish 1.0.24\Scans\2026-06-29-18-02-16-210-p3c6c-abec`, `Completed=120`, `Failed=0`, `IncompleteRoi=0`, 중복 내보내기 0, `quick_accept_count=0`, `row_scroll_overshot_count=0`, 핵심 수용 전체 패스; `completed_per_sec=3.621`, `panel_wait_ms_avg=153.684ms`, `scroll_ms_avg=94.636ms`.
- DXGI 빠른 기본 명령 최종 디렉터리: `publish 1.0.24\Scans\2026-06-29-18-06-52-713-p1c74-dd74`, 명령은 `--scan-once --fast-mode --capture-mode dxgi --max-items 120`입니다. `Completed=120`, `Failed=0`, `IncompleteRoi=0`, 반복 내보내기 0, `strict_one_way_scroll=pass`, `overlap_rows_complete=pass`, `completed_per_sec=3.656`, `3.406/s`가 1.0.20 DXGI를 빠르게 초과하고 이번 라운드의 `3.5/s` 목표입니다.
- GDI 빠른 새 조합 카탈로그: `publish 1.0.24\Scans\2026-06-29-17-46-55-703-p2754-8021`, 120개 전체 수용 통과, `completed_per_sec=3.187`.
- 느린 OCR 압력 디렉터리: `ocr-workers=1`, `ocr-queue=4`, `ocr-intra-op=1`, 실패 0, 반복 0, `IncompleteRoi=0` 아래의 `publish 1.0.24\Scans\2026-06-29-17-48-12-529-p11ec-33a4`, `adaptiveThrottleMs_avg=194.167ms`, `adaptiveThrottleMs_max=300ms`; 대기열 압력이 작은 `backlog_not_saturated=risk`는 기대에 부합합니다.
- 결론: 현재 권장되는 고속 경로는 1.0.24이다. OCR이나 빠른 수용보다는 프레임 감소를 기다리는 패널과 한 행 스크롤의 조기 수용을 결합하여 속도를 향상시킬 수 있습니다. 개별 기계가 변동하는 경우 비교를 위해 `--panel-accept-mode safe` 또는 `--scroll-accept-mode safe`를 폴백하는 것이 우선시되어야 합니다.

## 2026-06-29 1.0.23 스크롤 후 첫 번째 그리드 진단 및 조기 수용 실험

- `ScrollAcceptMode=safe|early-one-row`, CLI 사용 가능 `--scroll-accept-mode safe|early-one-row` 추가; GUI 고급 설정에 "스크롤 수용 전략"을 추가하고 WebSocket 페이로드에 `ScrollAcceptMode`를 추가했습니다.
- `early-one-row`를 사용하면 행 시그니처이 현재 뷰포트가 한 행만 전진한다는 것을 확인할 때 스크롤 결과를 조기에 수용할 수 있습니다. 다중 행 오버슈트는 여전히 즉시 차단되고 되돌림 보정이 이루어지지 않으며 `strict_one_way_scroll` 및 `overlap_rows_complete` 수용이 완화되지 않습니다.
- `CELL_TIMING`는 `afterScroll` 및 `postScrollFirstCell`를 추가합니다. `--scan-benchmark`에는 `same_row_panel_wait_ms_*`, `post_scroll_first_panel_wait_ms_*` 및 `post_scroll_first_cell_total_ms_*`가 추가되어 동일한 행의 일반 클릭을 별도로 관찰하고 스크롤 후 첫 번째 프레임을 기다리는 데 사용됩니다.
- 중첩 스캔은 성공적인 스크롤 수용 후 프레임의 행 시그니처을 재사용하므로 후속 메이크업 스캔 판단에서 추가 행 시그니처을 캡처할 필요가 없습니다. 패널 안정 소스는 기본적으로 여전히 `panel`이며 1.0.22의 `text-core`는 권장 경로로 활성화되지 않습니다.
- 이전 게시 디렉터리를 덮어쓰지 않고 `publish 1.0.23`에 게시합니다. `dotnet build -c Release`가 통과되었습니다. 경고 0개/오류 0개입니다.
- 실기기 DXGI 빠른 안전 기준 디렉터리: `publish 1.0.23\Scans\2026-06-29-16-38-46-790-paa8-da59`, 모든 120개 항목 허용 통과, `completed_per_sec=3.052`, `scroll_ms_avg=396.364ms`.
- 실기기 DXGI 빠른 초기 1행 디렉터리: `publish 1.0.23\Scans\2026-06-29-16-41-38-252-p828-3b18`, `Completed=120`, `Failed=0`, `IncompleteRoi=0`, 반복 내보내기 0, `row_scroll_overshot_count=0`, 핵심 수용 전체 패스; `completed_per_sec=3.119`, `scroll_ms_avg=101.636ms`, `same_row_panel_wait_ms_avg=211.044ms`, `post_scroll_first_panel_wait_ms_avg=219.845ms`.
- 실기기 GDI 빠른 초기 1행 카탈로그: `publish 1.0.23\Scans\2026-06-29-16-43-08-726-p7210-f397`, 120개 모두 허용되는 패스, `completed_per_sec=2.810`.
- 느린 OCR 압력 디렉터리: `publish 1.0.23\Scans\2026-06-29-16-44-27-731-p10f0-3edf`, `ocr-workers=1`, `ocr-queue=4`, `ocr-intra-op=1`, `adaptiveThrottleMs_avg=204.167ms`, `adaptiveThrottleMs_max=300ms`, 실패 0, 반복 0, `IncompleteRoi=0`, 배압은 여전히 자동으로 느려질 수 있습니다.
- 결론: `early-one-row`는 스크롤 대기를 크게 줄일 수 있으며 이번 라운드에서 중복/누락된 행이 발견되지 않았지만 120개 속도는 1.0.20 DXGI fast의 `3.406/s`보다 낮으므로 1.0.23에서는 이를 빠른 모드 기본값으로 설정하지 않고 명시적인 실험 및 진단 스위치로만 예약합니다. 다음 병목 현상은 주로 `panel_wait_ms`이며 스크롤 시그니처 자체를 기다리는 것이 아니라 스크롤 후 첫 번째 패널을 기다리는 것입니다.

## 2026-06-29 1.0.22 현장 수준 안정성 판단 실험 및 기본 fallback

- `PanelStabilityMode=panel|text-core|auto`, CLI 사용 가능 `--panel-stability-mode panel|text-core|auto` 추가; GUI 고급 설정에 "패널 안정성 결정"이 추가되고 WebSocket 페이로드에 `PanelStabilityMode`가 추가되었습니다.
- `text-core` 안정성 판단은 12개 OCR ROI의 텍스트 핵심 영역만 관찰합니다. 코어 프레임은 왼쪽과 오른쪽이 6% 잘리고, 위쪽과 아래쪽이 18% 잘리고, 최소 너비와 높이가 4px입니다. 수용 조건은 여전히 "상세 변경 사항 보기 + 12개 ROI 표시 + 최소 대기 시간 도달 + 안정적인 프레임 충족"으로 고정되어 있으며 빠른 수용은 복원되지 않습니다.
- `auto`의 처음 12개 워밍업 기록은 패널/텍스트 코어에 대해 안정적이고 시간이 많이 걸립니다. 텍스트 코어가 상당히 빠르고 오래되거나 재시도될 위험이 없는 경우에만 선택됩니다. 실제 테스트에 따르면 기본 텍스트 코어는 빠르지 않으므로 기본 경로는 `panel`로 대체되고 `text-core/auto`는 명시적인 실험 옵션으로 유지됩니다.
- `CELL_TIMING`는 `panelTextStableMs`, `panelStableSource`, `panelStabilityReason`, `rarityProbeMs` 및 `selectionProbeMs`를 추가합니다. `--scan-benchmark`는 출력 `panel_text_stable_ms_*`, `panel_stable_source_*`, `rarity_probe_ms_*`, `selection_probe_ms_*`에 해당합니다.
- 이전 게시 디렉터리를 덮어쓰지 않고 `publish 1.0.22`에 게시합니다. `dotnet build -c Release`가 통과되었습니다. 경고 0개/오류 0개입니다.
- 실기기 DXGI 빠른 자동 실험 디렉터리: `publish 1.0.22\Scans\2026-06-29-15-45-58-399-p5510-e445`, 120개 항목 모두 수용 패스가 있지만 1.0.21 및 1.0.20보다 낮은 `panel_stable_source_text_core_count=0`, `completed_per_sec=3.098`는 속도 향상 경로로 권장되지 않습니다.
- 실기기 DXGI 빠른 기본 패널 검수 디렉터리: `publish 1.0.22\Scans\2026-06-29-15-53-48-089-p958-c953`, `Completed=120`, `Failed=0`, `IncompleteRoi=0`, 반복 내보내기 0, 핵심 수용 전체 패스; `completed_per_sec=3.077`, `quick_accept_count=0`, `panel_stable_source_text_core_count=0`.
- 느린 OCR 압력 디렉터리: `publish 1.0.22\Scans\2026-06-29-15-57-00-519-p83c8-c37c`, `ocr-workers=1`, `ocr-queue=4`, `ocr-intra-op=1`, `adaptiveThrottleMs_avg=167.5ms`, `adaptiveThrottleMs_max=300ms`, 실패 0, 반복 0, `IncompleteRoi=0`, 배압은 여전히 자동으로 느려질 수 있습니다.

## 2026-06-28 1.0.21 컬렉션 바로가기 확인 및 안전폐쇄

- `--scan-benchmark`는 획득 진단을 지속적으로 확장합니다. `quick_accept_count`, `quick_accept_rate_percent`, `panel_frames_*` 및 `selection_change_ms_*`는 미래의 빠른 패널 수용 전략 평가를 위해 유지됩니다.
- `CELL_TIMING`는 `quickAccept` 및 `quickRejectReason`를 기록합니다. 빠른 패널 수용은 이번 실제 측정 이후 기본적으로 비활성화되어 있으며 공식 경로에서는 여전히 "상세 변경 사항 + 안정성 + 12 ROI 완료"를 요구합니다.
- 안전하지 않거나 수익성이 없는 두 가지 경로를 확인하고 거부합니다. `3.549/s`에 도달하면 공격적인 빠른 수용이 이루어졌으나 120개 항목 중 26개 항목이 중복되었습니다. 보수적 빠른 수용에는 중복이 없었지만 `2.973/s`로 떨어졌습니다. DXGI 원시 프레임 캐시는 30개 항목을 재사용한 후 반복적으로 내보내졌다가 철회되었습니다.
- `publish 1.0.21`는 DXGI 기본 `captureFrameBackend=bitmap-fallback`를 유지하며, 원시 BGRA는 여전히 `ZZZ_SCANNER_DXGI_RAW=1`에 대한 명시적인 실험을 통해서만 사용할 수 있습니다.
- 120개 항목의 최종 수용 카탈로그: `publish 1.0.21\Scans\2026-06-28-20-16-04-105-p7a74-96e8`, `MaxItems=120 --fast-mode --capture-mode dxgi`, `Completed=120`, `Failed=0`, `IncompleteRoi=0`, 반복 내보내기 0, 핵심 수용 전체 통과; `quick_accept_count=0`, `completed_per_sec=3.221`.
- 속도 개선의 다음 물결은 계속해서 글로벌 패널 대기 시간을 줄이거나 오래된 프레임을 재사용하는 것보다는 필드 수준 안정성 결정 및 숨겨진 스크린샷 비용 해체로 결정됩니다.

## 2026-06-28 1.0.20 DXGI Raw Frame 실험 및 동시 디렉터리 복구

- 내부 `CapturedFrame` 추상화를 추가했습니다. `GameWindow.CaptureFrame`는 GDI 및 DXGI를 균일하게 제공할 수 있습니다. 패널 시그니처, ROI 가시성, 행 시그니처 및 뷰포트 시그니처이 프레임에서 픽셀을 먼저 읽도록 변경되었으며 최종 수용된 상세 패널은 `Bitmap`로 변환되어 OCR 대기열에 입력됩니다.
- `CELL_TIMING` 및 `--scan-benchmark`는 `frame_capture_ms`, `frame_to_bitmap_ms`, `bitmap_created_count`를 추가하고 `scan.log`에 `captureFrameBackend=...`를 기록합니다.
- DXGI 원시 BGRA 경로는 명시적인 환경 변수 실험으로 유지됩니다. 로컬 검증에는 데스크탑 복제 `ReleaseFrame/Unmap` 및 액세스 손실의 안정성 위험이 있으므로 기본 `--capture-mode dxgi`는 검증된 `bitmap-fallback`를 계속 사용하고 원시 프레임은 권장 기본값으로 사용되지 않습니다.
- 스캔 디렉터리의 동일 초 충돌 수정: 디렉터리 이름은 밀리초 타임스탬프 + 프로세스 ID + 짧은 임의 접미사로 변경됩니다. `scan-once-result.json`는 해당 스캔 디렉터리에만 기록되며 릴리스 루트 디렉터리는 더 이상 임시 결과 파일을 생성하지 않습니다.
- 패널 프로브 시그니처는 통합 좌표계로 고정되고 "프로브는 변경되지 않지만 대상 그리드 선택 상태가 변경됩니다." 정책은 유지됩니다. 이는 매우 인접한 모양의 상세 패널에 사용됩니다. 변경 사항을 확인하지 않고 이전 패널을 직접 재사용하는 것은 여전히 허용되지 않습니다.
- 실기기 기본 모드 확인 디렉터리: `publish 1.0.20\Scans\2026-06-28-15-57-06-340-p7444-74dc`, `MaxItems=30`, `Completed=30`, `Failed=0`, `IncompleteRoi=0`, 반복 내보내기 0, 핵심 수용 전체 통과.
- 실기기 GDI 빠른 검증 디렉터리: `publish 1.0.20\Scans\2026-06-28-15-48-51-387-p4d10-caf9`, `Completed=120`, 반복 내보내기 0, 핵심 수용 전체 통과; `completed_per_sec=3.081`는 1.0.19 GDI의 `3.054/s`보다 약간 높습니다.
- 실기기 DXGI 빠른 최종 검증 디렉터리: `publish 1.0.20\Scans\2026-06-28-15-47-04-018-p75e8-c80c`, `Completed=120`, `Failed=0`, `IncompleteRoi=0`, 반복 내보내기 0, `strict_one_way_scroll=pass`, `overlap_rows_complete=pass`; `completed_per_sec=3.406`는 기본적으로 1.0.19 DXGI의 `3.410/s`와 동일합니다.
- 느린 OCR 압력 확인 디렉터리: `publish 1.0.20\Scans\2026-06-28-15-54-58-745-p67bc-f7a6`, 빠른 OCR을 끄고 `ocr-workers=1/queue=4/intra-op=1`, `adaptiveThrottleMs_avg=205ms`, `adaptiveThrottleMs_max=300ms`, 스캔이 자동으로 느려지고 0이 실패하고 0이 반복됩니다.

## 2026-06-28 1.0.19 안정적인 경계 내에서 수집 종료 속도 향상

- 패널 대기는 1.0.18의 안전 마진을 계속 유지합니다. 변경하고 안정화하려면 상세 사항을 확인해야 하며 12개의 OCR ROI가 모두 표시되어야 합니다. 변경 사항이 표시되지 않으면 이전 패널의 재사용이 여전히 거부됩니다.
- GDI 경로는 변경 대기 단계 동안 `panelChangeProbeRect` 경량 스크린샷을 사용하지만 전체 블록의 희소 샘플링을 통해 텍스트 변경 사항 누락을 방지하기 위해 시그니처은 여전히 12개 ROI 위치에 따라 샘플링됩니다.
- DXGI 경로 준비 후 안정적인 프레임 요구 사항이 2프레임에서 1프레임으로 감소합니다. 1.0.17 래디컬 버전의 기존 패널 복제 문제로 돌아가는 것을 방지하기 위해 변경 시그니처, ROI 무결성 및 최소 수용 시간이 계속 유지됩니다.
- 다중 행 오버슈트를 계속 차단하면서 검증된 행의 스크롤을 더 일찍 허용하기 위해 단일 행 스크스크롤이 "검증하기 전에 목록이 안정화될 때까지 대기"에서 "행 변위를 폴링하고 행 일치가 안정될 때까지 대기"로 변경되었습니다.
- 실기기 DXGI 빠른 검증 디렉터리: `publish 1.0.19\Scans\2026-06-28-03-02-41`, `Completed=120`, `Failed=0`, `IncompleteRoi=0`, 반복 내보내기 0, 핵심 수용 전체 통과; `completed_per_sec=3.410`는 1.0.18 DXGI `3.146`보다 `8.4%` 정도 높습니다.
- 1.0.19는 여전히 1.0.17 DXGI 최종 `3.467/s`보다 약간 낮지만 1.0.18의 이전 패널 거부, 12 ROI 완료 및 OCR 배압 전략을 유지합니다. 이번 라운드에서는 안정성이 최우선입니다.

## 2026-06-28 1.0.18 이번 라운드는 적응형 패널 상태 머신과 OCR 배압

- `--adaptive-timing` 및 `--no-adaptive-timing`가 추가되었습니다. `--fast-mode`는 기본적으로 이 적응 라운드를 활성화하며 일반 모드에서 수동으로 활성화할 수 있습니다. GUI는 "이 라운드에 대한 적응형 대기"를 추가하고 WebSocket 페이로드는 `AdaptiveTiming`를 추가합니다.
- 패널은 보다 명확한 상태 머신으로 변경되기를 기다립니다. 클릭한 후에는 이전 패널과 비교하여 패널 프로브의 변경 사항을 확인하고 안정적인 프레임을 기다려야 하며 수용하기 전에 12개의 OCR ROI가 모두 표시되어야 합니다. 변경 사항이 표시되지 않으면 클릭을 재시도하고 이전 패널을 재사용하지 마십시오.
- 실행 중에 `AdaptiveTimingState`를 추가했으며 처음 12개 항목은 패널 변경 사항, 안정성, ROI 완전성 및 프레임 주기 시간을 기록합니다. 워밍업 후에는 "변화 + 안정성 + ROI 완성도"가 충족되었다는 전제하에 축소하고 안전하게 기다릴 뿐이며 장기적인 기계 초상화는 작성되지 않습니다.
- 제한된 OCR 대기열을 유지하고 `AdaptiveOcrThrottle` 추가: OCR 백로그가 대기열 용량의 60%보다 지속적으로 높으면 다음 클릭 전에 약간의 지연이 추가됩니다. 25% 미만이 되면 점차 철회됩니다.
- `CELL_TIMING`는 `adaptiveThrottleMs`, `ocrBacklogBeforeEnqueue`, `adaptivePanelMinMs`, `adaptivePanelSamples` 및 `adaptivePanelReason`를 추가합니다. `--scan-benchmark`는 `adaptive_throttle_ms_*`, `ocr_backlog_before_enqueue_*` 및 `adaptive_panel_min_ms_*`를 추가합니다.

## 2026-06-28 1.0.17 DXGI 스크린샷 백엔드 및 획득 종료 진단

- `CaptureMode=gdi|dxgi`, CLI `--capture-mode gdi|dxgi`, GUI 고급 설정 "스크린샷 백엔드" 및 WebSocket `CaptureMode` 필드가 추가되었습니다. GDI는 여전히 기본적으로 사용되며 DXGI는 명시적인 실험 경로로만 사용됩니다.
- `GameWindow`가 소스 스크린샷을 캡처하도록 변경되었습니다. GDI는 원래 `CopyFromScreen` 동작을 유지하고 DXGI는 Desktop Duplication을 사용하여 창 좌표에 따라 자릅니다. DXGI 초기화 실패, 프레임 획득 실패 또는 크기가 비정상적인 경우 자동으로 GDI로 폴백하여 `scan.log`를 씁니다.
- `CELL_TIMING`는 `captureMs`, `signatureMs`, `visibleRoiMs`, `frameLoopMs`를 추가합니다. 스크롤 로그에는 `ROW_SCROLL_TIMING`가 추가되고 `scroll_tick_wait_ms`, `list_stable_ms`, `row_signature_ms` 및 `post_scroll_viewport_ms`가 기록됩니다.
- `--scan-benchmark`는 `capture_ms_*`, `panel_signature_ms_*`, `visible_roi_ms_*`, `frame_loop_ms_*`, `scroll_list_stable_ms_*`, `row_signature_ms_*` 및 기타 수집 종료 분해 표시를 추가합니다.
- 반복되는 스크린샷 줄이기: 행 시그니처 및 목록 뷰포트 시그니처에 동일한 스크린샷을 재사용해 보세요. 동일한 패널의 대기 루프에서 각 프레임의 스크린샷, 시그니처 및 ROI 확인 비용을 기록합니다. 기존 패널을 보호하려면 여전히 변경 사항을 확인하고 ROI가 그대로 유지되고 안정적이어야 합니다.
- 실기기 GDI 빠른 검증 디렉터리: `publish 1.0.17\Scans\2026-06-28-01-17-31`, `Completed=120`, `Failed=0`, `IncompleteRoi=0`, 반복 내보내기 0, `completed_per_sec=3.320`, 1.0.16에 비해 `5.6%` 정도 개선되었습니다.
- 실기기 DXGI 빠른 최종 검증 디렉터리: `publish 1.0.17\Scans\2026-06-28-01-28-45`, `Completed=120`, `Failed=0`, `IncompleteRoi=0`, 반복 내보내기 0, 스크롤 수용 전체 통과; `completed_per_sec=3.467`는 1.0.16의 `3.144`보다 약 `10.3%`가 높습니다.
- 보다 급진적인 DXGI 매개변수 라운드가 `4.213/s`에 도달했지만 반복적인 내보내기가 발생하여 안전하지 않은 결과로 판단되어 거부되었습니다. 최종 버전에서는 이전 패널을 반복해서 읽는 것을 방지하기 위해 DXGI 패널 변경에 대한 추가 안전 하한을 유지했습니다.
- 이번 라운드는 `+15%` 수용 목표에 도달하지 못했습니다. 벤치마크에서는 OCR과 스크린샷이 더 이상 주요 병목 현상이 아니며 나머지 느린 지점은 주로 `scroll_list_stable_ms_avg=349ms`에 있으며 스크롤 후 첫 번째 프레임을 기다리는 것으로 나타났습니다.

## 2026-06-27 1.0.16 패스트모드 및 수집단자 분해

- `--fast-mode` 추가: 빠른 스캔 프로필 및 빠른 OCR 지원을 자동으로 활성화합니다. 시작 시 `Data/ocr_fast_templates.json`가 v3 이상이어야 하고 활성화된 필드가 있는지 확인하십시오. 그렇지 않으면 일반 모드로 돌아가 `scan.log`를 작성합니다.
- 독립적인 스캔 프로필 `ZZZ-가방-드라이브디스크-16-9-fast`를 추가했습니다. 일반 프로필은 안전한 기본값을 유지합니다. 빠른 프로파일 전류 매개변수는 `loadPollMs=10`, `panelSettleDelayMs=30`, `panelChangedMinimumAcceptMs=60`, `scrollTickDelayMs=60`입니다.
- `loadPollMs`의 코드 하한 제한이 15ms에서 5ms로 완화되었습니다. `panelChangedMinimumAcceptMs` 프로필 매개변수가 추가되었으며 일반 모드는 120ms로 유지됩니다.
- `--scan-benchmark` 획득 측과 OCR 측의 병목 현상을 구별하기 위해 `panel_change_ms`, `panel_roi_ms`, `panel_stable_ms`, `after_scroll_extra_ms` 및 `capture_limited`를 추가했습니다.
- `name/subStat4`에서 v3 및 후보 v4 기능의 크로스라운드 허위 수용 및 수용 비율을 비교하기 위해 `--ocr-fast-feature-eval <shadow-parent>`를 추가했습니다. `--ocr-fast-calibrate`는 `--feature v4`에 명시적으로 전달될 수 있습니다.
- 패키지 `ocr_fast_templates.json`가 v4 기능으로 변경되었습니다. `level/mainStat/subStat1/subStat2/subStat3/subStat4`가 활성화되고 `name`는 크로스 라운드 수용률이 부족하여 비활성화된 상태로 유지됩니다.
- 실기기 `MaxItems=120 --fast-mode` 검증 디렉터리: `publish 1.0.16\Scans\2026-06-27-23-02-38`. 결과 `Completed=120`, `Failed=0`, `IncompleteRoi=0`, 반복 내보내기 0, 스크롤 수용 전체 통과; `completed_per_sec=3.144`, 1.0.15 assist `2.828`에 비해 약 `11.2%`가 향상되었습니다.
- 이번 라운드는 `3.3/s` 또는 `+15%` 목표에 도달하지 못했습니다. 벤치마크에는 `capture_limited=true`가 표시되고 나머지 병목 현상은 GDI 스크린샷과 상세 패널 프로브 루프에 있으며 OCR 백로그는 최대 1로 줄었습니다.

## 2026-06-27 1.0.15 빠른 OCR 자동 보정 및 v3 기능

- `--ocr-fast-calibrate <shadow-parent> --output <index.json>` 추가: 여러 라운드의 섀도우 데이터를 읽고, 필드 수준 `AssistEnabled`, `MinScore` 및 `MinMargin` 전략을 생성하고, `ocr_fast_eval.csv`, `ocr_fast_confusion.csv` 및 `ocr_fast_calibration.csv`를 작성합니다.
- `ocr_fast_templates.json` 스키마가 v3으로 업그레이드되고 `ahash-dhash-16x16-v3` 기능이 추가되었습니다. 이전 v1/v2 인덱스는 원래 `ahash-16x16-grayscale-v1` 호환성에 따라 계속 읽혀집니다.
- 캘리브레이터는 섀도우 데이터가 두 라운드 미만인 경우 지원을 완전히 비활성화된 상태로 유지합니다. 현장 활성화는 라운드 전반에 걸쳐 제로 오류 수용을 충족해야 하며 `name`도 95%의 수용률이 필요합니다.
- `--ocr-fast-eval` 및 `--ocr-fast-cross-validate`는 잘못된 수용 및 일반적인 거부 태그를 찾기 위해 `ocr_fast_confusion.csv`를 추가로 출력합니다.
- `--scan-benchmark`에는 `fast_accepted_per_item`, `fast_rejected_per_item`, `ppocr_roi_per_item` 및 `fast_match_ms_per_item`가 추가되어 지원이 PP-OCR ROI를 감소시키는지 직접 확인할 수 있습니다.
- 3라운드의 `MaxItems=120` 섀도우 샘플이 지원을 보정하고 측정하는 데 사용되었습니다. `level/mainStat/subStat1/subStat2/subStat3`가 활성화되고, 120개의 스캔이 실패하고, 0이 반복되고, `ppocr_roi_per_item`는 12에서 7로 떨어졌고, `ocr_total_ms_per_item_avg`는 약 927ms에서 약 271ms로 떨어졌습니다.

## 2026-06-27 1.0.14 빠른 OCR은 인식을 돕기 위해 대체될 수 있습니다.

- Fast OCR 템플릿 인덱스가 v2로 업그레이드되어 `minScore`, `minMargin`, 각 필드의 템플릿 수 및 태그 수를 기록하고 v1 인덱스 읽기 호환성을 유지합니다.
- `ocr_fast_eval.csv`를 출력하고 필드 수준 수용률, 매칭률, 허위 수용 횟수 및 시간 소비에 대한 통계를 수집할 수 있는 `--ocr-fast-eval <index.json> <shadow-dir-or-parent>` 및 `--ocr-fast-cross-validate <shadow-parent>`가 추가되었습니다.
- `--ocr-fast-assist --ocr-fast-index <index.json>` 추가: `level/mainStat/subStat1..4`는 템플릿 빠른 경로를 먼저 사용할 수 있으며 지원되지 않거나 비활성화되거나 임계값에 도달하지 않는 ROI는 PP-OCR로 대체됩니다. `name`는 여전히 기본적으로 섀도우/평가에만 참여합니다.
- PP-OCR의 실제 ROI가 감소했는지 확인하기 위해 `ocr_fast_assist.csv`, `ocr_diagnostics.csv` 및 `fast_match_ms`, `fast_accepted_count`, `fast_rejected_count` 및 `ppocr_roi_count`를 스캔 디렉터리에 추가했습니다.

## 2026-06-26 1.0.3 중복 시그니처 검사 실험 버전

- 기본 순회 스위치는 `OverlapSignaturePage`입니다. 창고 수를 기준으로 논리적 행을 계산하고 스캔된 논리적 행 집합을 사용하여 중복 항목을 제거합니다. 첫 번째 화면에서 시각적 행 1/2/3을 스캔하고, 중간에서 읽지 않은 새 행을 스캔하고, 하단에서 시각적 행 4를 스캔합니다.
- 스크롤은 자동 역방향 스크롤 복구 없이 단방향 아래쪽으로 유지됩니다. 게임이 실수로 스크롤 휠을 두 행으로 분리한 경우 오버랩 모드는 앞으로 거리를 수용하고 다음 화면의 두 번째 시각적 행에 해당하는 읽지 않은 논리 행을 보충하여 돌아갈 목적으로 반복해서 읽는 것을 방지합니다.
- 각 화면에서 스캔된 논리 행을 쉽게 재생할 수 있도록 `OVERLAP_VIEWPORT`, `OVERLAP_ROW_CANDIDATE`, `OVERLAP_ROW_SCANNED` 및 `OVERLAP_SCROLL_ACCEPTED` 로그를 추가했습니다.
- `--scan-benchmark`는 중복 페이지 수와 `acceptance.overlap_rows_complete`를 늘리고 중복 스캔 시나리오에서 합리적인 시각적 행 2 클릭을 허용하여 더 이상 안전하지 않은 것으로 잘못 보고하지 않습니다.
- GUI 순회 모드는 "중복 시그니처 스캔"을 추가하고 "구성별" 기본값은 새 프로필 기본값을 가리킵니다. `SafeBandViewport`, `CalibratedPage` 및 `LegacyThirdRow`는 고급 진단 옵션으로 유지됩니다.

## 2026-06-25 1.0.2 스캔 속도 및 벤치마크 수용

- 실기기 검증에서는 `OcrBatchSize=4`가 PP-OCRv5 단일 항목 시간을 약 405ms에서 약 549ms로 저하시키고 OCR 대기열 역압을 발생시키는 것으로 나타났습니다. 기본 일괄 대체는 `OcrBatchSize=1`입니다.
- 기본 OCR이 최대 2명의 작업자(`OcrQueueCapacity=48`, `OcrIntraOpThreads=3`)까지 자동으로 변경됩니다. `2026-06-26` 실기기 재테스트 결과 2명의 작업자가 대기열 백압력을 완화할 수 있고, 3명의 작업자가 더 빨리 종료할 수 있지만 스크롤의 위험이 있으므로 당분간 기본값으로 설정하지 않습니다.
- 스캔 프로필에 명시적인 대기 하한을 추가합니다: `minPanelSettleDelayMs`, `minPanelUnchangedFallbackMs`, `listStableTimeoutMs`, `minListStableTimeoutMs`, `minScrollTickDelayMs`. 기본 폴링은 `loadPollMs=15`로 줄어들고, 패널 블라인드 대기는 `panelSettleDelayMs=40`로 줄어들며, 한 행 스크롤 검증 실패를 방지하기 위해 줄별 스크롤 대기는 `scrollTickDelayMs=50`에 유지됩니다.
- `--scan-once`는 자동으로 스캔을 수행하고 릴리스 디렉터리 및 스캔 디렉터리에 `scan-once-result.json`를 기록하여 무인 벤치마크를 수행하여 성공, 실패 및 출력 디렉터리를 결정합니다.
- 등급검사에 새로운 고정점과 중앙 소규모 고속경로가 추가되었습니다. 실패할 경우에만 원래의 73x73 영역 스캔으로 돌아갑니다. 로그의 `Probe`는 `fullScan=True/False`로 기록됩니다.
- `--scan-benchmark`는 `publish 1.0.1`와 `publish 1.0.2`를 비교하기 위해 `cell_timing_per_sec`, `queued_per_sec`, `completed_per_sec`, `ocr_total_ms_per_item`, `unsafe_visual_row2_clicks`, 롤오버/복구 횟수, 내보내기 일관성 및 허용/위험 필드를 추가합니다.
- 상세 패널 프로브는 현재 상세 스크린샷을 계속 재사용하여 추가 스크린샷을 찍지 않고 시그니처을 계산합니다. 변경 감지는 여전히 대형 패널과 주요 ROI를 확인하며 안정적인 감지는 모든 OCR ROI만 확인하도록 변경되어 이전 패널의 보호를 완화하지 않으면서 배경 애니메이션으로 인한 대기 시간을 줄입니다. `CELL_TIMING`는 `panelFrames/changeMs/fullRoiMs/stableMs/accept`에 추가되며, 이는 느린 그리드가 패널 변경, ROI 모양 또는 안정적인 프레임을 기다리고 있는지 찾는 데 사용됩니다.
- `SafeBandViewport` 클릭 제한을 강화합니다. 첫 번째 화면 경계는 시각적 행 1, 2, 3을 허용하고 시각적 행 3은 중간에 고정되어야 합니다. 스크롤 확인에서 한 번에 여러 행이 진행되고 대상이 시각적 행 2로 떨어지는 것으로 확인되면 역방향 스크롤이 먼저 수행되고 대상의 맨 위로 돌아가도록 확인됩니다. 폴백이 실패하면 반복 읽기를 방지하기 위해 현재 검색 라운드가 중지됩니다.
- 안전벨트 행별 스크롤이 더 작은 `scrollTickDelta=-30` 단계별 전진으로 변경됩니다. 단일 틱 후 행 시그니처을 확인하기 전에 YAS 스타일로 80ms를 기다리면 게임이 한 번에 두 행을 정산할 확률이 줄어듭니다.
- 자동 역복구는 기본적으로 꺼져 있습니다: `allowScrollRecovery=false`. 게임이 여전히 특정 작은 틱을 두 행로 정하면 `ROW_SCROLL_STRICT_STOP`를 스캔하여 쓰고 중지하며, 폴백 작업으로 인해 반복 읽기 또는 누락된 스캔을 방지하기 위해 더 이상 자동으로 위로 스크롤되지 않습니다.

## 2026-05-19

- 새 하위 프로젝트 `ZZZ-Scanner.Next`를 만듭니다.
- WinForms GUI를 추가했습니다.
- 관리자 매니페스트 및 프로그램 항목 자체 승격 논리가 추가되었습니다.
- 비침해 창 제어 레이어 `GameWindow`를 추가했습니다.
- 비동기 스캔/OCR 대기열 `ScanController`를 추가했습니다.
- PP-OCRv5 ONNX 인식 모델을 재사용하고 OCR 입력 전처리를 다시 작성합니다.
- 드라이브 디스크 이름, 입력 규칙, 값 범위를 `Data/*.json`로 정리합니다.
- 상위 N 읽기, S/A/B 등급 필터링 및 디버깅 스크린샷 저장을 지원합니다.
- 데이터 소스, 아키텍처, 테스트 및 변경 사항을 기록하기 위한 docs 디렉터리를 추가했습니다.
- 루트 솔루션 `ZZZ-Scanner.sln`에 새 프로젝트를 추가합니다.

## 2026-05-19 DPI 보정

- 미리보기 이미지에 따르면 보조 화면 확대로 인해 좌표가 0.8배로 가상화되었으며, 상세정보 영역의 스크린샷이 왼쪽 그리드 영역으로 잘린 것으로 확인되었습니다.
- WinForms `PerMonitorV2` 높은 DPI 모드를 활성화합니다.
- 시작 시 `SetProcessDpiAwarenessContext(PER_MONITOR_AWARE_V2)`를 호출하고 실패 시 `SetProcessDPIAware`로 대체됩니다.
- DWM 물리적 창 경계 보정 추가: Win32 클라이언트 영역이 DPI로 가상화되면 물리적 픽셀 좌표가 DWM의 실제 경계에 따라 복원됩니다.
- 이제 GUI 로그가 게임 클라이언트 영역 크기와 DPI를 출력하므로 좌표가 여전히 가상화되어 있는지 더 쉽게 확인할 수 있습니다.
- 이전 `publish` 디렉터리의 EXE가 실행 중이므로 `publish-dpi-fix`에 대한 수정 사항이 릴리스되었습니다.
- `publish` 및 `publish-dpi-fix`가 이제 동일한 DPI 개정에 포함되는지 확인했습니다.
- GUI 제목이 `ZZZ Scanner Next - DPI Fix`로 업데이트되고, 실수로 이전 버전을 실행하는 것을 방지하기 위해 시작 로그에 실행 디렉터리가 표시됩니다.

## 2026-05-19 2차속성 탐지수정

- 모든 부옵션이 비어 있는 문제가 수정되었습니다.
- 이유: 부옵션 막대의 배경이 `RGB(22,22,22)`입니다. 기존 로직에서는 허용 오차 26을 사용하여 "검은색 배경에 가까운지 여부"를 결정하고 부옵션 막대를 빈 배경으로 잘못 판단합니다.
- 샘플링 포인트가 속성 막대의 배경색에 가까운지 여부를 감지하고 검은색 배경과 어두운 회색 막대 사이의 혼동을 피하기 위해 행 존재 허용치를 10으로 제한하는 새로운 로직이 변경되었습니다.
- 올바른 미리보기 이미지를 사용한 오프라인 검증, 상세정보 패널의 ROI 수가 4에서 12로 복원되었습니다.

## 2026-05-19 UI 및 속도 조정

- UI에서 읽기 상한 `0=제한 없음`를 명확하게 표시하고 실제 스캔 로직은 0을 무제한으로 유지합니다.
- "디버깅 스크린샷 저장"을 "디버깅 스크린샷을 일시적으로 표시"로 변경합니다. 스캔 중에는 최신 상세 정보만 인터페이스에 표시되며 `*.panel.png`는 더 이상 저장되지 않습니다.
- "미리보기 상세정보 영역"이 인터페이스에 일시적으로 표시되도록 변경되며, `preview-detail-panel.png`는 더 이상 저장되지 않습니다.
- 인식 실패 시 오류 텍스트만 기록되며, 오류 스크린샷은 더 이상 저장되지 않습니다.
- 기본 스캔 리듬이 가속화됩니다. 클릭 후 90ms -> 55ms, 로드 폴링 50ms -> 35ms, 페이지 넘김 대기 420ms -> 320ms.

## 2026-05-19 OCR 일괄 처리 속도 향상 및 오류 진단

- OCR은 단일 드라이브에 대한 단일 ONNX 호출에서 최대 8개 드라이브의 일괄 인식으로 변경됩니다.
- OCR 전처리 채널 복사가 픽셀 단위 `Mat.At<float>`에서 연속 메모리 블록 복사로 변경됩니다.
- OCR 디코딩은 이제 영역이 비어 있는 것으로 인식되더라도 후속 필드를 잘못 정렬하지 않고 각 ROI에 대한 결과를 유지합니다.
- UI 텍스트 새로 고침 오버헤드를 줄이기 위해 일반 검사 로그가 25개 디스크마다 한 번씩 출력되도록 변경됩니다.
- 기본 스캔 리듬이 다시 빨라졌습니다. 클릭 대기 55ms -> 35ms, 로드 폴링 35ms -> 25ms, 페이지 넘기기 대기 320ms -> 260ms.
- 이제 실패 로그에는 시퀀스 번호, 등급, ROI 번호, 각 OCR 필드의 텍스트 및 예외 스택이 포함되어 실패한 특정 필드를 쉽게 추적할 수 있습니다.

## 2026-05-19 맨 위로 돌아가서 단축키 중지

- 스캔을 시작하기 전에 더 이상 스크롤 막대 상단을 클릭하지 않아도 됩니다. 대신 목록 영역으로 마우스를 이동하여 위로 45번 스크롤한 후 스크롤 막대 상단을 클릭하면 사용자 목록이 상단에 없어 스캔이 누락되는 일이 없습니다.
- `scan_profiles.json` `listWheelArea`, `resetToTopWheelTicks`, `resetToTopWheelDelayMs`가 추가되었습니다.
- 스캐너가 포그라운드에 있지 않을 때에도 스캔을 취소할 수 있는 전역 중지 단축키 `Ctrl+Shift+C`를 추가했습니다.
- 중지 버튼 텍스트가 `중지(Ctrl+Shift+C)`로 업데이트되고 시작 로그에 단축키가 표시됩니다.

## 2026-05-19 안정적인 판독 보정

- 빠른 스캔 시 다수의 부옵션이 비어 있는 문제가 수정되었습니다.
- OCR 수량을 자르기 위해 더 이상 부옵션 행 감지 결과를 사용하지 않습니다. 각 드라이브 디스크는 12개의 OCR 텍스트 영역을 모두 수정하며 빈 영역은 정리 단계에서 건너뜁니다.
- 스크린샷을 찍기 전에 새 상세정보 패널이 안정될 때까지 기다립니다. 최소한 첫 번째 부옵션의 이름과 값, 지속적으로 안정적인 영역 수를 확인한 후 스크린샷을 찍습니다.
- 12개의 텍스트 영역을 모두 본 경우 두 개의 연속 프레임이 안정된 후에 계속할 수 있습니다. 부옵션 중 일부만 표시되는 경우 로딩 중간에 스크린샷을 찍지 않으려면 4개의 연속 프레임 동안 안정적이어야 합니다.
- `clickDelayMs`는 일괄 OCR과 함께 전체 속도를 유지하기 위해 35ms에서 60ms까지 콜백하는 동시에 상세 정보 패널을 새로 고치는 데 우선순위를 둡니다.
- OCR 일괄 처리 예외는 이제 일괄 처리의 각 드라이브 디스크에 대해 별도로 오류를 기록하며 소비자 스레드가 직접 종료되지 않습니다.

## 2026-05-19 순회 누락 스캔 수정(구식 계획)

- 600개 이상의 드라이브 디스크 중 200개 이상만 스캔한 후 게임이 종료되는 이유를 찾았습니다. 게임 휠은 한 번에 2~3행 정도 움직이지만, 기존 알고리즘은 스크롤할 때마다 3번째 행만 스캔하여 많은 행을 건너뛰고 맨 아래로 일찍 스크롤하는 현상이 발생했습니다.
- 목록 탐색을 "표시되는 페이지별 스캔"으로 다시 작성: 페이지당 4행의 시각적 지문을 캡처하고, 이전 페이지와 겹치는 행을 비교하고, 스크롤한 후 새 행만 스캔합니다.
- 스크롤 후 새로운 행이 발견되지 않으면 `새 행 없음`를 기록하고 종료하여 하단에 머물면서 스캔을 반복하는 것을 방지합니다.
- 스캔 로그는 이제 `스캔 페이지 N: 새 행 X-4`를 출력하므로 스크롤 휠 보폭과 겹치는 선 인식을 더 쉽게 판단할 수 있습니다.

## 2026-05-19 안정 순회 2차 수정(폐기된 계획)

- 재테스트에서는 행 지문 구성표가 "이미 스캔됨"과 동일한 모양의 다중 행 드라이브 디스크를 잘못 판단하여 207/252 행 근처에서 정상적인 끝이 발생하는 것으로 나타났습니다.
- 각 스캔 디렉터리 아래에 `scan.log`를 추가하여 맨 위로, 수량 OCR, 스크롤 포지셔닝, 등급 감지 및 종료 이유를 기록합니다.
- 스캔이 시작된 후 상단 `디스크 창고 [ 현재/상한 ]`를 먼저 OCR하고 현재 숫자를 사용하여 총 행 수와 스크롤 막대 단계를 계산합니다.
- 목록 탐색이 오른쪽 스크롤 막대를 정확한 행 위치로 드래그하도록 변경되었으며 더 이상 게임 휠 단계에 의존하지 않습니다.
- 맨 위로 돌아가기는 느린 스크롤 휠 주기로 변경되며, 스크롤 막대의 상단 색상은 상단에 도달했음을 확인하는 데 사용됩니다. 이렇게 하면 스크롤 휠 이벤트가 게임에서 너무 빨리 삭제되는 것을 방지할 수 있습니다.
- 등급 감지가 단일 포인트 RGB에서 작은 영역 색상/RGB 혼합 판단으로 변경되어 어두운 노란색, 그림자 및 선택된 상태가 S 레벨 카드를 비어 있는 것으로 잘못 판단하는 것을 방지합니다.
- 낮은 수준의 드라이브 디스크는 "슈트 효과"가 발생할 때 부옵션 읽기를 중지하고 더 이상 오류를 부옵션으로 쓰지 않습니다.

## 2026-05-19 기존 프로젝트 순회 메커니즘 마이그레이션

- 기존 프로젝트 `ZZZ-Scanner/Helpers/GameHelper.cs` 비교 확인 : 기존 프로젝트는 첫화면에서 4행 이후 연속적으로 4행을 스캔하지 않고 "1,2,4행은 정상적으로 스캔되고, 페이지를 넘기면 3행이 스캔됩니다."
- 다음으로 이전 프로젝트와 동일한 안정적인 전략으로 순회를 공식적으로 변경했습니다. 먼저 보이는 행 1, 2, 3을 스캔합니다. 행 3 이후에 행에 도달하지 않으면 `MouseWheel(-120)`를 보내고 500ms를 기다린 다음 보이는 행 3을 계속 스캔합니다. 스크롤 막대가 맨 아래에 도달한 후 표시되는 마지막 행 4를 스캔합니다.
- 행 4 근처에서 수평으로 스캔할 때 목록이 계속 이동하는 것을 방지하기 위해 공식 스캔 경로에서 스크롤 막대 끌기 및 `delta=-1` 행별 구성표를 제거했습니다.
- 후속 유지 관리에서 이전 솔루션의 오용을 방지하기 위해 소스 코드에서 버려진 스크롤 막대의 정확한 위치 지정 및 행 지문 보조 기능을 정리합니다.
- `scan.log`는 이제 실제 순회 순서를 확인하기 위해 `Traversal: legacy third-row mode`, `Pass ... visual row ...` 및 `Scroll: legacy third-row wheel ... delta=-120`를 기록합니다.

## 2026-05-26 YAS 스타일의 안정적인 스캔 재구성

- YAS의 아키텍처와 전략만 참고하시고, GPL-2.0 이상의 소스코드를 복사하지 마세요.
- 기본 `CalibratedPage` 순회 추가: `4 x 9` 페이지, 마지막 행과 열의 수, 창고 수에 따라 다음 페이지의 표시 가능한 시작 행을 계산합니다.
- `LegacyThirdRow` 호환 모드를 유지하고 GUI에 순회 모드 선택을 추가합니다.
- 프로필에 `listGridRect`, `rowAlignProbeRect`, `panelChangeProbeRect`, `scrollTickDelta`, `scrollMaxTicksPerRow`, `calibrationRows`가 추가되었습니다.
- 스크스크롤이 시그니처 드라이브로 변경됩니다. 목록 영역의 이동 여부를 감지하고 안정성을 기다린 후 한 행의 평균 스크롤 휠 틱을 기록합니다.
- 자세한 스크린샷을 찍기 전에 패널 검증을 추가했습니다. 클릭하기 전에 시그니처을 기록하고, 오래된 상세 정보를 읽지 않도록 클릭한 후에 시그니처이 변경되고 안정화될 때까지 기다립니다.
- OCR 정리가 성공하면 역직렬화된 지문이 생성됩니다. 한 행에 대해 계속 반복되면 보호가 실행되고 스캔이 취소됩니다.
- 참고 프로젝트 경험, 직접 포팅되지 않은 이유, 흡수된 설계을 기록하기 위해 `docs/yas-study.md`를 추가했습니다.

## 2026-05-26 안전벨트 스캔 재구성

- 실기기 검색에 따르면 드라이브 디스크 목록에는 가장자리 채우기 스크롤 규칙이 있습니다. 즉, 비주얼의 첫 번째 행을 클릭하면 위치가 채워지고, 비전의 네 번째 행을 클릭하면 위치가 아래쪽으로 채워집니다.
- 새로운 기본 순회 모드가 `SafeBandViewport`로 변경되었으며, 중간 영역에서만 클릭이 가능하며, 상단 1행과 하단 4행은 테두리 상태에서만 허용됩니다.
- 전체 페이지의 4행 연속 빠른 스크롤을 기본 솔루션으로 사용하는 대신 현재 표시되는 상단 논리 행을 유지하고 한 줄씩 스크롤하며 한 행 변위 검증을 수행하도록 스캔 논리가 변경됩니다.
- `scan.log` `VIEWPORT_STATE`, `EDGE_CLICK_BLOCKED`, `ROW_SCROLL_START`, `ROW_SCROLL_TICK`, `ROW_SCROLL_VERIFY`, `ROW_SCROLL_DONE`, `ROW_SCROLL_FAIL`를 추가하여 스크롤하고 클릭할 때마다 쉽게 위치를 지정할 수 있습니다.

## 2026-05-26 배경 OCR 병렬 속도 향상

- OCR은 단일 작업자에서 여러 작업자로 변경됩니다. 각 작업자는 독립적으로 ONNX 세션을 보유하며 스크린샷 제작 스레드는 계속해서 뒤로 스캔할 수 있습니다.
- 대기열 용량이 48에서 기본 192로 확장되어 OCR이 따라잡을 수 없을 때 클릭/스크린샷 스레드 차단이 줄어듭니다.
- GUI 설정 `OCR 스레드(0=자동)`를 추가했습니다. 자동 모드에서는 코어 6개 이상 작업자 2명과 코어 12개 이상 작업자 3명을 사용합니다.
- 안정성에 영향을 미치는 잘못된 인식을 방지하기 위해 GUI 업데이트, 내보내기 및 중복 방지 전에 다중 작업자 결과를 일련번호로 병합합니다.

## 2026-05-26 클릭리듬 및 결과표 최적화

- 클릭 전에 등급 감지가 실행되도록 변경되었습니다. 사용자가 선택하지 않은 등급은 더 이상 상세정보 패널에서 클릭되지 않으며, 필터링 및 스캔 속도가 빨라지고, 의미 없는 패널 대기가 방지됩니다.
- 각 셀을 클릭한 후 고정된 `clickDelayMs` 대기를 제거하고 대신 안정적인 감지를 위해 상세 정보 패널에 직접 입력했습니다. 패널 검증 및 ROI 안정화 조건에 따라 정확성이 여전히 보장됩니다.
- 등급 감지 실패 시 재시도 대기 시간이 90ms에서 25ms로 단축되었습니다.
- GUI 결과표에 결과를 추가한 후 자동으로 선택되어 최신 행으로 스크롤되어 현재 인식되는 시장을 보다 쉽게 관찰할 수 있습니다.

## 2026-06-08 꾸준한 속도 증가

- 상세 패널 변경 감지가 단일 배경 프로브에서 다중 프로브 시그니처로 변경되어 패널 프로브, 이름, 레벨 및 주옵션 ROI를 포괄하여 변경되지 않은 배경으로 인한 빈 대기 시간을 줄입니다.
- `panelUnchangedFallbackMs`는 180ms에서 110ms로 조정됩니다. fallback에서는 여전히 텍스트 ROI가 안정적이고 읽기 쉬워야 하며 부옵션의 가시성 판단을 완화하지 않습니다.
- 스캔 스레드는 `Bitmap`를 직접 대기열에 추가하도록 변경되며, `Bitmap`에서 `Mat`로의 변환은 OCR 워커로 이동되어 수집 스레드의 차단을 줄입니다.
- `scan.log`는 `CELL_TIMING` 이벤트를 추가하고, `ocr_diagnostics.csv`는 `bitmap_to_mat_ms` 열을 추가하여 속도 병목 현상을 계속 찾습니다.

## 2026-06-08 스캔 벤치마크 도구

- 스캔 디렉터리의 클릭, 스크롤, 패널 대기, OCR, 리소스 및 오류 표시기를 직접 요약할 수 있는 명령줄 `--scan-benchmark <scan-dir> [baseline-scan-dir]`가 추가되었습니다.
- 오래된 스캔 로그를 지원합니다. `CELL_TIMING` 또는 `bitmap_to_mat_ms`가 누락된 경우 `N/A`가 출력되고 클릭 간격과 총 OCR 시간을 계속 계산할 수 있습니다.
- 기준 디렉터리를 전달할 때 주요 지표의 백분율 차이가 출력되므로 각 매개변수 조정 라운드가 실제로 더 빠른지 쉽게 비교할 수 있습니다.
