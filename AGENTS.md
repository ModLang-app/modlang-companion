# modLang companion(C# 동반 모드) — 에이전트 규칙

DeepSeek(하네스)든 Claude 든 같은 규칙이다. `CLAUDE.md` 는 이 파일의 심링크다 — 이 파일만 고친다.
**공통 규칙(언어·커밋 trailer·동시 작업·완료 정의·비밀)은 `../pipeline/AGENTS.md` 가 정본**이다. 여기엔 동반 모드에만 해당하는 것과 요약을 둔다.

**먼저 읽기(순서)**: 이 파일 → `../pipeline/TASKS.md`(세 저장소 공용 작업 목록·잠근 파일) → `../pipeline/docs/decisions/README.md`(오너 결정) → `docs/DESIGN.md`(설계·범위) → `release/CHANGELOG.md` → `release/UPLOAD_CHECKLIST.md`.

## 1. 무엇
림월드 1.6 모드(`modlang.companion`, 처음부터 새로 작성 — 디컴파일 코드 없음). **동의한 뒤에만** https://modlang.app `/v1` 을 부른다:
모드 목록 점검(`/v1/check`) · 번역팩 받기(`/v1/pack.json`) · 호환 패치(`/v1/compatpatches`) · 정렬 제안(`/v1/sort`) · 오류 로그 분석(`/v1/logs/analyze`) · 제보(`/v1/reports`) · 용어집(`/v1/glossary`).
개인 번역은 사용자 키로 사용자가 고른 LLM 에 직접 보낸다(우리 서버 경유 없음, 24종 프리셋, 기본 무료 제공자 — `../pipeline/docs/decisions/0026`).

## 2. 저장소 지도
| 경로 | 내용 |
|---|---|
| `Source/` | C# 소스(`ModlangCompanion.csproj`). 동의 `ConsentDialog`·`ModlangConsent`, 요청 큐 `ModlangPoller`·`ModlangRequests`, 점검 `CheckClient`, 팩 `PackInstaller`, 호환 패치 `CompatPatchInstaller`·`CompatPatchLogic`(순수 검증·zip), 정렬 `SortClient`·`SortPreviewDialog`, 안전장치 `ModListBackups`·`ModListSafety`·`ModlangWatcher`, 로그 `LogClient`(마스킹), 개인 번역 `Personal*`·`Llm*`, JSON `MiniJson`, 자가 시험 `SelfTest` |
| `Tests/` | 단위 시험(`Program.cs`·`ProviderTests`·`ReportTests`·`SafetyTests`·`CompatPatchTests`), `devtest/`(격리 게임 자가 시험) |
| `1.6/Assemblies/` | **빌드 결과 DLL·PDB — 커밋 대상**(소스와 같은 커밋에) |
| `About/` | `About.xml`(Ludeon 고지문 포함)·`Preview.png` |
| `Languages/{English,Korean}/Keyed` | 화면 문구 |
| `release/` | 창작마당 설명(ko/en)·미리보기·`CHANGELOG.md`·`UPLOAD_CHECKLIST.md` |
| `verify.sh` | 단위 시험 + 빌드 + 그래픽 없는 게임 로딩 |

## 3. 빌드·검사 — rc 로 판정(`| tail` 로 가리지 말 것)
필요한 것: .NET SDK `~/.dotnet`(PATH 밖), 게임 `~/volume/modlang/rimworld-server/game`(1.6), 자가 시험은 Docker 이미지 `modlang-rimworld-xvfb:3`.
```sh
cd ~/volume/modlang/companion
export DOTNET_ROOT=$HOME/.dotnet PATH=$HOME/.dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1
dotnet run --project Tests -nologo            # 단위 시험 — 마지막 줄 PASS
./verify.sh; echo rc=$?                       # 단위 시험 + Release 빌드(1.6/Assemblies 를 다시 씀) + 게임 로딩, 마지막 줄 "OK: companion loaded without errors"
Tests/devtest/selftest.sh all; echo rc=$?     # 격리 컨테이너(임시 Mods·세이브)에서 모드 안 자가 시험 + 사고 재현. 항목별 PASS/FAIL 표
git status --short
```
- `verify.sh`·`selftest.sh` 는 몇 분 걸리고 게임을 띄운다. `verify.sh` 는 **작업 트리의 DLL 을 다시 쓴다** — 다른 에이전트가 companion 을 작업 중이면(TASKS.md 잠금) 돌리지 않는다.
- `selftest.sh selftest` 는 modlang.app 읽기 전용 API(check·sort·pack.json)에 실제로 접속한다(컨테이너 네트워크 허용). `incident` 는 네트워크 없음. 실제 게임의 Mods·세이브·설정은 건드리지 않는다.
- CI(`ci.yml`)는 gitleaks 만 — 빌드는 게임 DLL(남의 바이너리)이 필요해 **이 서버에서만** 검사된다. 그래서 커밋 전 `verify.sh` rc=0 이 필수.
- 소스를 바꿨으면 `verify.sh` 로 다시 빌드한 `1.6/Assemblies/ModlangCompanion.dll`(+`.pdb`)을 **같은 커밋에** 넣는다. 소스·DLL 불일치 금지.

## 4. 안전장치 (되돌리지 말 것)
- **동의 전 네트워크 0건**: 모든 호출은 `consented && consentVersion == CONSENT_VERSION` 뒤에만. 동의 문구를 바꾸면 버전을 올려 재동의.
- 보내는 것 최소화: 모드 목록은 packageId 만. 로그는 보내기 전에 내 PC 에서 마스킹(사용자 경로·IPv4·이메일)하고 미리보기 후 [보내기]. Steam ID 는 보내지 않는다.
- 서버 주소는 Uri 파싱으로 검증(https 또는 localhost 만).
- 번역팩 설치: `files` 경로 검사(상대 경로, `/` 만, `..`·`:` 없음, `About/About.xml` 또는 `Languages/` 로 시작, 또는 출처·라이선스 파일 `LICENSE_ATTRIBUTION/<이름>.txt` 한 단계 — `PackLogic.IsSafePackPath`) — 하나라도 어긋나면 중단. 기존 `modLang_Korean_Pack` 폴더는 About.xml packageId 가 `modlang.koreanpack` 일 때만 지운다. 설치된 팩에 든 모드가 배포 중단(`forbidden`·`personal`)이면 이유와 함께 알리고 [계속]을 눌러야 팩을 바꾼다 — 몰래 지우지 않는다(결정 0042).
- 모드 목록 안전장치(2026-11-07, `d36fb67`): 정렬 적용·팩 켜기·개인 번역 켜기 전에 `Config/modLang/backups` 에 백업(최근 5개) · 게임이 로딩 오류로 목록을 초기화하면 같은 실행에서 감지해 되돌리기 권유 · 정렬 제안이 About.xml 순서 규칙(loadAfter·loadBefore·forceLoad*·modDependencies)을 새로 깨면 적용 거부.
- 호환 패치 설치(T-058): 로컬 모드 `modLang_CompatPatches`(`modlang.compatpatches`) 하나에만 쓰고, 그 폴더는 About.xml packageId 가 맞을 때만 교체. 목록·manifest sha256 일치, 패치 XML 재검증(틀 FindMod/Sequence/Test(Defs) + 안쪽 Replace/Add/Remove/AttributeSet 만, 관련 모드 모두 FindMod 확인, xpath 문법, 새 def 금지, DTD 금지, 16KB), zip 항목은 manifest.json·자기 패치 파일만. 실험(CE) 패치는 설정 옵트인일 때만(`0014`). 켜기 전 백업.
- 성인 모드 항목은 [자세히](사이트 링크)를 숨긴다 — 사이트에는 없는 모드이기 때문(`0010`).

## 5. EULA·배포 제약
- 모드 안에 **광고·후원 요청·행동 유도(call-to-action)·외부 홍보 문구를 넣지 않는다**(Ludeon EULA — `0004`·`0005`). 사이트 링크는 기능(포털·내림·개인정보)에 필요한 것만.
- Ludeon 고지문을 `About/About.xml`·창작마당 설명(`release/workshop_description_*.txt`)에 유지(`0006`).
- **창작마당 업로드는 오너가 개인 Steam 계정으로 직접**(`0012`, `release/UPLOAD_CHECKLIST.md`). 에이전트는 준비물(빌드·설명문·CHANGELOG)까지만. SteamCMD·Steam 자격 증명을 다루지 않는다.
- 사용자에게 보이는 변경은 `release/CHANGELOG.md` 에 한/영 한 줄씩.

## 6. 규칙 (요약 — 정본 `../pipeline/AGENTS.md` 4~6절)
- 한국어: 오너 보고·문서·주석·커밋 메시지. 화면 문구는 `Languages/*/Keyed` 에 한/영 둘 다.
- 커밋 `type(범위): 한국어 요약`, 한 커밋 = 한 작업, 본문 끝 `Task: T-NNN` + 작성자 trailer(Claude: `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>` + `Claude-Session:` / DeepSeek: `Co-Authored-By: DeepSeek-V4.1-Flash-B300 <noreply@modlang.invalid>` + `Agent-Run: <id>`(+ 검토 시 `Reviewed-By:`)).
- 동시 작업: `../pipeline/TASKS.md` 에 잠글 파일을 적고 시작. `git add <경로들>` 만(`-A`·`.`·`-a`·`-p` 금지). DLL 은 한 번에 한 작업만 빌드·커밋.
- `git push` 는 끝 커밋이 「검사」 전부 rc=0 이고 `git log origin/main..HEAD` 에 남의 RED 커밋이 없을 때만(`0029` 2026-11-14 개정). force push 금지.
- 완료 정의: 3절 rc=0(단위 시험·verify·관련 시 selftest), 소스·DLL 같은 커밋, CHANGELOG, TASKS·`../pipeline/docs/worklog/` 기록, 미커밋 0.

## 7. 하지 말 것
- 동의 전 네트워크 호출, Steam ID·가리지 않은 경로 전송.
- 모드 안 광고·후원·행동 유도 문구, Ludeon 고지문 제거.
- 디컴파일한 남의 코드 사용(`../recovered-private`, `0030`), 게임·Unity·Harmony DLL 커밋.
- 백업 없이 사용자 모드 목록 바꾸기, About.xml 순서 규칙을 새로 깨는 정렬 적용.
- 개인 번역을 우리 서버 경유로 바꾸기, 사용자 API 키를 로그·제보에 싣기.
- 창작마당 업로드, force push.
- 비밀 열람(`~/.config/*`, `~/.ssh/*`).

## 8. 계약
- `/v1` 응답 파싱(`MiniJson` → `CheckClient`·`SortClient`·`PackInstaller`·`LogClient`)은 `../web/docs/API.md` 를 따른다. 판정 기준: 번역 받기는 `korean == "published"` 인 slug 만, 정렬은 `order`·`fallback`·`violations` 등(`/v1/sort` 응답).
- web 이 필드를 **추가**하는 것은 안전해야 한다(모르는 필드 무시). 이름 변경·삭제가 필요하면 web·companion 을 같은 작업에서 고치고 selftest 로 실제 서버 응답을 확인.
- 서버 응답 파싱은 `Tests/ContractSampleTests.cs` 가 pipeline `docs/contracts/` 의 표본으로 확인하고, selftest 가 실제 API 로 한 번 더 확인한다.
- 결정·작업·기록은 `../pipeline/docs/decisions/`, `../pipeline/TASKS.md`, `../pipeline/docs/worklog/` 에만 쓴다.
