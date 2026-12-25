# 데이터 출처

이 프로젝트는 사용자 요청에 따라 BiliGame 위키를 드라이브 디스크 자료 출처로 사용합니다.

- 드라이브 디스크 도감: https://wiki.biligame.com/zzz/%E9%A9%B1%E5%8A%A8%E7%9B%98%E5%9B%BE%E9%89%B4
- 드라이브 디스크 소개 및 속성: https://wiki.biligame.com/zzz/%E9%A9%B1%E5%8A%A8%E7%9B%98

## 프로젝트에 정리된 데이터

- `Data/drive_discs.json`
  - `sets`: OCR 이름 보정에 쓰는 드라이브 디스크 세트 이름입니다.
  - `extraNameCandidates`: 새 버전 세트를 빠르게 보충하기 위한 추가 후보 이름입니다. 기본 세트 목록에는 영향을 주지 않습니다.

- `Data/stat_rules.json`
  - `slotMainStats`: I~VI번 슬롯의 주옵션 후보입니다.
  - `subStats`: 부옵션 후보입니다.
  - `mainStatValues` / `subStatValues`: S/A/B 등급의 허용 수치 범위입니다.
  - `mainStatAliases` / `subStatAliases`: 위키 문구와 게임 내 문구 사이의 별칭 매핑입니다.
  - V번 슬롯의 원소별 피해 보너스는 같은 구간의 수치 성장을 사용합니다. 새 원소를 추가할 때는 후보와 S/A/B 세 등급의 수치 규칙을 함께 채워야 합니다.

- `Data/scan_profiles.json`
  - 가방 UI 지점, 색상, 상세 영역 OCR 자르기 사각형입니다.
  - 좌표는 `standardScreen`을 기준으로 하며 실행 중 창 클라이언트 영역 비율에 맞춰 크기를 조정합니다.

## 유지보수 규칙

1. 새 드라이브 디스크는 `Data/drive_discs.json`만 수정합니다.
2. 새 속성과 수치는 `Data/stat_rules.json`을 수정합니다.
3. UI 개편이나 16:9가 아닌 지점 적응은 `scan_profiles.json`에 새 프로필을 추가하고 기존 프로필을 덮어쓰지 않습니다.
4. 데이터나 스캔 알고리즘을 바꿀 때마다 `docs/CHANGELOG.md`에 기록을 추가합니다.

## 비고

위키 페이지는 표시 구성 요소와 MediaWiki API 내용이 서로 다를 수 있으므로 `extraNameCandidates`를 따로 저장해 OCR 보완 사전으로 씁니다. 정식으로 정리한 새 세트는 `sets`로 옮기고 sourcePage를 채워야 합니다.
