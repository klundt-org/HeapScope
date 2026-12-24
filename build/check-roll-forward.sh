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

# Checks that HeapScope itself runs on a newer .NET than the one it is built for (sprint 5.2; ADR-039): the CLI and its worker, on the
# newest .NET installed, read the LeakyConsole fixture's dump and count its 2,000 cache entries. The dotnet tool rolls forward so where
# .NET 10 is missing; here .NET 10 is present, so DOTNET_ROLL_FORWARD asks for it, and the logs must say that both ran there.
# Usage: check-roll-forward.sh <heapscope-cli> <dump> <the major version expected>
set -euo pipefail
cli="$1"
dump="$2"
major="$3"
work="$(mktemp -d)"
trap 'code=$?; if [ $code -ne 0 ]; then for f in "$work"/log/*.log; do [ -f "$f" ] && { echo "== $f" >&2; tail -40 "$f" >&2; }; done; fi; rm -rf "$work"' EXIT
# Never the user's own HeapScope folder (sprint 4.7).
export HEAPSCOPE_DATA_FOLDER="$work/data" Logging__File__Directory="$work/log" DOTNET_ROLL_FORWARD=LatestMajor

summary=$("$cli" summary "$dump" --filter StaticCacheEntry | tr -d '\r')
grep -qE "^ +2,000 .* Fixtures\.Leaks\.StaticCacheEntry$" <<< "$summary" || { echo "$summary"; echo "Known answer failed on .NET $major: 2,000 StaticCacheEntry objects"; exit 1; }
cat "$work"/log/*.log > "$work/all.txt"
grep -E "^# HeapScope " "$work/all.txt" | grep -qF "; .NET $major." || { echo "The CLI did not run on .NET $major"; exit 1; }
grep -E "HeapScope worker .* started: " "$work/all.txt" | grep -qF "; .NET $major." || { echo "The worker did not run on .NET $major"; exit 1; }
echo "The CLI and its worker run on .NET $major and count the fixture's objects."
