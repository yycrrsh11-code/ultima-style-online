# Ultima Style Online – 3차 작업 체크리스트

기준 브랜치: `unity-client` (`d2d4438`), `servuo-production` (`d80349d`)

이 문서는 다음 세션에서도 실제 완료 범위와 차단 사유를 이어가기 위한 진행 기록이다. 소스 정적 확인은 라이브 서버나 게임 실행 검증과 구분한다.

## 진행 상황

| 순서 | 작업 | 상태 | 근거 / 남은 검증 |
|---|---|---|---|
| 1 | 서버 스킬·능력치 상한 | 구현 및 소스 검사 통과 | pub57 패처가 `SkillCap=1000`, `TotalSkillCap=12000`, 능력치 합계 225/기본 능력치 125를 적용. 기존 캐릭터 로드 시 저장된 상한 필드 갱신, 숙련도/능력치 값은 보존. >120 파워스크롤 입력은 거부. 운영 서버 적용 및 기존 캐릭터 실제 로드는 미실행. |
| 1 | 필수 콘텐츠 설정·획득 경로 조사 | 부분 조사 | pub57 기본 `CurrentExpansion=EJ`, TOL 펫 훈련 게이트, 대상 스킬 및 펫 훈련 정의 확인. 기본 spawn XML에서 룬 비틀·히류·그레이터 드래곤·나이트메어 항목, 쿠시데는 Twisted Weald 항목 확인. 소울 포지 장식, Runic Reforging 코드 경로 확인. 획득 소스 검색에서는 Wizard's Crystal Reading Glasses의 Filbert 컬렉션 보상, Pendant of the Magi의 Tinkering 레시피, Crystalline Ring의 Shimmering Effusion 및 보상 컬렉션, 바드 아티팩트의 Leviathan/보물지도 경로를 확인. 기본 월드 파일의 스폰 활성화, 각 보상 서비스/레시피의 실제 운영 설정은 런타임 미검증. |
| 2 | 전체 한글화 | 부분 완료 | 앞선 커밋의 UI 리소스/폰트/스킬·마법 라벨, Cliloc 추출·감사 도구 유지. 이번 작업으로 총 항목/번역/미번역/자리표시자 오류/알 수 없는 ID 수를 JSON으로 기록하는 검사 추가. 한국어 Cliloc 전체 데이터와 완전한 번역 테이블은 미완료. 채팅·IME 및 전체 렌더링 검수 미실행. |
| 3 | 모바일 오류 수정 | 부분 완료 | `Control.Clear()`의 닫기 버튼 보존 대상 오류 수정. 같은 아이템의 맵 Gump를 다시 열 때 기존 인스턴스를 정리하도록 처리. 두 변경에 회귀 소스 검사 추가. 기기에서 닫기·재접속 및 다른 오류 재현/검증은 Android 런타임/기기가 없어 미실행. 터치, IME, 잘림, 메모리/프레임 조사 계속 필요. |
| 4–6 | 무료 자동사냥·자동수련·자동채집 | 미착수 | 메뉴, 클라이언트 동작, 서버 검증 연동 모두 미구현. |
| 7 | 순간이동 메뉴 연결 | 소스 연결 완료, 런타임 미검증 | Unity 모바일 메뉴에 `순간이동` 항목을 추가하고, 게임 씬/연결 상태일 때 pub57 기본 접두사 `[DungeonTravel`을 서버로 전송하도록 연결. 서버의 기존 Gump·비용·검증 경로 재사용. 실제 서버 접속으로 Gump 표시 및 이동 검증은 미실행. |
| 8 | APK 자동 업데이트 | 미착수 | 버전 조회, APK 다운로드·SHA256·서명 검증·설치 흐름과 리소스 증분 갱신 미구현. |
| 9 | 통합 검수 | 진행 중 | 서버 소스 단위 검사 6개 통과. Unity Editor, Android 기기/에뮬레이터, ServUO 컴파일러가 현재 작업 환경에 없어 통합 실행 검증 불가. |
| 10 | GitHub 반영 | 진행 중 | 서버 상한/기존 캐릭터 마이그레이션: `servuo-production` 커밋 `df9f17d` 푸시 완료. 현재 클라이언트 작업 체크포인트는 `unity-client` 커밋 `8d66dde`. |

## 현재 서버 소스 검증

- `python3 -m unittest discover -s deployment/servuo/tests -v`: 6개 통과 (DungeonTravel 3, PlayerCaps 3).
- `python3 -m unittest discover -s MobileUO/Tools -v`: 최신 실행 11개 통과 (Cliloc 검사 4, 한국어 게임 이름 4, 모바일 회귀/연결 소스 검사 3).
- `git diff --check`: 서버 작업 트리 통과.
- 서버 커밋 `df9f17d` (`Set player caps and migrate existing characters`)가 원격 `servuo-production`에 반영됨.
- `unity-client` 커밋 `8d66dde`가 최신 작업 체크포인트. Unity Editor, `dotnet`, Android `adb`는 현재 환경에 없음. 따라서 C# 컴파일, APK 생성, UI/서버 통합 실행 검증은 미실행.
- pub57 원본 소스/설정만 조사했으며 운영 서버의 `Config/Expansion.cfg`, XML 스폰 로더 상태, 저장 데이터는 읽거나 변경하지 않았다.
- 패처 실행은 별도 임시 pub57 소스 복사본에만 수행했다. 운영 서버 배포는 하지 않았다.

## 다음 작업

1. 서버 상한 패치 커밋·푸시 확인 및 콘텐츠 획득 경로 조사 마무리.
2. 기존 한글화 도구에 영어 원본 기반 Cliloc 미번역 검사/번역 리소스 범위를 넓힌다.
3. Unity 클라이언트 코드에서 실제 모바일 이슈와 입력/Gump 흐름을 추적하고 가능한 자동 검사 추가.
4. 자동 기능과 업데이트 시스템은 서버 규칙 및 Android 보안 정책을 만족하는 실제 연결 구현만 완료로 표시한다.
