# Builds KodiakCleaner.exe, the MSI and the portable ZIP on Windows with the .NET 10 SDK.
# The version and channel come from version.json.
#
#   .\build.ps1            packages are named after the channel in version.json: KodiakCleaner-Beta-Setup.msi etc.
#   .\build.ps1 -Release   release build (tagged CI builds): also runs the release checks below
#
# Release builds, and every Beta or Stable build, refuse to build with the test supporter key or without a
# CHANGELOG.md entry for this version.
param([switch]$Release)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

$info = Get-Content version.json -Raw | ConvertFrom-Json
$version = $info.version
$channel = $info.channel.ToLower()
$label = (Get-Culture).TextInfo.ToTitleCase($channel)
$versionName = if ($channel -eq "stable") { $version } else { "$version $label" }
if ($channel -ne "stable" -and [version]$info.targetStable -gt [version]"1.0.0") { $versionName += " (for $($info.targetStable))" }
# Package names keep the same name every release (Ted's standard, 0.8.31), so GitHub download links keep working:
# KodiakCleaner-Dev-Setup.msi (Docs\Download.url links it) and KodiakCleaner-Dev-Portable.zip. The version is in the
# release tag.
$product = "KodiakCleaner"
$branch = $label

if ($Release -or $channel -ne "dev") {
    if (-not (Test-Path keys/supporter-public.pem)) {
        Write-Error "Release builds need Ted's supporter public key (keys/supporter-public.pem). Run: dotnet run --project tools/SupporterCodes -- make-key"
    }
    if (-not (Select-String -Path CHANGELOG.md -SimpleMatch "## [$versionName]" -Quiet)) {
        Write-Error "CHANGELOG.md has no '## [$versionName]' section. Add one before releasing."
    }
}

dotnet test tests/KodiakCleaner.Core.Tests -c Release
if ($LASTEXITCODE) { exit $LASTEXITCODE }

Remove-Item publish -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish src/KodiakCleaner.App -c Release -r win-x64 -o publish
if ($LASTEXITCODE) { exit $LASTEXITCODE }

# The seven Docs files (Changelog.txt, Download.url, ...) go in publish\Docs: the MSI installs them and both ZIPs carry them.
# publish\Portable gets the Portable ZIP's own top-level files (Ted, 2026-11-27): Download Kodiak Cleaner.url, Kodiak Cleaner
# Homepage.url and <version>.txt, e.g. 0.9.13.txt (exact version + every change). The MSI doesn't install them.
Remove-Item publish\Portable -Recurse -Force -ErrorAction SilentlyContinue
dotnet run --project tools/MakeDocs -- publish\Docs $channel publish\Portable
if ($LASTEXITCODE) { exit $LASTEXITCODE }

dotnet build installer/KodiakCleaner.Installer.wixproj -c Release -p:PublishDir="$PSScriptRoot\publish\"
if ($LASTEXITCODE) { exit $LASTEXITCODE }

New-Item -ItemType Directory -Force dist | Out-Null
# dist\ gets the bare MSI for the GitHub release (Ted, 0.8.31); it installs the Docs folder itself. No Setup ZIP since 0.8.37 (Ted).
$msi = Get-ChildItem installer\bin -Recurse -Filter "$product-$version-x64.msi" | Select-Object -First 1
if (-not $msi) { Write-Error "The MSI wasn't built." }
Copy-Item $msi.FullName "dist\$product-$branch-Setup.msi" -Force
Remove-Item "dist\$product-$branch-Setup.zip" -ErrorAction SilentlyContinue # left over from builds before 0.8.37

# Portable ZIP: the app, its shortcuts and <version>.txt, plus the Docs folder. Never tests, tools, keys or store assets.
# No kodiak.cmd (Ted, 0.9.31): the app writes it beside the exe when Run Kodiak Cleaner From the Command Line is on.
$files = @("publish\KodiakCleaner.exe", "publish\Docs") + (Get-ChildItem publish\Portable | ForEach-Object FullName)
Compress-Archive -Path $files -DestinationPath "dist\$product-$branch-Portable.zip" -Force

Get-ChildItem dist | ForEach-Object { Write-Host "Output: $($_.FullName)" }
