#!/usr/bin/env bash
# Linux/macOS replacement for DevKit.exe: fills the lib/ folder needed to build the client and Preloader.
# Usage: ./setup-lib.sh /path/to/your/Karlson/folder
set -euo pipefail

if [ $# -ne 1 ]; then
    echo "Usage: $0 /path/to/Karlson   (the folder that contains Karlson.exe / Karlson.x86_64 / Karlson.app)"
    exit 1
fi

GAME="$1"
ROOT="$(cd "$(dirname "$0")" && pwd)"
LIB="$ROOT/lib"

# find the game's Managed folder (Windows, Linux and macOS builds use different layouts)
MANAGED=""
for d in "$GAME/Karlson_Data/Managed" "$GAME/Karlson_linux_Data/Managed" "$GAME/Karlson.app/Contents/Resources/Data/Managed" "$GAME/Contents/Resources/Data/Managed"; do
    if [ -f "$d/Assembly-CSharp.dll" ]; then MANAGED="$d"; break; fi
done
if [ -z "$MANAGED" ]; then
    echo "Couldn't find Assembly-CSharp.dll under $GAME (looked in Karlson_Data, Karlson_linux_Data and Karlson.app)."
    exit 1
fi

if [ -d "$LIB" ]; then
    echo "The 'lib' folder already exists. Delete it if you want to recreate it."
    exit 1
fi
mkdir -p "$LIB"

echo "Copying game files from $MANAGED"
cp "$MANAGED/Assembly-CSharp.dll" "$MANAGED/Unity.TextMeshPro.dll" "$LIB/"
cp "$MANAGED"/UnityEngine*.dll "$LIB/"

echo "Downloading other assemblies"
dl() { echo "  $1"; curl -fsSL -o "$LIB/$1" "$2"; }
dl RiptideNetworking.dll "https://github.com/devilExE3/RiptideKMP/releases/download/v2.2.1/RiptideNetworking.dll"
dl RiptideNetworking.xml "https://github.com/devilExE3/RiptideKMP/releases/download/v2.2.1/RiptideNetworking.xml"
dl KarlsonMapEditor.LevelLoader.dll "https://raw.githubusercontent.com/karlsonmodding/KarlsonMP/refs/heads/deploy/files/KarlsonMapEditor.LevelLoader.dll"

echo "Done, lib/ is ready."
