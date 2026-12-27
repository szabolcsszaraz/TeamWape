#!/bin/sh
set -eu
cd "$(dirname "$0")/../.."
: "${UNITY_EDITOR:?Set UNITY_EDITOR to the Unity executable}"
project=$(mktemp -d)
trap 'rm -rf "$project"' EXIT
mkdir -p "$project/Assets" "$project/Packages" "$project/ProjectSettings"
cp ProjectSettings/ProjectVersion.txt "$project/ProjectSettings/"
printf '%s\n' '{"dependencies":{}}' > "$project/Packages/manifest.json"
cp Assets/Scripts/Managers/ResortSimulationPause.cs Assets/Scripts/Services/ServiceCondition.cs "$project/Assets/"
cp Assets/Scripts/Managers/GuestSatisfactionCheckpoint.cs Assets/Scripts/Backend/AutosaveJournal.cs tests/autosave/AutosaveTest.cs "$project/Assets/"
for phase in BeforeQuit AfterRestart; do
    log="$project/$phase.log"
    if ! "$UNITY_EDITOR" -batchmode -nographics -quit -projectPath "$project" \
        -executeMethod "AutosaveTest.$phase" -logFile "$log" || ! grep -q "$phase passed" "$log"; then
        tail -40 "$log"
        exit 1
    fi
    echo "$phase passed"
done
