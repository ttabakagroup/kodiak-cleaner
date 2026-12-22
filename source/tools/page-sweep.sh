#!/usr/bin/env bash
# Page sweep (audit 2026-12-22): builds the app, opens every page twice under Wine and writes how long each took and every error,
# failed binding and pop-up (src/KodiakCleaner.App/PageSweep.cs). Exits 1 when it found a problem. The Windows twin of the Linux
# edition's tools/ui_check.py. Needs `sudo tools/container/setup.sh --wine` first.
# Usage: tools/page-sweep.sh [report.txt]   (default /tmp/kodiak-page-sweep.txt)
set -uo pipefail
cd "$(dirname "$0")/.."
report="$(realpath -m "${1:-/tmp/kodiak-page-sweep.txt}")"
work="$(mktemp -d /tmp/kodiak-sweep.XXXXXX)"
unset TMPDIR # Wine crashes with it set
export WINEPREFIX="${WINEPREFIX:-/tmp/kodiak-container/wineprefix}" WINEDEBUG=-all DISPLAY="${DISPLAY:-:97}"
pgrep -x Xvfb >/dev/null || { Xvfb "$DISPLAY" -screen 0 1600x1000x24 >/dev/null 2>&1 & sleep 1; }
# Wine can't start an uncompressed single file, so the sweep uses the compressed one. The copy is portable (settings beside it).
dotnet publish src/KodiakCleaner.App -c Release -r win-x64 --self-contained -p:EnableCompressionInSingleFile=true -o "$work" >/dev/null || exit 2
rm -f "$report"
KODIAK_PAGE_SWEEP="$(winepath -w "$report")" timeout 900 wine "$work/KodiakCleaner.exe" </dev/null >/dev/null 2>&1
code=$?
if [ ! -s "$report" ]; then echo "The sweep didn't finish (exit $code)."; exit 2; fi
cat "$report"
rm -rf "$work"
[ "$code" -eq 0 ] || exit 1
