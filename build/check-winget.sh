#!/usr/bin/env bash
# HeapScope
# Copyright (C) 2026 Ray Klundt
# https://github.com/klundt-org/HeapScope
#
# This program is free software: you can redistribute it and/or modify
# it under the terms of the GNU Affero General Public License as published
# by the Free Software Foundation, version 3 only, with additional terms
# under Section 7 of that license.
#
# Additional terms, including attribution requirements, apply.
# See the ADDITIONAL-TERMS.md file distributed with this program.
#
# This program is distributed in the hope that it will be useful,
# but WITHOUT ANY WARRANTY; without even the implied warranty of
# MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
# GNU Affero General Public License for more details.
#
# You should have received a copy of the GNU Affero General Public License
# along with this program (see the LICENSE file). If not, see
# <https://www.gnu.org/licenses/>.
#
# Commercial licenses are available. See COMMERCIAL.md.

# Installs a Windows release zip with winget from the manifest files build/winget-manifest.sh writes, as a user will once Microsoft
# has accepted them (sprint 5.4, ADR-039): validates the files, installs an older version from a web server on this machine (the
# same programs, in a zip and a folder named for 0.0.1), upgrades it to this one, runs the app and the command line by name from the
# PATH winget wrote, and removes the package again. For CI's Windows runner only: it turns
# on winget's setting for local manifests, which needs an administrator, and installs for the user it runs as.
# Usage: check-winget.sh <zip built by archive.sh> <fixture dump>
set -euo pipefail
[ $# -eq 2 ] || { echo "Usage: check-winget.sh <zip> <fixture dump>" >&2; exit 64; }
[ "${CI:-}" = true ] || { echo "check-winget.sh installs a package and changes winget's settings: it runs in CI only." >&2; exit 1; }
zip="$1"
dump="$2"
here=$(cd "$(dirname "$0")" && pwd)
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$here/../Directory.Build.props")
export HEAPSCOPE_DATA_FOLDER="${HEAPSCOPE_DATA_FOLDER:-$(cygpath -m "$(mktemp -d)")}"
# On failure, the end of each HeapScope log, as in check-tool.sh.
fail() { echo "$1" >&2; for f in "${Logging__File__Directory:-$HEAPSCOPE_DATA_FOLDER/logs}"/*.log; do [ -f "$f" ] && { echo "== $f" >&2; tail -40 "$f" >&2; }; done; exit 1; }
winget --version || fail "winget is not on this machine"

# winget downloads a zip from an address, so this machine serves a folder with both to itself.
work=$(mktemp -d)
mkdir "$work/web" "$work/old"
name=$(basename "$zip")
cp "$zip" "$work/web/$name"
old_name=HeapScope-v0.0.1-win-x64
mv "$(bash "$here/archive.sh" unpack "$zip" "$work/old")" "$work/old/$old_name"
bash "$here/archive.sh" pack "$work/old/$old_name" "$work/web" > /dev/null
port=8765
python -m http.server "$port" --bind 127.0.0.1 --directory "$(cygpath -w "$work/web")" > "$work/server.log" 2>&1 &
server=$!
trap 'kill "$server" 2>/dev/null || true' EXIT
site="http://127.0.0.1:$port"
for _ in $(seq 1 20); do curl -sfI "$site/$name" > /dev/null && break; sleep 0.5; done
curl -sfI "$site/$name" > /dev/null || { cat "$work/server.log" >&2; fail "The local web server does not serve $site/$name"; }

manifest() { bash "$here/winget-manifest.sh" "$1" "$(sha256sum < "$work/web/$2" | cut -d' ' -f1)" "$work/$1" "$site/$2" > /dev/null && cygpath -w "$work/$1"; }
older=$(manifest 0.0.1 "$old_name.zip")
folder=$(manifest "$version" "$name")
# A winget older than the files' format (1.11 on GitHub's Windows machines) accepts them with a warning about each file's schema
# header, and an exit code that is not 0. That warning alone passes: what such a winget does with them is checked below.
checked=$(winget validate --manifest "$folder" --disable-interactivity | tr -d '\r') || true
echo "$checked"
grep -q "^Manifest validation succeeded" <<< "$checked" || fail "winget refuses the manifest files"
! grep "^Manifest Warning:" <<< "$checked" | grep -v "The schema header URL does not match the expected pattern" || fail "winget warns about the manifest files"
winget settings --enable LocalManifestFiles

agree=(--accept-package-agreements --accept-source-agreements --disable-interactivity)
# A new terminal's PATH: what winget wrote for the machine and the user, not this shell's.
new_path() { powershell -NoProfile -Command "[Environment]::GetEnvironmentVariable('Path','Machine') + ';' + [Environment]::GetEnvironmentVariable('Path','User')" | tr -d '\r'; }
where_is() { PATHS="$(new_path)" powershell -NoProfile -Command "\$env:Path = \$env:PATHS; (Get-Command $1 -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source" | tr -d '\r'; }
# Both commands run from the folder of the version winget was last given ($1): an upgrade changes the folder, so also the PATH.
on_path() {
  cli=$(where_is heapscope-cli)
  app=$(where_is heapscope)
  case "$cli" in *"\\$1\\"*) case "$app" in *"\\$1\\"*) echo "A new terminal runs $cli and $app"; return ;; esac ;; esac
  echo "winget's folders on the PATH:" >&2
  { new_path | tr ';' '\n' | grep -i winget || echo "(none)"; } >&2
  fail "A new terminal does not run heapscope and heapscope-cli from $1, but \"$app\" and \"$cli\""
}

winget install --manifest "$older" "${agree[@]}" || fail "winget did not install HeapScope"
on_path "$old_name"
old_app="$app"
winget upgrade --manifest "$folder" "${agree[@]}" || fail "winget did not upgrade HeapScope"
on_path "${name%.zip}"
[ ! -e "$old_app" ] || fail "winget upgraded HeapScope but left $old_app"

found=$("$cli" --version | tr -d '\r' | head -1)
[ "$found" = "$version" ] || fail "The installed heapscope-cli is version $found, not $version"
summary=$("$cli" summary "$dump" --filter StaticCacheEntry | tr -d '\r') || fail "The installed heapscope-cli did not open the fixture dump"
grep -qE "^ +2,000 .* Fixtures\.Leaks\.StaticCacheEntry$" <<< "$summary" || { echo "$summary"; fail "The installed heapscope-cli did not count 2,000 StaticCacheEntry objects"; }
"$app" --headless --smoke-open "$dump" || fail "The installed app did not open the fixture dump"

winget uninstall --manifest "$folder" --accept-source-agreements --disable-interactivity || fail "winget did not remove HeapScope"
[ -z "$(where_is heapscope-cli)" ] || fail "heapscope-cli is still on the PATH after winget removed it"
[ ! -e "$app" ] || fail "winget removed HeapScope but left $app"
echo "winget installs HeapScope and upgrades it to $version from its zip, a new terminal runs the app and the command line, and winget removes it."
