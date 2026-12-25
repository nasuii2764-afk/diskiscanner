# Diskiscanner (한국어 전용)

*Zenless Zone Zero*의 드라이브 디스크 창고를 Windows에서 자동 스캔해 JSON으로 내보내는 도구입니다.
게임 창을 앞으로 가져와 셀을 클릭하고 목록을 스크롤한 뒤 화면을 캡처해 PP-OCRv5로 인식합니다.
게임 메모리를 읽거나 코드를 주입하지 않으며, 게임 플러그인을 설치하거나 후킹하지 않습니다.

이 저장소의 스캐너는 **한국어 게임 UI 전용**입니다. UI 문구, OCR 보정 사전, 오류 메시지,
JSON 키가 모두 한국어 기준으로 동작하며 중국어 UI 보정 경로는 포함하지 않습니다.

## 주요 특징

- WinForms 데스크톱 스캐너
- 웹 계산기에서 사용하는 NativeAOT Helper(`Diskiscanner-Helper.exe`)
- 동일한 소스에서 프레임워크 종속(FDD) 및 자체 포함(self-contained) Windows 패키지를 만드는 배포 스크립트
- 1.0.51 기준 선택 앵커(selection anchor) 기반 휠 스크롤 탐색과 중복/위치 검증
- 추출 JSON은 Diski의 드라이브 디스크 저장 형식과 호환됩니다.

## 지원 환경

| 항목 | 지원 내용 |
| --- | --- |
| 운영체제 | Windows 10 1809(빌드 17763) 이상, Windows 11 |
| 아키텍처 | x64 Windows, x64 패키지 |
| Windows 에디션 | 일반, N, LTSC 에디션 |
| 게임 클라이언트 | 로컬 PC 클라이언트, Cloud Zenless Zone Zero |
| 게임 언어 | **한국어 UI만 지원** |
| 기본 레이아웃 | 현재 한국어 드라이브 디스크 창고, 주로 16:9 |
| OCR | 번들 PP-OCRv5 ONNX 모델, 로컬 실행 |

지원하지 않는 환경:

- Windows 7/8/8.1 및 빌드 17763 미만의 Windows 10
- 32비트 Windows, x86 프로세스, ARM64 Windows
- 한국어가 아닌 게임 UI 언어(중국어 UI 포함)
- 모바일/콘솔 클라이언트, Wine/Proton, 알 수 없는 스트리밍 레이아웃
- 창고 UI 교체 모드 또는 향후 게임 업데이트로 바뀐 레이아웃

Helper는 다운로드 전에 OS 빌드와 아키텍처를 확인합니다. 스캐너를 수동으로 압축 해제해 실행하는 경우
이 사전 검사를 건너뛰지만, 지원하지 않는 시스템이 호환되는 것은 아닙니다.

### 검증된 화면 프로필

엄격한 고속 OCR 프로필은 다음 해상도에서 검증되었습니다.

- 로컬 클라이언트: `1280x720`, `1600x900`, `1920x1080`
- 클라우드 클라이언트: `1440x808`, `1592x896`, `1920x1080`

좌표는 게임 클라이언트 영역을 기준으로 비율에 맞춰 조정되므로 다른 16:9 해상도에서도 동작할 수
있습니다. 알 수 없는 화면 프로필은 인접한 고속 프로필을 재사용하지 않고 PP-OCR로 대체합니다.
16:9가 아닌 레이아웃, 사용자 지정 UI 배율, HDR/필터 변경, 향후 UI 변경은 보장하지 않습니다.

창고 준비 상태는 캡처 이미지에서 판정합니다. Windows HDR, 자동 HDR, 야간 조명, GPU 설정을
읽거나 추측하지 않습니다. 의미상 `디스크 창고` 제목과 회색조 그리드/패널 구조가 있어야 하며,
해체 버튼 색이나 S/A/B 등급 색은 준비 근거로 사용하지 않습니다. 클릭이나 휠 입력 전에 독립된
두 프레임의 창고 수량이 일치해야 하고, 이후 페이지가 닫히거나 가려지는 경우를 대비해 정규화된
가장자리 기준선을 사용합니다. 색상은 확인 후 등급 판별, 캡처 분류, OCR 라우팅에만 사용합니다.
극단적인 LUT, 강한 필터, UI 모드, 판독 불가능한 캡처는 안전하게 실패 처리됩니다.

## 설치 방법

### 방법 A: 계산기 + Helper (권장)

Helper는 다음 기능을 제공합니다.

- Windows, 아키텍처, 쓰기 권한, 여유 공간 확인
- .NET 8 Windows Desktop Runtime 감지
- 컴퓨터에 맞는 패키지만 다운로드
- 패키지 크기, SHA-256, ZIP 경로, 진입점, 설치 파일 검증
- 중단된 다운로드 재개 및 설정된 미러 시도
- 손상된 캐시 복구 및 계산기로 구조화된 오류 보고

`Diskiscanner-Helper.exe`를 안정적이고 쓰기 가능한 위치에 두고 실행하세요. ZIP 내부, 첨부 파일
미리보기, 삭제될 임시 폴더에서 실행하지 마세요. Helper는 NativeAOT라 .NET 8이 필요 없습니다.
현재 바이너리는 서명되지 않았으며, SmartScreen, 백신, 기업 정책이 실행을 막을 수 있습니다.

Helper를 한 번 실행하면 현재 Windows 계정에 `diskiscanner://` 프로토콜을 등록하고
`127.0.0.1:22355`에서만 수신합니다. EXE를 옮긴 경우 다시 실행해 프로토콜 등록 경로를 갱신하세요.
포트 22355를 소유할 수 있는 Helper 인스턴스는 하나뿐입니다.

계산기에서 스캔을 시작하는 순서:

1. 게임을 실행하고 로그인합니다.
2. 게임 UI 언어를 **한국어**로 설정합니다.
3. 가방에서 드라이브 디스크 목록을 엽니다.
4. 지원되는 계산기의 스캐너 페이지를 엽니다.
5. 로컬 또는 클라우드 클라이언트를 선택합니다.
6. 스캔을 시작하고 브라우저에서 `diskiscanner://` 열기를 허용합니다.
7. 스캔이 끝날 때까지 게임 창을 보이게 두고 마우스, 휠, 가방 탭, 정렬, 필터, 창 조작을 하지 않습니다.

브라우저는 Helper에서 일회성 토큰을 받아 토큰으로 보호되는 루프백 WebSocket을 사용합니다.
임의의 웹사이트는 허용되지 않습니다.

### 방법 B: 수동 패키지

| 패키지 | 선택 기준 | .NET 요구 사항 |
| --- | --- | --- |
| `Diskiscanner-win-x64-fdd.zip` | `Microsoft.WindowsDesktop.App 8.x` x64가 이미 설치됨 | 기존 설치 필요 |
| `Diskiscanner-win-x64-self-contained.zip` | .NET 8이 없거나 확실하지 않음 | 없음 |

두 패키지 모두 스캐너, 모델, 데이터, ONNX Runtime, 앱 로컬 Visual C++ 런타임 파일을 포함합니다.
자체 포함 패키지는 .NET 데스크톱 런타임도 포함하므로 더 큽니다.

ZIP 전체를 일반 쓰기 가능한 디렉터리에 압축 해제하세요. 압축 파일 안에서 EXE를 실행하거나
EXE만 복사해 `Data`, `Resources`, DLL을 빠뜨리거나 서로 다른 버전의 파일을 섞지 마세요.
EXE, `Data`, `Resources\models`, `onnxruntime.dll`, 번들 VC 런타임 파일은 함께 있어야 합니다.

`Diskiscanner.exe`를 실행하면 현재 사용자 권한으로 동작하며 기본적으로 관리자 권한을 요청하지
않습니다. 클라우드 게임을 사용할 때는 프로세스 이름으로 `Zenless Zone Zero Cloud`를 입력하세요.

## 사용 방법

### 1. 창 확인

**창 확인** 버튼을 클릭합니다.

- 성공: 설정된 프로세스와 사용 가능한 기본 창을 찾음
- 실패: 프로세스 이름 오류, 게임 미실행, 로컬/클라우드 선택 오류, 창 준비 미완료 등
- 권한 수준이 더 높은 게임은 일반 권한 스캐너가 제어할 수 없습니다.

### 2. 안전하게 시작

**스캔 시작** 전에 확인할 사항:

- 드라이브 디스크 창고를 열어 둡니다.
- 게임 창을 최소화하지 말고 보이게 둡니다.
- 그리드나 상세 패널을 가리는 오버레이/창을 닫습니다.
- 디스플레이 배율, HDR, 해상도, UI 배율, 정렬, 필터를 바꾸지 않습니다.
- 스캔 동안 마우스와 키보드를 사용하지 않습니다.

**스캔 시작**을 누르면 "마우스에서 손을 떼주세요" 안내 창이 뜹니다. 확인을 누르면 3초 뒤에
스캔이 시작됩니다.

스캐너는 의도적으로 포인터와 포그라운드 창을 제어합니다. 스캔 중 컴퓨터를 사용하면 잘못된 항목을
선택하거나 안전 중지가 발생할 수 있습니다. 필요하면 **중지**를 누르세요. 취소된 스캔도 출력
디렉터리에 진단 파일을 남길 수 있습니다.

### 3. 기본 설정

| 설정 | 의미 | 안내 |
| --- | --- | --- |
| 프로세스 이름 | 찾을 Windows 프로세스 | 로컬 `ZenlessZoneZero`, 클라우드 `Zenless Zone Zero Cloud` |
| 읽기 상한 | 최대 캡처 항목 수, 0은 명시적 상한 없음 | 연습 30, 검증 120, 일반 가져오기 0 |
| 등급 | 공식 스캔은 S등급 고정 | 기존 A/B 데이터는 계산기에서 계속 호환 |
| 레벨 15 디스크만 읽기 | 첫 번째 비15 레벨에서 중지 | 일반 계산기 가져오기에는 켜 두기 |
| 게임 창을 앞으로 가져오기 | 입력/캡처 전에 게임 활성화 | 보통 켜 두기 |

가져올 레벨 15 디스크가 낮은 레벨 디스크보다 앞에 오도록 게임에서 정렬하세요. **레벨 15 디스크만
읽기**가 켜져 있으면 첫 비15 항목에서 멈추는 것이 정상 동작입니다. 끄면 0~4개의 연속 부옵션을
가진 S등급 저레벨 디스크도 인식하며 계속 스캔합니다. 불완전한 쌍이나 누락은 안정될 때까지 기다린 뒤
보수적으로 실패합니다.

### 4. 고급 설정

첫 스캔에서는 기본값을 유지하세요.

- **검증된 고속 모드**: 검증된 고속 프로필, 엄격한 화면 라우팅, 고속 OCR 보조, 조기 1행 수락,
  적응형 전체 ROI 패널 수락, 복구 가능한 겹침 충돌을 활성화합니다. 템플릿이 잘못되면 안전하게 대체합니다.
- **GDI / DXGI**: GDI는 보수적이고, DXGI는 더 빠를 수 있으며 초기화/프레임 획득/모니터 매칭 실패 시
  GDI로 대체됩니다.
- 선택 앵커 기반 휠 스크롤이 기본입니다. `--selection-anchor off`는 진단용 기존 휠 평가기,
  `--selection-anchor strict`는 앵커 근거를 필수로 요구합니다.
- **디버그 캡처 생성**, **OCR 섀도 데이터셋 수집**, **OCR 빠른 경로 섀도 비교**는 로컬 파일을 많이
  만들 수 있으므로 진단/모델 작업용입니다.
- 작업자, 배치, 대기열, IntraOp 값은 OCR 처리량에 영향을 줍니다. 공격적인 값은 CPU/메모리 사용을
  늘리고 UI 타이밍을 방해할 수 있습니다.
- **이번 회차 적응형 대기**와 패널/스크롤 타이밍 제어는 반복 가능한 벤치마크용입니다.

## 게임 준비

매 스캔 전에:

1. 게임 UI 언어가 한국어인지 확인합니다.
2. 드라이브 디스크 창고를 엽니다.
3. 지원되는 로컬/클라우드 창 레이아웃을 사용합니다.
4. Windows 배율과 게임 해상도를 일정하게 유지합니다.
5. 창고와 상세 패널을 가리는 오버레이를 제거합니다.
6. 정렬과 필터를 확인합니다.
7. 게임 업데이트, 드라이버 변경, 해상도 변경, 로컬/클라우드 전환 후에는 30개 스모크 스캔을 실행합니다.

스모크 스캔에서 실패 항목, 중복, 불완전한 ROI, 예상치 못한 프로필 대체, 잘못된 수량이 보고되면
전체 가져오기 전에 `scan.log`를 확인하세요.

## 출력 파일

각 스캔은 스캐너 실행 파일 옆에 고유한 디렉터리를 만듭니다.

```text
Scans\YYYY-MM-DD-HH-mm-ss-fff-p<process>-<random>\
```

| 파일 | 용도 |
| --- | --- |
| `export.json` | 가져오기에 사용하는 정제된 드라이브 디스크 기록 |
| `scan.log` | 버전, 옵션, 진행, 안전 이벤트, 대체, 오류 |
| `ocr_diagnostics.csv` | ROI별 타이밍 및 OCR 진단 |
| `*.error.txt` | 항목 실패 상세 |
| `*.non15.txt` | 일반 중지를 일으킨 첫 저레벨 항목 |

선택 모드에 따라 섀도 ROI 이미지, 디버그 캡처, 고속 OCR CSV, 리소스 지표, 화면 프로필 메타데이터가
추가될 수 있습니다. **결과물 폴더 열기** 버튼으로 최신 결과를 열 수 있습니다. Helper 모드에서는
`%LOCALAPPDATA%\Diskiscanner\outputs` 아래에 저장됩니다.

진단 파일을 공유하기 전에 검토하세요. 캡처에는 게임 UI가 포함되고 로그에는 로컬 경로와 컴퓨터별
정보가 포함될 수 있습니다.

### 내보내기 JSON 형식

`export.json`은 최상위 배열이며 각 항목은 다음 한국어 키를 사용합니다.

```json
[
  {
    "순번": 1,
    "이름": "자유의 블루스",
    "슬롯": 4,
    "등급": "S",
    "레벨": 15,
    "최대 레벨": 15,
    "주옵션": { "치명타 확률": "24%" },
    "부옵션": [
      { "치명타 피해": "9.6%" },
      { "공격력": "3%" },
      { "공격력": 19 },
      { "이상 마스터리": 9 }
    ]
  }
]
```

- 체크포인트, 복구 파일, 저널도 같은 한국어 키를 사용합니다.
- Diski의 **JSON 파일 가져오기**로 이 파일을 불러올 수 있습니다.
- Diski에서 **새 디스크만 추가**를 선택하면 이미 가진 디스크(세트·슬롯·주옵션·부옵션·등급·레벨 기준)는
  건너뛰고 처음 보는 디스크만 추가합니다. 기존 목록은 유지됩니다.
- **전체 교체(덮어쓰기)** 는 기존 마이 디스크를 가져온 내용으로 교체합니다.

## 권한 및 UAC

스캐너는 `asInvoker`로 동작하며 일반 작업에 관리자 권한이 필요하지 않습니다. Windows는 낮은 무결성
프로세스가 높은 무결성 게임을 제어하는 것을 막습니다. 게임을 관리자로 실행했다면 스캐너는
`elevation_required`를 보고합니다. 계산기는 Helper를 통해 스캐너만 UAC로 다시 시작하도록 요청할 수
있습니다.

- 직접 스캔을 시작한 뒤에만 UAC를 승인하세요.
- UAC 취소는 시간 초과가 아니라 `uac_cancelled`로 보고됩니다.
- 게임과 스캐너 모두 일반 권한으로 실행하는 것을 권장합니다.

## 문제 해결

### Helper가 시작되지 않음

SmartScreen, Windows 보안 보호 기록, 백신 격리, 기업 정책, x64/OS 요구 사항, 포트 22355 소유
여부를 확인하세요. 시작 전 보안 차단은 앱 내부에서 진단할 수 없습니다.

### 계산기가 Helper가 없거나 오래되었다고 표시

1. 계산기에서 **Helper 다운로드 및 업데이트**를 선택합니다.
2. Helper 1.2.1을 실행하고 일회성 인수를 확인합니다.
3. 스캔 창을 열어 두면 설치 관리자가 검증된 기존 Helper를 닫고 관리 복사본을 설치하며 페이지가
   자동으로 다시 연결됩니다.

포트 22355를 소유한 알 수 없는 프로세스를 종료하지 마세요. 서비스 신원, 버전, 후보 프로세스가
모호하면 설치 관리자는 인수를 거부하고 복구 방법을 안내합니다. 정상 Helper는
`http://127.0.0.1:22355/`에서 버전을 보고합니다.

### 다운로드 실패 / 패키지 손상

다운로드 실패 시 **재시도**를 사용하세요. Helper는 부분 다운로드를 재개하고 모든 미러를 시도합니다.
계속 실패하면 네트워크 차단, TLS 프록시, 릴리스 업로드 누락, 공간 부족, LocalAppData 쓰기 권한,
보안 소프트웨어의 ZIP 삭제 등을 확인하세요. 원격 매니페스트, 패키지, 리디렉션은 HTTPS가 필요하며
루프백 HTTP는 로컬 개발 전용입니다. 패키지가 손상되었거나 파일이 빠졌다면 **스캐너 복구**를
선택하세요.

### 네이티브 DLL 누락 또는 즉시 종료

먼저 복구를 실행하세요. 릴리스에는 ONNX Runtime과 필요한 앱 로컬 VC 파일이 포함되어 있습니다.
Windows가 `0xC0000135`를 보고하면 백신 격리 여부, 전체 압축 해제 여부, x64 패키지 여부를 확인하고
Helper 로그와 진단 ID를 첨부하세요. 제3자 사이트에서 개별 DLL을 다운로드하지 마세요.

### 게임을 찾지 못함 / 데이터가 잘못되거나 스캔이 중지됨

프로세스 이름(`ZenlessZoneZero` 또는 `Zenless Zone Zero Cloud`), 게임 실행 여부, 창고 열기 여부를
확인하세요. 게임 UI가 한국어인지, 지원 레이아웃인지, 창이 가려지지 않았는지, 스캔 중 입력하지
않았는지, 정렬/필터/배율이 안정적인지 확인하고 `scan.log`에서 불완전한 ROI, 프로필 라우팅, 대체,
중복, 겹침 충돌, 슬롯 안전 이벤트를 확인하세요. 게임 UI 업데이트 후에는 스모크 스캔이 통과할 때까지
프로필을 오래된 것으로 간주하세요.

### 로그 및 진단

계산기의 **로그 폴더 열기** 또는 **진단 복사**를 사용하세요.

```text
%LOCALAPPDATA%\Diskiscanner\logs
```

브라우저 연결 전 시작 실패는 오류 코드, 진단 ID, 로그 위치를 보여 주는 네이티브 Windows 대화 상자를
사용합니다.

## 알려진 제한

- 스캐너는 보이는 UI 좌표, 색상, 패널 타이밍, OCR 텍스트에 의존합니다. 프로세스 이름이 그대로여도
  게임 패치가 동작을 깨뜨릴 수 있습니다.
- 한국어 OCR 사전과 창고 레이아웃만 유지합니다. 중국어 UI는 지원하지 않습니다.
- 고속 OCR 프로필은 제한된 로컬/클라우드 해상도 목록만 다룹니다. PP-OCR 대체가 알 수 없는 레이아웃의
  안전을 보장하지 않습니다.
- 시각적 안전 관문을 우회해 강제로 스캔을 계속하는 스위치는 없습니다.
- 저레벨 디스크 전체 스캔은 계산기 워크플로의 공식 지원 기능이 아닙니다.
- GDI는 보이는 데스크톱이 필요합니다. 최소화, 가림, 잠금, 연결 해제, 원격 세션 창은 오래되었거나
  빈 캡처를 만들 수 있습니다.
- DXGI는 GPU, 드라이버, 디스플레이, 세션에 의존하며 GDI로 대체될 수 있습니다.
- HDR, 색상 필터, 오버레이, UI 모드, 색상 관리 변경은 등급과 안정성 검사를 바꿀 수 있습니다.
- 서명되지 않은 바이너리는 자체 진단 전에 차단될 수 있습니다.
- 이 커뮤니티 프로젝트는 HoYoverse와 제휴하거나 승인받지 않았습니다.

## 명령줄 사용

명령줄 모드는 반복 가능한 검증과 개발용입니다. 라이브 스캔은 GUI와 동일하게 마우스와 게임 창을
제어합니다.

```powershell
.\Diskiscanner.exe --scan-once --max-items 30
.\Diskiscanner.exe --scan-once --max-items 120 --fast-mode --capture-mode dxgi
```

| 옵션 | 의미 |
| --- | --- |
| `--process <name>` | 로컬 또는 클라우드 프로세스 |
| `--profile <name>` | 정확한 스캔 프로필 |
| `--max-items <n>` | 0은 명시적 상한 없음 |
| `--rarities S,A` | 쉼표로 구분한 등급 필터 |
| `--include-non15` | 실험적 저레벨 스캔 |
| `--no-bring-to-front` | 게임 활성화 안 함 |
| `--capture-mode gdi|dxgi` | 캡처 백엔드 |
| `--fast-mode` | 검증된 고속 프로필 및 고속 OCR |
| `--selection-anchor off|verify|strict` | 선택 앵커 모드 |
| `--adaptive-timing` / `--no-adaptive-timing` | 회차별 적응형 대기 강제/비활성화 |
| `--ocr-workers 0..4` | 0은 자동 선택 |
| `--ocr-batch 1..16` | OCR 배치 크기 |
| `--ocr-queue 1..256` | 대기열 용량 |
| `--ocr-intra-op 1..8` | ONNX intra-op 스레드 |
| `--config <json>` | `ScanRunCommand` JSON 파일 불러오기 |

종료 코드: 0은 실패 항목 없음, 1은 실패, 73은 다른 스캔이 뮤텍스를 소유, 130은 취소.

오프라인 벤치마크:

```powershell
.\Diskiscanner.exe --scan-benchmark <scan-directory> [baseline-directory]
```

기존 출력만 읽으며 게임을 제어하지 않습니다.

## 소스에서 빌드

요구 사항:

- Windows x64
- .NET 8 SDK
- `Resources\models\PP-OCRv5_mobile_rec_infer.onnx`

큰 모델은 Git에 추적되지 않습니다. 공식 프로젝트 릴리스에서 받아 검증하세요.

```powershell
dotnet restore
dotnet build Diskiscanner.csproj -c Release -p:NuGetAudit=false
dotnet build Launcher\Diskiscanner.Helper.csproj -c Release -p:NuGetAudit=false
dotnet run --project Tests\Diskiscanner.RegressionTests.csproj -c Release -p:NuGetAudit=false
.\scripts\publish-slim.ps1
```

출력:

```text
dist\Diskiscanner-win-x64-fdd.zip
dist\Diskiscanner-win-x64-self-contained.zip
dist\publish-helper\Diskiscanner-Helper.exe
dist\scanner-manifest-<version>.json
dist\publish-report-<version>.json
```

### Windows에서 전체 회귀 테스트 실행

전체 회귀 테스트는 Windows x64에서만 실행됩니다. Windows 전용 GDI/DXGI 캡처, Win32 입력, Windows 파일 잠금 동작을 검사하기 때문입니다.

준비물:

- Windows 10 1809(빌드 17763) 이상 또는 Windows 11 x64
- .NET 8 SDK(Windows Desktop 포함)
- PowerShell 7(`pwsh`)
- 저장소 전체 체크아웃
- OCR 모델 `Resources\models\PP-OCRv5_mobile_rec_infer.onnx`(Git에 없음). 공식 프로젝트 릴리스에서 받아 `Resources\models`에 둡니다.
- 선택: 로컬 스크린샷 샘플 두 종류. 저장소에 없으므로 없으면 해당 이미지 테스트는 실행되지 않습니다.
  - `DISKISCANNER_RC1_FIXTURE`: `click-test-before.png`, `click-test-after.png`, `preflight-1920.png`가 들어 있는 폴더
  - `DISKISCANNER_RC2_TAIL`: 1920×1080에서 저장한 `navigation-failure-top-107.png` 목록 스크린샷 경로

1. PowerShell 7을 저장소 루트에서 엽니다.
2. 스캐너, Helper, 회귀 테스트 프로젝트를 빌드합니다.

```powershell
dotnet restore
dotnet build Diskiscanner.csproj -c Release -p:NuGetAudit=false
dotnet build Launcher\Diskiscanner.Helper.csproj -c Release -p:NuGetAudit=false
dotnet build Tests\Diskiscanner.RegressionTests.csproj -c Release -p:NuGetAudit=false
```

3. 스크린샷 샘플이 있으면 환경 변수를 설정하고 전체 오프라인 회귀 검사를 실행합니다.

```powershell
$env:DISKISCANNER_RC1_FIXTURE = (Resolve-Path '<RC1 스크린샷 폴더>').Path
$env:DISKISCANNER_RC2_TAIL = (Resolve-Path '<1920x1080 navigation-failure-top-107.png>').Path

pwsh -NoProfile -File scripts\test-rc-offline.ps1 -RequireFixtures
```

`-RequireFixtures`는 두 스크린샷 샘플이 없으면 실패하게 합니다. 샘플 없이 공통 테스트만 실행하려면 `pwsh -NoProfile -File scripts\test-rc-offline.ps1`를 쓰거나 회귀 실행 파일을 직접 실행합니다.

```powershell
dotnet Tests\bin\Release\net8.0-windows\Diskiscanner.RegressionTests.dll
```

성공 기준:

- 회귀 실행 파일이 `regression_tests.failed=0`을 출력하고 종료 코드 0으로 끝납니다.
- 오프라인 스크립트가 `PASS Scanner and Helper regression tests`와 `PASS Offline evidence scenarios`를 출력합니다. 스크린샷 샘플을 넘기면 합성 패널 재생 16개와 해당 이미지 검사도 함께 통과합니다.
- 테스트가 하나라도 실패하면 회귀 실행 파일은 종료 코드 1, 스크립트는 0이 아닌 종료 코드로 끝납니다.

4. 선택: 실제 게임 창으로 전체 스캔을 검증합니다. 이 스크립트는 게임 창을 클릭하고 마우스와 휠을 제어합니다. 게임을 한국어 UI로 열고 드라이브 디스크 창고를 띄운 상태에서, 컴퓨터를 다른 용도로 쓰지 않을 때만 실행하세요.

```powershell
.\scripts\test-rc-full.ps1 -Candidate .\bin\Release\net8.0-windows\Diskiscanner.dll -EvidenceDirectory .\Experiments\full-scan
.\scripts\verify-rc-scan.ps1 -Candidate .\bin\Release\net8.0-windows\Diskiscanner.dll -EvidenceDirectory .\Experiments\full-scan -ReferenceExport <전체 보관함 기준 export.json>
```

`-MaxItems 30` 같은 수량 제한, `-OnlyLevel15`, `-CaptureMode gdi`, `-MaskInventoryCount`, `-CountDelta -1`을 붙여 다른 조건도 검사할 수 있습니다. 검증 스크립트의 기준 내보내기 파일은 같은 보관함, 같은 정렬, 등급 필터가 없는 전체 스캔에서 얻어야 합니다. 브라우저와 계산기 연동 검사는 계산기 저장소가 필요하며 이 저장소의 전체 회귀 범위에 들어가지 않습니다.

## 보안 및 개인정보

- OCR과 화면 캡처는 로컬에서 처리됩니다.
- 일반 스캔은 캡처를 이 저장소로 업로드하지 않습니다.
- 웹 통합은 루프백 HTTP/WebSocket, 출처 허용 목록, 일회성 토큰을 사용합니다.
- 디버그 캡처와 OCR 섀도 데이터셋은 명시적으로 켰을 때만 로컬에 기록됩니다. 공유 전에 검토하세요.
- 원격 매니페스트, 패키지, 리디렉션은 HTTPS를 요구합니다.
- ZIP 압축 해제는 절대 경로, 경로 탐색, 런타임 루트 밖 항목을 거부합니다.
- 스캐너 WebSocket 메시지는 크기 제한이 있으며 한 번에 하나의 스캔만 실행됩니다.

## 라이선스

[MIT](LICENSE)

추가 개발 문서는 [docs](docs/README.md)에 있습니다. 과거 설계와 검증 문서도 한국어로 정리되어 있으며,
앱 UI와 런타임 동작은 한국어 전용입니다.

