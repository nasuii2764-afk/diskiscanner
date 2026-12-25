# 아키텍처

## 처리 흐름

1. GUI, 명령줄 또는 웹 요청이 `ScanOptions`를 만듭니다.
2. `ScanController`가 현재 Windows 세션의 입력 사용권을 먼저 얻은 뒤 게임 기본 창을 찾습니다. 1.0.54의 스캔 작업과 세 가지 입력 진단은 이름 있는 개체 `Local\ZZZScannerNext.ActiveInput`을 함께 씁니다. 이 개체를 가진 작업이 끝나기 전에는 다른 새 버전 프로세스(일반 권한 프로세스가 높은 권한 프로세스가 가진 개체에 접근할 때의 액세스 거부 포함)가 모두 사용 중으로 반환됩니다. 이전 버전과 사용자의 마우스는 이 표시의 제약을 받지 않습니다.
3. `GameWindow`가 창을 앞으로 가져오고 캡처를 보정합니다. 컨트롤러가 먼저 창고 페이지를 확인한 뒤 현재 목록 상태에 따라 맨 위로 복귀합니다. 짧은 창고는 처음과 끝을 따로 확인합니다. 스크롤바가 있으면 최종 상단 복귀 재확인은 슬라이더가 트랙 시작점에 정확히 도달하고 최소 5개의 연속 픽셀이 있어야 합니다.
4. 스캔 스레드가 창고 수량을 OCR로 읽고 기본적으로 `OverlapSignaturePage`를 사용합니다. 고정 `4 x 9` 페이지 모델로 현재 보이는 상단 논리 행을 유지하고 이미 스캔한 논리 행 집합으로 중복을 제거합니다. 첫 화면은 시각적 1, 2, 3행을, 중간에는 읽지 않은 새 행을 우선하고 바닥에서는 시각적 4행을 보충 스캔합니다.
5. 스캔 스레드가 프로필의 상대 좌표에 따라 셀을 하나씩 클릭합니다.
6. 클릭 후 작은 영역의 색조/RGB 혼합으로 셀 등급을 판정하며 공식 스캔은 S 등급만 수용합니다.
7. 오른쪽 상세 패널을 잘라 프로필의 ROI에 따라 이름, 레벨, 주옵션, 0~4개의 연속 부옵션을 읽습니다.
8. 수집 스레드는 순번을 배정하기 전에 자리를 하나 확보하며 첫 쌍, 일반 셀, 버퍼 행이 같은 상한을 공유합니다. 이미지가 입력 대기열에 들어간 뒤 인식 스레드나 마무리 로직이 자리를 반환합니다.
9. 인식 스레드는 각자 독립된 ONNX Runtime 세션을 가집니다. 인식 후 `DriveDiscCleaner`로 속성, 슬롯, 수치를 검증하고 성공, 단일 실패, 레벨 중지 결과를 보냅니다.
10. 소비 스레드가 순서대로 제출합니다. 첫 항목이 늦게 오면 뒤 결과를 계속 받으며 수집 스레드만 자리를 기다립니다. 성공하거나 실패한 항목을 연속으로 제출한 뒤 해당 자리를 돌려줍니다. 사용자 취소, 작업 스레드나 소비 스레드 예외가 나면 수집 대기를 풉니다.
11. 수집이 끝나면 먼저 입력을 닫고 작업 스레드 종료를 기다리며 남은 스크린샷을 해제한 뒤 결과 대기열을 닫고 순서대로 제출이 끝나기를 기다립니다. 마지막으로 내보내기 파일을 쓰고 자원 샘플을 한 번 더 기록합니다. 자원 기록에는 웹이 알림을 받은 시각이 들어가지 않습니다.
12. 중복 보호기는 위치 증거가 있는 셀을 이미 사용했는지 확인합니다. 인접 상세가 완전히 같으면 대상 전환도 검증해야 합니다. 위치 증거가 없는 예전 경로는 연속 중복 횟수도 셉니다.
13. 정상 작업은 `export.json`을 씁니다. 부분 결과는 `export.partial.json`을 씁니다. 제한 수량 성공은 창고 전체를 덮지 못했다고 따로 보고하며, 수신 측은 작업 상태, 커버리지 범위, 메시지 완전성, 요청 계정의 정리 권한으로 가져오기 방식을 정합니다.

## 비침습 경계

이 시스템은 메모리를 읽거나 후킹하거나 DLL을 주입하지 않습니다. 창 상호작용은 다음 Win32 API로만 제한됩니다.

- `SetForegroundWindow`
- `SetCursorPos`
- `mouse_event`
- `Graphics.CopyFromScreen`

## Helper 신뢰 경계

웹은 먼저 `ZZZ-Scanner-Helper`의 루프백 HTTP 서비스에 일회성 토큰을 요청한 뒤 토큰이 붙은 WebSocket으로 Helper에 연결합니다.
예전 스캐너 WebSocket 직접 연결은 프로젝트 허용 목록에 있는 브라우저 `Origin`만 받습니다. 스캐너가 받는 단일 메시지 상한은 256 KiB입니다. 단일 서비스 프로세스가 동시 작업을 제한하며 프로세스 간 입력 보호는 컨트롤러가 담당합니다.

Helper는 HTTPS로만 원격 manifest/스캐너 패키지를 내려받으며 로컬 개발에는 루프백 HTTP를 쓸 수 있습니다.
schema v2 manifest는 framework-dependent와 self-contained 패키지를 함께 설명합니다. Helper는 OS build, x64 아키텍처, 디렉터리 쓰기 권한, 디스크 공간, `Microsoft.WindowsDesktop.App 8.x`를 확인하고 데스크톱 런타임이 있으면 FDD를, 없거나 불확실하면
self-contained를 고릅니다. schema v1은 한 배포 주기 동안 계속 호환합니다. manifest는 파일 시스템 작업 전에 schema,
최소 Helper 버전, 스캐너 버전, SHA-256, 압축/해제 크기, 단일 EXE 진입점 검증을 통과해야 합니다.
모든 설치, 임시 디렉터리, 진입점 경로는 `%LOCALAPPDATA%\ZZZScannerNext`의 해당 루트 안에 있어야 합니다.

현재 schema v3 매니페스트는 각 파일의 경로, 크기, SHA-256을 담고 Helper가 이를 기준으로 설치된 실행 파일을 확인합니다. 이전 형식은 검증된 캐시 패키지를 항목별로 비교합니다.
`Scans`와 `StabilitySuites`는 실행 출력 디렉터리라 "추가 파일" 거부 규칙에 포함되지 않습니다. 그 밖의 누락, 변조, 추가 파일은 재설치를 유발합니다.
브라우저 세션이 끝나면 Helper는 내부 WebSocket을 닫고 이번 세션이 만든 스캐너 자식 프로세스를 종료합니다.

Helper 프로토콜 v2는 고정 오류 코드와 구조화된 `scan_error`로 단계, 사용자용 설명, 해결 방법, 재시도 가능 여부, 동작, 진단 번호를 반환합니다. 웹은 `repair_scanner`, `restart_scanner_elevated`, `open_log_folder`, `get_diagnostics`를 호출할 수 있습니다.
포트 점유나 프로토콜 등록 실패처럼 브라우저 연결 전 오류는 네이티브 Windows 대화 상자에 오류 코드와 로그 위치를 표시합니다.

Helper 1.4.0부터 프로토콜을 v5로 올리고 기존 OCR 스캔 조율 외에 관리형 패킷 캡처 기능을 추가했습니다(`capabilities`가 `packet-capture`를 선언):
- `capture-manifest.json`(schema v1)으로 `launcherMinVersion`, `status`(`ready` / `updating` / `disabled`), Windows 버전, SHA-256, 압축/해제 크기, 단일 진입점 `zzz-capture-engine.exe`를 검증하고 관리 데이터 디렉터리 안에만 캡처 엔진을 설치·갱신합니다.
- 캡처 작업은 Helper가 일회성 UAC 승격으로 엔진을 시작하게 하고, 엔진 상태 이벤트(`waiting_login` / `capturing` / `packetCount`), 스냅샷 결과, 요약을 웹에 전달하며 OCR 스캔과 전역 뮤텍스를 공유합니다(동시에 하나만 실행). 세션 종료, 취소, 비정상 종료 시 엔진 자식 프로세스를 종료하고 백그라운드 캡처가 남지 않게 합니다.
- .NET Desktop Runtime이 없는 깨끗한 Windows에서 self-contained OCR 자식 프로세스를 처음 시작할 때 내부 WebSocket 핸드셰이크는 45초 실제 시간 예산(`Stopwatch`)을 써서 첫 압축 해제/로딩이 느려 잘못 시간 초과되는 일을 막습니다.

## 해상도 전략

1.0.51 기본 하행 트랜잭션은 `WheelVerified + SelectionAnchorMode.Verify`입니다. 표준 `-120` 휠 입력으로 전진하며 같은 선택된 디스크가 화면 행 r0에서 r1로 움직인 변화를 추적하고 커서를 옮긴 뒤 최소 두 프레임이 일치하고 그리드가 안정되어야 한 행을 확정합니다. 두 행 초과와 신뢰할 수 있는 구조 충돌은 모두 중지합니다. 선택 프레임은 좌우 수직 변 기하와 유일성으로 식별하며 같은 확장 그리드 프레임을 재사용합니다. 구조 재확인은 실제 행 간격의 카드 내부 영역을 씁니다. 예전 4분할 행 시그니처는 off/폴백용으로 남깁니다. 신뢰할 수 있는 앵커가 있으면 슬라이더의 작은 변위로 행 수를 정하지 않고, 앵커가 없는 verify 트랜잭션만 예전 판정을 사용합니다. strict는 폴백을 금지합니다. 예전 `NativeEdgeClick`은 CLI 비교 경로로만 남으며, 아래의 이전 버전 자동 보정 설명은 역사적 동작으로 현재 게임을 뜻하지 않습니다.

상단 복귀는 대략 판단과 독립 확인으로 나뉩니다. 먼저 제한된 휠 입력과 슬라이더 상단 단서로 상단에 가까이 가고, 재시도 때는 스케일 전송을 늦춰 입력 누락을 줄입니다. 그 뒤 시각적 2행의 앵커를 골라 최소 두 번 위쪽 입력 후에도 같은 행에 있고 내용과 프레임이 안정되며 상단 표시가 확인되어야 확정합니다. 앵커가 내려가면 계속 보정합니다. 확정 전에는 절대 셀 위치를 만들거나 OCR 대기열에 넣지 않습니다. 확정 후 위치는 스크린샷마다 불변 값으로 비동기 OCR에 전달되며, 중복 보호는 같은 셀을 두 번 읽었는지 확인하고 같은 속성을 아이템 동일성으로 쓰지 않습니다. 인접한 두 항목이 완전히 같으면 위치 증거만으로 상세 패널이 갱신됐다고 증명할 수 없으므로 인접 셀 왕복 증거를 계속 요구합니다.

`scan_profiles.json`에 1920x1080 지점이 남아 있지만 실행 중에는 비율 좌표로 바꾼 뒤 현재 게임 클라이언트 영역 크기를 곱합니다. 그래서 같은 UI 비율이면 여러 해상도에서 동작할 수 있습니다.

색 변동으로 인한 오판을 줄이려고 프로필에 `colorTolerance`가 있습니다. 사용자 모니터, HDR, 게임 필터로 색이 바뀌면 이 값을 먼저 조정하세요.

`OverlapSignaturePage`와 `SafeBandViewport`는 `listGridRect`와 `panelChangeProbeRect`에 의존합니다. 게임은 목록 중간에서 시각적 1행을 클릭하면 위로 자동 보정하고 시각적 4행을 클릭하면 아래로 자동 보정하므로 중간 상태에서는 이 두 행을 먼저 클릭하지 않습니다. 겹침 시그니처 모드와 예전 안전 밴드 모드의 핵심 차이는, 한 번 스크롤이 게임에서 두 행으로 처리되면 다음 화면의 읽지 않은 틈이 시각적 2행에 온다는 점입니다. 이때 논리 행 집합에 따라 그 행을 보충 스캔하지 위로 되돌려 복구하지 않습니다. `CalibratedPage`는 고급 호환 모드로 남아 있으며 `rowAlignProbeRect`도 씁니다.

행별 스크롤(1.0.46부터)은 트랜잭션마다 표준 `-120` 휠 눈금을 최대 2개 보냅니다. 1.0.51 기본은 선택 프레임 앵커가 전진 행 수를 정하며, 아래 행 시그니처와 스크롤바 판정은 `off`이거나 앵커를 쓸 수 없는 폴백 트랜잭션에서만 유효합니다. 초기 버전은 더 작은 휠 delta로 단계적으로 진행했습니다. 작은 틱마다 행 시그니처를 확인하고 한 행 이동이 보이며 그 한 행이 안정적으로 일치하면 전체 목록의 고정 안정 창을 기다리지 않고 바로 수용했습니다. `SafeBandViewport`는 기본 `allowScrollRecovery=false`일 때 한 번에 두 행 전진이 감지되면 멈추고 `ROW_SCROLL_STRICT_STOP`을 씁니다. `OverlapSignaturePage`는 검증된 전진 거리를 수용하고 보이는 상단을 단조 증가로 유지하며, 다음 화면 겹침 후보로 빠진 논리 행을 보충합니다. 1.0.23에 `ScrollAcceptMode=safe|early-one-row`를 추가했습니다: `safe`는 기존 확인 경로이며 `early-one-row`는 행 시그니처가 한 행 전진만 확인하면 일찍 수용하고, 여러 행 overshoot는 계속 막으며 되돌리지 않습니다. 1.0.24 실측에서 이 정책은 패널 early full ROI 수용과 함께 1.0.20 DXGI fast 기준을 넘었으므로 fast-mode 기본은 `early-one-row`이며 `safe`로 명시적 폴백할 수 있습니다.

## OCR 전략

상세 패널의 글자 위치는 이미 알고 있으므로 이 시스템은 문자 감지 모델을 돌리지 않고 인식 모델만 돌립니다. 각 ROI는 `Bitmap.LockBits`로 바로 잘라 양선형 크기 조정을 하고 BGR/NCHW 정규화 tensor에 써서 한 번에 `PP-OCRv5_mobile_rec_infer.onnx`로 보냅니다. 이 관리형 전처리 경로는 더 이상 OpenCV에 의존하지 않습니다.

이 방식은 전체 화면 OCR보다 훨씬 빠르고 게임 안의 관계없는 글자를 읽지 않게 합니다.

새 드라이브 디스크를 클릭하기 전에 상세 다중 프로브 시그니처를 기록하고, 캡처 전에 패널/텍스트 프로브 변화, 연속 안정, 12개 OCR ROI 전체 표시를 확인해 이전 상세 패널이 다시 대기열에 들어가지 않게 합니다. GDI 변화 대기 단계는 먼저 `panelChangeProbeRect`를 캡처하지만 시그니처는 12개 ROI의 상대 위치로 샘플링해 전체를 성기게 샘플링할 때 글자 변화를 놓치지 않게 합니다. DXGI는 워밍업 후 1프레임 안정을 허용하지만 변화 시그니처, ROI 완전성, 최소 수용 시간은 계속 유지합니다. 변화가 없으면 클릭만 다시 시도하고 이전 패널을 재사용하지 않습니다. 1.0.32부터 `selection_changed_stable_full_roi`는 이전 패널을 바로 수용하는 경로로 쓰지 않으며, 스크롤 후 첫 셀, 재시도/폴백/복구 상황, 또는 선택 변화 시각에 명확한 양수 값이 없으면 `PANEL_SELECTION_ONLY_BLOCKED`를 기록하고 오래된 재시도를 계속합니다. 같은 줄 인접 셀의 약한 panel change와 클릭 후 25ms 이내의 이른 change도 `PANEL_WEAK_CHANGE_BLOCKED`를 기록하며, 이후 신뢰할 수 있는 패널 변화나 재시도 성공 후에만 대기열에 넣습니다.

1.0.22에 `PanelStabilityMode=panel|text-core|auto`를 추가했습니다. `panel`이 기본 안정 판정이고, `text-core`는 12개 OCR ROI의 텍스트 핵심 영역만으로 안정 프레임을 계산하며 핵심 상자는 좌우 6%, 상하 18%를 자릅니다. `auto`는 첫 12개 항목 워밍업에서 panel/text-core 안정 시간을 함께 기록하고 text-core가 확실히 빠르면서 오래된 재시도 위험이 없을 때만 고릅니다. 어느 모드든 수용 조건은 여전히 "변화 감지, 12 ROI 전체 표시, 최소 대기 충족, 안정 프레임 충족"입니다. 로컬 1.0.22 실측에서는 text-core가 빨라지지 않아 fast-mode 기본은 다시 `panel`이며 text-core/auto는 명시적 실험으로 남깁니다.

1.0.24에 `PanelAcceptMode=safe|adaptive-early-full-roi`를 추가했습니다. `safe`는 기존 패널 수용 경로입니다. `adaptive-early-full-roi`는 워밍업 후이면서 스크롤 후 첫 셀이 아닐 때만 켜지고, 수용 조건은 여전히 "상세 변화 감지, 12 ROI 전체 표시, 적응 최소 대기 충족"이며 quick accept를 쓰지 않습니다. ROI 완전 프레임을 조기 수용 신호로 써서 전체 패널 애니메이션이 완전히 안정되기를 기다리지 않습니다. 스크롤 후 첫 셀은 계속 보수 경로를 씁니다. 기기에서 UI 흔들림이 보이면 `--panel-accept-mode safe`로 명시 폴백할 수 있습니다.

1.0.25에 `PostScrollPanelAcceptMode=safe|adaptive-after-scroll`과 `--panel-min-accept-floor`를 추가해 스크롤 후 첫 셀과 최소 대기 하한을 명시적으로 재측정했습니다. 1.0.26에서 여러 회차 suite로 재확인한 결과 DXGI `110ms + adaptive-after-scroll`이 현재 가장 안정적인 명시적 속도 후보지만 평균 이득이 기본 승격 기준에 이르지 못했습니다. GDI는 한 회차가 더 빠를 수 있지만 1.0.26 5회차에서 중복 내보내기가 나와 권장 백엔드로 쓰지 않습니다.

기본 OCR은 자동 worker 병렬, `OcrBatchSize=1`, `OcrQueueCapacity=48`, `OcrIntraOpThreads=3`을 쓰며 자동 모드는 최대 2개 worker를 켭니다. 실기기 로그에서 batch를 키우면 단일 항목 시간이 나빠졌고 3 worker는 마무리를 줄일 수 있지만 스크롤/패널 대기 변동을 더 쉽게 만들므로 기본으로 쓰지 않습니다. GUI에서 worker, batch, 대기열 용량, IntraOp 스레드를 직접 조정할 수 있으며 여러 worker는 캡처 후 인식에만 영향을 주고 클릭, 대기, 스크롤 로직은 바꾸지 않습니다.

Fast OCR은 필드 이름 계열 ROI의 폴백 가능한 빠른 경로입니다. `--ocr-shadow-dataset`은 PP-OCR로 정제한 ROI 샘플을 저장하고 `--ocr-fast-calibrate`는 여러 회차 shadow 데이터로 템플릿 인덱스를 만듭니다: v3는 16x16 회색조 aHash와 가로 차분 해시, v4는 세로 차분 해시를 더하고, v6는 먼저 ROI 텍스트 핵심을 표준 자르기로 자른 뒤 회색조, 가로 차분, 세로 차분, 가장자리 기울기 해시를 만듭니다. 필드 정책은 `AssistEnabled`, `MinScore`, `MinMargin`을 기록합니다. Assist 모드는 필드 정책을 통과한 `level/mainStat/subStat1..4`만 바꾸며 수치 필드와 `name`은 계속 PP-OCR에 맡깁니다. 비활성, 임계값 미달, 지원하지 않는 ROI는 반드시 PP-OCR로 폴백해야 합니다. 1.0.36부터 `name`은 템플릿 정책에 활성화가 남아 있어도 실행 중 강제로 비활성화해 세트 이름 템플릿의 잘못된 수용이 슬롯을 오염시키지 않게 합니다.

1.0.31부터 Fast OCR에 profile family 라우팅을 추가했습니다. `visual_profile.json`에 `ProfileFamilyId`가 기록되며 `client + aspect bucket + dpi bucket + quality`로 구성됩니다. 1.0.32부터 기본 `--profile-routing strict`는 정확한 프로필 템플릿만 assist 내보내기에 참여하게 합니다. `family`, `compatible`, `auto`는 오프라인 평가나 명시적 실험에는 쓸 수 있지만 기본 assist 경로로는 쓰지 않습니다. 1.0.34는 로컬 3개 해상도와 클라우드 젠레스 존 제로 큰 창/일반 창/전체 화면 v6 템플릿을 `Data/ocr_fast_templates.json`에 내장했습니다: `local-1280x720-current`, `local-1600x900-current`, `local-1920x1080-current`, `cloud-1592x896-current`, `cloud-1440x808-current`, `cloud-1920x1080-current`. `--ocr-fast-calibrate-visual-profiles --feature v6`은 `ProfileFieldPolicies`와 `FamilyFieldPolicies`를 쓰며, 각 필드는 여러 회차/프로필에서 `false_accepts=0`이고 수용률 기준을 넘어야 켜집니다. `--ocr-fast-merge-indexes`는 여러 v6 표준 인덱스를 병합하고 프로필별 정책을 유지하며 전역/패밀리 정책에는 더 엄격한 임계값을 씁니다. `--fast-mode`는 인덱스가 v3 이상과 활성 필드 검증을 통과하면 고속 프로필과 assist를 켜고 아니면 일반 모드로 폴백합니다.

1.0.18부터 `--fast-mode`는 기본으로 이번 회차 적응 대기를 켭니다. 이번 스캔의 패널 변화, 안정 프레임, ROI 완전성, OCR backlog만 메모리에 기록하고 장기 기기 프로필은 쓰지 않습니다. 패널 수용은 "변화 감지, 안정, 12 ROI 전체 표시"를 충족해야 하며 OCR backlog가 높으면 제한된 대기열과 약간의 클릭 전 지연으로 속도를 줄입니다. 1.0.19는 이 경계 안에서 수집 대기를 최적화해 주로 DXGI 워밍업 후 안정 프레임과 스크롤 안정 대기를 줄였고 검증하지 않은 고정 짧은 지연을 기본으로 쓰지 않습니다. 1.0.20은 내부 frame API와 `captureFrameBackend` 진단을 추가했고 DXGI raw BGRA는 명시적 실험 경로로만 두며 기본 DXGI 배포 후보는 안정적인 bitmap 폴백을 씁니다. 1.0.21은 quick accept 진단을 기록하지만 기본으로 끕니다: 전체 안정 대기를 건너뛰면 중복 내보내기나 속도 저하가 생겼습니다. 1.0.22는 필드 안정 진단을 기록하지만 text-core/auto가 기본 권장 기준에 이르지 못했습니다. 1.0.23은 스크롤 후 첫 셀 진단을 기록하고 `early-one-row`를 추가했지만 기본은 `safe`를 유지했습니다. 1.0.24는 패널 수용에 `adaptive-early-full-roi`를 추가하고 fast-mode 기본을 `adaptive-early-full-roi + early-one-row`로 바꿨습니다. 최종 DXGI 120개는 `3.656/s`이며 모든 정확성 수용 검사를 통과했습니다. 1.0.26은 기본 안전 경계를 더 넓히지 않고 `--capture-stability-suite`를 추가해 후보가 충분히 안정적인지 증명했습니다.

## 성능 벤치마크

명령줄 `--scan-benchmark <scan-dir> [baseline-scan-dir]`는 클릭 간격, 패널 대기, 스크롤, OCR, 자원 사용, 검수 위험을 요약합니다. 1.0.26부터 `--scan-stability-suite`는 `recommended_candidate`, `reject_reason`, `speed_vs_baseline_percent`를 출력하고 `--capture-stability-suite`는 GDI/DXGI 후보를 자동으로 순차 실행해 요약합니다. 1.0.24부터 `roi_complete_frames`, `selected_stable_frames`, `panel_frames_after_warmup`, `accept_gate_reason_*_count`를 출력해 패널 수용이 변화, ROI 완전성, 안정 프레임, 최소 대기 중 어디에서 멈추는지 판단합니다. 1.0.23부터 `same_row_panel_wait_ms`, `post_scroll_first_panel_wait_ms`, `post_scroll_first_cell_total_ms`를 출력해 같은 줄 일반 클릭과 스크롤 후 첫 셀 대기를 나눕니다. 1.0.22부터 `panel_text_stable_ms`, `panel_stable_source_*`, `rarity_probe_ms`, `selection_probe_ms`를 출력해 필드 안정이 실제로 대기를 줄이는지와 새 프로브 비용이 이득을 상쇄하는지 판단합니다. 1.0.21부터 `quick_accept_count`, `quick_accept_rate_percent`, `panel_frames`, `selection_change_ms`를 출력해 빠른 패널 수용 실험이 실제로 대기를 줄이고 중복을 만들지 않는지 평가합니다. 1.0.18부터 `adaptive_throttle_ms`, `ocr_backlog_before_enqueue`, `adaptive_panel_min_ms`를 출력해 이번 회차 적응이 개입했는지 판단합니다. 1.0.16부터 `panel_change_ms`, `panel_roi_ms`, `panel_stable_ms`, `after_scroll_extra_ms`, `capture_limited`를 출력해 병목이 수집 쪽인지 OCR 쪽인지 판단합니다. 1.0.15부터 `fast_accepted_per_item`, `fast_rejected_per_item`, `ppocr_roi_per_item`, `fast_match_ms_per_item`을 출력해 assist가 실제로 PP-OCR ROI를 줄이는지 판단합니다. 1.0.3부터 `overlap_viewport_count`, `overlap_row_scanned_count`, `overlap_scroll_accepted_count`, `acceptance.overlap_rows_complete`를 출력해 겹침 페이지 스캔이 내보내기 전체를 덮는지 판단합니다. `unsafe_visual_row2_clicks`는 겹침 모드에서 정당한 틈 보충 스캔을 제외하고 예상하지 못한 시각적 2행 클릭을 찾는 데 계속 씁니다.
