# Release scripts

These are the scripts the code owner uses to package and ship each Windows build. They're kept here so they survive a lost session.
Paths inside are written for the build container (Source at `/home/claude/k/Kodiak Cleaner/Source`, a clone of the repo at
`/home/claude/kodiakcleaner`, the shared project folder at `/mnt/project-files`). Adjust them for a new setup.

## Review builds (Ted, 2026-12-10)
A build Ted tries on his PC before "push" is numbered from the last released version plus a fourth part, never from the version
it becomes: `bash review-version.sh` prints the next one (0.9.61.2 while 0.9.61 is the latest release). Set it in version.json for
the review build only, and put the MSI parts in `/mnt/project-files/review/<that number>/`. The pushed build gets the next
three-part number (0.9.62), which the update check offers and whose MSI replaces the review's exe, settings kept.

## Order for a release V (previous PV, Linux LV)
1. In Source: apply patches, move CHANGELOG [Unreleased] under `## [V Dev] - date`, set version.json, run
   `dotnet test tests/KodiakCleaner.Core.Tests -p:EnableWindowsTargeting=true`, publish, `bash installer/package-linux.sh publish dist-out`,
   commit and `git tag vV-dev`.
2. `bash winrel.sh V PV <linux dist dir> <screenshot.png> "<what's new line>" <tested.md>`: builds release-V in the project folder.
   Copy the Mac DMG and ZIP over from release-PV.
3. In the repo clone: `git fetch origin main && git merge --ff-only origin/main`.
4. `bash stage.sh V LV && SELF_SITE=1 bash finish-nopush.sh V LV PV` (website tests must say `# fail 0`).
5. Known traps, fix before pushing:
   - Staging drops `.claude/settings.json` and can copy stale site screenshots: `git checkout origin/main -- .claude/settings.json website/src/assets/images/screens`,
     then `node build.mjs` and `node --test` in website/ and commit.
   - Check `website/content/mac` still shows the current Mac version.
   - The CI workflow lives in Source/.github/workflows/build.yml (keep `continue-on-error` and `retention-days: 2` on the artifact upload).
   - If origin moved (the website thread pushes too): rebase, take theirs for website/public, rebuild and rerun the site tests.
6. `git push origin main` and wait for Build MSI and Publish Downloads and Website to go green.
7. `KC_WORKING_COPY=<the project folder's working copy of the app> bash sync-after.sh V PV` updates the project's website, repo copy and
   that working copy (changed files and dist/). Keep only the newest two release-<ver> folders.

## Windows files are no longer committed (2026-12-06)

releases/Windows-<ver>-<channel>/ isn't committed any more (each release added ~150 MB to the repository). On a push to main,
Publish Downloads and Website runs `.github/scripts/fetch-windows-build.sh`, which waits for the Build MSI run of the same commit
and takes its MSI and Portable ZIP from the artifact (kept 14 days); Create GitHub Release does the same. A version bump in
source/version.json starts the publish. The scripts here that still copy Windows files into releases/ should skip that step.
Linux and Mac files stay in releases/ (about 6 MB).
