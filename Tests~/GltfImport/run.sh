#!/bin/bash
# Imports damaged .glb files with the importer in the tree (NEW) and the one at a commit (OLD, default HEAD) and says which
# leave a model standing in the scene. Usage: bash run.sh <empty scratch folder> [commit]. Needs Unity 6000.3.21f1.
set -e
D="$1"; C="${2:-HEAD}"; H="$(cd "$(dirname "$0")" && pwd)"; G="$H/../../Runtime/Scripts/3rdParty/GLTFUtility-master"
mkdir -p "$D/Assets/New" "$D/Assets/Old"; cp -r "$H/Packages" "$D/"; cp "$H"/Assets/*.cs "$D/Assets/"
cp -r "$G/Plugins" "$G/Scripts" "$D/Assets/New/"; rm -r "$D/Assets/New/Scripts/Editor"
cp -r "$D/Assets/New/Scripts" "$D/Assets/Old/"; (cd "$G" && for f in Importer Spec/GLTFAccessor Spec/GLTFImage; do git show "$C:./Scripts/$f.cs" > "$D/Assets/Old/Scripts/$f.cs"; done)
rm "$D/Assets/Old/Scripts/BufferedBinaryReader.cs"; find "$D/Assets/Old" -name '*.meta' -delete
find "$D/Assets/Old" -name '*.cs' -exec sed -i 's/Siccity\.GLTFUtility/OldGltf/g' {} +
export ANDROID_ADB_SERVER_PORT=5071 # Unity restarts adb: not the shared one
"${UNITY:-/c/Program Files/Unity/Hub/Editor/6000.3.21f1/Editor/Unity.exe}" -batchmode -projectPath "$D" -executeMethod Rig.Run -logFile "$D/log.txt"
cat "$D/result.txt"; ! grep -E '^NEW .*(loose=[1-9]|NEVER|uncaught=[1-9])' "$D/result.txt"
