#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
managed=$(realpath "${1:-../dist/linux-x86_64/Fireman_Data/Managed}")
dotnet=${DOTNET:-$(command -v dotnet || echo "$HOME/.dotnet/dotnet")}
"$dotnet" build Desktop/FiremanDesktop.csproj -c Release -p:GameManaged="$managed" -p:NuGetAudit=false
"$dotnet" build LinuxManaged -c Release -p:NuGetAudit=false
desktop=Desktop/bin/Release/net10.0/FiremanDesktop.dll
"$dotnet" LinuxManaged/bin/Release/net10.0/LinuxManaged.dll --desktop "$managed" "$desktop"
