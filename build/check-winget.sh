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
# has accepted them (sprint 5.4, ADR-039): validates the files, installs from a web server on this machine, runs the app and
# the command line by name from the PATH winget wrote, and removes the package again. For CI's Windows runner only: it turns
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
fail() { echo "$1" >&2; exit 1; }
winget --version || fail "winget is not on this machine"

# winget downloads the zip from an address, so this machine serves the zip's folder to itself.
port=8765
python -m http.server "$port" --bind 127.0.0.1 --directory "$(dirname "$zip")" > /dev/null 2>&1 &
server=$!
trap 'kill "$server" 2>/dev/null || true' EXIT
url="http://127.0.0.1:$port/$(basename "$zip")"
for _ in $(seq 1 20); do curl -sfI "$url" > /dev/null && break; sleep 0.5; done
curl -sfI "$url" > /dev/null || fail "The local web server does not serve $url"

manifests=$(mktemp -d)
bash "$here/winget-manifest.sh" "$version" "$(sha256sum < "$zip" | cut -d' ' -f1)" "$manifests/m" "$url"
folder=$(cygpath -w "$manifests/m")
winget validate --manifest "$folder" --disable-interactivity || fail "winget refuses the manifest files"
winget settings --enable LocalManifestFiles
winget install --manifest "$folder" --accept-package-agreements --accept-source-agreements --disable-interactivity \
  || fail "winget did not install HeapScope"

# A new terminal's PATH: what winget wrote for the machine and the user, not this shell's.
new_path() { powershell -NoProfile -Command "[Environment]::GetEnvironmentVariable('Path','Machine') + ';' + [Environment]::GetEnvironmentVariable('Path','User')" | tr -d '\r'; }
where_is() { PATHS="$(new_path)" powershell -NoProfile -Command "\$env:Path = \$env:PATHS; (Get-Command $1 -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source" | tr -d '\r'; }
cli=$(where_is heapscope-cli)
app=$(where_is heapscope)
[ -n "$cli" ] && [ -n "$app" ] || { new_path | tr ';' '\n' | grep -i winget; fail "winget installed HeapScope, but a new terminal does not find heapscope and heapscope-cli"; }
echo "A new terminal runs $cli and $app"

[ "$("$cli" --version | tr -d '\r' | head -1)" = "$version" ] || fail "The installed heapscope-cli is not version $version"
summary=$("$cli" summary "$dump" --filter StaticCacheEntry | tr -d '\r') || fail "The installed heapscope-cli did not open the fixture dump"
grep -qE "^ +2,000 .* Fixtures\.Leaks\.StaticCacheEntry$" <<< "$summary" || { echo "$summary"; fail "The installed heapscope-cli did not count 2,000 StaticCacheEntry objects"; }
"$app" --headless --smoke-open "$dump" || fail "The installed app did not open the fixture dump"

winget uninstall --manifest "$folder" --accept-source-agreements --disable-interactivity || fail "winget did not remove HeapScope"
[ -z "$(where_is heapscope-cli)" ] || fail "heapscope-cli is still on the PATH after winget removed it"
[ ! -e "$app" ] || fail "winget removed HeapScope but left $app"
echo "winget installs HeapScope $version from its zip, a new terminal runs the app and the command line, and winget removes it."
