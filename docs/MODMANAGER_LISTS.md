# Mod Manager 저장 목록으로 내보내기 (T-130)

오너 요청 2026-11-14: Mod Manager (Continued)(창작마당 3306654341, packageId `Mlie.ModManager`)가 켜져 있으면
동반 모드의 정렬 제안(그리고 번역팩 설치 뒤 `modlang.koreanpack` 을 켠 목록)을 **Mod Manager 자기 형식의 저장 목록 파일**로 남겨,
사용자가 Mod Manager 화면에서 한 번에 불러오게 한다(모드를 손으로 옮기지 않게).

## 1. 안전 규칙 (T-096 그대로)
- 관리 도구가 켜져 있으면 동반 모드는 **`ModsConfig.xml` 을 쓰지 않는다.** 새로 쓰는 것은 Mod Manager 목록 폴더의 **새 파일 하나**뿐이고,
  실제로 목록을 바꾸는 것은 사용자가 Mod Manager 에서 그 목록을 불러올 때(그 뒤 Mod Manager 가 창을 닫으며 `ModsConfig` 를 저장)다.
- 기존 파일을 덮지 않는다: 이름은 `modLang-<sort|pack|list>-yyyyMMdd-HHmmss.xml`(`list` = 「모드 목록」 창 내보내기, T-132), 같은 이름이 있으면 `-2`…`-9`, 쓰기는 `FileMode.CreateNew`.
- 회전: 이름 꼴이 맞고 **파일 안에 우리 표식 주석**(`<!-- written by modLang Companion …`)이 있는 파일만 최근 5개를 남긴다.
  사용자 목록(`rjw.xml` 등)·게임 본편 `.rml`·우리 이름 꼴이지만 표식 없는 파일(사용자가 Mod Manager 에서 다시 저장하면 주석이 사라진다)은 건드리지 않는다.
- 단추는 기존 단추([전체 순서 복사]·[닫기], 팩 안내 창)를 그대로 두고 하나 더 붙인다. Mod Manager (Continued)(`mlie.modmanager`)일 때만 — 원조 Fluffy Mod Manager(`fluffy.modmanager`)는 같은 계보지만 1.6 판이 없어 확인하지 않았다(미지원).
- 정렬 흐름은 저장 전에 기존 순서 보호(`OrderGuard` — About.xml 규칙을 새로 깨면 거부)를 그대로 통과해야 단추가 나온다(거부되면 안내 창 자체가 안 뜬다). 옮길 모드가 0개면 단추를 달지 않는다.

## 2. Mod Manager 목록 형식 — 근거
출처: GitHub `emipa606/ModManager` `main` a6b72a46 (2026-08-14, `About/Manifest.xml` version 1.6.8).
오너 데스크탑 설치본(`…\workshop\content\294100\3306654341`)도 `About/Manifest.xml` version **1.6.8**, Changelog 첫 줄 같음(2026-11-14 읽기 전용 확인) → 같은 판.

| 항목 | 근거 (파일:줄) |
|---|---|
| 폴더 = `GenFilePaths.SaveDataFolderPath` + `ModLists`, 없으면 만든다 | `Source/ModManager/ModList/ModListManager.cs:24-37` |
| 그 폴더의 `*.xml` 만 읽는다(게임 본편의 `.rml` 저장 목록은 무시) | `ModListManager.cs:49` |
| 파일 이름 = `<Name>` + `.xml` (편집·삭제·이름 바꾸기가 이 규칙으로 파일을 찾는다) | `ModListManager.cs:134-142`, `:170-189` |
| 루트 요소 `ModList` | `ModListManager.cs:16`, `ModList.cs:161`(`Scribe.EnterNode`), `:461`(`InitSaving`) |
| 필드 `Name`·`Color`(기본 흰색 — 기본값이면 Scribe 가 생략)·`modIds`·`modNames`·`modSteamWorkshopIds`(각각 `<li>`) | `ModList.cs:136-143` |
| 세 목록이 비면 안 되고 길이가 같아야 한다(아니면 `InvalidDataException`) | `ModList.cs:166-181` |
| 창작마당 ID 가 없으면 `"0"`(로컬·본편·DLC) | `ModList.cs:43`, `:166-167`, `ModButton/ModButton_Installed.cs:59` |
| 불러오기: id 의 `_steam`·`_copy` 접미를 떼고 설치된 모드를 찾음, 없으면 「없는 모드」 단추(이름·창작마당 ID 로 구독 권유) | `ModList.cs:244-272`, `Utilities/IO.cs:22-23,323-326` |
| 불러오기는 지금 목록을 비우고(`Reset(false)`) 차례로 켬, Shift 클릭이면 더하기 | `ModList.cs:246-249`, `Page_BetterModConfig.cs:451-462` |
| 목록 캐시 `_modLists` — 처음 읽은 뒤 `Notify_ModListsChanged()` 전엔 다시 안 읽음 | `ModListManager.cs:39-63`, `:110-114` |
| 메뉴: 켜진 모드 목록 위 파일 아이콘(툴팁 `ModListsTip`) → `Import mod list...` → `From mod list...` → 목록 이름 | `Page_BetterModConfig.cs:286-289`, `:416-424`, `:440-462`; 문구 `Languages/English/Keyed/*.xml:57,71-72` (Mod Manager 에 한국어 번역 없음) |

데스크탑 실제 파일(`…\RimWorld by Ludeon Studios\ModLists\rjw.xml`, 오너가 만든 목록 — 읽기만)도 같은 모양: 탭 들여쓰기, `<Name>`, `<modIds>`·`<modNames>`·`<modSteamWorkshopIds>`, `Color` 없음, 본편·DLC·로컬은 `0`.

우리가 쓰는 파일:
```xml
<?xml version="1.0" encoding="utf-8"?>
<!-- written by modLang Companion (modLang-sort-20261114-165207). Mod Manager: Import mod list... > From mod list... Safe to delete. -->
<ModList>
	<Name>modLang-sort-20261114-165207</Name>
	<modIds>
		<li>brrainz.harmony</li>
		…
	</modIds>
	<modNames>…</modNames>
	<modSteamWorkshopIds>…</modSteamWorkshopIds>
</ModList>
```
- 주석은 루트 앞에 있어 Scribe 로더(`XmlDocument` → 루트 요소의 자식 이름으로 찾음)에 영향이 없다.
- id: 설치된 모드의 `PackageId`(소문자, Mod Manager 가 쓰는 `button.Identifier` 와 같음). 이름의 줄바꿈·탭은 공백, 그 밖의 제어 문자는 버림. XML 이스케이프(`& < >`).
- 창작마당 ID: `ContentSource.SteamWorkshop` 이면 폴더 이름(= 창작마당 파일 ID), 숫자가 아니면 `0`. 로컬 모드·본편·DLC 는 `0`.
- **설치되지 않은 모드는 빼고** 개수를 안내 창에 적는다(Mod Manager 의 「없는 모드」로 넣지 않는다). 남는 모드가 0개면 파일을 쓰지 않는다(Mod Manager 가 빈 목록을 거부).
- 같은 모드 중복(`_steam` 접미 포함 정규화 기준)은 첫 번째만.

## 3. 흐름
- 정렬 제안(`SortClient.ShowManagerInstructions`): 옮길 모드가 1개 이상이면 세 번째 단추 [Mod Manager 목록으로 저장] → `modLang-sort-…` (이미 순서 보호를 통과한 제안 순서 그대로).
- 번역팩 설치(`PackInstaller.Install` → `ModListBackups.ManagerBlocks(…, "pack")`): 「Mod Manager 에서 켜 주세요」 안내 창에 [Mod Manager 목록으로 저장]·[닫기].
  목록 = 지금 켜진 순서 + `modlang.koreanpack` 을 그 About.xml 이 선언한 대상(loadAfter·forceLoadAfter·modDependencies) 가운데 가장 뒤 바로 뒤(`OwnMods.PlaceOwn`, T-123 과 같은 규칙) → `modLang-pack-…`.
  호환 패치·개인 번역 켜기 안내는 그대로(단추 없음).
- 쓴 뒤 `ModManager.ModListManager.Notify_ModListsChanged()`(공개 정적, 캐시만 비움)를 리플렉션으로 불러 게임을 다시 켜지 않아도 메뉴에 보이게 한다. 실패하면 「안 보이면 게임을 다시 시작」 문구를 덧붙인다.
- 안내 창: 목록 이름, 불러오는 메뉴 경로(영어 메뉴 이름 그대로), Shift 주의, 파일 경로.

## 4. 코드
- 순수 로직 `Source/ModManagerListLogic.cs`(`ModManagerLists`·`MmListMod`) — 시험 `Tests/ModManagerListTests.cs`.
- 게임 쪽 `Source/ModManagerListWriter.cs`(폴더·모드 정보·캐시 새로 고침·안내 창), 단추 `SortClient.cs`·`ModListBackups.cs`·`PackInstaller.cs`.
- 문구 `Languages/{Korean,English}/Keyed/ModlangManagers.xml` 의 `ModlangMmList*`.

## 5. 미확인
- 실제 게임에서 Mod Manager 메뉴에 목록이 보이고 불러와지는지(이 서버의 시험 게임에는 Mod Manager 가 없음 — 오너 화면 확인 필요).
- 리플렉션 새로 고침이 실제로 메뉴를 갱신하는지(소스상 `_modLists = null` 이면 다음 메뉴 열 때 폴더를 다시 읽음).
- `Dialog_MessageBox` 세 번째 단추(정렬 창) 배치 — 게임 DLL 에 `buttonCText`·`buttonCAction`·`buttonCClose` 필드가 있는 것만 확인.
