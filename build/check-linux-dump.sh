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

# Checks on Windows that a full dump taken on Linux, of Microsoft's own .NET, is opened as docs/containers.md says (sprint 5.3; ADR-017): refused
# with the setting that allows it, opened once a download is allowed, opened again from the file kept then with downloads off, and
# the file deleted by Purge all. Needs the network (msdl.microsoft.com). The dump is a LeakyConsole fixture's.
# Usage: check-linux-dump.sh <heapscope-cli> <dump>
set -euo pipefail
cli="$1"
dump="$2"
work="$(mktemp -d)"
trap 'code=$?; if [ $code -ne 0 ]; then for f in "$work"/log/*.log; do [ -f "$f" ] && { echo "== $f" >&2; tail -40 "$f" >&2; }; done; fi; rm -rf "$work"' EXIT
# Never the user's own HeapScope folder (sprint 4.7).
export HEAPSCOPE_DATA_FOLDER="$work/data" Logging__File__Directory="$work/log"
downloads="$work/data/symbols"
fail() { echo "$1" >&2; exit 1; }
# Each open reads the dump itself, not the index an earlier one saved beside it.
fresh() { rm -f "$dump".hsidx*; }
dacs() { find "$downloads" -type f -name mscordaccore.dll 2>/dev/null | wc -l; }
counted() { grep -qE "^ +2,000 .* Fixtures\.Leaks\.StaticCacheEntry$" <<< "$1" || fail "Known answer failed: 2,000 StaticCacheEntry objects. $1"; }

fresh
if refused=$("$cli" summary "$dump" 2>&1); then fail "A Linux dump opened with downloads off and nothing downloaded"; fi
grep -q -- "--allow-symbol-server" <<< "$refused" || fail "The refusal does not name the option: $refused"
[ "$(dacs)" -eq 0 ] || fail "A file was downloaded with downloads off"

fresh
counted "$("$cli" summary "$dump" --filter StaticCacheEntry --allow-symbol-server | tr -d '\r')"
[ "$(dacs)" -eq 1 ] || fail "The downloaded DAC is not in HeapScope's folder: $(find "$work/data" -type f)"
grep -hq "DAC for .* downloaded from Microsoft's symbol server (no local file matched)" "$work"/log/*.log || fail "The log has no warning that a DAC was downloaded"

fresh
counted "$("$cli" summary "$dump" --filter StaticCacheEntry | tr -d '\r')"
grep -hq "accepted by downloaded before from Microsoft's symbol server" "$work"/log/*.log || fail "The log does not say the kept DAC was used"

if command -v jq > /dev/null; then
  fresh
  bash "$(dirname "$0")/check-known-answers.sh" "$cli" "$dump"
elif [ -n "${CI:-}" ]; then
  fail "jq is missing: the known answers were not checked"
else
  echo "jq is missing here: only the cache entries were counted."
fi

"$cli" purge all --yes
[ ! -e "$downloads" ] || fail "Purge all left the downloads: $(find "$downloads")"
fresh
echo "The Linux dump opens on Windows as documented."
