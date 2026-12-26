#!/usr/bin/env bash
# End-of-session cleanup.
#   scripts/cleanup.sh            report only, changes nothing
#   scripts/cleanup.sh --apply    also deletes the build output listed
# Deletes only bin/ and obj/ of the three projects and the harness's own folders under artifacts/.
# Benchmark baselines, untracked files and everything outside the repository are left alone.
set -euo pipefail
cd "$(dirname "$0")/.."

apply=0
case "${1:-}" in
  "") ;;
  --apply) apply=1 ;;
  -h|--help) sed -n '2,6s/^# \{0,1\}//p' "$0"; exit 0 ;;
  *) echo "Unknown option: $1" >&2; exit 2 ;;
esac

echo "Build output:"
found=0
for dir in PoeRedux.Core/bin PoeRedux.Core/obj PoeRedux.Shell/bin PoeRedux.Shell/obj \
           PoeRedux.Tests/bin PoeRedux.Tests/obj \
           artifacts/init artifacts/publish artifacts/rehearsal artifacts/release-build artifacts/render; do
  [ -d "$dir" ] || continue
  found=1
  if [ -L "$dir" ] || [ -n "$(git ls-files -- "$dir")" ]; then
    echo "  skipped  $dir (a link, or holds tracked files)"
  elif [ "$apply" = 1 ]; then
    rm -rf -- "$dir"
    echo "  deleted  $dir"
  else
    echo "  $(du -sh "$dir" | cut -f1)  $dir"
  fi
done
[ "$found" = 1 ] || echo "  none"

show() { if [ -n "$1" ]; then printf '%s\n' "$1" | sed 's/^/  /'; else echo "  none"; fi; }

echo "Uncommitted changes (yours to decide, never deleted here):"
show "$(git status --short)"

# git grep and git diff --check exit non-zero as part of a normal answer.
echo "Debug leftovers in C# sources:"
show "$(git grep -nE --untracked 'Console\.Write|Debugger\.(Break|Launch)|TODO|FIXME|HACK' -- 'PoeRedux.Core/*.cs' 'PoeRedux.Shell/*.cs' || true)"

echo "Whitespace errors in changed tracked files:"
show "$(git diff HEAD --check || true)"

[ "$apply" = 1 ] || [ "$found" = 0 ] || echo "Run scripts/cleanup.sh --apply to delete the build output."
