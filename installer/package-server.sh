#!/usr/bin/env bash
# Builds the server release archives that GitHub releases need for server auto-update:
#   dist/BetterKarlsonMP-server-linux-x64.tar.gz
#   dist/BetterKarlsonMP-server-linux-arm64.tar.gz
#   dist/BetterKarlsonMP-server-win-x64.zip
# Each holds ServerNET_CORE(.exe), Gamemodes/*.dll and version.txt (= the tag you pass).
#
#   bash installer/package-server.sh v1.1.0
#
# Then make a GitHub release with that exact tag and attach the three files.
# Tick "pre-release" to send it only to servers with update_channel=beta.
set -euo pipefail
TAG="${1:-}"
[[ "$TAG" =~ ^v?[0-9]+(\.[0-9]+){1,3}([-.][A-Za-z0-9.]+)?$ ]] || { echo "usage: bash installer/package-server.sh <tag like v1.1.0 or v1.1.0-beta.1>" >&2; exit 1; }
ROOT=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
OUT="$ROOT/dist"
command -v dotnet >/dev/null || { echo "Error: dotnet isn't installed" >&2; exit 1; }
command -v zip >/dev/null || { echo "Error: you need zip" >&2; exit 1; }

echo "Building the gamemodes..."
for g in FFA Race Tag; do
    dotnet build "$ROOT/Gamemodes/$g/$g.csproj" -c Release -nologo -v q >/dev/null
done

mkdir -p "$OUT"
for RID in linux-x64 linux-arm64 win-x64; do
    echo "Publishing the $RID server..."
    STAGE="$OUT/server-$RID"
    rm -rf "$STAGE"
    dotnet publish "$ROOT/ServerNET_CORE/ServerNET_CORE.csproj" -c Release -r "$RID" --self-contained true \
        -p:PublishSingleFile=true -p:DebugType=none -nologo -v q -o "$STAGE" >/dev/null
    rm -f "$STAGE"/*.pdb
    mkdir -p "$STAGE/Gamemodes"
    for g in FFA Race Tag; do
        DLL=$(find "$ROOT/Gamemodes/$g/bin/Release" -name "$g.dll" -print -quit)
        [ -n "$DLL" ] || { echo "Error: $g.dll not built" >&2; exit 1; }
        cp "$DLL" "$STAGE/Gamemodes/"
    done
    printf '%s\n' "$TAG" > "$STAGE/version.txt"
    if [[ "$RID" == win-* ]]; then
        rm -f "$OUT/BetterKarlsonMP-server-$RID.zip"
        (cd "$STAGE" && zip -qr "$OUT/BetterKarlsonMP-server-$RID.zip" .)
    else
        chmod +x "$STAGE/ServerNET_CORE"
        tar -czf "$OUT/BetterKarlsonMP-server-$RID.tar.gz" -C "$STAGE" .
    fi
    rm -rf "$STAGE"
done
echo
echo "Made (version $TAG):"
ls -1 "$OUT"/BetterKarlsonMP-server-*
echo
echo "Now make a GitHub release with the tag $TAG and attach those files."
