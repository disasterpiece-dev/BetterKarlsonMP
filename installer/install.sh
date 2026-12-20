#!/usr/bin/env bash
# KarlsonMP (modded) installer for Linux.
#
# Loadson is a Windows mod loader, so on Linux Karlson runs through Wine / Proton / Lutris / Bottles,
# and the Loadson folder lives inside that Wine prefix. This script finds it, downloads the libraries
# the official KarlsonMP needs, then drops the modded files on top.
#
#   bash install.sh                  install (finds the Loadson folder by itself)
#   bash install.sh --dir PATH       install into this Loadson folder (the one that has Loadson.dll in it)
#   bash install.sh --uninstall      put the official KarlsonMP files back
#   bash install.sh --help
set -euo pipefail

API="https://raw.githubusercontent.com/karlsonmodding/KarlsonMP/refs/heads/deploy"
MODDED_FILES=(KarlsonMP.dll Preloader.dll RiptideNetworking.dll karlsonmp.bundle)

say()  { printf '%s\n' "$*"; }
ok()   { printf '\033[32m%s\033[0m\n' "$*"; }
warn() { printf '\033[33m%s\033[0m\n' "$*" >&2; }
die()  { printf '\033[31mError: %s\033[0m\n' "$*" >&2; exit 1; }

usage() {
    sed -n '2,13p' "$0" | sed 's/^# \{0,1\}//'
    exit 0
}

UNINSTALL=0
LOADSON_DIR=""
while [ $# -gt 0 ]; do
    case "$1" in
        --uninstall|-u) UNINSTALL=1 ;;
        --dir|-d) shift; [ $# -gt 0 ] || die "--dir needs a path"; LOADSON_DIR="$1" ;;
        --help|-h) usage ;;
        *) die "unknown option: $1 (try --help)" ;;
    esac
    shift
done

# ---- tools ----
if command -v curl >/dev/null 2>&1; then
    fetch() { curl -fsSL --retry 3 -o "$2" "$1"; }
    fetch_text() { curl -fsSL --retry 3 "$1"; }
elif command -v wget >/dev/null 2>&1; then
    fetch() { wget -q --tries=3 -O "$2" "$1"; }
    fetch_text() { wget -q --tries=3 -O - "$1"; }
else
    die "you need curl or wget"
fi
command -v md5sum >/dev/null 2>&1 || die "you need md5sum (coreutils)"
md5() { md5sum "$1" | cut -d' ' -f1; }

# ---- find the Loadson folder ----
find_loadson() {
    local roots=() found=()
    [ -n "${WINEPREFIX:-}" ] && roots+=("$WINEPREFIX")
    roots+=(
        "$HOME/.wine"
        "$HOME/.local/share/Steam/steamapps/compatdata"
        "$HOME/.steam/steam/steamapps/compatdata"
        "$HOME/.var/app/com.valvesoftware.Steam/data/Steam/steamapps/compatdata"
        "$HOME/.var/app/com.usebottles.bottles/data/bottles/bottles"
        "$HOME/.local/share/bottles/bottles"
        "$HOME/.local/share/lutris"
        "$HOME/Games"
        "$HOME/.PlayOnLinux/wineprefix"
    )
    for r in "${roots[@]}"; do
        [ -d "$r" ] || continue
        while IFS= read -r d; do
            [ -f "$d/Loadson.dll" ] || [ -d "$d/KarlsonMP" ] || [ -f "$d/Launcher.exe" ] || continue
            found+=("$d")
        done < <(find "$r" -maxdepth 8 -type d -path '*/drive_c/users/*/AppData/Roaming/Loadson' 2>/dev/null)
    done
    # native Mono (unusual, but that's where .NET's ApplicationData points on Linux)
    [ -d "$HOME/.config/Loadson" ] && found+=("$HOME/.config/Loadson")

    # dedupe (symlinked Steam folders show the same prefix twice)
    local uniq=() seen="" real
    for d in "${found[@]+"${found[@]}"}"; do
        real=$(readlink -f "$d")
        case "$seen" in *"|$real|"*) continue ;; esac
        seen="$seen|$real|"
        uniq+=("$real")
    done

    if [ ${#uniq[@]} -eq 0 ]; then
        die "couldn't find your Loadson folder.
  Install Loadson and start Karlson through it once, then run this again.
  If it's somewhere unusual, point at it:  bash install.sh --dir \"/path/to/drive_c/users/<you>/AppData/Roaming/Loadson\""
    elif [ ${#uniq[@]} -eq 1 ]; then
        LOADSON_DIR="${uniq[0]}"
    else
        say "Found more than one Loadson folder:"
        local i=1
        for d in "${uniq[@]}"; do say "  $i) $d"; i=$((i + 1)); done
        [ -t 0 ] || die "pick one with --dir"
        local pick
        read -r -p "Which one? [1-${#uniq[@]}] " pick
        [[ "$pick" =~ ^[0-9]+$ ]] && [ "$pick" -ge 1 ] && [ "$pick" -le ${#uniq[@]} ] || die "not a valid choice"
        LOADSON_DIR="${uniq[$((pick - 1))]}"
    fi
}

if [ -n "$LOADSON_DIR" ]; then
    [ -d "$LOADSON_DIR" ] || die "$LOADSON_DIR doesn't exist"
    LOADSON_DIR=$(readlink -f "$LOADSON_DIR")
else
    find_loadson
fi
KMP_DIR="$LOADSON_DIR/KarlsonMP"
say "Loadson folder: $LOADSON_DIR"

if pgrep -f -i 'karlson(\.exe|\.x86_64)' >/dev/null 2>&1; then
    warn "Karlson looks like it's running. Close it first or the files may not update properly."
fi

# ---- find the modded files (not needed to uninstall) ----
SCRIPT_DIR=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
PAYLOAD=""
if [ "$UNINSTALL" -eq 0 ]; then
    for c in "$SCRIPT_DIR/KMP" "$SCRIPT_DIR/../build/KMP" "$SCRIPT_DIR"; do
        have_all=1
        for f in "${MODDED_FILES[@]}"; do [ -f "$c/$f" ] || have_all=0; done
        if [ "$have_all" -eq 1 ]; then PAYLOAD=$(cd "$c" && pwd); break; fi
    done
    [ -n "$PAYLOAD" ] || die "the modded files (${MODDED_FILES[*]}) aren't next to this script.
  Put them in a KMP folder next to install.sh, or build the mod first (they end up in build/KMP)."
fi

# ---- official file list + hashes ----
say "Getting the official KarlsonMP file list..."
HASHMAP=$(fetch_text "$API/hashmap") || die "couldn't reach GitHub ($API). Check your internet connection."

TMP=$(mktemp -d)
trap 'rm -rf "$TMP"' EXIT

# download one official file into KMP_DIR, skipping it if we already have the right version
get_official() {
    local file="$1" hash="$2" dest="$KMP_DIR/$1"
    if [ -f "$dest" ] && [ "$(md5 "$dest")" = "$hash" ]; then
        say "  $file (already up to date)"
        return 0
    fi
    fetch "$API/files/$file" "$TMP/$file" || die "download failed: $file"
    [ "$(md5 "$TMP/$file")" = "$hash" ] || die "$file downloaded corrupted (hash mismatch), try again"
    mv -f "$TMP/$file" "$dest"
    say "  $file (downloaded)"
}

is_modded_file() {
    local f
    for f in "${MODDED_FILES[@]}"; do [ "$f" = "$1" ] && return 0; done
    return 1
}

mkdir -p "$KMP_DIR"

if [ "$UNINSTALL" -eq 1 ]; then
    say "Restoring the official KarlsonMP files..."
    while IFS=: read -r file hash; do
        file=${file%$'\r'}; hash=${hash%$'\r'}
        [ -n "$file" ] || continue
        is_modded_file "$file" && get_official "$file" "$hash"
    done <<< "$HASHMAP"
    rm -f "$KMP_DIR/modded-install.txt"
    ok "Done. You're back on the official KarlsonMP (your settings, hotbar.txt etc. were left alone)."
    exit 0
fi

# ---- install ----
say "Downloading the libraries KarlsonMP needs..."
while IFS=: read -r file hash; do
    file=${file%$'\r'}; hash=${hash%$'\r'}
    [ -n "$file" ] || continue
    is_modded_file "$file" && continue # these come from the modded build
    get_official "$file" "$hash"
done <<< "$HASHMAP"

say "Copying the modded KarlsonMP files..."
for f in "${MODDED_FILES[@]}"; do
    cp -f "$PAYLOAD/$f" "$KMP_DIR/$f"
    say "  $f"
done
{
    echo "KarlsonMP (modded) installed $(date '+%Y-%m-%d %H:%M:%S')"
    for f in "${MODDED_FILES[@]}"; do echo "$f:$(md5 "$KMP_DIR/$f")"; done
} > "$KMP_DIR/modded-install.txt"

ok "Installed into $KMP_DIR"
say "Start Karlson through Loadson and click \"Open KarlsonMP\"."
