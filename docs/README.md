# ZZZ Scanner Next

ZZZ Scanner Next는 기존 명령줄 스캐너를 독립적으로 다시 작성한 버전입니다. 목표는 시각적이고 빠르며 게임에 간섭하지 않는 드라이브 디스크 내보내기 도구를 만드는 것입니다.

## 현재 기능

- WinForms GUI: 창 감지, 상세 영역 미리보기, 스캔 시작/중지, 실시간 결과와 로그 보기.
- 기본적으로 현재 사용자 권한으로 실행: `app.manifest`는 `asInvoker`를 사용합니다. 게임 프로세스의 무결성 수준이 더 높을 때만 구조화된 `elevation_required`를 반환하고, 웹 페이지가 필요할 때 Helper를 통해 UAC로 스캐너를 다시 시작하도록 요청합니다.
- 비침습 스캔: 창 앞으로 가져오기, 마우스 클릭, 휠, 화면 캡처만 사용하며 게임 프로세스를 읽거나 주입하지 않습니다.
- 빠른 스캔: 스캔 스레드가 클릭과 스크린샷을 담당하고 여러 OCR 작업자가 대기열을 비동기로 소비합니다.
- 데이터 기반: 드라이브 디스크 이름, 속성 후보, 속성 수치, 스캔 지점이 모두 `Data/*.json`에 있습니다.
- 겹침 시그니처 안정 탐색: 기본적으로 `OverlapSignaturePage`를 사용해 논리 행 집합으로 이미 스캔한 행을 기록하고 첫 화면에서 시각적 1/2/3행을 스캔합니다. 1.0.51은 `WheelVerified + verify`를 사용하며 휠 입력마다 선택 프레임의 행 번호 변화와 안정된 해제 프레임으로 정확히 한 행을 확인합니다.
- 같은 속성 디스크 보존: 서로 다른 검증된 셀은 완전히 같은 속성을 내보낼 수 있습니다. 인접한 두 항목이 완전히 같을 때는 인접 셀 왕복 증거가 필요합니다. 같은 셀을 다시 읽는 것은 계속 차단합니다. 신뢰할 수 있는 위치가 없으면 기존 대상 검증 보호를 유지합니다.
- 상단 복귀 확인: 슬라이더가 상단에 가까운 것은 대략 판단만 합니다. 그 뒤 최소 두 번 위쪽 입력에 앵커 이동이 없고 행 내용이 안정되며 상단 표시가 확인되어야 수집을 시작합니다.
- 읽기 범위 설정: 앞 N개만 읽기, `0=제한 없음`, S 등급의 모든 레벨, 0~4개의 연속 부옵션, 임시 디버그 스크린샷 표시를 지원합니다.

## 진입점

- 프로젝트 파일: `ZZZ-Scanner.Next.csproj`
- 실행 파일: `bin/Release/net8.0-windows/ZZZ-Scanner.Next.exe`
- GUI 메인 폼: `Ui/MainForm.cs`
- 스캔 주 흐름: `Scanning/ScanController.cs`
- OCR: `Ocr/PaddleOcrRecognizer.cs`
- 위키 자료 정제: `Cleaning/DriveDiscCleaner.cs`

## 명령줄 진단

- 스캔 로그 벤치마크:
  `ZZZ-Scanner.Next.exe --scan-benchmark <scan-dir> [baseline-scan-dir]`

`--scan-benchmark`는 스캔 출력 디렉터리만 읽으며 GUI를 실행하지 않고 관리자 권한을 요청하지 않으며 게임 창을 조작하지 않습니다. 기준 디렉터리를 넘기면 주요 속도 지표의 백분율 변화를 추가로 출력합니다.

- Fast OCR 보정:
  `ZZZ-Scanner.Next.exe --ocr-fast-calibrate <shadow-parent> --output <index.json> --feature v6`

`--ocr-fast-calibrate`는 여러 회차의 `--ocr-shadow-dataset` 출력을 읽어 템플릿 인덱스와 필드별 정책을 만듭니다. 1.0.31 권장 `--feature v6`: 먼저 텍스트 핵심 영역을 표준 자르기로 자른 뒤 회색조, 가로 차분, 세로 차분, 가장자리 기울기 해시를 만듭니다. 섀도 데이터가 두 회차보다 적으면 안전하게 비활성화된 인덱스를 만들고 보조(assist)를 자동으로 켜지 않습니다.

- Fast OCR 특징 평가:
  `ZZZ-Scanner.Next.exe --ocr-fast-feature-eval <shadow-parent>`

- 다중 시각 프로필 보정:
  `ZZZ-Scanner.Next.exe --ocr-fast-calibrate-visual-profiles <shadow-parent> --output <index.json> --feature v6`

- 다중 인덱스 병합:
  `ZZZ-Scanner.Next.exe --ocr-fast-merge-indexes <output.json> <index1.json> <index2.json> [...]`

1.0.34에는 검증된 로컬 3개 해상도와 클라우드 젠레스 존 제로 큰 창/일반 창/전체 화면 Fast OCR v6 템플릿이 내장되어 있습니다: `local-1280x720-current`, `local-1600x900-current`, `local-1920x1080-current`, `cloud-1592x896-current`, `cloud-1440x808-current`, `cloud-1920x1080-current`. `--profile-routing strict`가 기본 보조 라우팅입니다. 정확한 프로필 템플릿만 내보내기에 참여하고 알 수 없는 해상도나 학습하지 않은 프로필은 자동으로 PP-OCR로 폴백합니다. `family`, `compatible`, `auto`는 명시적 실험으로 남으며 기본 전역 폴백으로 쓰지 않습니다. `--ocr-fast-merge-indexes`는 v6 표준 인덱스만 병합하고 프로필별 정책을 유지하며 전역/패밀리 정책에는 더 엄격한 임계값을 적용합니다. 1.0.35부터 웹 WebSocket `scan_req`는 `processName`을 명시적으로 전달할 수 있습니다. 클라우드 젠레스 존 제로는 `Zenless Zone Zero Cloud`를 전달하고 `visualProfileClient=cloud`를 함께 써야 합니다. 1.0.36부터 `name`은 정식 Fast OCR 보조에 참여하지 않으며 슬롯/주옵션 조합이 잘못되면 내보내기 전 검증과 벤치마크에서 차단됩니다.

1.0.32 `selection_changed_stable_full_roi` 강화: 스크롤 후 첫 셀, 재시도/폴백/복구 상황, 선택 변화 시각에 명확한 양수 값이 없을 때 선택 상태 변화만으로 상세 패널을 수용하지 못합니다. 같은 줄 인접 셀의 약한 패널 변화나 클릭 후 25ms 이내의 이른 패널 변화도 수용 게이트를 열지 않고 `PANEL_WEAK_CHANGE_BLOCKED`를 기록하며 오래된 재시도를 유발합니다. 벤치마크는 `selection_only_accept_count`, `post_scroll_selection_only_blocked_count`, `weak_panel_change_blocked_count`, `fast_exact_profile_accept_count`를 출력합니다.

1.0.47 비슷한 디스크에 조합 증거 추가: 일반 같은 줄 항목은 대상 선택 변화의 안정된 두 프레임과 완전히 안정된 상세 ROI를 모두 충족해야 합니다. 첫 항목, 스크롤 후 첫 항목, 재시도는 먼저 호버를 분리한 인접 셀 왕복을 완료해야 합니다. 상세의 강한 변화는 래치할 수 있지만 TextCore와 선택 안정성은 여전히 프레임마다 확인합니다. 스크롤 애니메이션에 모호함이 생기면 입력을 멈추고 500ms 안에 안정되기를 기다립니다. 구분할 수 없으면 안전하게 중지하고 OCR에서 이미 빼낸 부분 결과를 보존합니다.

- 검증된 고속 모드:
  `ZZZ-Scanner.Next.exe --scan-once --max-items 120 --fast-mode`

`--fast-mode`는 고속 프로필과 Fast OCR 보조를 켭니다. 템플릿 인덱스가 v3 이상이 아니거나 활성화된 필드가 없으면 자동으로 일반 모드로 돌아가 로그를 작성합니다.

- 기본 전체 스캔(1.0.51: 휠 + 선택 프레임 앵커 검증):
  `ZZZ-Scanner.Next.exe --scan-once --max-items 0`

`--row-advance-mode`는 `wheel`과 `native-edge-click`을 지원하며 우선순위는 명령줄, 설정 파일, 프로필입니다. 1.0.51의 내장 프로필 두 개는 기본 `wheel`입니다. 예전 맨 아래 행 클릭은 CLI 비교에만 사용하며, 웹이 예전 값을 넘기면 wheel로 바꾸고 덮어쓰기 이벤트를 기록합니다.

- 앵커 검증: `--selection-anchor off|shadow|verify|strict`; 환경 변수 `ZZZ_SCANNER_SELECTION_ANCHOR`의 우선순위가 가장 높습니다.
- 현장 캡처: `--selection-anchor-capture --capture-mode gdi|dxgi`.
- 오프라인 평가: `--selection-anchor-eval <png-or-directory> [--manifest <json>]`; 잘라낸 이미지에는 기하 매니페스트가 필요하고 라벨 없는 이미지는 감지 결과만 출력합니다.
- 휠 프로브: `--wheel-anchor-probe --runs 30 --selection-anchor verify --capture-mode dxgi`; `--continuous`를 추가해 깊은 목록의 연속 진행을 검증합니다.
- 활성 앵커와 바닥 진단: `--anchor-force-active`, `--debug-inventory-count-delta 9`. 후자는 실제 창고 수량을 유지하고 수량 불일치 partial을 반환하도록 기대하며 정상 전체 완료로 보지 않습니다.

- 예전 기본 하단 행 클릭(과거 비교 전용, **현재 게임에서는 사용 불가**):
  `ZZZ-Scanner.Next.exe --scan-once --max-items 0 --row-advance-mode native-edge-click`
  `ZZZ-Scanner.Next.exe --edge-scroll-probe --runs 30 --capture-mode gdi`

2026-11 게임 업데이트 후 시각적 4행 클릭으로는 목록이 더 이상 스크롤되지 않습니다. 1.0.51 로컬 비교에서 예전 모드는 visited=38일 때 중복 보호가 걸려 35개 partial만 내보냈습니다. 이 두 명령은 예전 동작을 재현할 때만 쓰며 실제 스캔에는 쓰지 마세요. 시작 시 `EDGE_CLICK_GAME_BEHAVIOR_WARNING`을 기록합니다.

- 캡처 백엔드 실험:
  `ZZZ-Scanner.Next.exe --scan-once --max-items 120 --fast-mode --capture-mode dxgi`

`--capture-mode`는 `gdi`와 `dxgi`를 지원합니다. 웹 고속 스캔은 기본 DXGI를 사용합니다. 초기화 실패, 프레임 획득 시간 초과, 크기 이상 시 자동으로 GDI로 폴백하고 그 이유를 `scan.log`에 기록합니다.
1.0.47부터 DXGI는 기본으로 raw BGRA 프레임을 직접 읽습니다. `ZZZ_SCANNER_DXGI_RAW=0`은 bitmap 경로를, `1`은 raw를 강제하며 설정하지 않으면 `default-raw`를 사용합니다. 로그에는 `dxgiFramePolicy`와 `captureFrameBackend`를 함께 기록합니다.

- 패널 안정 판정 실험:
  `ZZZ-Scanner.Next.exe --scan-once --max-items 120 --fast-mode --capture-mode dxgi --panel-stability-mode text-core`

`--panel-stability-mode`는 `panel`, `text-core`, `auto`를 지원합니다. `text-core`는 보이는 OCR ROI의 텍스트 핵심 영역만 안정 프로브로 사용하며 "변화 감지, 안정, ROI 전체 보임" 경계를 바꾸지 않습니다. 1.0.47 fast mode는 `Safe + TextCore`, 120ms 하한, 두 프레임 안정을 강제합니다. 웹이 넘긴 예전 완화 매개변수는 호환 파싱만 하며 이 기준을 낮출 수 없습니다.

- 스크롤 수용 정책 실험:
  `ZZZ-Scanner.Next.exe --scan-once --max-items 120 --fast-mode --capture-mode dxgi --scroll-accept-mode early-one-row`

`--scroll-accept-mode`는 `safe`와 `early-one-row`를 지원합니다. `early-one-row`는 행 시그니처로 현재 화면이 정확히 한 행만 전진했다고 확인되면 스크롤 결과를 일찍 수용합니다. 여러 행을 지나친 경우(overshoot)는 계속 차단하며 되돌림 보정은 하지 않습니다. 1.0.24부터 fast-mode 기본은 `early-one-row`이며 보수 비교가 필요하면 `--scroll-accept-mode safe`를 명시합니다.

- 패널 수용 정책:
  `ZZZ-Scanner.Next.exe --scan-once --max-items 120 --fast-mode --capture-mode dxgi --panel-accept-mode adaptive-early-full-roi`

`--panel-accept-mode`는 `safe`와 `adaptive-early-full-roi`를 지원합니다. `adaptive-early-full-roi`는 워밍업 후이면서 스크롤 후 첫 셀이 아닐 때만 켜집니다. 여전히 상세 변화 확인, 12 ROI 전체 보임, 이번 회차 적응 최소 대기 충족이 필요하며 `quick_accept_count=0`을 유지해야 합니다. 1.0.24부터 fast-mode 기본은 이 정책이며 보수 비교가 필요하면 `--panel-accept-mode safe`를 명시합니다.

- 스크롤 후 첫 셀 실험:
  `ZZZ-Scanner.Next.exe --scan-once --max-items 120 --fast-mode --capture-mode dxgi --post-scroll-panel-accept-mode adaptive-after-scroll`

`--post-scroll-panel-accept-mode`는 `safe`와 `adaptive-after-scroll`을 지원합니다. 기본은 `safe`입니다. 실험 모드는 스크롤 후 첫 셀에서만 이번 회차에 관찰한 ROI 전체 표시 시점을 이용해 일찍 수용하려고 시도하며 여전히 상세 변화 확인, 12 ROI 전체 보임, 최소 대기를 충족해야 합니다.

- 패널 최소 대기 실험:
  `ZZZ-Scanner.Next.exe --scan-once --max-items 120 --fast-mode --capture-mode dxgi --panel-min-accept-floor 110`

`--panel-min-accept-floor`는 `90..120`을 허용합니다. 1.0.25 기본은 여전히 `120ms`입니다. 로컬 3회차 110ms는 모두 통과하고 평균도 빨랐지만 최저 회차가 1.0.24를 넘지 못해 명시적 재측정 매개변수로만 둡니다. 90ms는 스크롤 시그니처 일관성 보호가 걸렸으므로 권장하지 않습니다.

- 상황별 패널 최소 대기 실험:
  `ZZZ-Scanner.Next.exe --scan-once --max-items 120 --fast-mode --capture-mode dxgi --panel-floor-mode scene-adaptive --same-row-panel-min-accept-floor 105 --post-scroll-panel-min-accept-floor 110 --post-scroll-panel-accept-mode adaptive-after-scroll --scroll-tick-delay-ms 50`

`--panel-floor-mode`는 `static`과 `scene-adaptive`를 지원합니다. `scene-adaptive`는 같은 줄 일반 클릭에만 더 낮은 최소 대기를 씁니다. 워밍업, 스크롤 후 첫 셀, 시각적 2행 보충 스캔, 재시도/폴백 상황은 보수적 하한을 유지합니다. 1.0.27 실측 최고 10회차 후보는 위 105/110/scroll50 조합으로 10/10 회차 정확성 통과였지만 `completed_per_sec_avg=3.624`로 1.0.26 최고 안정 후보를 넘지 못해 명시적 실험으로 남겨 둡니다.

- 전체 스캔 스크롤 충돌 자가 회복:
  `ZZZ-Scanner.Next.exe --scan-once --max-items 0 --fast-mode --capture-mode dxgi --overlap-conflict-mode recover`

`--overlap-conflict-mode`는 `strict`, `recheck`, `recover`를 지원합니다. 일반 모드 기본은 `recheck`, `--fast-mode` 기본은 `recover`입니다. 1.0.28부터 스크롤 후 `scrollRows=1`인데 시그니처 추정이 `signatureRows=2`인 충돌이 나오면 먼저 목록 시그니처를 연속 재확인합니다. 약한 2행 증거는 1행으로 계속하고 진단을 기록하며, 강한 2행은 이미 스캔한 논리 행 집합으로 중간 행 누락이 없다고 증명될 때만 수용하고 아니면 안전하게 중지합니다.

- 안정성 요약:
  `ZZZ-Scanner.Next.exe --scan-stability-suite "publish 1.0.25\StabilitySuites\dxgi-default-20260629-193815"`

`--scan-stability-suite`는 여러 회차 스캔의 속도 분포, 정확성 통과 수, 실패/중복/ROI/overshoot/fallback/quick accept 합계를 요약해 한 매개변수가 충분히 안정적인지 판단하는 데 씁니다.

- 백엔드 안정성 행렬:
  `ZZZ-Scanner.Next.exe --capture-stability-suite both --max-items 120 --rounds 5`

`--capture-stability-suite`는 DXGI/GDI와 110ms 하한, 스크롤 후 첫 셀 adaptive 후보 조합을 자동으로 순차 실행하고 각 스캔 디렉터리를 `StabilitySuites\capture-*` 아래에 복사한 뒤 안정성 요약을 출력합니다. 1.0.26부터 `--scan-stability-suite`는 `recommended_candidate`, `reject_reason`, `speed_vs_baseline_percent`도 함께 출력합니다.

1.0.27부터 `--suite-profile speed-1.0.27`을 전달하면 DXGI 기본, floor110+postscroll, scene-adaptive 105/100, scroll 60/50 후보 행렬을 고정 실행합니다.

- 이번 회차 적응:
  `ZZZ-Scanner.Next.exe --scan-once --max-items 120 --fast-mode --adaptive-timing`

`--adaptive-timing`은 이번 스캔 안에서 패널 상태 기계 적응과 OCR backlog 속도 제한을 켭니다. `--fast-mode`는 기본으로 켜며 `--no-adaptive-timing`으로 비교용으로 끌 수 있습니다. 장기 기기 프로필에 기록하지 않습니다. 1.0.19부터 fast-mode는 예전 패널 거부와 12 ROI 완전성 검사를 완화하지 않은 상태에서 DXGI 워밍업 후 안정 프레임 요건을 줄이고, 행별 스크롤을 한 행 일치 안정 후 조기 수용으로 바꿨습니다.

1.0.20 실기기 DXGI fast 검수 디렉터리는 `publish 1.0.20\Scans\2026-06-28-15-47-04-018-p75e8-c80c`입니다: `MaxItems=120`, 중복 내보내기 0, `IncompleteRoi=0`, 핵심 스크롤 검수 모두 통과, `completed_per_sec=3.406`. 1.0.24 기본 DXGI fast 디렉터리 `publish 1.0.24\Scans\2026-06-29-18-06-52-713-p1c74-dd74`는 120개 모두 수용 통과, `quick_accept_count=0`, `completed_per_sec=3.656`입니다. 1.0.25 기본 DXGI fast 3회차 suite `publish 1.0.25\StabilitySuites\dxgi-default-20260629-193815`는 3/3 회차 정확성 통과, `completed_per_sec_min=3.576`, `completed_per_sec_avg=3.593`; `--panel-min-accept-floor 110` 3회차 suite `publish 1.0.25\StabilitySuites\dxgi-floor110-20260629-194751`은 3/3 회차 통과, `completed_per_sec_avg=3.675`이지만 최저 회차가 1.0.24를 넘지 못해 명시적 실험으로 둡니다. 1.0.26 5회차 suite `publish 1.0.26\StabilitySuites\capture-both-20260629-200949`에서 DXGI `--panel-min-accept-floor 110 --post-scroll-panel-accept-mode adaptive-after-scroll`은 5/5 회차 통과, `completed_per_sec_min=3.669`, `completed_per_sec_avg=3.719`로 현재 가장 안정적인 명시적 속도 개선 후보입니다. GDI 기본 5회차는 `export_duplicate_items_sum=2`가 나와 권장 백엔드에서 제외합니다. 1.0.27 scene-adaptive 최종 10회차 suite `publish 1.0.27\StabilitySuites\dxgi-scene105-post110-scroll50-final10-20260629-215153`은 10/10 회차 통과, `completed_per_sec_min=3.574`, `avg=3.624`로 3.8/s에 이르지 못하고 1.0.26 후보도 넘지 못해 기본값으로 승격하지 않습니다.

## 중요 제한

이 버전은 예전 절대 픽셀 지점을 게임 클라이언트 영역 비율에 맞춰 크기를 조정하도록 바꿨고 색 판정에 허용 오차를 넣었습니다. OCR 입력도 모델 높이로 통일해 크기를 맞춥니다. 그래서 예전보다 해상도 변화에 더 강합니다.

하지만 여전히 가방 페이지 전체 레이아웃에 의존합니다. 게임 UI 비율, 언어 또는 상세 패널 레이아웃이 크게 바뀌면 `Data/scan_profiles.json`의 지점과 사각형을 유지보수해야 합니다.
