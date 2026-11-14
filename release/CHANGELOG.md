# 변경 이력 / Changelog

## 2026-11-14 「모드 목록」 창 / Mod list window
- 설정 주요 기능 탭에 네 번째 카드 [모드 목록] 추가. 한 창에서 모드 켜기·끄기(켤 때 About.xml 이 선언한 대상 뒤에 놓음), 순서 바꾸기(단추와 키보드: ↑↓ 선택, Ctrl+↑↓ 옮기기, Ctrl+Home/End, Delete 끄기, Insert 켜기), 검색·거르기, 경고(빠진 의존 모드·비호환 선언·About.xml 순서 위반·지금 게임 버전 미지원·설치 안 된 모드)를 다룸. 이름 붙인 목록 저장·불러오기(바꾸기/합치기)·지우기, Mod Manager 저장 목록·게임 저장 목록·백업·ModsConfig 형식 XML·클립보드에서 가져오기, ModsConfig 형식 XML·클립보드·Mod Manager 목록으로 내보내기. [modLang 정보 받기](동의 뒤, 켠 모드 packageId 만)로 한국어 상태 꼬리표·한국어 거르기·호환 장부 경고를 보고 [정렬 제안 넣기]로 modLang 정렬 제안을 작업 목록에 넣을 수 있고(순서 규칙을 새로 깨면 거부), [한국어 팩 알맞은 자리에]로 번역팩을 대상 모드 뒤에 둠. [적용]은 메인 메뉴에서만, 쓰기 전에 늘 백업하고, 다른 모드 관리 도구가 켜져 있으면 ModsConfig.xml 을 쓰지 않고 그 도구의 목록 파일·순서 복사를 안내함. [마지막 적용 되돌리기] 제공. 재시작은 [지금 재시작]을 눌렀을 때만(Enter·Esc 로는 재시작하지 않음). 모드 폴더 삭제·로컬 사본·창작마당 업로드 같은 기능은 일부러 없음. / New fourth card "Mod list" in the Main tab: enable/disable mods (enabling places a mod after the mods its About.xml names), reorder with buttons or keys (↑↓ select, Ctrl+↑↓ move, Ctrl+Home/End, Delete disable, Insert enable), search and filters, and warnings (missing dependencies, declared incompatibilities, About.xml order violations, no support for this game version, mods not installed). Save, load (replace/merge) and delete named lists; import from Mod Manager lists, game saved lists, backups, ModsConfig-format XML or the clipboard; export as ModsConfig-format XML, to the clipboard or as a Mod Manager list. "Get modLang info" (after consent, active mods' packageIds only) adds Korean status tags, Korean filters and compatibility-ledger warnings; "Use sort suggestion" puts modLang's suggested order into the working list (refused if it would newly break declared rules); "Place Korean pack" puts the translation pack after its target mods. Apply works only from the main menu, always backs up first, and with another mod manager active it never writes ModsConfig.xml and offers that tool's list file or copying the order instead. "Undo last apply" is available. The game restarts only when you click "Restart now" (Enter/Esc never restart). Deleting mod folders, local copies and Workshop uploads are intentionally not included.

## 2026-11-14 Mod Manager 저장 목록으로 저장 / Save as a Mod Manager list
- Mod Manager (Continued) 가 켜져 있을 때 정렬 제안 안내 창과 번역팩 설치 안내 창에 [Mod Manager 목록으로 저장] 추가. 제안 순서(또는 지금 목록 + modLang 번역팩)를 Mod Manager 목록 폴더에 새 목록 「modLang-sort-…」·「modLang-pack-…」으로 저장하고, Mod Manager 모드 화면의 파일 아이콘 → Import mod list... → From mod list... 에서 불러오면 한 번에 적용됨. 모드 목록(ModsConfig.xml)은 여전히 직접 바꾸지 않고, 기존 목록 파일은 덮지 않으며, modLang 이 만든 목록은 최근 5개만 남김. 설치되지 않은 모드는 빼고 개수를 알려 줌. / With Mod Manager (Continued) active, the load-order and translation-pack notices get a "Save as Mod Manager list" button. It saves the suggested order (or your current list plus the modLang translation pack) as a new Mod Manager list "modLang-sort-…" / "modLang-pack-…"; load it from Mod Manager's file icon → Import mod list... → From mod list... to apply it in one step. The companion still never writes ModsConfig.xml itself, never overwrites existing list files, and keeps only the 5 newest lists it made. Mods that are not installed are left out and counted.

## 2026-11-14 점검·정렬 창 정리 / Cleaner check and sort windows
- 번역 상태 확인 창: 위에 요약 카드 4장(확인할 것·번역 있음·본편·DLC·modLang 모드, 누르면 그 탭), 탭 3개(확인할 것 — 기본·번역 있음·본편·modLang). 할 수 있는 일이 먼저 오게 정렬(받지 않은 번역팩 → 개인 번역 가능 → 원작자 대기 → 번역 전 → 확인 전 → 사전에 없음), 받을 번역이 있으면 [번역 받기] 버튼. 본편·DLC 는 「사전에 없음」 대신 「공식 한국어」, 동반 모드·번역팩·개인 번역·호환 패치는 목록에서 빼 따로(버전·팩 크기), 켜 둔 개인 번역은 「개인 번역 켜짐」, Harmony 는 「번역할 글 없음」. / Check window: four summary cards (to check, translated, core and DLC, modLang mods; click to open that tab) and three tabs (to check — default, translated, game and modLang), sorted so items you can act on come first, with a Get translations button when a pack is available. Core and DLC show "Official Korean" instead of "Not in the dictionary"; the companion, translation packs, personal translations and compat patches are listed separately with version and pack size; active personal translations show as "Personal translation on"; Harmony shows "No text to translate".
- 점검·번역 받기·정렬 제안은 modLang 자체 모드(modlang.*)를 서버에 보내지 않음. 정렬 제안의 「등록 안 된 모드」에서 빠지고, 번역팩·개인 번역·호환 패치는 About.xml 이 선언한 대상 모드 뒤에 놓고 동반 모드는 지금 자리 그대로 두며 번역팩끼리의 지금 앞뒤는 지킴. / Check, Get translations and Suggest load order no longer send modLang's own mods (modlang.*). They no longer appear as "Not registered"; translation packs, personal translations and compat patches are placed after the mods their About.xml names, the companion where it is now, keeping the current relative order of the packs.

## 2026-11-10 림월드 1.7 지원 표시 / RimWorld 1.7 listed as supported
- About.xml 지원 버전에 1.7 추가. 1.7(unstable 1.7.4998) 시험 서버에서 Harmony 와 함께 그래픽 없이 로딩해 동반 모드 오류 0건 확인(로딩까지만 — 게임 안 화면·네트워크 기능은 1.7 정식 출시 뒤 다시 확인). 1.7 전용 폴더 없이 같은 DLL 을 씀. / Added 1.7 to supported versions. Loaded headless with Harmony on the 1.7 test server (unstable 1.7.4998) with zero companion errors (load only — in-game UI and network features will be rechecked after the official 1.7 release). Uses the same DLL; no 1.7-specific folder.

## 2026-11-10 1.7 대체 패치 안내(링크만, 아직 꺼짐) / RimWorld 1.7 compatibility patches: link only (not active yet)
- 1.7 준비도 창에서 modLang 대체 패치가 있는 모드에 「창작마당의 실험용 modLang 1.7 Compatibility Patches 에 들어 있음」을 표시하고, 그 모드를 아직 켜지 않았으면 [창작마당에서 보기] 버튼을 보여 줌. 동반 모드는 아무것도 내려받지 않음. 서버가 1.7 준비도를 켜기 전(1.7 정식 출시 뒤)에는 보이지 않음. / In the 1.7 readiness window, mods with a modLang fix say it is included in the experimental Workshop mod "modLang 1.7 Compatibility Patches", and an "Open on Workshop" button appears if that mod is not active. The companion downloads nothing. Hidden until the server enables 1.7 readiness after the official 1.7 release.

## 2026-11-09 이 문장 신고 / Report a translated line
- 설정 주요 기능 탭 도구 줄에 [이 문장 신고] 추가. 게임에서 본 한국어 문장 일부를 적으면 지금 불러온 modLang 번역팩에서 맞는 문장을 찾아(이 PC 안에서만) 모드·키·영어 원문과 함께 보여 주고, 하나를 골라 문제 종류·고칠 문장·덧붙일 말을 적어 보낼 수 있음. 동의한 뒤, 창 안의 체크를 켰을 때만 보내며, 보내는 것은 그 모드의 packageId·slug·문장 키·번역팩 한국어 문장·종류·고칠 문장·덧붙일 말·게임 버전뿐(다른 모드 목록·검색어는 보내지 않음). / New "Report a translated line" button in the Main tab tool row: type part of the Korean text you saw, the companion finds matching lines in the loaded modLang translation pack (on your PC only) with mod, key and English source; pick one and send a report with a problem type, suggested fix and note. Sent only after consent and the in-window checkbox, and only the mod packageId/slug, line key, pack Korean line, type, fix, note and game version (no other mods, no search text).

## 2026-11-09 림월드 1.7 준비(아직 꺼짐) / RimWorld 1.7 readiness (not active yet)
- 게임 버전이 1.7 이상이고 이미 동의했을 때만, 시작 때 켜 둔 모드 중 1.7 에서 문제가 알려진 모드(Harmony 3 거절 위험·modLang 시험에서 로딩 실패, 제작자 1.7 판이 없는 것)를 창 하나로 알려 줌. 1.6 에서는 아무것도 하지 않고, 서버가 켜기 전(1.7 정식 출시 뒤)에는 보이지 않음. / On game 1.7+ and only after consent, the companion lists active mods with known 1.7 problems (likely Harmony 3 rejection or a failed load in modLang's test, with no 1.7 version from the author) once at startup. Does nothing on 1.6, and stays hidden until the server enables it after the official 1.7 release.

## 2026-11-09 설정 창 정리 / Settings window layout
- 설정 창을 탭 3개(주요 기능·개인 번역·설정·정보)로 나눔. 주요 기능 탭 맨 위에 [목록 확인]·[번역 받기]·[정렬 제안] 큰 카드(창이 좁으면 세로로), 그 아래 도구 버튼과 CE 실험 패치 옵션. / The settings window now has three tabs (Main, Personal translation, Settings & info); the Main tab leads with large Check list / Get translations / Suggest load order cards (stacked when the window is narrow), followed by tool buttons and the experimental CE option.
- 주요 기능 탭에 이 PC 에서 아는 상태 한 줄(동의·서버, 번역 팩 설치 날짜, 설치된 호환 패치 수). 기능과 동작은 그대로. / A status line on the Main tab shows what is known locally (consent and server, pack install date, installed compat patches); features and behaviour are unchanged.

## 2026-11-08 호환 패치 받기 / Compatibility patches
- 모드 목록 점검 결과 창에 "호환 패치 n개 사용 가능"과 [설치/업데이트]·상세(모드 조합·고치는 내용·검증 날짜) 추가. 받은 패치는 로컬 모드 modLang_CompatPatches 하나에 넣고, 켜기 전에 모드 목록을 백업. / The mod list check window shows "n compatibility patches available" with Install/Update and details (mod pair, what it fixes, verified date); patches go into one local mod, modLang_CompatPatches, and the mod list is backed up before it is activated.
- 설치 전에 내 PC에서 다시 확인: 목록·manifest 의 sha256, 허용된 패치 연산(FindMod·Sequence·Test 틀 + Replace·Add·Remove·AttributeSet)만, 관련 모드 모두 확인 뒤에만 동작, zip 경로 검사. 서버에서 내려간 패치는 다음 업데이트 때 지움. / Re-checked on your PC before install: sha256 against the list and manifest, allowed patch operations only, gated on all involved mods, zip path checks; patches withdrawn from the server are removed on the next update.
- 설정에 [CE 실험 패치 받기] 추가(기본 꺼짐). / New setting "Get experimental CE patches" (off by default).

## 2026-11-07 모드 목록 안전장치 / Mod list safety
- 정렬 적용·번역팩 켜기·개인 번역 켜기 전에 지금 모드 목록을 설정 폴더(Config/modLang/backups)에 백업(최근 5개). / The active mod list is backed up to Config/modLang/backups (last 5) before sort apply, pack activation and personal-translation activation.
- 게임이 로딩 오류로 모드 목록을 공식 콘텐츠만 남기고 초기화하면, 같은 실행에서 알아채고 백업으로 되돌리기를 권함. 설정에 [이전 모드 목록으로 되돌리기] 추가. / If the game resets the mod list to official content after a loading error, the companion notices in the same session and offers to restore the backup; settings gain "Restore previous mod list".
- 정렬 제안이 모드가 About.xml 에 선언한 순서(loadAfter·loadBefore·forceLoad*·modDependencies)를 새로 깨면 적용을 거부하고 이유를 보여 줌. / Sort suggestions that newly break load-order rules declared in About.xml are refused, with the reasons shown.

## 2026-11-05 보안 수정 / Security fixes
- 서버 주소 저장 시 Uri 파싱으로 검증 (https 또는 로컬호스트만). / Server address is validated by URI parsing (https or localhost only).
- Player.log 마스킹에 IPv4 주소와 이메일 추가. / Player.log masking now also covers IPv4 addresses and e-mail addresses.

## v2.1
- 개인 번역 제공자 24종 프리셋, 기본값은 무료 제공자(Gemini). / 24 provider presets for personal translation; free provider (Gemini) is the default.
- 하루 사용량 기록·남은 양 예상, 한도·429·402 처리, 이어서 번역. / Daily usage tracking and estimate, quota/429/402 handling, resume.

## v2
- 오류 로그(Player.log) 분석: 내 PC에서 마스킹, 미리보기 후 [보내기]. / Player.log analysis: masked locally, preview then Send.
- 원작자 포털 링크. / Author portal links.
- 개인 번역(사용자 본인의 AI 키), 개인 사용 전용. / Personal translation with your own AI key, personal use only.
- 기본 서버를 https://modlang.app 으로 변경, 재동의 요구. / Default server https://modlang.app; consent asked again.

## v1
- 모드 목록 점검 (동의 후에만 전송). / Mod list check (sent only after consent).
- 허락된 번역팩 설치. / Install permitted translation packs.
- 로드 순서 정렬 제안(미리보기 후 적용). / Load-order suggestion (preview, then apply).
