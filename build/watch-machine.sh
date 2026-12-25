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

# Prints how loaded the machine is, a line every few seconds, until it is stopped (Linux only). CI runs it beside the Linux integration
# tests: their machine was shut down in the middle of them now and then, and what a lost machine leaves behind is the log it had
# already sent. Numbers and program names only.
#   load     processes running or waiting, over 1 minute          free   memory still available, in MB
#   dirty    MB written by programs and not yet on the disk       disk   free on / and in the temp folder, in MB
#   stalled  the share of the last 10 s in which some process waited for the CPU, memory or the disk, in percent
#   top      the programs using the most memory, in MB, with how many of each run
# Usage: watch-machine.sh [seconds between lines, default 5]
set -uo pipefail
every="${1:-5}"
stalled() { sed -n 's/^some avg10=\([0-9]*\).*/\1/p' "/proc/pressure/$1" 2> /dev/null || true; }
while true; do
  read -r load _ < /proc/loadavg
  memory=$(awk '/^MemAvailable:/ { free = $2 } /^SwapFree:/ { swap = $2 } /^(Dirty|Writeback):/ { dirty += $2 } END { printf "free %d swap %d dirty %d", free / 1024, swap / 1024, dirty / 1024 }' /proc/meminfo)
  disk=$(df -Pm / "${TMPDIR:-/tmp}" | awk 'NR > 1 { printf "%s%d", (NR > 2 ? "/" : ""), $4 }')
  top=$(ps -eo rss=,comm= | awk '{ rss = $1; $1 = ""; sum[$0] += rss; count[$0]++ } END { for (name in sum) printf "%d%s x%d\n", sum[name] / 1024, name, count[name] }' | sort -rn | head -4 | paste -sd, | sed 's/,/, /g')
  echo "machine $(date -u +%T) load $load $memory disk $disk stalled cpu $(stalled cpu) memory $(stalled memory) io $(stalled io); top $top"
  sleep "$every"
done
