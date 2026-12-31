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

# Checks that objects held only by GC handles are reachable in a dump of a Server GC process with fewer heaps than processors
# (peer review 4.5: the runtime's own walk of the handle tables leaves out those past the heap count). On Linux a dump does not
# record its processors, so nothing but the count of the tables says that the walk read them all.
# Usage: check-handles.sh <heapscope-cli, by its full path> <work folder>
set -euo pipefail
cli="$1"
work="$2"
# Never the user's own HeapScope folder (sessions, logs, trusted DACs) (sprint 4.7).
export HEAPSCOPE_DATA_FOLDER="${HEAPSCOPE_DATA_FOLDER:-$work/data}"
mkdir -p "$work"
here="$(dirname "$0")"
export DOTNET_gcServer=1 DOTNET_GCHeapCount=2 DOTNET_GCDynamicAdaptationMode=0
export FIXTURE_ARGS="--leak none --handles-under-load 200"
bash "$here/fixture-dump.sh" "$work/handles.dmp" "cli=$cli"
unset DOTNET_gcServer DOTNET_GCHeapCount DOTNET_GCDynamicAdaptationMode
export Logging__File__Directory="$work/log"
expected=$(grep -oE 'HANDLES [0-9]+' "$work/fixture.log" | cut -d' ' -f2 || true)
[ -n "$expected" ] || { echo "The fixture did not say how many handles it made"; exit 1; }
for type in HandleHeld HandleValue; do
  "$cli" instances "$work/handles.dmp" --type "Fixtures.Leaks.$type" --retained --all --format json > "$work/$type.json"
  jq -e --argjson n "$expected" '.TotalObjects == $n and (.Rows | length) == $n and all(.Rows[]; .Retained != null and .Retained > 0)' "$work/$type.json" > /dev/null \
    || { echo "Known answer failed: $expected reachable objects of $type"; jq '{TotalObjects, Reached: ([.Rows[] | select(.Retained != null)] | length)}' "$work/$type.json"; exit 1; }
done
walk=$(grep -rhoE "GC handles [A-Z][a-z]+: [^;]*;[^;]*" "$work/log" | head -1 || true)
echo "$walk"
case "$walk" in
  "GC handles Recovered"*) ;;
  # .NET 11's own walk leaves none out (sprint 5.2), and .NET 6 to 8 make no handle in a table past their heaps.
  "GC handles Complete"*) [ "$(nproc)" -le 2 ] || [[ "${HEAPSCOPE_FIXTURE_RUNTIME:-}" =~ ^net(6|7|8|11)\.0$ ]] || { echo "Nothing was left out, so nothing was checked"; exit 1; } ;;
  *) echo "The walk of the GC handles is in doubt"; exit 1 ;;
esac
rm -f "$work"/handles.dmp*
echo "All $expected objects held by GC handles are reached, and those held by dependent handles."
