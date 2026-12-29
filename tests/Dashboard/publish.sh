#!/usr/bin/env bash
# Run from the root of the revision being measured, with a fresh output path.
set -euo pipefail
out=$(realpath -m "$1")
rid=${2:-linux-x64}
server=src/Summerdawn.Evelyn.Server
dashboard=src/Summerdawn.Evelyn.Dashboard
mkdir "$out"
dotnet restore "$server" -r "$rid" -p:PublishSingleFile=true
if grep -q PublishDashboardForSingleFile "$server"/*.csproj; then
    dotnet restore "$dashboard"
fi
dotnet publish "$server" -c Release -r "$rid" --self-contained --no-restore -m:1 \
    -p:PublishSingleFile=true -p:DebugSymbols=false -p:GenerateDocumentationFile=false \
    -p:NoWarn=IDE0005 -p:Version=1.0.0 -o "$out"
cd "$out"
zip -r "$out.zip" .
case "$rid" in
    win-*) binary=evelyn.exe ;;
    *) binary=evelyn ;;
esac
wc -c "$binary" "$out.zip"
