#!/usr/bin/env bash
# Start-of-session check: proves the tree builds and the harness agrees with the code.
#   ./init.sh             SDK, Debug build, tests, scripts/check.cs
#   ./init.sh --render    also draws the main window to artifacts/render (opens a window briefly)
#   ./init.sh --publish   also builds the Windows release exe into artifacts/publish
#   ./init.sh --all       everything
# Never opens game files. Runs on macOS, Linux and Git Bash on Windows.
set -euo pipefail
cd "$(dirname "$0")"

render=0 publish=0
for arg in "$@"; do
  case "$arg" in
    --render) render=1 ;;
    --publish) publish=1 ;;
    --all) render=1 publish=1 ;;
    -h|--help) sed -n '2,7s/^# \{0,1\}//p' "$0"; exit 0 ;;
    *) echo "Unknown option: $arg" >&2; exit 2 ;;
  esac
done

export DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
if ! command -v dotnet >/dev/null 2>&1; then
  echo "FAIL dotnet is not on PATH. Install the .NET 10 SDK: https://dotnet.microsoft.com/download/dotnet/10.0" >&2
  exit 1
fi
if ! dotnet --list-sdks | grep -q '^10\.'; then
  echo "FAIL the .NET 10 SDK is not installed. Found:" >&2
  dotnet --list-sdks >&2
  exit 1
fi

logs=artifacts/init
mkdir -p "$logs"

run_check() { dotnet run scripts/check.cs; }

run_test() { dotnet test --project PoeRedux.Tests --no-build; }

run_publish() {
  # Its own artifacts path: a Release restore in the shared obj/ would break the Debug build next to it.
  dotnet publish PoeRedux.Shell/PoeRedux.Shell.csproj -c Release --artifacts-path artifacts/publish/obj -o artifacts/publish/out
  test -f artifacts/publish/out/PoeRedux.exe
}

run_render() {
  local out=artifacts/render pid waited=0 name language size
  rm -f "$out"/PoE*.png
  dotnet PoeRedux.Shell/bin/Debug/net10.0/PoeRedux.dll --render "$out" 1280 860 PoE1 "" @windows camera color-mods &
  pid=$!
  while kill -0 "$pid" 2>/dev/null; do
    if [ "$waited" -ge 45 ]; then
      kill "$pid" 2>/dev/null || true
      echo "The window did not finish in 45 s."
      return 1
    fi
    sleep 1
    waited=$((waited + 1))
  done
  wait "$pid" || return 1
  for name in setup-game setup-file basic advanced; do
    for language in en vi; do
      for size in 1000x540 1120x740; do
        test -s "$out/PoE1-$name-$language-$size.png" || { echo "Not drawn: $name in $language at $size."; return 1; }
      done
    done
  done
  test -s "$out/PoE1-camera-1280x860.png" && test -s "$out/PoE1-color-mods-1280x860.png"
}

# Builds first; the rest does not depend on each other and runs at the same time.
echo "Building (Debug)..."
if ! dotnet build PoeRedux.slnx -c Debug > "$logs/build.log" 2>&1; then
  tail -30 "$logs/build.log"
  echo "FAIL build"
  exit 1
fi
grep -E 'Warning\(s\)' "$logs/build.log" || true
echo "ok   build"

names="test check"
[ "$render" = 1 ] && names="$names render"
[ "$publish" = 1 ] && names="$names publish"
pids=""
for name in $names; do
  ( "run_$name" ) > "$logs/$name.log" 2>&1 &
  pids="$pids $name:$!"
done

failed=0
for entry in $pids; do
  name=${entry%%:*}
  if wait "${entry##*:}"; then
    [ "$name" = check ] && cat "$logs/check.log"
    # On GitHub the line starts with a color code. It is only for information, so not finding it is no failure.
    [ "$name" = test ] && { grep -oE 'succeeded: [0-9]+' "$logs/test.log" || true; }
    echo "ok   $name"
  else
    tail -40 "$logs/$name.log"
    echo "FAIL $name (full log: $logs/$name.log)"
    failed=1
  fi
done
[ "$render" = 1 ] && [ "$failed" = 0 ] && echo "Look at the PNGs in artifacts/render: the check only proves they were drawn."
exit "$failed"
