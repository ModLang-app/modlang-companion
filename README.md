# modLang Companion

림월드(RimWorld) 1.6 모드. 내 모드 목록을 [modLang](https://modlang.app)과 대조해 모드별 한국어 번역 상태를 보여 주고,
modLang 한국어 번역팩·호환 패치 설치, 로드 순서 제안, `Player.log` 오류 분석, 내 AI 서비스 키로 만드는 개인 번역을 돕습니다.

- packageId `modlang.companion` · 지원 버전 1.6(1.7 은 그래픽 없는 로딩까지만 확인) · 의존 모드 없음(Harmony 불필요)
- **동의 창에서 동의하기 전에는 modLang 서버로 아무것도 보내지 않습니다.**
- 라이선스 MIT(`LICENSE`), 제3자 고지 `THIRD_PARTY_NOTICES.md`, 변경 이력 `release/CHANGELOG.md`

English summary is [below](#english).

## 필요한 것
- RimWorld 1.6 (Steam 판이든 아니든 상관없음). DLC 는 필요 없습니다.
- 다른 모드는 필요 없습니다. 목록 어디에 두어도 됩니다(Core 뒤 권장).

## 설치 (GitHub Release zip)
1. [Releases](https://github.com/ModLang-app/modlang-companion/releases) 에서 `modLang-companion-<버전>.zip` 을 받습니다.
2. (선택) 같은 곳의 `.zip.sha256` 과 값이 같은지 확인합니다.
   - Windows PowerShell: `Get-FileHash .\modLang-companion-<버전>.zip -Algorithm SHA256`
   - macOS / Linux: `shasum -a 256 modLang-companion-<버전>.zip` 또는 `sha256sum …`
3. 압축을 풀면 `modLang_Companion` 폴더가 나옵니다. 이 폴더를 통째로 게임 설치 폴더 안 `Mods` 폴더에 넣습니다.
   - Steam(Windows) 예: `C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Mods\modLang_Companion`
   - Steam 라이브러리에서 RimWorld 오른쪽 클릭 → 관리 → 로컬 파일 보기 → `Mods`
   - 폴더 안에 바로 `About`·`1.6`·`Languages` 가 있어야 합니다(`Mods\modLang_Companion\modLang_Companion\…` 처럼 두 번 겹치면 안 됨).
4. 게임 → 모드 메뉴에서 **modLang Companion** 을 켜고 재시작합니다.
5. 옵션 → 모드 설정 → **modLang** 에서 씁니다. 서버 기능을 처음 누르면 동의 창이 뜹니다.

## 업데이트
- 새 버전이 나오면, **직접 설치한 경우에만** 그리고 **이미 동의했다면** modLang 설정 주요 기능 탭 맨 위에 「새 버전이 나왔습니다」 한 줄과 [내려받기 쪽 열기] 단추가 보입니다. 창을 띄우거나 자동으로 받지는 않습니다.
- 갱신 방법: 게임을 끄고 → `Mods/modLang_Companion` 폴더를 **지운 뒤** → 새 zip 을 같은 자리에 풉니다. 덮어쓰기만 하면 새 판에서 없어진 파일이 남을 수 있습니다.
- 동의·서버 주소·개인 번역 키 같은 설정은 게임 설정 폴더(`Config`)에 따로 저장돼 그대로 남습니다.

## 지우기
1. 모드 메뉴에서 modLang Companion 을 끄고 게임을 끕니다.
2. `Mods/modLang_Companion` 폴더를 지웁니다.
3. (선택) 동반 모드가 만든 로컬 모드도 필요 없으면 지웁니다: `Mods/modLang_Korean_Pack`(번역팩), `Mods/modLang_CompatPatches`(호환 패치), `Mods/modLang_Personal_*`(개인 번역). 지우기 전에 모드 메뉴에서 먼저 끄세요.
4. (선택) 게임 설정 폴더의 `Config/modLang/`(모드 목록 백업·번역팩 캐시·개인 번역 캐시)와 이름에 `modlang.companion` 이 든 모드 설정 파일(동의·키 저장)을 지웁니다.

## modlang.app 으로 보내는 것
**동의한 뒤에만**, 그리고 아래 기능을 쓸 때만 보냅니다. 모든 요청에는 보통의 웹 요청처럼 IP 주소와 게임(Unity)이 붙이는 기본 머리글이 함께 갑니다. 서버는 보낸 목록·로그를 저장하지 않고, 요청 폭주를 막으려고 IP 해시만 1시간 보관합니다(동의 창 문구). Steam ID 는 보내지 않습니다.

| 기능 | 언제 | 보내는 것 |
|---|---|---|
| 목록 확인 `POST /v1/check` | [목록 확인]·[번역 받기]·모드 목록 창 [modLang 정보 받기]를 누를 때 | 켠 모드의 packageId 목록(modLang 자체 모드 `modlang.*` 제외), 게임 언어(`lang=ko`/`en`) |
| 번역 받기 `POST /v1/pack.json`, `GET /v1/packs/<이름>.zip`, `POST /v1/packs/bundle` | [번역 받기] | 받을 번역의 이름(slug·팩 파일 이름) 목록 |
| 정렬 제안 `POST /v1/sort` | [정렬 제안]·모드 목록 창 | 켠 모드 packageId 목록과 그 순서(`modlang.*` 제외) |
| 호환 패치 `GET /v1/compatpatches?…`, `GET /v1/compatpatches/<id>.zip` | 확인 창의 [설치/업데이트] | 켠 모드 packageId 목록(주소 질의에), CE 실험 패치 받기 여부 |
| 검증된 조합 `GET /v1/combos` | 모드 목록 창 [검증된 조합 불러오기] | 없음(요청만) |
| 오류 로그 분석 `POST /v1/logs/analyze` | [오류 로그 분석] → 미리보기 확인 → [보내기] | `Player.log` 본문 — 보내기 전에 내 PC 에서 사용자 경로(`C:\Users\<이름>`, `/home/<이름>`, `/Users/<이름>`)·Steam ID·이메일·IPv4 주소를 가리고, 크기가 크면 앞뒤만 |
| 제보 `POST /v1/reports` | 분석 결과 창에서 제보 내용을 보고 체크한 뒤 [보내기] | 게임 버전, 판정, 켠 모드 packageId 목록, 오류 묶음(경로·숫자·이메일·IP 를 가린 오류 문장 요약, 스택 메서드 이름, 의심 모드 packageId) — 보내기 전에 전체 JSON 을 화면에 보여 줌 |
| 이 문장 신고 `POST /v1/translation-reports` | [이 문장 신고]에서 체크한 뒤 보내기 | 그 모드의 packageId·slug, 문장 키, 번역팩 한국어 문장, 문제 종류, 고칠 문장, 덧붙일 말, 게임 버전 |
| 용어집 `GET /v1/glossary` | 개인 번역을 시작할 때(동의했을 때만) | 없음(요청만) |
| 1.7 준비 경고 `POST /v1/readiness17` | 게임 1.7 이상에서 시작할 때 한 번(1.6 에서는 안 함) | 켠 모드 packageId 목록 |
| 새 버전 확인 `GET /v1/companion/latest` | 직접 설치본(창작마당 아님)에서 게임 시작 때 또는 modLang 설정을 열 때, 한 실행에 한 번 | 없음(요청만). 판 비교는 내 PC 에서 |

- **개인 번역**: 모드의 영어 문장은 내가 고른 AI 서비스(내 API 키)로 직접 갑니다. modLang 서버를 거치지 않습니다. 키는 이 PC 의 모드 설정 파일에 암호화 없이 저장됩니다.
- 사이트 링크(모드 쪽·원작자 포털·내림 요청)는 브라우저로 열 뿐이고 동반 모드가 따로 보내는 것은 없습니다.
- 서버 주소는 설정 → 서버 주소에서 바꿀 수 있습니다(https 또는 이 PC 의 localhost 만). 동의는 설정에서 언제든 철회할 수 있습니다.

## 나중에 Steam 창작마당 판으로 옮기기
창작마당 판도 같은 packageId(`modlang.companion`)를 씁니다. 둘을 함께 두면 게임이 같은 모드가 두 개라고 경고하고 하나만 씁니다.
1. 게임을 끕니다.
2. `Mods/modLang_Companion`(직접 설치한 폴더)을 **먼저 지웁니다.**
3. 창작마당에서 modLang Companion 을 구독하고, 게임 모드 메뉴에서 켭니다.
- 설정(동의·서버 주소·키)은 packageId 가 같아 그대로 이어집니다. 번역팩·호환 패치·개인 번역 로컬 모드도 그대로 둡니다.
- 창작마당 판은 Steam 이 갱신하므로 새 버전 알림을 띄우지 않습니다.

## 만들기(개발자용)
`AGENTS.md` 3절. 요약: `./verify.sh`(단위 시험 + 빌드 + 게임 로딩) → `tools/make_release.sh`(→ `dist/modLang-companion-<판>.zip` + `.sha256`). 빌드에는 게임 DLL 이 필요해 CI 에서는 빌드하지 않습니다.

---

## English

**modLang Companion** is a RimWorld 1.6 mod that checks your mod list against [modLang](https://modlang.app), shows each mod's Korean translation status, and can install modLang's Korean translation packs and compatibility patches, suggest a load order, analyse `Player.log` errors, and make a personal translation with your own AI service key. No dependencies (Harmony is not needed). MIT licensed.

**Nothing is sent to modlang.app until you agree in the consent window.** After consent, data is sent only when you use a feature: active mods' packageIds (check, sort, packs, compat patches, 1.7 readiness on 1.7+), the names of packs to download, a masked `Player.log` you preview before pressing Send, reports you preview and tick before sending, and a body-less version check (`GET /v1/companion/latest`, manual installs only, once per run). Every request carries your IP address like any web request; the server keeps only an IP hash for 1 hour. Steam IDs are never sent. Personal translation goes straight to the AI service you configure, never through modLang. See the Korean table above for the full list.

- **Install**: download `modLang-companion-<version>.zip` from [Releases](https://github.com/ModLang-app/modlang-companion/releases) (optionally check the `.sha256`), unzip, put the `modLang_Companion` folder into the game's `Mods` folder (it must contain `About`, `1.6`, `Languages` directly), enable it in the Mods menu, restart. Use it from Options → Mod settings → modLang.
- **Update**: when a newer version exists (manual installs, after consent) a one-line notice with "Open download page" appears at the top of the modLang settings. Quit the game, delete the old `Mods/modLang_Companion` folder, unzip the new one. Settings live in the game's `Config` folder and are kept.
- **Uninstall**: disable, quit, delete `Mods/modLang_Companion`; optionally also the local mods it created (`modLang_Korean_Pack`, `modLang_CompatPatches`, `modLang_Personal_*`) and `Config/modLang/`.
- **Moving to the Steam Workshop version later**: it uses the same packageId, so **delete `Mods/modLang_Companion` first**, then subscribe and enable. Settings carry over. The Workshop version does not show update notices (Steam updates it).

Portions of the materials used to create this content/mod are trademarks and/or copyrighted works of Ludeon Studios Inc. All rights reserved by Ludeon. This content/mod is not official and is not endorsed by Ludeon.
