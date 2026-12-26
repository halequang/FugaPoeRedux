#!/usr/bin/env bash
# Builds what a release uploads: scripts/build-release.sh v1.2.5 <new folder>
# It stops when the tag is not the version of the app or CHANGELOG.md has no text for it. It publishes nothing.
# release.yml runs it for a tag, and scripts/rehearse-release.sh on every push. Runs on macOS, Linux and Git Bash.
set -euo pipefail
[ $# = 2 ] || { echo "Usage: scripts/build-release.sh <tag> <new folder>" >&2; exit 2; }
tag=$1
mkdir -p "$(dirname "$2")"
mkdir "$2" # an old file in it could be uploaded
out=$(cd "$2" && pwd)
cd "$(dirname "$0")/.."

dotnet run scripts/release.cs -- "$tag" "$out/notes.md"

build=artifacts/release-build
rm -rf "$build/out"
# Its own artifacts path: a Release restore in the shared obj/ would break a Debug build next to it.
dotnet publish PoeRedux.Shell/PoeRedux.Shell.csproj -c Release --artifacts-path "$build/obj" -o "$build/out"
exe="PoeRedux-$tag-win-x64.exe"
mv "$build/out/PoeRedux.exe" "$out/$exe"

# Computed here, from the exe that is uploaded, so the notes can never name another file's hash.
cd "$out"
if command -v sha256sum > /dev/null; then hash=$(sha256sum "$exe"); else hash=$(shasum -a 256 "$exe"); fi
hash=$(echo "$hash" | cut -d' ' -f1 | tr 'a-f' 'A-F')
test ${#hash} -eq 64
echo "$hash  $exe" > "$exe.sha256"
printf '\n### SHA-256\n```\n%s\n```\nCompare it as the README says under Installation. Open the file only if it matches.\n' "$hash" >> notes.md
echo "ok   built $exe"
