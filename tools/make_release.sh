#!/usr/bin/env bash
# 직접 내려받기용 릴리스 zip 만들기(T-165). GitHub Release 에 올릴 파일을 dist/ 에 만든다 — 올리기·push 는 하지 않는다.
#
#   tools/make_release.sh            # 커밋된 상태 그대로 묶기(작업 트리가 깨끗해야 함)
#   tools/make_release.sh --dirty    # 시험용: 미커밋 변경이 있어도 묶기(이름에 -dirty)
#
# 결과: dist/modLang-companion-<판>.zip + .zip.sha256(sha256sum 형식)
# zip 안: modLang_Companion/{About/About.xml, About/Preview.png, 1.6/Assemblies/ModlangCompanion.dll, Languages/**, LICENSE, THIRD_PARTY_NOTICES.md, README.md}
# 판은 About/About.xml <modVersion>. Source/UpdateCheckLogic.cs CurrentVersion 과 다르면 멈춘다.
# DLL 은 이 스크립트가 빌드하지 않는다 — 먼저 ./verify.sh(rc=0)로 빌드·로딩 확인 뒤 커밋한 DLL 을 묶는다.
set -euo pipefail
cd "$(dirname "$0")/.."
ROOT=$(pwd)

DIRTY=0
[ "${1:-}" = "--dirty" ] && DIRTY=1

VERSION=$(python3 -I - "$ROOT/About/About.xml" <<'PY'
import sys, xml.etree.ElementTree as ET
v = ET.parse(sys.argv[1]).getroot().findtext("modVersion") or ""
print(v.strip())
PY
)
[[ "$VERSION" =~ ^[0-9]+(\.[0-9]+){1,3}$ ]] || { echo "FAIL: About.xml modVersion 이 숫자 판이 아님: '$VERSION'" >&2; exit 1; }

CODE_VERSION=$(sed -n 's/.*const string CurrentVersion = "\([^"]*\)".*/\1/p' Source/UpdateCheckLogic.cs)
[ "$CODE_VERSION" = "$VERSION" ] || { echo "FAIL: UpdateCheckLogic.CurrentVersion($CODE_VERSION) != About.xml modVersion($VERSION)" >&2; exit 1; }

INCLUDE=(About/About.xml About/Preview.png 1.6/Assemblies/ModlangCompanion.dll Languages LICENSE THIRD_PARTY_NOTICES.md README.md)
for p in "${INCLUDE[@]}"; do [ -e "$p" ] || { echo "FAIL: 없음: $p" >&2; exit 1; }; done
[ ! -e About/PublishedFileId.txt ] || { echo "FAIL: About/PublishedFileId.txt 가 있음(창작마당 항목 id — 직접 배포 zip 에 넣지 않음)" >&2; exit 1; }

SUFFIX=""
if [ -n "$(git status --porcelain -- "${INCLUDE[@]}" Source)" ]; then
  if [ "$DIRTY" = 1 ]; then SUFFIX="-dirty"; echo "경고: 미커밋 변경 포함(--dirty)" >&2
  else echo "FAIL: 묶을 파일·Source 에 미커밋 변경이 있음(시험이면 --dirty)" >&2; git status --short -- "${INCLUDE[@]}" Source >&2; exit 1; fi
fi
COMMIT=$(git rev-parse HEAD)

# DLL 이 소스보다 오래됐으면(빌드 안 하고 소스만 고침) 멈춘다 — 커밋 시각이 아니라 마지막으로 바뀐 커밋으로 판단.
LAST_SRC=$(git log -1 --format=%ct -- Source)
LAST_DLL=$(git log -1 --format=%ct -- 1.6/Assemblies/ModlangCompanion.dll)
if [ "$DIRTY" = 0 ] && [ "${LAST_DLL:-0}" -lt "${LAST_SRC:-0}" ]; then
  echo "FAIL: Source 가 DLL 보다 나중에 커밋됨 — ./verify.sh 로 다시 빌드해 DLL 을 같은 커밋에 넣을 것" >&2; exit 1
fi

mkdir -p dist
NAME="modLang-companion-${VERSION}${SUFFIX}"
ZIP="dist/${NAME}.zip"
rm -f "$ZIP" "$ZIP.sha256"

# 결정적 zip: 이름순, 고정 시각(마지막 커밋 시각), 권한 0644/0755.
python3 -I - "$ROOT" "$ZIP" "$(git log -1 --format=%ct)" "${INCLUDE[@]}" <<'PY'
import os, sys, time, zipfile
root, out, ts, *inc = sys.argv[1:]
t = time.gmtime(int(ts))[:6]
TOP = "modLang_Companion"
files = []
for p in inc:
    full = os.path.join(root, p)
    if os.path.isdir(full):
        for d, _, fs in os.walk(full):
            for f in fs:
                files.append(os.path.relpath(os.path.join(d, f), root))
    else:
        files.append(p)
files = sorted(set(f.replace(os.sep, "/") for f in files))
bad = [f for f in files if f.endswith((".pdb", ".cs", ".csproj")) or "/obj/" in f or "/bin/" in f or f.startswith(".")]
if bad:
    sys.exit("FAIL: 넣으면 안 되는 파일: " + ", ".join(bad))
with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    dirs = sorted({"/".join(f.split("/")[:i]) for f in files for i in range(1, f.count("/") + 1)})
    for d in [""] + dirs:
        zi = zipfile.ZipInfo(f"{TOP}/{d}/" if d else f"{TOP}/", t)
        zi.external_attr = (0o40755 << 16) | 0x10
        z.writestr(zi, b"")
    for f in files:
        zi = zipfile.ZipInfo(f"{TOP}/{f}", t)
        zi.compress_type = zipfile.ZIP_DEFLATED
        zi.external_attr = 0o100644 << 16
        with open(os.path.join(root, f), "rb") as fh:
            z.writestr(zi, fh.read())
print(f"{len(files)} files")
PY

(cd dist && sha256sum "${NAME}.zip" > "${NAME}.zip.sha256")

# 검증: 풀어서 필수 파일·모드 폴더 모양·About.xml 판·DLL 동일성 확인.
CHECK=$(mktemp -d)
trap 'rm -rf "$CHECK"' EXIT
python3 -I - "$ZIP" "$CHECK" "$VERSION" "$ROOT/1.6/Assemblies/ModlangCompanion.dll" <<'PY'
import hashlib, sys, zipfile, xml.etree.ElementTree as ET
zp, dest, ver, dll = sys.argv[1:]
with zipfile.ZipFile(zp) as z:
    names = z.namelist()
    assert all(n.startswith("modLang_Companion/") for n in names), "top folder"
    assert not any(".." in n or n.startswith("/") for n in names), "unsafe path"
    z.extractall(dest)
base = dest + "/modLang_Companion/"
need = ["About/About.xml", "About/Preview.png", "1.6/Assemblies/ModlangCompanion.dll",
        "Languages/English/Keyed/Modlang.xml", "Languages/Korean/Keyed/Modlang.xml", "LICENSE", "README.md", "THIRD_PARTY_NOTICES.md"]
for n in need:
    open(base + n, "rb").close()
root = ET.parse(base + "About/About.xml").getroot()
assert root.findtext("packageId") == "modlang.companion", "packageId"
assert (root.findtext("modVersion") or "").strip() == ver, "modVersion"
assert "Ludeon" in (root.findtext("description") or ""), "Ludeon notice"
h = lambda p: hashlib.sha256(open(p, "rb").read()).hexdigest()
assert h(base + "1.6/Assemblies/ModlangCompanion.dll") == h(dll), "dll differs"
print("zip check OK:", len(names), "entries")
PY

SHA=$(cut -d' ' -f1 "dist/${NAME}.zip.sha256")
echo "OK: $ZIP"
echo "sha256: $SHA"
echo "commit: $COMMIT  version: $VERSION"
cat <<EOF

# 공개 결정 뒤 오너가 실행(이 스크립트는 실행하지 않음):
gh release create v${VERSION} \\
  --repo ModLang-app/modlang-companion \\
  --target ${COMMIT} \\
  --title "modLang Companion ${VERSION}" \\
  --notes-file <(sed -n '/^## /,\$p' release/CHANGELOG.md | awk 'NR>1 && /^## /{exit} {print}') \\
  ${ZIP} ${ZIP}.sha256
EOF
