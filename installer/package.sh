#!/usr/bin/env bash
# Builds dist/KarlsonMP-modded.zip: the 4 modded files + the Windows and Linux installers, ready to hand out.
# Build the client and Preloader first (their files land in build/KMP).
set -euo pipefail
ROOT=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
SRC="$ROOT/build/KMP"
for f in KarlsonMP.dll Preloader.dll RiptideNetworking.dll karlsonmp.bundle; do
    [ -f "$SRC/$f" ] || { echo "Error: $SRC/$f is missing, build the client and Preloader first (see README)" >&2; exit 1; }
done
command -v zip >/dev/null 2>&1 || { echo "Error: you need zip (sudo apt install zip)" >&2; exit 1; }
OUT="$ROOT/dist"
STAGE="$OUT/KarlsonMP-modded"
rm -rf "$STAGE" "$OUT/KarlsonMP-modded.zip"
mkdir -p "$STAGE/KMP"
cp "$SRC"/KarlsonMP.dll "$SRC"/Preloader.dll "$SRC"/RiptideNetworking.dll "$SRC"/karlsonmp.bundle "$STAGE/KMP/"
cp "$ROOT/installer/install.sh" "$ROOT/installer/install.ps1" "$ROOT/installer/install.bat" "$ROOT/installer/uninstall.bat" "$ROOT/installer/INSTALL.txt" "$STAGE/"
chmod +x "$STAGE/install.sh"
(cd "$OUT" && zip -qr KarlsonMP-modded.zip KarlsonMP-modded)
rm -rf "$STAGE"
echo "Made $OUT/KarlsonMP-modded.zip"
