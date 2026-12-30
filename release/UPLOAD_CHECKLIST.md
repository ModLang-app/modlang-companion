# Steam 창작마당 업로드 체크리스트 (오너용)

업로드·공개는 오너 개인 Steam 계정으로 직접 합니다. 이 문서는 준비물만 정리합니다.

## 0. 올리기 전 확인
- [ ] `release/workshop_description_ko.txt` 를 읽고 사실과 다른 문장이 없는지 검토(특히 개인정보 절과 서버 보관 설명).
- [ ] `https://modlang.app/privacy`, `/takedown` 이 실제로 열리는지, `contact@modlang.app` 이 수신되는지.
- [ ] 위 두 페이지 내용이 설명문(전송 항목)과 어긋나지 않는지.

## 1. 빌드 검증
```
cd ~/volume/modlang/companion
./verify.sh
```
- 마지막 줄이 `OK: companion loaded without errors` 여야 합니다.
- `1.6/Assemblies/ModlangCompanion.dll` 이 방금 빌드한 최신본인지 `git status` 로 확인하고, 변경이 있으면 커밋합니다.

## 2. 올릴 폴더 구성
모드 폴더 이름은 `modLang_Companion` 처럼 단순하게. 포함:
- `About/` (About.xml, Preview.png — 업로드 뒤 `PublishedFileId.txt` 가 생깁니다)
- `1.6/Assemblies/ModlangCompanion.dll`
- `Languages/`

제외: `Source/`, `Tests/`, `obj/`, `bin/`, `release/`, `docs/`, `.github/`, `*.pdb`, `.git`, `.gitignore`, `verify.sh`

예시(복사본 만들기):
```
rsync -a --exclude='.git*' --exclude='Source' --exclude='Tests' --exclude='docs' \
  --exclude='release' --exclude='obj' --exclude='bin' --exclude='*.pdb' \
  --exclude='verify.sh' --exclude='.github' ~/volume/modlang/companion/ /경로/modLang_Companion/
```
(Windows PC로 옮길 때는 위 목록대로 폴더를 압축해 복사해도 됩니다.)

## 3. 오너 PC에서 업로드
1. 폴더를 RimWorld `Mods` 폴더에 복사합니다 (Steam 라이브러리 → RimWorld → 로컬 파일 보기 → `Mods`).
2. 게임 실행 → 설정에서 「개발자 도구」 켜기 → 모드 메뉴에서 modLang Companion 선택 → [고급] → [스팀 창작마당에 등록](RimWorld 내장 업로더). 1.7 의 「에셋 팩 빌드」는 끈다(이 모드에는 텍스처·소리가 없음).
3. 처음 올리는 계정이면 Steam 창작마당 법적 동의(Workshop Legal Agreement) 창이 뜹니다. 동의해야 올라갑니다.
4. 공개 범위는 먼저 **숨김(Hidden)** 으로 올립니다.
5. 창작마당 페이지에서 [편집]: 설명에 `workshop_description_ko.txt` 내용을 붙여 넣습니다(영어는 번역 탭 또는 설명 아래에 `workshop_description_en.txt`). 미리보기 이미지는 `release/preview.png`(640x360)를 쓰고, 정사각형이 필요하면 `release/preview_square_512.png`.
6. 태그: Mod, 1.6, 1.7.
7. 깨끗한 프로필 시험: 다른 Steam 계정이나 모드 없는 새 RimWorld 설치에서 구독 → 모드 목록에 보이는지, 의존 모드 없이 켜지는지, 동의 전에 네트워크 요청이 없는지, 점검 버튼 동작을 확인합니다.
8. 이상이 없으면 공개 범위를 **공개(Public)** 로 바꿉니다.

## 4. 이후 업데이트
1. 코드 수정 → `./verify.sh` 통과 → `About/About.xml` 의 `modVersion` 올림 → `CHANGELOG.md` 갱신.
2. 오너 PC의 `Mods/modLang_Companion` 에 같은 구성으로 덮어씁니다. `About/PublishedFileId.txt` 는 지우지 말고 그대로 둡니다.
3. 게임 안 모드 메뉴에서 다시 [Steam 창작마당에 업로드] — 같은 항목이 갱신됩니다. 변경 노트에 CHANGELOG 의 해당 절을 붙입니다.
4. 서버 주소·전송 항목·동의 문구가 바뀌면 설명문과 `https://modlang.app/privacy` 도 같이 고칩니다.

## 5. 주의
- 모드 안과 창작마당 페이지에 광고·후원 요청을 넣지 않습니다. Ludeon 로고는 쓰지 않습니다.
- 설명문은 사실 그대로만(다운로드 수·"모든 모드 지원" 같은 표현 금지).

## 6. 직접 내려받기 판과 함께 쓸 때 (T-165)
- 창작마당 판과 GitHub Release zip 은 같은 packageId(`modlang.companion`)다. 창작마당 설명에 「직접 설치했던 분은 `Mods/modLang_Companion` 폴더를 먼저 지운 뒤 구독」 한 줄을 넣는다(README 「나중에 Steam 창작마당 판으로 옮기기」).
- 창작마당 판에는 `About/PublishedFileId.txt` 가 생기지만 직접 배포 zip 에는 넣지 않는다(`tools/make_release.sh` 가 있으면 멈춤 — 업로드용 복사본 폴더에만 둔다).
- 창작마당 판은 새 판 알림을 띄우지 않는다(`ModMetaData.OnSteamWorkshop`). 두 판의 `modVersion` 은 같게 유지한다.

## 확인 기록
- 2026-12-31: 2.2.0 릴리스 zip 을 게임 1.7(`rimworld-server/game17`, 격리 컨테이너)에서 Harmony·공식 확장과 함께 로딩 — status ok · load_errors 0 · `[modLang] ready`. 화면·서버 통신은 1.7 에서 미확인(오너가 게임에서 확인).
