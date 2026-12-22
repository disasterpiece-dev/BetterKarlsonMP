# Publishes the client you just built (build\KMP) to the "deploy" branch of this repo on GitHub.
# Everyone's game downloads it the next time they click KarlsonMP (see Preloader\UpdateConfig.cs).
#
#   powershell -ExecutionPolicy Bypass -File installer\deploy.ps1         (asks before pushing)
#   powershell -ExecutionPolicy Bypass -File installer\deploy.ps1 -Yes    (doesn't ask)
#   powershell -ExecutionPolicy Bypass -File installer\deploy.ps1 -Beta   (pushes to "deploy-beta": only players on the beta channel get it)
#   powershell -ExecutionPolicy Bypass -File installer\deploy.ps1 -Promote (copies deploy-beta to deploy byte for byte: everyone gets the build you tested)
param([switch]$Yes, [switch]$Beta, [switch]$Promote)
$ErrorActionPreference = "Stop"
if ($Promote -and $Beta) { Write-Host "error: -Promote copies deploy-beta to deploy, it can't go with -Beta" -ForegroundColor Red; exit 1 }
$Branch = if ($Beta) { "deploy-beta" } else { "deploy" }

$Files = @("KarlsonMP.dll", "Preloader.dll", "RiptideNetworking.dll", "karlsonmp.bundle")
$Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$Build = Join-Path $Root "build\KMP"
function Fail($msg) { Write-Host "error: $msg" -ForegroundColor Red; exit 1 }
function RunGit { & git @args; if ($LASTEXITCODE -ne 0) { throw "git $($args -join ' ') failed" } }

if (-not (Get-Command git -ErrorAction SilentlyContinue)) { Fail "git isn't installed (https://git-scm.com)" }
& git -C $Root rev-parse --git-dir *> $null; if ($LASTEXITCODE -ne 0) { Fail "$Root isn't a git repo" }
& git -C $Root remote get-url origin *> $null; if ($LASTEXITCODE -ne 0) { Fail "this repo has no 'origin' remote (the GitHub repo to push to)" }
if ($Promote) {
    & git -C $Root ls-remote --exit-code --heads origin deploy-beta *> $null
    if ($LASTEXITCODE -ne 0) { Fail "there's no deploy-beta branch to promote (deploy with -Beta first)" }
    RunGit -C $Root fetch -q origin "+refs/heads/deploy-beta:refs/kmp/promote-beta"
} else {
    foreach ($f in $Files) { if (-not (Test-Path -LiteralPath (Join-Path $Build $f))) { Fail "$Build\$f is missing. Build the client first (README, section 3.1)." } }
}

$Work = Join-Path ([IO.Path]::GetTempPath()) ("kmp-deploy-" + [guid]::NewGuid().ToString("N"))
try {
    Write-Host "Getting the $Branch branch..."
    & git -C $Root ls-remote --exit-code --heads origin $Branch *> $null
    if ($LASTEXITCODE -eq 0) {
        RunGit -C $Root fetch -q origin $Branch
        RunGit -C $Root worktree add -q --force -B $Branch $Work FETCH_HEAD
    } else {
        Write-Host "(no $Branch branch yet, making one)"
        RunGit -C $Root worktree add -q --force --detach $Work
        RunGit -C $Work checkout -q --orphan $Branch
        & git -C $Work rm -rfq . *> $null
        RunGit -C $Work clean -fdxq
    }

    $filesDir = Join-Path $Work "files"
    if (Test-Path $filesDir) { Remove-Item -Recurse -Force $filesDir }
    New-Item -ItemType Directory -Path $filesDir | Out-Null
    $lines = @()
    if ($Promote) {
        Write-Host "Copying the beta build..."
        RunGit -C $Work checkout -q refs/kmp/promote-beta -- files hashmap
        & git -C $Root update-ref -d refs/kmp/promote-beta *> $null
        foreach ($l in [IO.File]::ReadAllLines((Join-Path $Work "hashmap"))) {
            if ($l.Trim().Length -eq 0) { continue }
            $f, $h = $l.Split(':', 2)
            $actual = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $filesDir $f)).Hash.ToLowerInvariant()
            if ($actual -ne $h.Trim()) { Fail "files/$f on deploy-beta doesn't match its hash, not promoting" }
            $lines += $l
        }
    } else {
        foreach ($f in $Files) {
            Copy-Item -LiteralPath (Join-Path $Build $f) -Destination (Join-Path $filesDir $f) -Force
            $h = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $filesDir $f)).Hash.ToLowerInvariant()
            $lines += "${f}:$h"
        }
        [IO.File]::WriteAllText((Join-Path $Work "hashmap"), (($lines -join "`n") + "`n"))
    }
    [IO.File]::WriteAllText((Join-Path $Work "README.md"), "# $Branch branch`n`nMade by ``installer/deploy.sh`` / ``installer/deploy.ps1``, don't edit by hand.`nThe KarlsonMP Preloader downloads ``hashmap`` (one ``file:sha256`` per line) and the changed files from ``files/`` when the game starts.`n")

    RunGit -C $Work add -A
    & git -C $Work diff --cached --quiet
    if ($LASTEXITCODE -eq 0) { Write-Host "Nothing changed since the last deploy, nothing to push."; exit 0 }
    Write-Host ""
    Write-Host "Files going out:"
    foreach ($l in $lines) { Write-Host "  $l" }
    Write-Host ""
    RunGit -C $Work commit -q -m ("Deploy ($Branch) " + (Get-Date).ToUniversalTime().ToString("yyyy-MM-dd HH:mm") + " UTC")
    if (-not $Yes) {
        $ans = Read-Host "Push this to $Branch? Players on that channel will download it next time they start KarlsonMP. [y/N]"
        if ($ans -notmatch '^(y|yes)$') { Write-Host "Not pushed."; exit 1 }
    }
    RunGit -C $Work push -q origin $Branch
    Write-Host "Deployed to $Branch. Players on that channel get it the next time they click KarlsonMP." -ForegroundColor Green
}
finally {
    & git -C $Root worktree remove --force $Work *> $null
    if (Test-Path $Work) { Remove-Item -Recurse -Force $Work }
}
