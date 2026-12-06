#!/usr/bin/env bash
# Puts this commit's Windows MSI and Portable ZIP in releases/Windows-<version>-<channel>/, taken from the Build MSI
# workflow's artifact instead of from git (clarity review, 2026-12-06: each release added ~150 MB to the repository).
# The Build MSI run for this commit is waited for when one is running; a commit that didn't start one (website or
# Linux/Mac only) uses the newest successful Build MSI run on main. A Windows folder already in git is used as it is.
# Needs GH_TOKEN (actions: read) and GITHUB_REPOSITORY, GITHUB_SHA.
set -euo pipefail
ver=$(jq -r .version source/version.json); channel=$(jq -r .channel source/version.json | tr A-Z a-z)
label=$(tr '[:lower:]' '[:upper:]' <<<"${channel:0:1}")${channel:1}
dir="releases/Windows-$ver-$channel"
if [ -f "$dir/KodiakCleaner-$label-Setup.msi" ] && [ -f "$dir/KodiakCleaner-$label-Portable.zip" ]; then
  echo "Using $dir from the repository."; exit 0
fi
api() { gh api -H "Accept: application/vnd.github+json" "$@"; }
run=""
for try in $(seq 1 60); do   # up to 30 minutes for this commit's build
  read -r id status conclusion < <(api "repos/$GITHUB_REPOSITORY/actions/workflows/build.yml/runs?head_sha=$GITHUB_SHA&per_page=1" \
    -q '.workflow_runs[0] | "\(.id // "") \(.status // "") \(.conclusion // "")"' || echo "")
  if [ -z "${id:-}" ]; then break; fi
  if [ "$status" = completed ]; then
    [ "$conclusion" = success ] || { echo "::error::Build MSI for this commit ended with '$conclusion', so there is no Windows build to publish."; exit 1; }
    run=$id; break
  fi
  echo "Waiting for Build MSI run $id ($status)..."; sleep 30
done
if [ -z "$run" ]; then
  run=$(api "repos/$GITHUB_REPOSITORY/actions/workflows/build.yml/runs?branch=main&status=success&event=push&per_page=1" -q '.workflow_runs[0].id // ""')
  [ -n "$run" ] || { echo "::error::No successful Build MSI run on main to take the Windows downloads from."; exit 1; }
  echo "This commit didn't build Windows; using the newest successful Build MSI run on main ($run)."
fi
art=$(api "repos/$GITHUB_REPOSITORY/actions/runs/$run/artifacts?per_page=100" \
  -q "[.artifacts[] | select(.expired | not) | select(.name | startswith(\"KodiakCleaner-v$ver-\")) | select(.name | contains(\"-msix-\") | not)][0].id // \"\"")
[ -n "$art" ] || { echo "::error::Build MSI run $run has no unexpired KodiakCleaner-v$ver-* artifact (version.json says $ver)."; exit 1; }
mkdir -p "$dir"
api "repos/$GITHUB_REPOSITORY/actions/artifacts/$art/zip" > /tmp/windows-build.zip
unzip -o -j /tmp/windows-build.zip "KodiakCleaner-$label-Setup.msi" "KodiakCleaner-$label-Portable.zip" -d "$dir"
ls -l "$dir"
