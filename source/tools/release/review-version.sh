#!/usr/bin/env bash
# The version number for the next Windows review build (Ted, 2026-12-10: "if I install an update locally before pushing it, I
# want it to have an older number; when you push it, it gets the latest number without overriding anything").
#
# A review build is numbered from the LAST RELEASED version (origin/main's source/version.json) plus a fourth part, never from
# the version it will become: work for 0.9.62 is reviewed as 0.9.61.1, 0.9.61.2, ... and pushed as 0.9.62. So:
#   - the in-app update check offers the pushed 0.9.62 to a review copy (0.9.62 > 0.9.61.x),
#   - the website MSI replaces the review exe (file version 0.9.62.0 > 0.9.61.x), settings kept (same MajorUpgrade),
#   - a review never looks newer than a release, so nothing is ever skipped.
# The fourth part counts up across every review folder made from that release, whichever thread made it.
#
#   tools/release/review-version.sh [repo-dir] [review-dir]     prints e.g. 0.9.61.3
# Put it in source/version.json for the review build only; the pushed build gets the next three-part number.
set -euo pipefail
REPO="${1:-$(git rev-parse --show-toplevel)}"
REVIEW="${2:-/mnt/project-files/review}"
git -C "$REPO" fetch -q origin main 2>/dev/null || true
released=$(git -C "$REPO" show origin/main:source/version.json | sed -n 's/.*"version"[[:space:]]*:[[:space:]]*"\([0-9.]*\)".*/\1/p')
[[ "$released" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "Couldn't read the released version from origin/main" >&2; exit 1; }
last=0
for d in "$REVIEW"/"$released".*/; do
  [ -d "$d" ] || continue
  n=$(basename "$d"); n=${n#"$released".}
  [[ "$n" =~ ^[0-9]+$ ]] && (( n > last )) && last=$n
done
echo "$released.$((last + 1))"
