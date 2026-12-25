# YAS 참고 메모

참고 프로젝트:

- https://github.com/wormtql/yas
- 저장소 컨트롤러: https://github.com/wormtql/yas/blob/main/yas-genshin/src/scanner_controller/repository_layout/controller.rs
- 아티팩트 작업자: https://github.com/wormtql/yas/blob/main/yas-genshin/src/scanner/artifact_scanner/artifact_scanner_worker.rs

## 참고할 점

- 계층 분리: YAS는 창 정보, 목록 제어, 스크린샷 생산, OCR 작업자, 내보내기를 분리하고 스캔 중에는 컨트롤러가 "클릭/스크롤/대기"만 담당하게 합니다.
- 자가 보정 스크롤: 무작정 고정 페이지 넘김을 하지 않고 화면 샘플링으로 목록이 움직였는지 판단하며 한 행에 필요한 휠 틱 수를 대략 기록합니다.
- 전환 대기: 상세 패널이 실제로 바뀐 뒤에 스크린샷을 작업자에게 넘겨 이전 패널을 읽을 확률을 줄입니다.
- 중복 보호: 중복 아이템이 계속 인식되면 먼저 중지해 페이지 넘김 실패 후 같은 페이지를 반복 내보내지 않습니다.
- 데이터 기반 레이아웃: 서로 다른 해상도가 같은 의미 지점 집합을 쓰고 비율에 따라 크기를 조정합니다. 로직에 각 지점을 하드코딩하지 않습니다.

## 그대로 옮기지 않는 이유

- YAS 핵심 라이브러리는 GPL-2.0-or-later로 표시되어 있습니다. 이 프로젝트는 라이선스 오염을 피하려고 그 소스 코드를 복사하지 않습니다.
- YAS는 원신/붕괴: 스타레일/명조를 대상으로 하며 지점, UI 행 수, OCR 모델, 내보내기 형식이 모두 젠레스 존 제로와 다릅니다.
- 이 프로젝트는 WinForms GUI, 기존 PP-OCRv5 배치 처리, BiliGame 위키 데이터, 현재 내보내기 구조를 계속 유지합니다.

## Next에 반영한 설계

- `CalibratedPage`는 한때 YAS 스타일의 기본 탐색 모드였습니다. 젠레스 존 제로의 1/4행 클릭 보정 규칙을 발견한 뒤 기본 모드는 `SafeBandViewport`로 바뀌었습니다.
- 프로필에 목록 영역, 행 정렬 프로브, 상세 전환 프로브, 휠 보정 매개변수를 추가했습니다.
- 클릭 전에 상세 프로브 서명을 기록하고 클릭 후 서명이 바뀌고 안정될 때까지 기다립니다.
- OCR 정제 성공 후 순번을 뺀 fingerprint를 만들고 연속 중복이 한 행에 이르면 스캔을 취소합니다.
- `LegacyThirdRow`는 호환 모드로 남아 있으며 GUI에서 직접 전환할 수 있습니다.
