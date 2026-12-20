# Builds dist\KarlsonMP-modded.zip: the 4 modded files + the Windows and Linux installers, ready to hand out.
# Build the client and Preloader first (their files land in build\KMP).
$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$src = Join-Path $root "build\KMP"
$files = @("KarlsonMP.dll", "Preloader.dll", "RiptideNetworking.dll", "karlsonmp.bundle")
foreach ($f in $files) {
    if (-not (Test-Path -LiteralPath (Join-Path $src $f))) {
        Write-Host "Error: $src\$f is missing, build the client and Preloader first (see README)" -ForegroundColor Red
        exit 1
    }
}
$out = Join-Path $root "dist"
$stage = Join-Path $out "KarlsonMP-modded"
$zip = Join-Path $out "KarlsonMP-modded.zip"
Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath $zip -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Path (Join-Path $stage "KMP") -Force | Out-Null
foreach ($f in $files) { Copy-Item -LiteralPath (Join-Path $src $f) -Destination (Join-Path $stage "KMP") }
foreach ($f in @("install.sh", "install.ps1", "install.bat", "uninstall.bat", "INSTALL.txt")) {
    Copy-Item -LiteralPath (Join-Path $root "installer\$f") -Destination $stage
}
Compress-Archive -Path $stage -DestinationPath $zip
Remove-Item -LiteralPath $stage -Recurse -Force
Write-Host "Made $zip"
