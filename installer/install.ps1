# KarlsonMP (modded) installer for Windows.
# Downloads the libraries the official KarlsonMP needs, then drops the modded files on top.
#
#   install.bat                       install (double click it)
#   uninstall.bat                     put the official KarlsonMP files back
#   powershell -ExecutionPolicy Bypass -File install.ps1 [-Uninstall] [-LoadsonDir <path>]
param(
    [switch]$Uninstall,
    [string]$LoadsonDir = ""
)
$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue" # the progress bar makes Invoke-WebRequest painfully slow on PowerShell 5
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$Api = "https://raw.githubusercontent.com/karlsonmodding/KarlsonMP/refs/heads/deploy"
$ModdedFiles = @("KarlsonMP.dll", "Preloader.dll", "RiptideNetworking.dll", "karlsonmp.bundle")

function Fail($msg) {
    Write-Host "Error: $msg" -ForegroundColor Red
    exit 1
}
function Md5($path) { (Get-FileHash -Algorithm MD5 -LiteralPath $path).Hash.ToLowerInvariant() }

# ---- Loadson folder ----
if ($LoadsonDir -eq "") {
    $appData = [Environment]::GetFolderPath("ApplicationData")
    if (-not $appData) { $appData = $env:APPDATA }
    if (-not $appData) { Fail "can't find your AppData folder, pass -LoadsonDir <path to Loadson>" }
    $LoadsonDir = Join-Path $appData "Loadson"
    if (-not (Test-Path -LiteralPath $LoadsonDir)) {
        Fail "Loadson isn't installed (no $LoadsonDir).`n  Install Loadson and start Karlson through it once, then run this again."
    }
} elseif (-not (Test-Path -LiteralPath $LoadsonDir)) {
    Fail "$LoadsonDir doesn't exist"
}
$LoadsonDir = (Resolve-Path -LiteralPath $LoadsonDir).Path
$KmpDir = Join-Path $LoadsonDir "KarlsonMP"
Write-Host "Loadson folder: $LoadsonDir"

if (Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -like "Karlson*" }) {
    Write-Host "Karlson is running. Close it first, Windows won't let us replace files it has open." -ForegroundColor Yellow
    Fail "close Karlson and run this again"
}

# ---- find the modded files (not needed to uninstall) ----
$payload = $null
if (-not $Uninstall) {
    $scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
    foreach ($c in @((Join-Path $scriptDir "KMP"), (Join-Path $scriptDir "..\build\KMP"), $scriptDir)) {
        $all = $true
        foreach ($f in $ModdedFiles) { if (-not (Test-Path -LiteralPath (Join-Path $c $f))) { $all = $false } }
        if ($all) { $payload = (Resolve-Path -LiteralPath $c).Path; break }
    }
    if (-not $payload) {
        Fail "the modded files ($($ModdedFiles -join ', ')) aren't next to this script.`n  Put them in a KMP folder next to install.bat, or build the mod first (they end up in build\KMP)."
    }
}

# ---- official file list + hashes ----
Write-Host "Getting the official KarlsonMP file list..."
try {
    $hashmapRaw = (Invoke-WebRequest -UseBasicParsing -Uri "$Api/hashmap").Content
} catch {
    Fail "couldn't reach GitHub ($Api). Check your internet connection."
}
if ($hashmapRaw -is [byte[]]) { $hashmapRaw = [Text.Encoding]::UTF8.GetString($hashmapRaw) }
$hashmap = [ordered]@{}
foreach ($line in ($hashmapRaw -split "`n")) {
    $line = $line.Trim()
    if ($line -eq "") { continue }
    $parts = $line.Split(":")
    $hashmap[$parts[0]] = $parts[1].ToLowerInvariant()
}

$tmp = Join-Path ([IO.Path]::GetTempPath()) ("kmp-install-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $tmp | Out-Null
New-Item -ItemType Directory -Path $KmpDir -Force | Out-Null

function Get-Official($file, $hash) {
    $dest = Join-Path $KmpDir $file
    if ((Test-Path -LiteralPath $dest) -and ((Md5 $dest) -eq $hash)) {
        Write-Host "  $file (already up to date)"
        return
    }
    $t = Join-Path $tmp $file
    try {
        Invoke-WebRequest -UseBasicParsing -Uri "$Api/files/$file" -OutFile $t
    } catch {
        Fail "download failed: $file"
    }
    if ((Md5 $t) -ne $hash) { Fail "$file downloaded corrupted (hash mismatch), try again" }
    Move-Item -LiteralPath $t -Destination $dest -Force
    Write-Host "  $file (downloaded)"
}

try {
    if ($Uninstall) {
        Write-Host "Restoring the official KarlsonMP files..."
        foreach ($f in $hashmap.Keys) {
            if ($ModdedFiles -contains $f) { Get-Official $f $hashmap[$f] }
        }
        Remove-Item -LiteralPath (Join-Path $KmpDir "modded-install.txt") -ErrorAction SilentlyContinue
        Write-Host "Done. You're back on the official KarlsonMP (your settings, hotbar.txt etc. were left alone)." -ForegroundColor Green
        exit 0
    }

    # ---- install ----
    Write-Host "Downloading the libraries KarlsonMP needs..."
    foreach ($f in $hashmap.Keys) {
        if ($ModdedFiles -contains $f) { continue } # these come from the modded build
        Get-Official $f $hashmap[$f]
    }

    Write-Host "Copying the modded KarlsonMP files..."
    $marker = @("KarlsonMP (modded) installed $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
    foreach ($f in $ModdedFiles) {
        $dest = Join-Path $KmpDir $f
        Copy-Item -LiteralPath (Join-Path $payload $f) -Destination $dest -Force
        Write-Host "  $f"
        $marker += "${f}:$(Md5 $dest)"
    }
    Set-Content -LiteralPath (Join-Path $KmpDir "modded-install.txt") -Value $marker

    Write-Host "Installed into $KmpDir" -ForegroundColor Green
    Write-Host "Start Karlson through Loadson and click `"Open KarlsonMP`"."
} finally {
    Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
}
