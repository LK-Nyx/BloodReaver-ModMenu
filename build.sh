#!/bin/bash
# Blood Reaver Mod Menu — build script
# Usage: GAME_DIR="/path/to/BloodReaver" ./build.sh

set -e

GAME_DIR="${GAME_DIR:-path/to/BloodReaver}"
MANAGED="$GAME_DIR/BloodReaver_Data/Managed"
BEPINEX="$GAME_DIR/BepInEx/core"
SRC="src/BRConfigBootstrap.cs"
OUT="bin/BRConfigBootstrap.dll"

mkdir -p bin

# Step 1: Compile with Mono + nostdlib
echo "==> Compiling..."
mcs -target:library -nostdlib \
  -out:"bin/BRConfigBootstrap_raw.dll" \
  -r:"$MANAGED/mscorlib.dll" \
  -r:"$MANAGED/System.dll" \
  -r:"$MANAGED/System.Core.dll" \
  -r:"$MANAGED/netstandard.dll" \
  -r:"$MANAGED/UnityEngine.dll" \
  -r:"$MANAGED/UnityEngine.CoreModule.dll" \
  -r:"$MANAGED/UnityEngine.TextRenderingModule.dll" \
  -r:"$MANAGED/UnityEngine.JSONSerializeModule.dll" \
  -r:"$MANAGED/UnityEngine.IMGUIModule.dll" \
  -r:"$MANAGED/UnityEngine.InputLegacyModule.dll" \
  -r:"$MANAGED/UnityEngine.PhysicsModule.dll" \
  -r:"$MANAGED/Assembly-CSharp.dll" \
  -r:"$MANAGED/Mirror.dll" \
  -r:"$BEPINEX/MonoMod.RuntimeDetour.dll" \
  -r:"$BEPINEX/MonoMod.Utils.dll" \
  "$SRC"

# Step 2: Patch with Cecil
echo "==> Patching BaseUnityPlugin..."
GAME_DIR="$GAME_DIR" dotnet run --project cecil-patcher/ \
  -- "bin/BRConfigBootstrap_raw.dll" "$OUT"

rm -f "bin/BRConfigBootstrap_raw.dll"
echo "==> Done: $OUT"
