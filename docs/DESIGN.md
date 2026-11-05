# modLang 동반 모드 — 설계 v0 (2026-11-05)

처음부터 새로 작성한다(원작자 번역 코어의 코드는 쓰지 않는다 — 오너 2026-11-05). 정책: `~/volume/modlang/pipeline/docs/POSITIONING.md`.

## 원칙
- 모드 안에 광고·후원 요청·외부 홍보 문구를 넣지 않는다(EULA).
- 서버로 무엇이든 보내기 전에 **동의 화면**을 띄운다. 동의 전에는 네트워크 호출 0건.
- 보내는 것은 최소: 모드 목록은 packageId 만, 로그는 보내기 전에 사용자 경로(`/home/<이름>`, `C:\Users\<이름>`)를 가린다. Steam ID 는 보내지 않는다.
- 서버 주소는 설정값(기본: 공개 API). 번역·LLM 호출은 동반 모드에 없다(개인 번역 모드는 v2 에서 사용자 키로 따로).

## v0 범위
1. 모드 설정 화면(동의 상태·서버 주소·[점검] 버튼).
2. 동의 창: 무엇을 보내는지·보관 기간·철회 방법 — 동의/거절, 기록은 모드 설정에 저장.
3. [점검]: 활성 모드 packageId 목록을 POST /v1/check 로 보내 결과 창(모드별 한글화 상태)을 띄운다.
4. 로딩 완료 시 한 줄 로그(`[modLang] ready`) — 서버 로딩 검증기의 측정용 모드와 같은 시점.

## v1 범위 (2026-11-05)

### 공통
- 모든 네트워크 호출은 동의(`Settings.consented && consentVersion == CONSENT_VERSION`) 이후에만 일어난다. 아니면 동의 창만 띄운다.
- 요청은 `ModlangPoller` 큐를 통해 하나씩 보내고, 완료(성공·실패)는 `Action<UnityWebRequest>` 콜백으로 처리한다.

### 번역 받기 (`Source/PackInstaller.cs`)
1. POST `/v1/check` — 활성 모드 packageId 목록(v0 점검과 같은 본문을 재사용).
2. 응답 items 중 `korean == "published"` 인 `slug` 만 모은다. 없으면 "받을 번역이 없습니다".
3. POST `/v1/pack.json` `{"slugs":[...]}` → `{"package_id","folder","included":[..],"files":{path: text}}`.
4. 경로 검증: 상대 경로, 슬래시(`/`)만, `..` 없음, `:` 없음, 그리고 `About/About.xml` 이거나 `Languages/` 로 시작. 하나라도 어긋나면 설치 중단.
5. 대상은 `GenFilePaths.ModsFolderPath/modLang_Korean_Pack`. 이미 있으면 `About/About.xml` 에 `<packageId>modlang.koreanpack</packageId>` 가 있을 때만 지운다. 아니면 "같은 이름의 다른 폴더가 있어 설치하지 않았습니다".
6. 파일은 UTF-8(BOM 없음)로 쓴다. 그 뒤 `ModLister.RebuildModList()` → `ModsConfig.SetActive("modlang.koreanpack", true)` → `ModsConfig.Save()` → 재시작/나중에 안내(설치한 모드 수 표시).

### 정렬 제안 (`Source/SortClient.cs`)
1. POST `/v1/sort` `{"package_ids":[...현재 로드 순서...]}`.
2. 응답 `{"order","unknown","incompatible":[[a,b]..],"missing_deps":{id:[..]},"cycles","unsupported"}`.
3. `Dialog_ModlangSortPreview`(스크롤): 순서가 바뀌는 모드 수, 비호환 쌍, 빠진 의존 모드, 1.6 미지원, 등록 안 된 모드, 순환 의존. [적용]/[닫기].
4. 적용: `order` 중 현재 활성인 것만 남기고, `order` 에 없는 활성 모드는 뒤에 붙여 `ModsConfig.SetActiveToList(...)` → `ModsConfig.Save()` → 재시작 안내.

### 데이터
서버로 보내는 것은 활성 모드의 packageId 목록(과 번역팩 요청 시 공개된 slug 목록)뿐이다. 개인정보·로그·Steam ID 는 보내지 않는다.

## v1 이후
(v2 에서 구현됨 — 아래 참조)

## v2 범위 (2026-11-05)

### 공통
- 기본 서버는 `https://modlang.app` 이다. 옛 자리표시자 `api.modlang.invalid` 는 자동으로 교체한다.
- `CONSENT_VERSION` 을 `2026-11-05b` 로 올려 재동의를 받는다.
- 설정 창은 구역별(서버/모드 목록/오류 로그/원작자/개인 번역) 스크롤 구조로 한다.
- 링크 열기는 동의가 필요 없다(`ModlangLinks`). `https` 또는 로컬호스트만 허용하고, slug 는 `EscapeDataString` 으로 처리한다.

### 데이터 규칙
| 흐름 | 보내는 것 | 시점·조건 |
| --- | --- | --- |
| ① 모드 목록 확인·번역팩·정렬 | 활성 packageId 와 요청한 slug 만 | 동의 후 |
| ② 오류 로그 분석 | 가린 로그 본문 | 사용자가 [보내기]를 눌렀을 때만 |
| ③ 개인 번역 | 사용자 자신의 AI 서비스로만 전송(modLang 으로는 가지 않음) | 사용자 키 설정 시 |

- ② 오류 로그 분석: 사용자가 버튼을 눌렀을 때만 `Player.log` 를 읽는다(`FileShare.ReadWrite|Delete`). 290만 자를 초과하면 앞 2만 자 + 뒤 290만 자만 취한다. 내 PC에서 `C:\Users\<user>\`, `/home/<user>/`, `/Users/<user>/`, SteamID64→`<steamid>` 로 가린 뒤 미리보기(크기·가린 건수·앞 40줄)를 확인하고 [보내기]로만 `POST /v1/logs/analyze`(제한시간 60초)를 호출한다. 서버는 로그를 저장하지 않고 IP 해시만 1시간 보관한다. 결과 창에는 요약·오류 묶음·의심 모드·사전 링크·웹 분석 페이지를 표시한다.
- ③ 개인 번역: 사용자 자신의 OpenAI 호환 키·엔드포인트(`https` 또는 로컬호스트)를 쓴다. 모드의 영어 문장은 그 AI 서비스로만 가고 modLang 으로는 가지 않는다. 키는 모드 설정 파일에 평문으로 저장하며 경고를 표시한다. 용어집 `GET /v1/glossary` 는 동의했을 때만 호출하고, 실패해도 계속 진행한다.

### 개인 번역 동작
- 추출: Keyed 전체와 DefInjected 는 단일 문자열 필드만 대상으로 한다. 목록 필드(`fullListTranslation` 포함)는 순서·개수 불일치 위험이 있어 v2 에서는 건너뛴다. 이미 한국어가 있는 키는 제외한다.
- 요청: 40개씩 순차 요청하고, 실패하면 10개 단위로 1회 재시도한다.
- 검증: `{..}`/`[..]` 자리표시자 집합이 원문과 다르면 그 번역은 버린다.
- 결과: 별도 로컬 모드 `Mods/modLang_Personal_<id>`(packageId `modlang.personal.<id>`, loadAfter 원본, 언어 폴더 `Korean (한국어)`)로 임시 폴더에 쓴 뒤 교체한다(우리 packageId 인 폴더만 지움). 활성화 후 재시작을 안내한다. 개인용이며 업로드·배포를 금지한다.

### 시험
- 순수 로직(`Source/Pure.cs`, Unity 의존 없음)을 `Tests/`(net8 콘솔, `dotnet run`)로 검증한다.
- `verify.sh` 가 게임 로딩 전에 실행한다.
