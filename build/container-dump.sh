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

# Takes a dump of the LeakyConsole fixture in a container with the commands docs/containers.md shows, as written (sprint 5.3): a command
# the page changes is run as changed, and one that no longer works fails here. The container gets none of this machine's
# environment, which the dump would hold; that is checked.
# Usage: container-dump.sh <docker|docker-alpine|docker-chiseled|kubernetes> <dump path> [configuration]
#   docker           Microsoft's default .NET image, as root
#   docker-alpine    the Alpine image, as its user "app" and with the musl build of dotnet-dump
#   docker-chiseled  the image without a shell: the lines the page says to leave out are left out
#   kubernetes       the default image in a pod of a new kind cluster, deleted afterwards
set -euo pipefail
[ $# -ge 2 ] || { echo "Usage: container-dump.sh <docker|docker-alpine|docker-chiseled|kubernetes> <dump path> [Release|Debug]" >&2; exit 64; }
where="$1"
mkdir -p "$(dirname "$2")"
dump="$(cd "$(dirname "$2")" && pwd)/$(basename "$2")"
cd "$(dirname "$0")/.."
fixture="$PWD/fixtures/LeakyConsole/bin/${3:-Release}/net10.0"
image=mcr.microsoft.com/dotnet/runtime:10.0
leak=(/app/LeakyConsole.dll --leak all --count 2000 --payload 32 --late-garbage 300)
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

section() { awk -v heading="## $1" '$0 == heading { on = 1; next } /^## / { on = 0 } on' docs/containers.md | awk '/^```bash$/ { on = 1; next } /^```$/ { on = 0 } on'; }
ready() { for _ in $(seq 1 60); do "$@" 2>&1 | grep -q "READY pid=1" && return 0; sleep 1; done; echo "The fixture was not ready within 60 s:" >&2; "$@" >&2; return 1; }

case "$where" in
  docker*)
    steps=$(section Docker)
    user=()
    case "$where" in
      docker) ;;
      docker-alpine) image="$image-alpine"; user=(--user app); steps="${steps//linux-x64/linux-musl-x64}" ;;
      docker-chiseled)
        image="$image-noble-chiseled"
        steps=$(grep -v -- "--user 0" <<< "$steps" | sed 's/^docker cp dotnet-dump /chmod 755 dotnet-dump\n&/') ;;
      *) echo "Unknown container: $where" >&2; exit 64 ;;
    esac
    # Refused when a container of that name exists, which is not this script's to remove; the trap removes only the one made here.
    docker run -d --name my-app --entrypoint dotnet "${user[@]}" -v "$fixture:/app:ro" "$image" "${leak[@]}" > /dev/null
    trap 'docker rm -f my-app > /dev/null 2>&1 || true; rm -rf "$work"' EXIT
    ready docker logs my-app
    ;;
  kubernetes)
    steps=$(section Kubernetes)
    if kind get clusters 2> /dev/null | grep -qx heapscope; then echo "A kind cluster named heapscope exists already" >&2; exit 1; fi
    printf 'FROM %s\nCOPY . /app\n' "$image" | docker build -q -t heapscope-fixture:ci -f - "$fixture"
    trap 'kind delete cluster --name heapscope || true; rm -rf "$work"' EXIT
    kind create cluster --name heapscope --wait 120s
    kind load docker-image heapscope-fixture:ci --name heapscope
    kubectl run my-app --image=heapscope-fixture:ci --image-pull-policy=Never --command -- dotnet "${leak[@]}"
    kubectl wait --for=condition=Ready pod/my-app --timeout=120s
    ready kubectl logs my-app
    ;;
  *) echo "Unknown container: $where" >&2; exit 64 ;;
esac

[ -n "$steps" ] || { echo "docs/containers.md has no commands for $where" >&2; exit 1; }
echo "$steps"
(cd "$work" && bash -euo pipefail -c "$steps")
if grep -qaE "GITHUB_[A-Z_]+=|RUNNER_[A-Z_]+=|ACTIONS_[A-Z_]+=" "$work/app.dmp"; then echo "The dump holds this machine's environment" >&2; exit 1; fi
# Whole, as a copy that was cut short is not: every part the core file lists is inside it.
python3 - "$work/app.dmp" <<'PY'
import os, struct, sys
with open(sys.argv[1], "rb") as f:
    head = f.read(64)
    assert head[:4] == b"\x7fELF", "not a core file"
    offset, size, count = struct.unpack_from("<Q", head, 32)[0], *struct.unpack_from("<HH", head, 54)
    f.seek(offset)
    parts = [struct.unpack_from("<QQQQ", f.read(size), 8) for _ in range(count)]
end = max(p[0] + p[3] for p in parts)
length = os.path.getsize(sys.argv[1])
assert parts and end <= length, f"the dump is cut short: {length} of {end} bytes"
PY
mv "$work/app.dmp" "$dump"
echo "docs/containers.md's commands took a dump ($where): $(du -h "$dump" | cut -f1)"
