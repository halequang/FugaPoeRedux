#!/usr/bin/env bash
# Goes through a release up to the upload, in a copy of the working tree: scripts/rehearse-release.sh
# The result is in artifacts/rehearsal/release. Nothing in the tree changes, no tag is made and nothing is published.
# check.yml runs it on every push, and then starts the exe. The RR rules are in docs/product/parts.
set -euo pipefail
cd "$(dirname "$0")/.."

# Higher than any real one, so that the app never offers an update while it is tested.
version=99.0.0
copy=artifacts/rehearsal
rm -rf "$copy"
mkdir -p "$copy/tree"
# Files that git knows or would add, as they are now. A file that was deleted but not committed is left out.
git ls-files -z --cached --others --exclude-standard | while IFS= read -r -d '' file; do
  if [ -f "$file" ]; then printf '%s\0' "$file"; fi
done | tar --null -T - -cf - | tar -xf - -C "$copy/tree"
cd "$copy/tree"

fail() { echo "FAIL $1" >&2; exit 1; }

# It must stop, with this reason, and before it builds anything.
must_stop() {
  local reason=$1 out=../stopped log=../stopped.log
  shift
  rm -rf "$out"
  if scripts/build-release.sh "$1" "$out" > "$log" 2>&1; then fail "a release was built, although: $reason"; fi
  grep -qF "$reason" "$log" || { cat "$log" >&2; fail "it stopped, but not because of: $reason"; }
  if ls "$out"/*.exe > /dev/null 2>&1; then fail "an exe was built, although: $reason"; fi
  echo "ok   it stops: $reason"
}

must_stop "The tag is v$version, but Version" "v$version"

project=PoeRedux.Shell/PoeRedux.Shell.csproj
sed "s|<Version>[^<]*</Version>|<Version>$version</Version>|" "$project" > ../project
cp ../project "$project"
# Right after a real release no change is waiting, so there is always this one.
echo '- **Rehearsal**: This line must reach the notes.' > docs/changes/999-rehearsal.md
must_stop "docs/changes still has" "v$version"

dotnet run scripts/release.cs -- --collect "$version"
must_stop "is not like v1.2.5" "v$version-beta"
cp CHANGELOG.md ../changelog
grep -vx "## $version" ../changelog > CHANGELOG.md
must_stop "CHANGELOG.md has no text" "v$version"
cp ../changelog CHANGELOG.md

scripts/build-release.sh "v$version" ../release

cd ../release
exe="PoeRedux-v$version-win-x64.exe"
[ "$(ls | tr '\n' ' ')" = "$exe $exe.sha256 notes.md " ] || { ls >&2; fail "other files than expected"; }
if command -v sha256sum > /dev/null; then sha256sum -c "$exe.sha256"; else shasum -a 256 -c "$exe.sha256"; fi
# In capitals, as the command in the README prints it.
grep -qE '^[0-9A-F]{64}  ' "$exe.sha256" || fail "the hash is not 64 capital digits"
grep -qF "This line must reach the notes." notes.md || fail "the change is not in the notes"
grep -qF "$(cut -d' ' -f1 "$exe.sha256")" notes.md || fail "the hash is not in the notes"
echo "ok   the release was rehearsed: $copy/release"
