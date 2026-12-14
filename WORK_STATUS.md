# Ultima Style Online – 3차 작업 체크리스트

기준 브랜치: `unity-client` (`d2d4438`), `servuo-production` (`d80349d`)

이 문서는 다음 세션에서도 실제 완료 범위와 차단 사유를 이어가기 위한 진행 기록이다. 소스 정적 확인은 라이브 서버나 게임 실행 검증과 구분한다.

## 진행 상황

| 순서 | 작업 | 상태 | 근거 / 남은 검증 |
|---|---|---|---|
| 1 | 서버 스킬·능력치 상한 | 구현 및 소스 검사 통과 | pub57 패처가 `SkillCap=1000`, `TotalSkillCap=12000`, 능력치 합계 225/기본 능력치 125를 적용. 기존 캐릭터 로드 시 저장된 상한 필드 갱신, 숙련도/능력치 값은 보존. >120 파워스크롤 입력은 거부. 운영 서버 적용 및 기존 캐릭터 실제 로드는 미실행. |
| 1 | 필수 콘텐츠 설정·획득 경로 조사 | 부분 조사 | pub57 기본 `CurrentExpansion=EJ`, TOL 펫 훈련 게이트, 대상 스킬 및 펫 훈련 정의 확인. 기본 spawn XML에서 룬 비틀·히류·그레이터 드래곤·나이트메어 항목, 쿠시데는 Twisted Weald 항목 확인. 소울 포지 장식, Runic Reforging 코드 경로 확인. 획득 소스 검색에서는 Wizard's Crystal Reading Glasses의 Filbert 컬렉션 보상, Pendant of the Magi의 Tinkering 레시피, Crystalline Ring의 Shimmering Effusion 및 보상 컬렉션, 바드 아티팩트의 Leviathan/보물지도 경로를 확인. 기본 월드 파일의 스폰 활성화, 각 보상 서비스/레시피의 실제 운영 설정은 런타임 미검증. |
| 2 | 전체 한글화 | 부분 완료 | UI 리소스 대조: 660개 중 651개 번역(98.64%), 9개 원문 유지, 키/자리표시자 누락 0. 스킬 58개와 주문 182개 이름은 240/240 번역. Cliloc ENU/KOR 쌍 비교, 용어집·ID 오버레이 반영, 번역률/누락/서식/폰트 검사를 추가. `.kor` 파일 필터와 기존 UOS 설치에서 누락 Cliloc·Unicode 폰트만 추가하는 경로 연결. 기존 이용자는 Cliloc 2종과 서버에 올라온 unifont 슬롯 0~12만 확인해 누락분을 받는다. 현장 감사 CLI는 원본 unifont 변형별 글리프 지원도 별도로 산출한다. 작업 환경에서 파일 서버 실데이터 목록/다운로드 접근 불가하여 VPS/기기 검증 대기. 전체 Cliloc 실제 수량과 번역률은 원본이 클라우드 작업공간에 없어 미산출. 내장 폰트 12,244개 글리프, 감사 대상 문자열 지원 누락 0. Android IME/Unicode 송수신은 코드 경로 정적 확인만, 실제 기기 검수 미실행. |
| 3 | 모바일 오류 수정 | 부분 완료 | `Control.Clear()`의 닫기 버튼 보존 대상 오류 수정. 같은 아이템의 맵 Gump를 다시 열 때 기존 인스턴스를 정리하도록 처리. 두 변경에 회귀 소스 검사 추가. 기기에서 닫기·재접속 및 다른 오류 재현/검증은 Android 런타임/기기가 없어 미실행. 터치, IME, 잘림, 메모리/프레임 조사 계속 필요. |
| 4–6 | 무료 자동사냥·자동수련·자동채집 | 미착수 | 메뉴, 클라이언트 동작, 서버 검증 연동 모두 미구현. |
| 7 | 순간이동 메뉴 연결 | 소스 연결 완료, 런타임 미검증 | Unity 모바일 메뉴에 `순간이동` 항목을 추가하고, 게임 씬/연결 상태일 때 pub57 기본 접두사 `[DungeonTravel`을 서버로 전송하도록 연결. 서버의 기존 Gump·비용·검증 경로 재사용. 실제 서버 접속으로 Gump 표시 및 이동 검증은 미실행. |
| 8 | APK 자동 업데이트 | 미착수 | 버전 조회, APK 다운로드·SHA256·서명 검증·설치 흐름과 리소스 증분 갱신 미구현. |
| 9 | 통합 검수 | 진행 중 | 서버 소스 단위 검사 6개 통과. Unity Editor, Android 기기/에뮬레이터, ServUO 컴파일러가 현재 작업 환경에 없어 통합 실행 검증 불가. |
| 10 | GitHub 반영 | 완료 | 서버 상한/기존 캐릭터 마이그레이션은 `servuo-production` 커밋 `df9f17d`에 반영됨. 이번 클라이언트 보완은 `unity-client` 커밋 `688d27e`(KOR Cliloc 파일 해석 및 누락 파일 다운로드), `8635cf1`(원본 Unicode 폰트 감사)로 푸시·원격 파일 확인 완료. |

## 현재 서버 소스 검증

- `python3 -m unittest discover -s deployment/servuo/tests -v`: 6개 통과 (DungeonTravel 3, PlayerCaps 3).
- `python3 -m unittest discover -s MobileUO/Tools -v`: 최신 실행 26개 통과 (기존 자동 검사 19개 포함, 번역 감사 및 누락 파일 다운로드 경로 검사 추가).
- `python3 MobileUO/Tools/korean_localization_audit.py --cliloc-enu /srv/uo-client/Cliloc.enu --cliloc-kor /srv/uo-client/Cliloc.kor --unicode-font-dir /srv/uo-client`: UI 651/660(98.64%), 스킬·주문 이름 240/240, 9개 UI 원문 유지, 누락 키/자리표시자 오류 0, 감사 대상 문자열의 번들 한글 글꼴 누락 0. 작업 환경에서는 파일 서버 연결이 실패해 실제 Cliloc 수량·번역률과 원본 글꼴 결과 미산출.
- `git diff --check`: 서버 작업 트리 통과.
- 서버 커밋 `df9f17d` (`Set player caps and migrate existing characters`)가 원격 `servuo-production`에 반영됨.
- `unity-client` 한글화 기준은 `b0cb25e`. Unity Editor, `dotnet`, Android `adb`는 현재 환경에 없음. 따라서 C# 컴파일, APK 생성, UI/서버 통합 실행 검증은 미실행.
- pub57 원본 소스/설정만 조사했으며 운영 서버의 `Config/Expansion.cfg`, XML 스폰 로더 상태, 저장 데이터는 읽거나 변경하지 않았다.
- 패처 실행은 별도 임시 pub57 소스 복사본에만 수행했다. 운영 서버 배포는 하지 않았다.

## 다음 작업

1. 서버 상한 패치 커밋·푸시 확인 및 콘텐츠 획득 경로 조사 마무리.
2. 기존 한글화 도구에 영어 원본 기반 Cliloc 미번역 검사/번역 리소스 범위를 넓힌다.
3. Unity 클라이언트 코드에서 실제 모바일 이슈와 입력/Gump 흐름을 추적하고 가능한 자동 검사 추가.
4. 자동 기능과 업데이트 시스템은 서버 규칙 및 Android 보안 정책을 만족하는 실제 연결 구현만 완료로 표시한다.
