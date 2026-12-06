#!/usr/bin/env bash
# Regenerates website/src/clean-items.json (run from source/ on Linux after adding or changing a Cleaner item).
# The catalog lists program and browser items only when their folders exist, so this makes a stand-in home folder with
# every folder the catalog looks for, then runs CleanItemList with HOME pointing at it. Nothing outside the temp folder is touched.
set -euo pipefail
OUT=$(realpath -m "${1:-../website/src/clean-items.json}")
FAKE=$(mktemp -d); trap 'rm -rf "${FAKE:?}"' EXIT
python3 - "$FAKE" src/KodiakCleaner.Core/Cleaning/CleanCatalog.cs src/KodiakCleaner.Core/Cleaning/CleanCatalog.More.cs <<'PY'
import os, re, sys
home, *files = sys.argv[1:]
src = "".join(open(f).read() for f in files)
local, roam = os.path.join(home, ".local/share"), os.path.join(home, ".config")
for fn, base in (("Local", local), ("Roaming", roam)):
    for m in re.finditer(fn + r'\(@?"([^"]+)"\)', src):
        os.makedirs(os.path.join(base, m.group(1)), exist_ok=True)
for m in re.finditer(r'"([\w.]+_)"', src):  # Microsoft Store packages
    os.makedirs(os.path.join(local, "Packages", m.group(1) + "x"), exist_ok=True)
for edition in ("Opera Stable", "Opera GX Stable"):
    os.makedirs(os.path.join(roam, "Opera Software\\" + edition), exist_ok=True)
for d in ("C:\\/AMD", "C:\\/NVIDIA", "Steam"):  # ProgramFiles and C:\ are relative off Windows
    os.makedirs(os.path.join(home, d), exist_ok=True)
open(os.path.join(home, "Steam", "steam.exe"), "w").close()
PY
dotnet build tools/CleanItemList -c Release -p:EnableWindowsTargeting=true >/dev/null
DLL=$(realpath tools/CleanItemList/bin/Release/net10.0/CleanItemList.dll)
(cd "$FAKE" && HOME="$FAKE" dotnet "$DLL" "$OUT")
