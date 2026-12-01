# 제3자 고지 / Third-party notices

modLang Companion 배포 zip(`modLang-companion-<판>.zip`)에 **들어 있는 것**은 아래뿐입니다.
The release zip contains only:

| 파일 / File | 출처 / Origin | 라이선스 / License |
|---|---|---|
| `1.6/Assemblies/ModlangCompanion.dll` | 이 저장소 `Source/` 를 빌드한 것(처음부터 새로 작성 — 다른 모드·게임 코드 없음) / built from `Source/` in this repository, written from scratch | MIT (`LICENSE`) |
| `About/About.xml`, `Languages/**` | 이 저장소 / this repository | MIT (`LICENSE`) |
| `About/Preview.png` | 이 저장소용으로 만든 그림(글자와 선만, 게임 그림 없음) / made for this repository (text and lines only, no game art) | MIT (`LICENSE`) |
| `LICENSE`, `THIRD_PARTY_NOTICES.md`, `README.md` | 이 저장소 / this repository | MIT (`LICENSE`) |

## 들어 있지 않은 것 / Not included
- **Harmony**: 쓰지 않습니다(의존 모드 없음). / Not used; no dependency.
- **RimWorld·Unity 어셈블리**(`Assembly-CSharp.dll`, `UnityEngine.*.dll`): 빌드할 때만 참조하고 배포하지 않습니다(`Private=false`). 게임에 이미 들어 있습니다. / Referenced at build time only and never shipped.
- **Microsoft.NETFramework.ReferenceAssemblies**(NuGet, MIT): 빌드용 참조 어셈블리. 배포물에 들어가지 않습니다(`PrivateAssets=all`). / Build-time reference assemblies only.
- **글꼴 / Fonts**: 넣지 않습니다. 화면 글자는 게임 글꼴을 씁니다. / None bundled; the game's fonts are used.

## 상표 / Trademarks
Portions of the materials used to create this content/mod are trademarks and/or copyrighted works of Ludeon Studios Inc. All rights reserved by Ludeon. This content/mod is not official and is not endorsed by Ludeon.

"RimWorld" 는 Ludeon Studios 의 상표입니다. modLang 은 Ludeon Studios 와 관계가 없습니다.

## 실행 중에 받는 것 / Downloaded at runtime (not in the zip)
- modLang 번역팩(`modLang_Korean_Pack`)·호환 패치(`modLang_CompatPatches`)는 사용자가 누를 때 modlang.app 에서 받아 내 PC 에 만드는 별도 로컬 모드입니다. 번역팩 안 원작 모드 출처·라이선스는 그 팩의 `LICENSE_ATTRIBUTION/` 에 있습니다. 이 zip 에는 들어 있지 않습니다.
- The modLang translation pack and compatibility patches are separate local mods created on your PC from modlang.app when you ask for them; their attribution is in the pack's `LICENSE_ATTRIBUTION/` folder.
