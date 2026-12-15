# Korean localization source review checkpoint

첨부된 `Cliloc.enu`와 `Cliloc.kor`를 로컬에서 검사했다. 원본 게임 데이터는 저장소에 복사하지 않았다. 이 문서는 `unity-client`의 소스 기준 한글화 마감 기록이며, 실제 Android 표시 검증 결과가 아니다.

## 최종 집계

- ENU 124,490개 ID, 원본 KOR 69,123개 레코드. 런타임 중복 번역 재사용을 포함한 유효 한글 ID는 **68,762개 / 55.23%**다.
- 검증된 원문 보존·제외 55,765개, 번역 후보 68,725개, 후보 중 한글 68,720개, **미확인 5개**다. 후보 기준 번역률은 **99.99%**다. 미확인 항목을 번역 완료나 제외로 집계하지 않았다.
- 제외 내역: 빈 문자열 등 서식 전용 55,528개, 숫자·기호 113개, 코드에서 추출한 시전 주문 Cliloc 16개, 보호 특수 문구 40개, ID별 원문 해시를 대조한 원문 보존 68개다.
- 이번 작업의 신규 번역은 Cliloc 1개 ID(`1061000`), ClassicUO 위치 입력창 리소스 1개, 다운로드 오류 안내 10개 코드 위치(고유 문구 5종)다. 기존 Cliloc 오버레이는 331개에서 332개 ID가 됐다.

## 잔여 36개 ID 처리

- **원문 보존 30개:** 파일 참조 표기 16개, Cliloc 리소스 키 9개, 진단·콜백 코드 토큰 4개, 예약 표기 1개. 개별 ID의 영문 원문 SHA-256과 관련 ID 문맥을 `protected-source-ids.json`에 기록했다. 모양만으로 자동 제외하지 않으며 원문이 달라지면 보존 판정이 해제된다.
- **번역 1개:** `1061000`은 `TID 강제 적용`으로 오버레이에 연결했다. 내부 약어 `TID`는 유지했다.
- **미확인 5개:** `500942`는 `LOP`의 뜻과 호출 경로 불명, `1075974`·`1075975`는 영문 관사 `a`·`an`이 동적 문장 조합에 쓰이는지 불명, `1159718`은 의미 없는 라틴어 자리표시 문단이라 원래 의도한 퀘스트 내용 부재, `3005021`은 GM 도구 문맥의 깨진 표기 `Gray Areaservs`로 원래 기능명이 불명이다. 임의의 뜻을 만들어 번역하지 않았다.
- 위 ID의 정확한 숫자 참조와 영문 토큰 참조는 저장소의 ClassicUO 소스 및 ServUO 배포 패치에서 검색했으나 직접 일치를 찾지 못했다. 인접 Cliloc 문맥도 확인했다. 운영 ServUO 전체 소스와 실제 호출 추적은 이 작업 환경에 없어 미확인 5개의 런타임 표시 여부를 확정하지 못했다.

## 제외 항목 및 연출 재검사

- 서식 전용 55,528개를 별도 HTML·치환 변수 파서로 전수 재검사했다. **빈 문자열 55,447, 공백만 8, 치환 변수만 43, 태그만 14, 혼합 16개**다. 태그와 변수를 제거한 뒤 자연어 또는 다른 잔여 내용이 남은 잘못된 제외는 **0개**다. 테스트는 태그 속성에 숨은 영문 및 일반 문장을 변수처럼 감싼 경우를 잡는다.
- 시전 주문 137종은 `SpellDefinition`에서 추출한 원문을 유지한다. 실제 ENU와 일치한 주문 ID 16개는 별도 제외되며, 로더는 모든 현지화 계층을 적용한 뒤 시전 주문과 보호 문구를 원문으로 복원한다. 하트·음표 기호와 기존 연출은 변경하지 않았다.
- 원본 KOR의 서식은 언어별 HTML 차이 364건과 원문 그대로 비교한 치환 변수 차이 123건이 있다. 오버레이 및 기존 런타임 변수 정규화를 적용한 유효 번역 검사에서는 치환 변수·줄바꿈 오류 **0건**이다. 원본 KOR 파일은 수정하지 않았다.

## 검증과 후속 기기 검사

- 자동 검사 `python3 -m unittest discover -s MobileUO/Tools -q`: **52개 통과**. `git diff --check` 통과.
- 첨부 원본 기반 검사: ENU·KOR 중복 ID **0**, 오버레이 변수·마크업 오류 **0**, 서식 전용 잘못 제외 **0**, 대체 글꼴 미지원 문자 **0**. UI 리소스 **652/661**, 스킬·주문 이름 **240/240**.
- 소스의 다운로드 오류 경로와 ClassicUO 위치 입력창 한글 연결을 확인했다. Unity/C# 컴파일 및 Android 실행 검증은 수행하지 못했다.
- 다음 통합 검수에서 실제 Android 화면의 Cliloc·Gump·툴팁, 한글 채팅 송수신, IME 조합, 글자 잘림·줄바꿈, 원문 시전 주문 표시와 다운로드 실패 안내를 확인해야 한다.
- **소스 기준 단계는 미확인 5개 ID를 예외로 기록하고 마감한다.** 실제 호출 경로나 콘텐츠 원문이 확보되면 해당 ID만 처리한다. 나머지 기기 검증은 통합 검수로 이관한다. 운영 서버나 다음 개발 단계는 이번 작업에서 변경하지 않았다.

# 3단계 모바일 안정화 체크포인트

기준 브랜치 `unity-client`, 작업 기준 로컬 HEAD `f9cae07`.
모바일 안정화 소스 변경은 GitHub 커밋 `87e33e51cea4645ce5e5e9fd26de16acd36ff995`에 반영했고, 전송 검수에서 발견한 `PacketHandlers.cs` 누락은 `4bfc3bf9a7f6061386344ce69e60af3a4679226f`에서 전체 파일로 복구했다.

## 이번 변경

- [x] TCP EOF 감지: 수신 대기 중 원격 연결이 닫혀도 `Available == 0`을 유휴 상태로만 취급하던 문제를 수정했다. EOF 시 연결 해제 콜백을 한 번만 보내고 소켓을 정리한다. 새 연결은 이전 소켓을 폐기하고, 접속별 압축/로컬 IP 상태를 초기화한다.
- [x] 월드 진입 대기 제한: `EnteringBritannia` 단계가 45초 이상 지속되면 연결을 닫고 기존 연결 안내 팝업으로 전환한다. 로딩 화면을 강제로 닫지 않는다. 로그인 단계와 끊김 원인은 인증 정보를 제외해 로그에 남긴다.
- [x] 서버 Gump 재사용: 위치 캐시가 없는 경우에도 발신자와 서버 Gump ID가 같은 활성 창을 찾아 내용을 갱신하도록 바꿨다.
- [x] 씬/UI 정리: 창 목록 제거 시 키보드 포커스, 호버·드래그, 모달, 팝업, 채팅 참조와 마우스 캡처를 정리한다. 같은 Gump 인스턴스를 다시 Add해도 목록에 중복 삽입되지 않는다.
- [x] 모바일 입력 취소: 첫 손가락만 포인터로 고정하고, 손가락이 끊기거나 앱이 백그라운드로 갈 때 마우스 버튼/드래그를 해제한다. 두 손가락 창 닫기는 두 손가락이 같은 창을 가리킬 때만 실행한다. 앱 복귀 시 취소된 입력을 새 탭으로 이어받지 않는다.
- [x] 모바일 키보드 정리: 키보드 취소·포커스 상실 때 정적 참조를 해제하고, 앱 일시정지 시 키보드를 닫는다.
- [x] 화면 비율 변경: 화면 크기 변경 시 모바일 창 위치를 다시 화면 안으로 제한한다. 이 처리는 모바일 전용이며 데스크톱 `SetInScreen` 동작은 유지한다.

## 검증

- `python3 -m unittest discover -s MobileUO/Tools -q`: **58개 통과**. 기존 52개와 이번 단계 회귀 검사 6개가 포함된다. 신규 검사는 소스 계약 검사이며 실제 TCP/Unity UI 런타임 시뮬레이션은 아니다.
- `git diff --check`: 통과.
- Unity, C# 컴파일러, Android 기기 런타임을 이 환경에서 사용할 수 없어 컴파일 및 실제 기기 동작은 미검증이다.
- FPS·메모리·장시간 접속 성능은 프로파일링하지 않았다. 측정값이나 개선 수치는 기록하지 않는다.

## 기기 통합 검수 대기

Android에서 최초 로그인/캐릭터 선택/월드 진입, 캐릭터 변경 및 재접속, 네트워크 전환, 화면 잠금·복귀, 다양한 화면비 회전 후 창 배치, 서버 Gump 갱신/닫기, 다중 터치·드래그·아이템 이동, 한글 IME 취소/완료와 채팅 송수신, 이동·전투·마법·펫·전리품 및 리콜을 확인해야 한다. 실제 FPS/메모리/장시간 접속 측정도 이 검수에 포함한다.

운영 서버와 서버 브랜치, Unity Cloud 빌드 및 게임 데이터를 변경하지 않았다. 자동 플레이, 순간이동 신규 메뉴, APK 업데이트 기능은 이번 단계 범위에서 다루지 않았다.

# 4단계 자동사냥 구현 체크포인트

기준 브랜치 `unity-client`, 원격 기준 커밋 `fffcdff4479a6021fc03f2600ee36de384bf999b`.

## 소스 연결 완료

- [x] 캐릭터별 `AutoHuntSettings` 프로필 저장과 자동사냥·훈련·채집에서 공유할 배타 실행 소유자(`AutomationCoordinator`)를 추가했다. 훈련·채집 자체는 구현하지 않았다.
- [x] 모바일 사용자 메뉴의 `자동사냥` 항목을 ClassicUO 로컬 Gump에 연결했다. 실행 시 화면을 줄인 상태창(대상·행동·경과·처치 수·골드·안내, 일시정지·중지)이 표시되고 설정 확장이 가능하다.
- [x] Gump에서 전사·마법사·테이머·바드·혼합 프리셋, 반경 5~18(기본 10), 중심 위치, 이동/복귀, 무기 기본 기술, 공격 마법 선택, 펫 공격, 불협화음, 붕대 회복, 골드 획득, 몬스터 그래픽 제외를 설정한다.
- [x] 선택한 몬스터 그래픽을 허용 목록에 추가하고 해당 목록으로 대상을 제한하는 옵션을 추가했다.
- [x] 초당 750ms 탐색 간격으로 사냥 중심/반경 안의 공격 가능 후보를 검사한다. 화면 내 현재 월드 객체와 기존 Pathfinder로 접근하고, 실패 대상은 15초 제외한다. 공격 요청은 대상마다 한 번만 보내 기존 서버 공격 처리를 따른다.
- [x] 정상 공격, 기존 학교별 SpellDefinition 인덱스를 이용한 단일 공격 주문, 불협화음, 펫 `All Kill`, 본체/한 펫 붕대, 명상, 처치 대상의 시체에서 골드만 획득하는 표준 요청을 연결했다. 붕대·마법·기술·아이템 이동 결과는 기존 서버 규칙에서 결정된다.
- [x] 일시정지/중지, 백그라운드 전환, 연결 해제, 사망, 위험 체력, 사냥 중 맵 변경, 무게 초과 시 이동·자동 행동을 정리한다. 직접 입력 경로에서는 자동사냥을 먼저 멈추며 자동 호출은 억제 플래그로 자기 일시정지를 방지한다.

## 범위상 미완료 또는 미검증

- 서버 브랜치에는 새 자동사냥 세션 프로토콜이나 별도 빈도 제한을 추가하지 않았다. 기존 공격·시전·기술·아이템 패킷을 재사용하여 ServUO가 권한과 소비를 판단하지만, 자동사냥 세션 상태나 모든 위험 지역/소유권 조건을 별도 검증하는 확장은 없다. PvP 허용 지역에서 클라이언트의 인간/동행/명성 정보만으로 변장 플레이어와 모든 커스텀 NPC 유형을 완벽히 판별할 수 없으므로 실제 서버 검증이 필요하다.
- 전체 지정 기능은 아직 아니다. 현재 한 마리 펫 명령·붕대 회복만 연결했다. 복수 펫 선택/따라오기, 펫 마법·해독·복귀, 진정·도발, 바드 마스터리, 보조/2차 전투 기술, 물약·해독제, 시전자별 조건·우선순위 편집, 마법서 보유 여부 대조, 몬스터 유형 목록/선공 우선, 광범위한 전리품 필터와 옵션 검사, 사망 시 전리품 권한 확인은 미완료다. 자동 획득은 골드만 요청하며 아이템은 서버 승인에 의존한다.
- 자동 검사 `python3 -m unittest discover -s MobileUO/Tools -q`: **77개 통과**(이전 58개와 자동사냥 소스 계약 검사 19개). 이 신규 검사는 소스 구조를 확인할 뿐 C# 동작 테스트가 아니다. `git diff --check` 통과.
- 대상 지정 커서가 서버 응답을 기다리는 동안 중복 기술·아이템·전리품 요청을 막고, 수동 중지/일시정지 및 시간 초과 시 현재 자동 대상 커서를 취소하도록 보완했다.
- 작업 환경에 Unity/C# 컴파일러(`dotnet`, `csc`, `mcs`)가 없어 C# 컴파일 및 게임 실행은 확인하지 못했다. Android 기기, 실제 ServUO 테스트 서버, 장시간 부하/성능 검증도 미실행이다. FPS/메모리 향상 수치는 없다.
- 운영 VPS/서버, 서버 브랜치, Unity Cloud 및 키스토어를 변경하거나 빌드하지 않았다. 실제 테스트 서버에서 대상 판별, 시전 커서, 펫 명령, 수의학, 전리품 권한, 수동 우선 처리와 재접속을 검증하기 전에는 운영 적용하지 않는다.

## 4-2단계 테이머 자동사냥 및 펫 관리

기준 브랜치 `unity-client` 시작 커밋 `a52a4fff34048cc95cf3cf5370cb430d51ebb463`. 서버 패치는 `servuo-production`의 다운로드형 `Scripts/Custom` 설치 구조를 사용한다.

### 구현

- [x] 기존 `AutoHuntManager`, 캐릭터 프로필 설정, 상단 자동사냥 Gump를 확장했다. 새 자동사냥 엔진은 만들지 않았고 4-1 전사·마법사·바드·혼합 흐름은 유지했다.
- [x] 한글 펫 관리 Gump에 서버가 확인한 현재 범위의 펫 이름, 개별 체력·중독·사망, 사냥 참여 선택, 공격·따라오기·대기·보호·중단, 선택 펫 복귀와 전체 귀환을 연결했다. 기준값은 펫 회복 60%, 위험 25%, 공격 재개 80%, 본체 회복 50%, 위험 중단 30%이며 캐릭터 프로필에 저장한다. 자동사냥 실행 상태는 저장하지 않는다.
- [x] 클라이언트가 `ControlMaster`, `Controlled`, `Commandable`을 서버에서 확인받는 펫 목록 요청(`0x7F01/0x7F02`)과 시리얼 기반 명령 요청/응답(`0x7F03/0x7F04`)을 추가했다. 같은 이름의 펫도 각 시리얼로 분리해 제어한다.
- [x] 서버 명령 처리에서 소유권·명령 가능 상태·거리·맵을 검증한다. 공격은 다른 플레이어와 통제 중인 펫을 거부하고, 시야·지역 공격 허용 여부를 확인한 뒤 pub57 `BaseAI.EndPickTarget` 및 `CheckControlChance` 경로를 사용한다. 수동 공격은 펫별 기본 대상 커서를 사용한다. 따라오기·대기·보호·중단은 기존 펫 명령의 성공 확률과 `ControlOrder`를 유지하며 동일 명령 중복은 250ms 제한으로 거른다.
- [x] 위험 펫은 공격을 멈추고 따라오도록 명령한 뒤 해독·회복을 시도한다. 실제 보유한 Magery 책에 있는 Heal(4), Greater Heal(29), Cure(11), Arch Cure(25)만 기존 시전 및 대상 요청으로 사용하고, 수의학 붕대는 기존 아이템·대상 절차를 따른다. 회복이 불가능할 정도로 위험하면 자동사냥을 중지한다. 독이 사라지고 회복 기준에 도달한 펫은 공격 대상으로 복귀한다.
- [x] 기존 `apply-linux-patch.sh`가 새 `AutoHuntPets.cs`를 `Scripts/Custom`에 설치하도록 연결했다. 패치 파일만 브랜치에 반영했으며 운영 서버에는 실행하지 않았다.

### 검증 및 한계

- 클라이언트 자동 검사 `python3 -m unittest discover -s MobileUO/Tools -q`: **95개 통과**(기존 77개와 테이머 회귀 검사 18개).
- ServUO 패치 정적 검사 `python3 deployment/servuo/tests/test_auto_hunt_pets_patch.py -q`: **12개 통과**. 요청 형식, 소유권·대상 검사, 성공 조건, 중복 제한 및 설치 파일을 검사한다. 게임 실행 검증은 아니다.
- `bash -n deployment/servuo/apply-linux-patch.sh`, 클라이언트·서버 `git diff --check`: 통과.
- Unity/C# 컴파일러(`dotnet`, `csc`, `mcs`)와 실제 Android/ServUO 실행 환경이 없어 C# 컴파일, 실기기, 펫 명령 성공률·시야 및 회복 결과는 검증하지 못했다. FPS·메모리 수치는 측정하지 않았다.
- 공식 pub57 저장소 전체를 임시 clone하려 했지만 실행 환경의 네트워크/DNS 제한으로 실패했다. 대신 공식 GitHub의 pub57 `PacketHandlers`, `Packets`, `PacketWriter`, `PacketReader`, `BaseCreature`, `BaseAI`, `World` 관련 구현을 조회해 사용한 API를 대조했다.
- 서버 roster는 현재 맵의 18타일 이내, 최대 32마리만 반환한다. 실제 게임에서 끊김·사망·이탈 판정, 연결 재시도, 회복 결과와 패치 적용 후 컴파일을 확인하기 전에는 운영 적용하지 않는다.

### GitHub 반영

- 클라이언트: `unity-client`, 구현 커밋 `de60587ee2358f86aadbe6080ce8074afae18f75`.
- 서버: `servuo-production`, 서버 패치 커밋 `2a57595eb69e4b8db5a9659722e6d1b7913a2a1b`.
- 운영 서버 재시작·배포와 Unity Cloud 빌드는 하지 않았다.


## 4-3단계 바드·마스터리·혼합형 자동사냥

기준: 클라이언트 `unity-client@7496f7e8c2b43e5692a824bce7a36b15ff54705e`, 서버 `servuo-production@2a57595eb69e4b8db5a9659722e6d1b7913a2a1b`. 기존 자동사냥·테이머 엔진을 확장했다.

### 구현 상태

| 기능 | 상태 | 반영/검증 |
|---|---|---|
| 위험 펫 복귀 | 소스 구현 | ServUO 명령 응답, 실제 3타일 이내 도착 확인, 최대 3회 재시도 후 안전 중단 |
| 펫 회복 재개 기준 | 소스 구현 | 위험 복귀 펫은 독 해소와 체력 80%까지 회복 후에만 공격 재개 |
| 펫 명령 대상 검증 | 소스 구현 | 직접 시리얼·대상 커서 경로 모두 플레이어/펫/소환수/마을 인간/NPC/경비병/무적/지역 제한 검사 |
| 명령 빈도 제한 | 소스 구현 | 캐릭터 초당 제한, 펫별 명령 공통 제한, 안전 중단·복귀용 별도 제한 |
| 불협화음 | 소스 구현 | 기존 서버 기술·악기 경로, 서버 cliloc 성공/실패 판정, 효과 상태 질의와 중복 사용 방지 |
| 단일·광역 진정 | 소스 구현 | 기존 서버 기술로 요청, 위험 조건 설정, 서버 효과 확인 대기 중 공격 보류 |
| 도발 | 소스 구현 | 서버가 첫 대상 커서를 제공한 뒤 두 번째 커서가 실제로 오는 경우에만 지정, 결과·시간 초과 처리 |
| 악기 선택 | 소스 구현 | 가방 소유·잔여 내구도 서버 검증, 예비 악기 재시도, 슬레이어 악기는 ServUO 대상 판정 재사용 |
| 마스터리 | 소스 구현 | pub57 마스터리 목록과 ID 변환 사용, 현재 마스터리 계열·기술 90·정확한 교본 단계·활성 효과를 서버 확인 |
| 혼합 행동 순위 | 소스 구현 | 바드, 마스터리, 펫 공격, 공격 마법, 무기 기술, 명상 순서를 캐릭터별 설정에 저장하고 재정렬 |
| Gump 설정 | 소스 구현 | 한글 바드/마스터리 화면과 페이지형 행동 목록, 조건·대상·주문 선택, 추가·삭제·이동·기본 복원 |
| C# 컴파일 | 미검증 | 실행 환경에 `dotnet`, `csc`, `mcs`, `mono`가 없음 |
| 실제 게임 실행 | 미검증 | 테스트 ServUO/Android 연결 실행은 수행하지 않음 |

### 실제 pub57 마스터리 범위

서버 원본의 `MasteryInfo.Configure`가 등록한 능동 마스터리 38개를 클라이언트가 선택할 수 있고, 수동 마스터리는 실행 대상에서 제외한다. 등록 계열은 바드, Magery, Mysticism, Necromancy, Spellweaving, Bushido, Chivalry, Ninjitsu, Archery, Fencing, Macing, Swords, Throwing, Parrying, Poisoning, Wrestling, Animal Taming이다. 요청은 일반 spellcast 프로토콜을 사용하고 효과·성공을 클라이언트가 만들지 않는다.

### 검증

- `python3 -m unittest discover -s MobileUO/Tools -q`: 110개 통과(정적 소스 계약 및 회귀 검사 포함).
- `python3 -m unittest discover -s deployment/servuo/tests -q`: 31개 통과.
- 두 저장소 `git diff --check`: 통과.
- ServUO pub57 원본을 임시 작업 폴더에서 조회하여 악기, SlayerEntry, BaseCreature, bard 기술, MasteryInfo/SkillMasterySpell API를 대조했다. 실제 C# 컴파일과 서버·Android 실행은 하지 않았다.

### 남은 검증/기능 제한

- 행동 우선순위는 구현된 자동사냥 행동 유형(불협화음, 단일/광역 진정, 도발, 마스터리, 펫 공격, 공격 마법, 무기 기술, 명상)을 편집한다. 임의의 모든 ServUO skill/spell을 새 행동 타입으로 등록하는 기능은 이번 코드에 없다.
- 일반 공격 마법 목록은 기존 Magery spellbook 검색 경로를 재사용한다. 다른 spell school의 임의 주문을 자동사냥 목록에 추가하는 기능은 실제 연결하지 않았다.
- UI 배치, 대상 지정 순서, 확률 성공·실패, 펫 실제 이동/회복, 악기 파손, 서버 빈도 제한은 Unity/ServUO 실행 환경에서 검증하지 않았다. 자동 정적 검사만으로 이를 완료 처리하지 않는다.
- 운영 서버에 배포하거나 재시작하지 않았고 Unity Cloud 빌드도 하지 않았다. 운영 적용 전 테스트 서버에서 양쪽 브랜치 코드를 컴파일하고 수동 전투·기술 실행 및 연결 해제 정리를 확인해야 한다.


### GitHub 반영

- 클라이언트 코드: `unity-client`, 093a69b1903816779b2a4a6351d4c07f420a1c6d.
- 서버 코드: `servuo-production`, 13a11ba4f527a528d4c0fed97007307a4ea10c79.
- 운영 서버 배포/재시작과 Unity Cloud 빌드는 하지 않았다.


## 4-4단계 전투 선택 및 자동 전리품

기준: `unity-client@a617807f2e664e9b95344c9577eaf2b7c29ea5dd`, `servuo-production@13a11ba4f527a528d4c0fed97007307a4ea10c79`. 이번 체크아웃은 해당 커밋의 원격 트리에서 만들었으며 `/workspace/ultima-style-online`은 수정하지 않았다.

### 구현 상태

| 요구사항 | 상태 | 연결 경로 및 제한 |
|---|---|---|
| 근접·원거리 거리 설정 | 소스 구현 / 정적 검사 통과 | `AutoHuntGump`에서 1~10타일과 거리 유지 설정, 궁수 7·마법사/바드 7·테이머 9·전사 1타일 프리셋. `Pathfinder.WalkTo`로 접근/후퇴하며 장애물·반경 실패 시 대상을 보류한다. 무기/주문별 서버 사거리 표를 읽어 자동 설정하는 기능은 없고 최종 거리 적합성은 서버에 맡긴다. |
| 기본 공격 선택 | 소스 구현 / 정적 검사 통과 | 우선순위 행동 처리 후 일반 공격 여부를 확인한다. 일반·근접·원거리 토글을 따로 두며 테이머/바드 프리셋은 기본 공격을 끈다. 무기 그래픽으로 원거리 여부를 분류하며 모든 확장 무기 그래픽은 아직 실기기에서 대조하지 않았다. |
| 캐릭터 설정 역호환 | 소스 구현 / 정적 검사 통과 | 기존 프로필에서 숫자로 저장되는 프리셋과 행동 enum 값(Mage/Tamer/Bard/Hybrid, 기존 능동 행동)을 고정값으로 유지하고 신규 Archer/보조 무기 행동은 기존 번호 뒤에 배치했다. |
| 주문 계열 선택·사용 | 부분 구현 / 정적 검사 통과 | 기존 `SpellDefinition.FullIndexGetSpell`와 책/주문 소유 확인을 사용한다. Magery, Necromancy, Chivalry, Bushido, Ninjitsu, Spellweaving, Mysticism, Mastery 책 그래픽 및 주문 ID 구간을 확인하고, Neutral/Harmful/Beneficial 대상 유형으로 실행한다. 개별 무기 능력과 기존 마스터리 행동은 유지한다. 모든 기술 마스터리 외 액티브 스킬, 모든 대상/지면 지정 변형을 메뉴에서 구성할 수 있는 것은 아니며 자동화 불가 조합 설명도 완성되지 않았다. |
| 기술별 재사용 | 소스 구현 / 정적 검사 통과 | 주문·마스터리는 실제 Spell ID 키를 사용해 같은 주문의 중복 등록으로 대기시간을 우회하지 못하게 한다. 다른 행동은 RuleId별 대기시간이며 서버 원본 제한도 그대로 적용한다. |
| 시체 열기와 전리품 이동 | 소스 구현 / 정적 검사 통과 | 처치 모바일을 `CorpseManager.GetCorpseObject`로 시체와 연결하고, 2타일 접근·기존 DoubleClick 열기·열림 상태 대기 후 필터와 `GameActions.GrabItem`을 순차 호출한다. 가방에 들어온 수량 증가를 확인한 뒤 통계를 올리고, 한 번 재시도 후 실패 항목은 제외한다. ServUO의 기존 시체 권리 검사를 그대로 사용한다. 실제 loot-right 서버 실행은 하지 않았다. |
| 종류 및 장비 속성 필터 | 부분 구현 / 정적 검사 통과 | Graphic/레이어 및 서버 OPL Cliloc ID·인수로 보석, 파워스크롤, 마스터리 교본, 마법서, 악기, 장비, 가죽, 목재, 광석/주괴, 비늘, 깃털, 고기, 양털, 물약, 시약, 임뷰잉 재료를 분류한다. 명중/방어확률/공격속도/피해/LMC/LRC/마나·속성·시전·행운/저항/내구도/흡수/슬레이어/Exceptional과 속성 개수에 대해 최소값·Any/All/AtLeast를 제공한다. OPL 데이터가 오기 전에는 획득하지 않고 요청한다. |
| 아티팩트·기타 희귀 보상 | 부분 구현 | 서버 클래스/보상 종류를 나타내는 OPL 범용 데이터가 없어 이름 추측 분류를 하지 않는다. 아티팩트/희귀 보상은 자동 분류 목록에서 감췄고, 이용자가 마지막 선택 아이템의 Graphic ID를 직접 허용/제외하는 우회 설정을 제공한다. 서버 보상 종류 프로토콜은 이번에 추가하지 않았다. |
| 시체 채집·원피 가공 | 소스 구현 / 정적 검사 통과 | 가방의 칼/가위로 기존 DoubleClick→서버 대상 커서→대상 지정 흐름을 사용한다. 채집 권한·도구 효과·수량 변환은 ServUO 원본 처리에 맡기고, 시체/가방의 생성 또는 스택 증가를 확인한다. 작업별 2회 제한과 시간초과가 있다. 서버/Android에서 도구 성공을 실행 확인하지 않았다. |
| 전리품 설정 UI·기록·안전 한도 | 소스 구현 / 정적 검사 통과 | 한국어 페이지 Gump에서 분류, 장비 속성 임계값, 결합 규칙, 채집/가공, 무게 50~100%, 가방 아이템 수, 최근 이동 기록 및 마지막 아이템 Graphic ID 허용/제외를 조작한다. 기본 무게 기준 90%, 가방 120개다. |
| 서버 전투·전리품 검증 | 기존 서버 권한 사용 / 신규 패치 없음 | 클라이언트는 기본 공격·마법·도구·Grab 요청만 보낸다. 소유권·거리·지역·시야·loot rights·아이템 이동은 ServUO의 기본 처리에 맡긴다. 이 단계에서 새 AutoHunt 세션 패킷 또는 일괄 서버 필터를 추가하지 않았다. |

### 추적된 호출 경로

- 전투 거리/기본 공격: `AutoHuntGump.OnButtonClick` → 캐릭터 `AutoHuntSettings` → `AutoHuntManager.Update` → 우선순위 행동 → 선택된 기본 공격/경로 탐색.
- 주문: 우선순위 Gump 주문 변경 → Spell ID 및 소유 책 검사 → `GameActions.CastSpell` → 기존 대상 커서/서버 시전 처리. 주문 성공이나 피해는 클라이언트가 만들지 않는다.
- 속성: MegaCliloc 패킷 파서가 원본 Cliloc ID와 변수를 보관 → 필터가 서버 요청/응답 OPL을 사용 → 일치 시 기존 Grab 요청 → 컨테이너 이동/동일 그래픽 스택 증가 후 기록.
- 채집/가공: 설정 Gump → 보유 도구 검색 → 서버 대상 커서 대기 → 시체/원피 대상 확인 → 기본 서버 carve/scissor 실행 → 생성된 재료/스택 변화를 확인.

### 변경 파일

- `MobileUO/Assets/Scripts/ClassicUO/src/ClassicUO.Client/Configuration/AutoHuntSettings.cs`
- `MobileUO/Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/Managers/AutoHuntManager.cs`
- `MobileUO/Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/Managers/ObjectPropertiesListManager.cs`
- `MobileUO/Assets/Scripts/ClassicUO/src/ClassicUO.Client/Network/PacketHandlers.cs`
- `MobileUO/Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/UI/Gumps/AutoHuntGump.cs`
- `MobileUO/Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/UI/Gumps/AutoHuntPriorityGump.cs`
- 신규 `MobileUO/Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/UI/Gumps/AutoHuntLootGump.cs`
- `MobileUO/Tools/test_auto_hunt_regressions.py`
- 신규 `MobileUO/Tools/test_auto_hunt_44_regressions.py`
- `WORK_STATUS.md`

### 검증 및 미검증 항목

- `python3 -m unittest discover MobileUO/Tools -p 'test*.py' -q`: **129개 통과**. 기존 클라이언트 검사와 4-4 정적 소스 계약 검사 19개가 포함된다. 이 검사는 Unity/서버 동작을 실행하지 않는다.
- `python3 -m unittest discover -s deployment/servuo/tests -q`: **31개 통과**. 4-4에서 서버 파일은 수정하지 않았으며, 기존 ServUO 배포 패치/검사 코드의 회귀 결과다.
- 변경 C# 파일의 줄 끝 공백 검사 통과. 소스 정적 검사 통과는 C# 컴파일 결과가 아니다.
- `dotnet build`를 실제 시도했으나 `dotnet: command not found`로 실패했다. 작업 소스 트리에서 `.sln`/`.csproj`가 없고 `csc`, `mcs`, `mono`, `msbuild`도 확인되지 않아 다른 컴파일 경로가 없다. Unity/ServUO/Android 런타임 연결 테스트와 화면·타깃 커서·가방 이동 확인도 미수행이다. Unity Cloud 빌드 및 운영 서버 배포/재시작은 하지 않았다.
- 남은 기능 범위: 아티팩트 자동 분류, 모든 희귀 보상 서버 유형, 전 기술/마법의 모든 대상 지정 유형과 해당 기술 조합 안내, 서버가 실제 허용하는 주문/무기별 사거리의 자동 협상, 서버에서 신규 자동사냥 세션 검증은 부분 또는 미구현이다. 잘못된 주문/무기 그래픽 분류 가능성과 한글 UI 레이아웃은 실제 게임에서 확인해야 한다.

### GitHub 반영

- 클라이언트 변경은 `unity-client`에 이 문서와 함께 커밋할 예정이다. 작업 기준 HEAD는 `a617807f2e664e9b95344c9577eaf2b7c29ea5dd`다.
- `servuo-production`은 수정하지 않았다. 운영 데이터/서버, `main`, 신묘담, 키스토어, Unity Cloud 빌드는 변경하지 않았다.


## 4-5단계 자동사냥 통합 검수 체크포인트

기준 클라이언트 `21a91b7b15b2081a62fe09d3276e374b44038522`, 서버 `13a11ba4f527a528d4c0fed97007307a4ea10c79`. 순간이동 코드는 건드리지 않았다. 이 기록은 소스 검토와 정적 검사의 결과이며 실제 게임 실행 완료 기록이 아니다.

| 요구사항 | 현재 상태 | 근거·남은 일 |
|---|---|---|
| 일반 공격 우선순위 및 중단 | 소스 구현, 정적 검사 | `BasicAttack = 10`을 기존 번호 뒤에 추가하고 우선순위 Gump/실행 switch에 연결했다. 비활성화·일시정지·종료 시 자동 공격 상태를 정리한다. 서버의 실제 전투 해제는 미검증이다. |
| 추격 시 무한 후퇴 | 소스 구현, 정적 검사 | 같은 대상에 대한 후퇴를 4초 간격으로 제한하고 후퇴 경로 실패 시 현 위치의 전투 행동을 허용한다. 실제 지형·서버 이동 상태는 미검증이다. |
| 처치 시체 보존·이동 실패 | 소스 구현, 정적 검사 | 12초 만료를 제거했다. 시체가 존재하면 기록을 보존하고, 발견되지 않은 시체는 2분 뒤 정리한다. 진전 없는 시체 접근 5회, 열기 응답 2회 뒤 해당 시체를 건너뛴다. |
| 전리품 이동 직렬화와 집계 | 소스 구현, 정적 검사 | 서버 이동 승인/거부 패킷을 아이템 시리얼과 결합한다. 승인과 가방 수량 증가를 함께 확인하기 전에는 성공 집계·다음 이동 요청을 하지 않는다. 기존 선택 가방 대신 플레이어 가방으로 이동하도록 명시한다. 실제 패킷 순서와 스택 병합은 서버 실행 미검증이다. |
| 속성 응답·캐시 제한 | 소스 구현, 정적 검사 | OPL 응답 3회 실패 시 항목을 건너뛰고 시체 처리 후 관련 캐시를 지운다. 장시간 메모리/요청량은 실측하지 않았다. |
| 무기·주문·기술별 실제 사거리 | 미구현 | 서버 원본의 무기/기술별 범위를 클라이언트 설정과 연결하지 못했다. 현재 사용자 거리와 서버 원본 판정이 별개다. |
| 아티팩트·희귀 보상·기술 보너스·저항 합계 | 미구현 | 범용 서버 클래스/보상 식별 응답 및 필요한 필터가 없다. 기존 4-4 Graphic 기반 선택을 정확한 서버 클래스 판정으로 대체하지 못했다. |
| 시체 획득 사전 권한·도구 소유권 | 미구현 | 서버 원본의 실제 획득/채집 요청 단계 판정을 사용하지만 자동 요청 전 권한 확인 응답은 추가하지 않았다. |
| 서버 권위형 자동사냥 세션 | 부분 구현 | 서버 세션 시작·하트비트·중단, 15초 만료, 플레이어 생존·지도·반경 검증을 추가했다. 세션 토큰이 있는 자동 펫 명령만 별도 패킷으로 묶어 소유권·시야·공격 허용 검증을 재사용한다. 일반 공격·마법·전리품·채집 패킷은 아직 세션 토큰 경로가 아니므로 전체 서버 권위 검증 완료가 아니다. 테스트 서버 실행 전 미완료 상태로 유지한다. |

### 변경 및 검증

- 변경: `AutoHuntSettings.cs`, `AutoHuntManager.cs`, `AutoHuntPriorityGump.cs`, `PacketHandlers.cs`, 기존 자동사냥 정적 검사 두 파일, 이 문서.
- 클라이언트 `python3 -m unittest discover MobileUO/Tools -p 'test*.py' -q`: **129개 통과**. 서버 `python3 -m unittest discover -s deployment/servuo/tests -q`: **31개 통과**. 두 검사는 소스 계약 중심이며 기능 실행의 근거가 아니다.
- 이 환경에 `dotnet`, `csc`, `mcs`와 Unity 프로젝트용 `.sln`/`.csproj`가 없어 C# 컴파일하지 못했다. Android/ServUO 실행, 모든 직업 조합, 채집·권한·패킷 순서, 한글 UI, 장시간 메모리 실측도 미수행이다.
- 기존 ServUO 패치와 운영 서버를 수정·재시작하지 않았다. `main`과 별도 순간이동 브랜치도 수정하지 않았다. 서버 세션/권한 검증을 구현하고 테스트 서버에서 양쪽 코드를 컴파일·실행하기 전에는 운영 적용하지 않는다.
- 클라이언트 구현 커밋: `4ddf97cf25c2c022a769fe122b3dd62365ef997b` (`unity-client`). 서버 구현 커밋은 없다. 이 체크포인트는 4-5 최종 완료가 아니다.

## 4-5 서버 세션 연결 보완

- 자동사냥 시작은 ServUO 세션 승인 응답까지 대기한다. 5초 응답 제한, 연결 종료/게임 종료 안전 중단, 실행 또는 일시정지 중 5초 heartbeat를 추가했다.
- ServUO는 캐릭터별 무작위 토큰, 시작 위치/지도/반경과 15초 만료를 기록한다. heartbeat 및 자동 펫 명령에서 생존·지도·반경·대상 범위를 확인하고, 펫 명령은 기존 소유권·시야·공격 가능 여부·조련 명령 판정을 재사용한다.
- 자동 펫 명령만 토큰 패킷으로 묶였다. 일반 공격·주문/기술·전리품·시체 채집/가공은 아직 서버 세션 요청으로 묶이지 않았다. 따라서 전체 세션 권위 검증 요구사항은 부분 구현이며 완료가 아니다.
- 정적 검사: 클라이언트 130개 통과, 서버 34개 통과. C# 컴파일러(dotnet/csc/mcs/mono/msbuild)와 Unity/ServUO 프로젝트 파일이 없어 C# 컴파일하지 못했다. ServUO 실행·Android 실기기/네트워크 검증은 미수행.
- 서버 패치는 GitHub 소스에만 반영하고 운영에 배포하거나 재시작하지 않는다.

- 4-5 세션 보완 클라이언트 커밋: `b6a69bf22eaff535e6716df190cb467c3d27d2d7`; 서버 패치 커밋: `a20df78ac5cf8319227be7ff59abb77fdf93046c` (`servuo-production`). 두 커밋은 소스 브랜치에만 반영했다.


## APK update integration (source checkpoint)

- Integrated `apk-update-integration` commit `3ae164c403ce340b26e3c2e67b78ccc51eee8454` into `unity-client`, preserving the current server selection and startup flow.
- Startup now enters the optional Android update gate before the existing resource download/login. The update flow checks package/version, downloads the declared APK, verifies size/SHA-256 and installed signing certificate, then invokes Android's user-confirmed installer.
- Added the Android read-only content provider, manifest/Gradle bridge, release manifest generator, and update documentation. No keystore or password was added.
- The release-code file currently says 76, inherited from the integration branch. No published APK or update manifest exists in GitHub releases; the installed APK's versionCode and signing certificate were not available here, so this value and update compatibility remain unverified.
- No Unity Editor, Android SDK/build tools, signed keystore access, or Unity Cloud build connection is available in this environment. Therefore no APK was compiled, signed, installed, or published. Source integration is not an APK delivery.


## Final integration verification

- APK update source from `apk-update-integration` is included. The mobile travel menu's `OpenDungeonTravel` handler sends the existing `[DungeonTravel` server command.
- Client Python regression suite: **135 tests passed** in an isolated verification snapshot. The snapshot used branch test/tool files and current V2 autohunt/client sources. These are static and Python unit checks, not Unity or Android execution.
- The new APK manifest-tool test uses a synthetic APK and stubbed signer/package tools. It verified package ID, monotonic version code, tag, size, SHA-256, and rejection of stale version/wrong certificate.
- Manifest generator Python compilation and CLI help passed. No real APK was available; no update manifest/release was produced.
- `AndroidReleaseVersionCode.txt` is 76 from the integration branch. It has not been checked against the installed APK. Do not publish an updater release until the current installed versionCode and UltimaRelease certificate are confirmed.
- Unity Editor, Android SDK/NDK, adb, aapt, apksigner, Gradle, and the registered Unity Cloud signing context are unavailable here. No Unity C# compilation, APK build, installation, or device test was performed.

- GitHub merge checkpoint: `d00ae421d5d963e0984a6eea0a44521f12742f11` has the integrated client tree as first parent and reviewed `apk-update-integration` as an additional parent; the tree preserves newer automatic-hunt V2 files.


## Unity Cloud build #3 failure triage (2026-12-14)

- User-provided screenshots show Unity Cloud build `#3 Ultima Android` failed. No replay build was started to avoid consuming additional build/storage quota.
- The screenshots are cropped and do not expose complete compiler diagnostic codes, source paths, or line numbers. Visible fragments include `Next`, `Control.Priority`, and `CLSCompliant`; these alone do not establish the fatal error.
- Source inspection found a definite inherited-name collision: `AutoHuntBardGump.Priority` shadowed `Control.Priority`. Renamed the button constant to `PriorityButtonId`. Renamed the priority editor helper `Next` to `NextValue` to remove ambiguity without changing behavior.
- Remote-source checks passed: the constant and all uses are consistent, and the helper has one definition with four call sites. C# compile and Unity Cloud rebuild remain unverified; neither was run in this triage.
- Before any replay, inspect the full first error block from build #3 (diagnostic code, file, line, and surrounding message) to resolve any remaining compiler failures.
- Fix commits: `57ad991bfd9bc8bd46c1502dd87058e94e783b6c`, `f4ddd25d66502655c46f8635629537fe263d1dbb`.

## 자동사냥 소스 재검수 (2026-12-14)

- 기준: `unity-client` 최신 소스와 `servuo-production@f22becf`의 `AutoHuntPets.cs`. 모바일 메뉴 클릭 → `ClientRunner.OpenAutoHunt` → `AutoHuntGump` → `AutoHuntManager.Start` 경로를 확인했다. `Scene.unity`의 `clientRunner` 참조도 존재한다.
- 클라이언트의 0x7F0F 세션 시작·갱신·중단, 0x7F11 펫 명령, 0x7F13 자동 행동 봉투와 서버의 동일 subcommand·버전을 소스 대조했다. 공격·시전·대상 지정·도구 사용·전리품 이동은 `PerformAutomaticAction`/NetClient 패킷 포획 경로를 사용한다. 서버 패치의 운영 적용 여부는 확인하지 못했다. 해당 패치가 없으면 시작 승인이 5초 후 시간 초과된다.
- 수정 1: 이전 세션의 늦은 중지 응답(토큰 0)이 새 세션의 승인 대기 상태를 지우는 경합을 제거했다. `EndServerSession`이 로컬 토큰을 이미 정리한다. 커밋 `6d0f58806ea218178ea52958ebcb283f380c91b0`.
- 수정 2: 일시정지 상태에서도 캐릭터 사망·캐릭터 정보 소실·맵 변경을 즉시 검사하고 세션을 중단한다. 기존에는 `Paused` 조기 반환 뒤에 사망·맵 검사 코드가 있었다. 커밋 `9097777d56f9217733fb440cb92df8a6dee27e97`.
- 클라이언트 기존 정적 검사 137개 통과, 서버 AutoHunt 패치 정적 검사 24개 통과. 두 검사는 실제 C# 컴파일·게임 플레이 테스트가 아니다. 이 작업 환경에 Unity 6000.3.8f1과 C# 컴파일러가 없어 Android 컴파일은 미검증이다. Unity Cloud 빌드는 실행하지 않았다.
- 남은 검수: 운영 서버에 동일 프로토콜 패치가 실제 적용됐는지, ServUO/Unity C# 컴파일, Android 첫 로그인·자동사냥 시작/중지·펫/마법/바드/전리품 실동작, 장시간 세션과 재접속. 현재 결과만으로 APK 빌드 성공이나 자동사냥 실동작을 완료로 판정하지 않는다.
- 추가 수정: 이전 시작 승인·중지 응답이 새 시작 요청에 섞이지 않도록, 토큰이 없는 시작 대기 상태도 서버에 중지를 요청하고 중지 승인 전 새 시작을 거부한다. 중지 응답이 없으면 재접속이 필요하다. 커밋 `6f54b3801ff80cc6e152289575938c9f566a4ca7`. 이 소스 경로의 클라이언트 정적 검사 137개·서버 패치 정적 검사 24개 통과. 실제 컴파일 및 서버 실행은 미검증이다.

## 자동사냥 주문·수련 기술 등록 추가

최신 원격 `unity-client` HEAD `eb3de123acaa18d1dde6f3f39e6dcea743e3a51f`를 기준으로 구현했다.

- 자동사냥 화면과 우선순위 화면에서 주문 선택기를 열 수 있다. 보유 마법책의 실제 `GumpIconID` 아이콘과 주문명을 보여주고, 여러 주문을 각각 등록한다. 각 주문은 기존 `ActionPriority`의 `SpellID`, 대상, 우선순위, 조건 및 개별 재사용 시간으로 저장된다. 고유 주문을 추가할 수 있도록 행동 목록 상한을 24개에서 128개로 늘렸다.
- 기술 선택기는 캐릭터의 `BaseFixed > 0`이면서 클라이언트가 직접 사용 가능(`IsClickable`)으로 표시한 기술을 숙련도와 함께 나열한다. 각 기술을 추가하거나 기존 기술 행동의 선택을 바꿀 수 있다. 새 기술 슬롯도 기존 행동 목록에서 순서를 조정하고 활성화·비활성화할 수 있다.
- 자동 실행은 기존 `GameActions.UseSkill`을 자동사냥 세션 패킷 경로로 호출한다. 재사용 대기는 기술 인덱스별로 분리된다. 서버가 보낸 생물 대상 커서는 본체, 선택한 소유 펫, 공격 가능 대상으로 제한한다. 아이템·지면 대상 기술은 잘못된 대상 조작을 막기 위해 등록은 허용하지만 자동 대상 지정은 취소하고 상태에 제한을 알린다. 따라서 모든 기술이 자동 전투에 적합하다고 간주하지 않는다.
- 대상 커서 시간 초과, 사냥 중지 또는 수동 조작 때 등록 기술의 대기 상태를 정리하고, 해당 자동 대상 커서가 아직 열려 있으면 취소하도록 보완했다. 프로필의 기존 직렬화 경로로 설정을 보존하며 재접속 후 자동 실행은 시작하지 않는다.

검증 상태:
- `test_auto_hunt_regressions.py`: 55개 소스 계약 검사 통과. 이 검사는 Unity 게임 동작을 실행하는 테스트가 아니다.
- 수정된 C# 파일의 괄호·중괄호 균형 검사를 통과했다.
- 이 실행 환경에 `dotnet`, `csc`, `mcs`, `mono`, Unity Editor가 없어 C# 컴파일은 미검증이다. Unity Cloud Build는 실행하지 않았다.
- Android 화면, 실제 서버의 기술별 성공/실패 응답, 펫·적 대상 지정 및 터치 동작은 실제 클라이언트에서 추가 확인해야 한다.
