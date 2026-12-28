#!/usr/bin/env bash
# Compile a separate instrumented build. Never write to the player's profile.
set -euo pipefail
cd "$(dirname "$0")/../.."
tmp=$(mktemp -d)
echo "Unity pair logs in $tmp"
cp -r dist/linux-x86_64 "$tmp/game"
mkdir "$tmp/Desktop" "$tmp/host" "$tmp/guest"
touch "$tmp/host/pair.txt" "$tmp/guest/pair.txt"
cp tools/Desktop/*.{cs,csproj} "$tmp/Desktop/"
cp tools/MapTests/UnityPair.cs.txt "$tmp/Desktop/UnityPair.cs"
sed -i '/^        UpdateSettings();/a\        PairTest();' "$tmp/Desktop/FiremanDesktop.cs"
sed -i '/bool Held(int i)/,+1 { /{/a\        if (stage == 3) return TestHeld(i);
}' "$tmp/Desktop/Settings.cs"
sed -i '/float seconds = (Now - sentAt/a\        if (stage == 3 \&\& !switched) timings.Add(seconds * 2000);' "$tmp/Desktop/NetMotion.cs"
managed="$tmp/game/Fireman_Data/Managed"
dotnet=${DOTNET:-dotnet}
"$dotnet" build "$tmp/Desktop" -c Release -p:GameManaged="$managed" -p:NuGetAudit=false
"$dotnet" run --project tools/LinuxManaged -c Release -p:NuGetAudit=false -- --desktop "$managed" "$tmp/Desktop/bin/Release/net10.0/FiremanDesktop.dll"
pids=()
trap 'for pid in "${pids[@]}"; do kill "$pid" 2>/dev/null || true; done' EXIT
for role in host guest; do
    HOME="$tmp/$role" XDG_CONFIG_HOME="$tmp/$role" PAIR=$role "$tmp/game/Fireman.sh" -screen-width 800 -screen-height 450 -logFile "$tmp/$role.log" > "$tmp/$role.out" 2>&1 &
    pids+=($!)
    sleep 1
done
for i in {1..40}; do
    if grep -q 'PAIR host' "$tmp/host/pair.txt" && grep -q 'PAIR guest' "$tmp/guest/pair.txt"; then
        grep 'PAIR ' "$tmp/"*/pair.txt
        for role in host guest; do
            grep -Eq "PAIR $role moved=[1-9].*jump=True shot=True fallback=True udpAck=[1-9][0-9]* tcpAck=[1-9]" "$tmp/$role/pair.txt"
        done
        grep -Eq ' n=[1-9][0-9]+ ' "$tmp/guest/pair.txt"
        exit 0
    fi
    sleep 1
done
tail -n 20 "$tmp/"*/pair.txt
exit 1
