# modLang 동반 모드 — 설계 v0 (2026-11-05)

처음부터 새로 작성한다(원작자 번역 코어의 코드는 쓰지 않는다 — 오너 2026-11-05). 정책: `~/volume/rimworld-translator/docs/POSITIONING.md`.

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
로그 보내기(가림 처리), 원작자 포털 링크, 개인 번역(사용자 키).
