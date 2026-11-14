# 「모드 목록」 관리 창 — 기능 명세 (T-132)

오너 결정 2026-11-14(`../pipeline/docs/decisions/0048`): 별도 모드 관리 모드를 만들지 않고 동반 모드 안에 「모드 목록」 창을 둔다.
모드 목록 관리는 ② 호환 기둥 범위다. Mod Manager 수준의 전반 기능을 목표로 하되, modLang 과 함께 쓸 때 효과가 가장 크게 만든다.

## 0. 클린룸 — 이 명세의 입력
- 쓴 것: 일반적인 모드 관리 도구의 **기능 이름**(이름 붙인 목록, 불러오기·내보내기, 검색·거르기, 의존·비호환·순서·버전 경고, 되돌리기), 림월드 바닐라 동작·공개 API(`ModsConfig`·`ModMetaData`·`ModLister`·`Window`), 동반 모드 자기 코드·문서, modLang `/v1` 계약(`../web/docs/API.md`, `../pipeline/docs/DEPGRAPH.md`), 상호 운용 파일 형식 문서 `MODMANAGER_LISTS.md`(기존 작성기 그대로).
- 안 쓴 것: Mod Manager·다른 관리 도구의 소스·바이너리(읽지도, 위임하지도 않는다). 화면 배치·내부 구조·문구를 그쪽에서 가져오지 않는다.

## 1. 원칙 (기존 그대로 — 되돌리지 말 것)
1. 바닐라 화면 Harmony 패치 없음. 창은 동반 모드 설정의 「주요 기능」 탭에서 연다(바닐라 모드 화면은 그대로).
2. 다른 모드 의존 0(동반 모드 단독).
3. `ModsConfig.xml` 을 쓰기 전 **매번** 백업(`ModListBackups.BeforeChange`, 최근 5개). 백업을 못 쓰면 적용하지 않는다.
4. 다른 관리 도구(`ModManagers.Detect`)가 켜져 있으면 `ModsConfig.xml` 을 쓰지 않는다(T-096). 대신 [Mod Manager 목록으로 저장](T-130 작성기, Mod Manager (Continued) 일 때)·[순서 복사]를 준다.
5. 위험 기능은 일부러 없다: 모드 폴더 삭제, 로컬 사본 만들기, 창작마당 업로드·구독 조작.
6. 동의 전 네트워크 0건. 이 창은 동의 없이도 열리고 로컬 기능(편집·경고·목록 저장)은 모두 된다. modLang 정보(한국어 상태·서버 경고·정렬 제안)는 [modLang 정보 받기]를 눌렀을 때만, 동의 뒤에만.
7. 게임 재시작은 오직 사용자가 [지금 재시작] 단추를 **마우스로** 눌렀을 때만. Enter·Esc 로는 재시작하지 않는다(Esc = 나중에).
8. 화면 문구는 `Languages/{Korean,English}/Keyed/ModlangModList.xml` — 한국어·영어 둘 다. 광고·행동 유도 문구 없음(EULA, 0004).

## 2. 작업 사본 모델
- 창을 열면 지금 켜진 순서(`ModsConfig.ActiveModsInLoadOrder`)를 **작업 사본**으로 복사한다. 모든 편집은 작업 사본에만 하고, [적용]을 눌러야 `ModsConfig` 에 쓴다.
- 식별자는 `OrderGuard.Norm`(소문자, `_steam` 접미 제거)으로 비교한다. 같은 모드가 두 번 들어가지 않는다.
- 편집이 남은 채 Esc/닫기를 누르면 「편집을 버리고 닫을까요?」 확인을 띄운다(버리기·계속 편집).
- 적용은 **메인 메뉴에서만**(게임 진행 중이면 편집·내보내기만, 적용 단추는 비활성 + 이유).

## 3. 기능과 단계

### 1단계 (이번 작업 T-132 — 구현·시험)
| # | 기능 | 동작 | modLang 연계 |
|---|---|---|---|
| 1 | 두 칸 화면 | 왼쪽 「꺼진 모드」(설치됐지만 작업 사본에 없음, 이름순), 오른쪽 「켜진 모드」(작업 사본 순서, 번호). 행을 누르면 선택. | 행마다 한국어 상태 꼬리표(정보를 받은 뒤) |
| 2 | 켜기·끄기 | 왼쪽 선택 → [켜기 →]: 그 모드가 About.xml 에 선언한 대상(loadAfter·forceLoadAfter·modDependencies) 가운데 작업 사본에서 가장 뒤 바로 뒤에, 대상이 없으면 맨 끝에 넣는다. 오른쪽 선택 → [← 끄기]. | |
| 3 | 키보드 순서 바꾸기 | 끌어 놓기(drag)는 쓰지 않는다. 단추 [▲][▼][맨 위][맨 아래] + 키: `↑/↓` 선택 이동, `Ctrl+↑/↓` 한 칸 옮기기, `Ctrl+Home/End` 맨 위/아래, `Delete` 끄기, `Insert` 켜기. 검색 칸에 초점이 있으면 키를 가로채지 않는다. | |
| 4 | 검색·거르기 | 검색어: 이름·packageId 부분 일치(대소문자 무시). 거르기: 전체 / 경고 있는 것 / 한국어 필요(번역 받기·배포 중단·미확인 등 「확인할 것」) / 한국어 있음(번역팩·외부·내장·개인) / 본편·DLC / modLang / 로컬 모드. | 한국어 상태 거르기는 modLang 만 가능 |
| 5 | 로컬 경고(네트워크 없음) | 작업 사본마다 다시 계산: ① 빠진 의존 모드(`modDependencies`, 대체 id 하나라도 있으면 통과) ② 비호환(`incompatibleWith`, 쌍마다 한 번) ③ 순서 위반(About.xml loadAfter·loadBefore·force*·의존 — `OrderGuard.Find`) ④ 지원 버전 선언에 지금 게임 버전(예: 1.6)이 없음(본편·DLC 제외, 선언이 없으면 경고 안 함) ⑤ 설치되지 않은 모드(불러온 목록에서). 행에 ⚠ 표시·툴팁, 위쪽 요약 줄. | |
| 6 | modLang 정보 받기 | (동의 뒤) 작업 사본의 켠 모드 packageId 만 `/v1/check` 와 `/v1/sort` 로 보낸다(modLang 자체 모드 제외 — T-123 과 같음). 받은 것: 한국어 상태(점검 창과 같은 분류 `CheckView`), 서버 경고(호환 장부 비호환 쌍·빠진 의존·1.6 미지원·순환). 이 실행 동안 기억. | 다른 관리 도구에는 없는 것: 한국어 상태·호환 장부 |
| 7 | modLang 정렬 제안 넣기 | 받은 `/v1/sort` 순서를 작업 사본에 넣는다(`OwnMods.PlaceOwn` — 우리 팩은 대상 뒤, 동반 모드 제자리). 제안이 About.xml 순서 규칙을 지금보다 새로 깨면 넣지 않고 이유를 보여 준다(`OrderGuard.NewViolations`). 작업 사본이 정보를 받은 뒤 바뀌었으면 「다시 받기」를 먼저 권한다. | 정렬기(커뮤니티 규칙·패치 순서 간선) |
| 8 | 한국어 팩 한 번에 | `modlang.koreanpack` 이 설치돼 있으면 [한국어 팩 알맞은 자리에]: 작업 사본에 없으면 켜고, 있으면 About.xml 대상 가운데 가장 뒤 바로 뒤로 옮긴다(2번 규칙). 설치돼 있지 않으면 단추가 [번역팩 받기]가 되어 기존 흐름(`PackInstaller.Start`)을 부르고 창을 닫는다. | 번역팩 |
| 9 | 이름 붙인 목록 | 저장(작업 사본 → `Config/modLang/lists/<이름>.xml`, 같은 이름이면 덮어쓸지 묻는다), 불러오기 두 방식 — **바꾸기**(작업 사본을 그 목록으로, 설치 안 된 모드는 빼고 개수 안내)·**합치기**(지금 순서 유지, 없는 모드만 그 목록의 앞 모드 바로 뒤에), 목록 지우기(우리 목록 파일만 — 모드 폴더가 아님). | |
| 10 | 가져오기 | 같은 메뉴에서 다른 곳의 목록도 바꾸기·합치기로 읽는다: Mod Manager 저장 목록(`SaveData/ModLists/*.xml`, `modIds`), 바닐라 저장 목록(같은 폴더 `*.rml`, `ids`/`modIds` 목록을 찾음 — 형식 미확인), 동반 모드 백업(`Config/modLang/backups`), 내보내기 폴더(`Config/modLang/exports/` — RimSort 등이 만든 ModsConfig 형식 XML 을 여기 두면 읽음), 클립보드(packageId 한 줄에 하나 또는 위 XML). 형식은 내용으로 알아본다. | |
| 11 | 내보내기 | ModsConfig 형식 XML(`Config/modLang/exports/<이름>.xml` — `activeMods`, RimSort·다른 도구가 읽는 형식으로 예상, 미확인), Mod Manager 저장 목록(T-130 작성기, 이름 `modLang-list-<시각>`), 클립보드(packageId 줄 목록). 경로를 알리고 복사한다. | |
| 12 | 적용 | 관리 도구가 켜져 있으면 쓰지 않고 4번 원칙의 단추만. 아니면: 순서 위반이 지금 목록보다 새로 늘면 「그래도 적용」 확인(정렬 제안과 달리 사용자가 손으로 만든 순서라 막지는 않음), 백업 → `SetActiveToList` → `Save` → 「마지막 적용」 기록 → 재시작 안내 창. | |
| 13 | 마지막 적용 되돌리기 | 이 창이 적용할 때 만든 백업 경로를 `Config/modLang/lists/last-apply.txt` 에 남긴다. [마지막 적용 되돌리기] = 확인 창 → `ModListBackups.Restore`(지금 목록도 먼저 백업) → 재시작 안내. 관리 도구가 켜져 있으면 비활성. | |
| 14 | 재시작 안내 | 전용 창: [지금 재시작](마우스만)·[나중에]. Enter 무시, Esc = 나중에. | |
| 15 | modLang 바로가기 | 아래 줄에 [점검 창]·[오류 로그 분석]·[호환 패치 받기] — 기존 흐름을 그대로 부른다. | 로그 분석·호환 패치 |

### 2단계 (T-134 — 구현·시험)
| # | 기능 | 동작 |
|---|---|---|
| 16 | 1.7 준비 경고 | [modLang 정보 받기] 때 `/v1/readiness17` 도 부른다(서버 기능이 꺼져 있으면 404 → 조용히 없음). Harmony 3 위험·알려진 고장·1.7 판 없음을 경고 칸에 `[modLang] 1.7: …`. 로컬: 지원 버전 선언에 1.7 이 없는 모드는 거르기 「1.7 지원 선언 없음」. |
| 17 | 호환 패치 상태 열 | 설치된 modLang 호환 패치(`CompatPatchInstaller.Installed`)와 받을 수 있는 패치(`/v1/compatpatches`, 정보 받기 때)를 조합 기준(패치의 모든 모드가 켜져 있을 때)으로 세어 행에 「패치 n」(툴팁: 설치됨·받을 수 있음), 거르기 「호환 패치 있음」. |
| 18 | 패치 겹침·CE 안내 | `/v1/check` 의 `warnings` 에서 `patch_clobber`(두 모드가 같은 XML 을 고침 — 참고)·`ce_existing_patch`(CE 호환 패치가 창작마당에 있음, 제목)를 경고 칸에. 판정을 바꾸지 않는 안내. |
| 19 | 번역팩 「갱신 필요」 | web `/v1/check` 항목의 `translated_at`(pipeline 스냅샷 새 필드 — 공개 번역 줄이 마지막으로 바뀐 시각)이 설치된 번역팩 시각(`About.xml` 수정 시각, UTC 로)보다 새로우면 경고 + 거르기 「번역팩 갱신 필요」 + [번역팩 갱신] 단추(기존 받기 흐름). 필드가 없으면(옛 서버) 판정하지 않는다. |
| 20 | 목록 메모·비교 | 저장 창에 메모(여러 줄, 목록 파일 `<note>`), 불러올 때 메모를 알림에. 「비교...」: 작업 목록 ↔ 고른 목록 — 한쪽에만 있는 모드·자리가 다른 모드(최소 이동 기준). 색 꼬리표는 넣지 않았다(메모로 대신). |
| 21 | 모드 정보 칸 | 경고 칸 오른쪽: 미리보기 그림·이름·packageId·만든 이·지원 버전·한국어 상태(이유)·패치·설명 앞 300자, [창작마당](창작마당 모드만)·[modLang 사이트](슬러그가 있고 **성인 모드가 아닐 때만** — 0010). |

### 3단계 (T-134 — 구현·시험)
| # | 기능 | 동작 |
|---|---|---|
| 22 | 로그 의심 모드 끄기 | 오류 로그 분석 결과 창에 [의심 모드 끄기(모드 목록)] — 무시 묶음이 아닌 묶음의 의심 모드(근거 `patch` 는 원인이라는 뜻이 아니라 뺌)를 작업 목록에서 끈 채 창을 연다(본편·DLC·Harmony·modLang 은 끄지 않음). 적용은 사용자가 [적용]. |
| 23 | 문제 모드 찾기(반씩 끄기) | modLang 메뉴 → 확인 창(후보 수·예상 단계) → 단계마다 후보 절반(+그 모드에 의존하는 켜진 모드 — 빠진 의존으로 게임이 목록을 초기화하지 않게)을 끄고 백업 뒤 적용 → 재시작 안내. 상태는 `Config/modLang/lists/bisect.txt`(재시작을 넘어 유지), 시작 때 「진행 중」 알림. 다시 열면 띠: [그대로 있음]·[사라짐]·[그만두고 원래 목록으로]. 끝나면 「원인으로 보이는 모드」 + [원래 목록으로 되돌리기]·[이 모드만 빼고 되돌리기], 못 찾으면 후보 밖 원인 안내. 후보: 본편·DLC·Harmony·modLang 모드 제외. 진행 중에는 [적용]·[마지막 적용 되돌리기]를 막는다. 앞 절반을 끄면 의존 때문에 후보가 다 꺼지는 경우 뒤 절반·마지막 하나로 바꿔 나눈다. |
| 24 | 검증된 조합 불러오기 | modLang 메뉴 → web `GET /v1/combos`(새 경로 — 스냅샷 `combos.json` 의 이름 붙은 공개 조합, 성인·internal 제외) → 「이름 — 오류 0건 · 검증일」 목록 → 고르면 설치된 구성 모드를 작업 목록에 합치기, 설치 안 된 모드 이름 알림. web 배포 전에는 「받지 못했습니다」. |
| 25 | selftest 왕복 | `modlist_bisect_mmlist_roundtrip`(반씩 끄기 한 단계 저장·읽기·적용·원래대로, 꺼진 모드에 기대는 켜진 모드 없음, Mod Manager 목록 쓰기→읽기), `api_combos`(배포 전 404 → 빈 목록으로 넘어감, 배포 뒤 모양 확인). RimSort 왕복은 RimSort 가 없어 못 함(미확인). |

### 오너 결정이 필요한 것 (구현 안 함)
- 꺼진 모드의 한국어 상태: 동의 문구가 「활성화된 모드의 패키지 ID」라 꺼진 설치 모드까지 보내려면 동의 문구 개정·`CONSENT_VERSION` 올림·재동의가 필요하다 — 오너 결정 전에는 보내지 않는다.

### 일부러 하지 않는 것
모드 폴더 삭제, 로컬 사본, 창작마당 업로드·구독/구독 해지, 바닐라 모드 화면 바꾸기(Harmony), 관리 도구가 켜진 상태에서 `ModsConfig.xml` 쓰기, 자동 재시작.

## 4. 정책 해석 (오너 확인 필요 — 미확인)
- 성인 모드: 사용자의 자기 목록이므로 이 창에서는 숨기지 않는다. 사이트 링크([자세히])만 숨긴다(0010 과 같은 규칙). 「adult hidden per policy」를 이렇게 읽었다.
- 동의 범위: [modLang 정보 받기]는 작업 사본의 「켠」 모드 packageId 만 보낸다(꺼진 설치 모드는 보내지 않음). 아직 적용 전인 켠 목록을 「활성 모드」로 본 해석이다.

## 5. 코드 (1단계 T-132, 2·3단계 T-134)
- 순수 로직 `Source/ModListManageLogic.cs` — Unity 없음, 시험 `Tests/ModListManageTests.cs`:
  - `MlMod`·`MlDep` 설치 모드 사실, `MlIssue`(`MlIssueKind`)
  - `ModListEdit` — 켜기(대상 뒤)·끄기·한 칸/맨 위/맨 아래 옮기기·합치기·바꾸기(설치 안 된 것 빼기)
  - `ModListAnalyzer` — 로컬 경고 5종, 서버 경고(`SortResult`) 합치기
  - `ModListFilter` — 검색어·거르기
  - `NamedModLists` — 이름 → 안전한 파일 이름, 우리 목록 XML 쓰기·읽기, 아무 형식 읽기(`ParseAny`: 우리 목록·Mod Manager·ModsConfig·바닐라 rml 추정·줄 목록)
- 게임 쪽 `Source/ModListWindow.cs`(창 `Dialog_ModlangModList`·이름 창 `Dialog_ModlangListName`·키보드), `Source/ModListManage.cs`(설치 모드 → `MlMod`, 파일 위치, 저장·지우기·내보내기, 적용·되돌리기, modLang 정보 받기·정렬 제안), `Source/RestartPrompt.cs`(재시작 안내 창 `Dialog_ModlangRestart`).
- 진입점: 설정 「주요 기능」 탭의 네 번째 카드(`ModlangCompanion.cs`). 문구 `Languages/*/Keyed/ModlangModList.xml`(`ModlangMl*`).
- Mod Manager 내보내기는 `ModManagerLists` 의 이름 종류에 `list` 를 더해 기존 작성기로(`modLang-list-<시각>.xml`, 회전 규칙 같음).
- 자가 시험 `SelfTest` 단계 `modlist_window_roundtrip`: 설치 모드 읽기·순서 경고·창 생성·이름 목록 저장/목록/읽기/지우기·ModsConfig 형식 내보내기/읽기·적용(백업·디스크 확인)·마지막 적용 되돌리기(디스크 원래대로).
- 파일 위치: 내 목록 `Config/modLang/lists/<이름>.xml`(표식 주석 `<!-- written by modLang Companion (mod list)` — 이 표식이 있는 이 폴더 파일만 지운다), 마지막 적용 `Config/modLang/lists/last-apply.txt`, 내보내기 `Config/modLang/exports/`.
- 검토(DeepSeek review) 뒤 고친 것: 되돌리기에도 적용과 같은 관문(메인 메뉴·관리 도구 꺼짐), 경고 칸 null 방어, 작업 사본을 통째로 바꾼 뒤 낡은 선택 정리, 지우기 실패 알림, 목록 덮어쓰기는 `File.Replace`. 화면 밖 행은 그리지 않고 이름 자르기는 캐시.

## 5.1 2·3단계 코드 (T-134)
- 순수 `Source/ModListMoreLogic.cs`(`ModListAnalyzer` 부분 — `FromReadiness`·`FromCheckJson`·`PackOutdated`·`No17`·`PatchStates`, `ModListDiff`, `ModBisect`, `ComboLogic`) + `ModListManageLogic.cs` 확장(경고 종류·거르기·메모·`DisableMany`), 시험 `Tests/ModListMoreTests.cs`.
- 게임 쪽 `ModListManage.cs`(정보 받기 사슬: check → sort → readiness17 → compatpatches, 조합 받기, 반씩 끄기 상태 파일, `ApplyRaw`, 모드 정보), `ModListWindow.cs`(띠·정보 칸·메뉴·`ModlangBisectNotice`), `LogResultDialog.cs`(의심 모드 끄기 단추).
- 서버: pipeline `publish.py` `_translated_at`(모드 쪽 `translated_at`), 계약 `docs/contracts/snapshot/mod`·`v1/check`(선택 필드)·`v1/combos`(새로), web `app.py` `/v1/check` 항목 `translated_at`·`GET /v1/combos`, `docs/API.md`.

## 6. 미확인 (게임 화면 확인 필요)
- 창 배치·글자 잘림(1280×720·한국어), 키보드 조작이 바닐라 단축키와 겹치지 않는지.
- 바닐라 `.rml` 저장 목록 읽기(형식을 실제 파일로 확인하지 못함), RimSort 가 우리 ModsConfig 형식 내보내기를 읽는지.
- 적용 → 재시작 → 순서 유지, [마지막 적용 되돌리기] 실제 동작(격리 자가 시험에서 디스크 왕복은 확인 — 화면 흐름은 미확인).
- Esc: 창은 `closeOnCancel=false` + `OnCancelKeyPressed` 재정의로 「편집 버리기」 확인을 띄우게 했는데, 바닐라가 Esc 를 이 재정의로 보내는지 화면에서 확인 필요(안 보내면 Esc 가 아무것도 안 함 — 안전 쪽). 확인 창(`Dialog_MessageBox`)에서 Enter 가 [그래도 적용]을 누르지 않는지도 확인.
- 글자: 행 경고 표시는 「!」, 메뉴는 「...」 — 처음 초안의 특수 기호(⚠ ▾ ▲)는 게임 글꼴에 없을 수 있어 뺐다. 「→」「←」「…」「「」」는 남아 있음(한국어 글꼴엔 있을 것으로 봄, 영어 화면 미확인).
- 모드 수백 개에서 창 반응 속도.
- (T-134) 정보 칸 배치·미리보기 그림 크기, 행의 「패치 n」 열이 이름을 너무 줄이지 않는지.
- (T-134) 반씩 끄기 실제 흐름: 단계 적용 → 재시작 → 시작 알림 → 창 띠 → [그대로 있음]/[사라짐] → 결과 → 되돌리기 재시작. 격리 자가 시험은 한 단계 적용·원래대로만 확인.
- (T-134) 1.7 준비 경고는 서버 플래그가 켜진 뒤(1.7 정식 출시 뒤)에만 보인다 — 지금은 확인 불가. 「갱신 필요」는 pipeline 다음 게시 + web 배포 뒤에만(그전엔 필드 없음 → 표시 안 함). 「검증된 조합 불러오기」는 web 배포 뒤.
- (T-134) 오류 로그 결과 창의 새 단추가 기존 두 단추와 겹치지 않는지(창 폭 860 기준 계산상 안 겹침).
