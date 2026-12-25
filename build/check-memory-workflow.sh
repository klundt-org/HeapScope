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

# Runs the steps of docs/memory-check.yml, the workflow users copy into their own repositories, as they are written there, on the
# LeakyApi fixture: only the values under its "env" are replaced, as a user replaces them, and HeapScope is installed from the package
# given instead of nuget.org. Without a leak it must pass; with one it must fail in the comparison, naming the type; and a request
# the app refuses, a count that is no number and a limit that is no size must each end it where they belong, and say why. Linux only, with yq (GitHub's machines have it).
# Usage: check-memory-workflow.sh <folder with HeapScope.Cli.<version>.nupkg>
set -euo pipefail
[ $# -eq 1 ] || { echo "Usage: check-memory-workflow.sh <package folder>" >&2; exit 64; }
packages=$(cd "$1" && pwd)
cd "$(dirname "$0")/.."
workflow=docs/memory-check.yml
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
work=$(mktemp -d)
pid=""
trap '[ -z "$pid" ] || kill "$pid" 2> /dev/null || true; rm -rf "${work:?}"' EXIT

# The actions a user gets are the major versions this repository's own CI runs with, named by their commit as there.
grep -oE "uses: .*" "$workflow" | while read -r line; do
  [[ "$line" =~ ^uses:\ ([^@]+)@[0-9a-f]{40}\ #\ (v[0-9]+)\. ]] || { echo "$workflow does not name an action by its commit and version: $line" >&2; exit 1; }
  grep -qE "uses: ${BASH_REMATCH[1]}@[0-9a-f]{40} # ${BASH_REMATCH[2]}\." .github/workflows/ci.yml || { echo "$workflow has another major version of ${BASH_REMATCH[1]} than ci.yml: copy ci.yml's line" >&2; exit 1; }
done

# From the given package only, never the one of the same version on nuget.org.
cat > "$work/nuget.config" <<CONFIG
<configuration><packageSources><clear /><add key="heapscope" value="$packages" /></packageSources></configuration>
CONFIG
[ "$(yq '.env.HEAPSCOPE_VERSION' "$workflow")" = "$version" ] || { echo "$workflow installs another version of HeapScope than this one, $version" >&2; exit 1; }
[ "$(yq '.defaults.run.shell' "$workflow")" = bash ] || { echo "$workflow does not run its steps in bash, as this check does" >&2; exit 1; }
dotnet tool install HeapScope.Cli --version "$version" --configfile "$work/nuget.config" --tool-path "$work/tool"

# LeakyApi as an app for one version of .NET, as a user's is: the fixture's own project builds for several, which "dotnet publish"
# refuses without being told which.
mkdir "$work/app"
cat > "$work/app/LeakyApi.csproj" <<PROJECT
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$PWD/fixtures/LeakyApi/Program.cs" />
    <ProjectReference Include="$PWD/fixtures/Leaks/Leaks.csproj" />
  </ItemGroup>
</Project>
PROJECT

# run <name> <expected result> <step it must end in> [KEY=value ...]: each step in a shell of its own, as GitHub runs it ("shell: bash"
# is bash -eo pipefail), with what the steps before it wrote to GITHUB_ENV. What they print is kept in <name>/log.
run() {
  local name="$1" expected="$2" last="$3" step count shell code=0 ended="" result=0
  shift 3
  local temp="$work/$name"
  mkdir -p "$temp"
  : > "$temp/env"
  : > "$temp/summary.md"
  yq -o=props '.env' "$workflow" | sed -n 's/^\([A-Z_]*\) = /\1=/p' > "$temp/values"
  for value in "$@"; do
    case "$value" in
      Leaks__*|Clean__*) ;; # the fixture's own settings
      *) grep -q "^${value%%=*}=" "$temp/values" || { echo "$workflow has no value ${value%%=*} to replace" >&2; exit 1; } ;;
    esac
    echo "$value" >> "$temp/values"
  done
  echo "== $name"
  count=$(yq '.jobs.memory-check.steps | length' "$workflow")
  for ((i = 0; i < count; i++)); do
    step=$(yq ".jobs.memory-check.steps[$i].name // \"\"" "$workflow")
    shell=$(yq ".jobs.memory-check.steps[$i].run // \"\"" "$workflow")
    condition=$(yq ".jobs.memory-check.steps[$i].if // \"\"" "$workflow")
    [ -n "$shell" ] && [ "$step" != "Install HeapScope" ] || continue
    # After a failure only a step with a condition runs: the app's output, unless the comparison is what failed.
    case "$condition" in
      "") [ "$result" -eq 0 ] || continue ;;
      "failure() && steps.compare.outcome != 'failure'") [ "$result" -ne 0 ] && [ "$ended" != Compare ] || continue ;;
      *) echo "This check does not know the condition of \"$step\": $condition" >&2; exit 1 ;;
    esac
    echo "-- $step" | tee -a "$temp/log"
    mapfile -t environment < <(cat "$temp/values" "$temp/env")
    code=0
    env "${environment[@]}" PATH="$work/tool:$PATH" RUNNER_TEMP="$temp" GITHUB_ENV="$temp/env" GITHUB_STEP_SUMMARY="$temp/summary.md" \
      HEAPSCOPE_DATA_FOLDER="$temp/data" bash --noprofile --norc -eo pipefail -c "$shell" 2>&1 | tee -a "$temp/log" | tail -30 || code=${PIPESTATUS[0]}
    pid=$(sed -n 's/^APP_PID=//p' "$temp/env")
    if [ -z "$condition" ]; then
      ended="$step"
      result="$code"
    fi
  done
  # The next run's app listens on the same port.
  if [ -n "$pid" ]; then
    kill "$pid" 2> /dev/null || true
    for _ in $(seq 50); do kill -0 "$pid" 2> /dev/null || break; sleep 0.2; done
  fi
  pid=""
  [ "$result" -eq "$expected" ] && [ "$ended" = "$last" ] || { echo "$name: ended in \"$ended\" with $result, expected \"$last\" with $expected" >&2; exit 1; }
}

# says <run> <log or summary.md> <text>
says() {
  grep -qF -- "$3" "$work/$1/$2" || { echo "$1: its $2 does not say \"$3\"" >&2; exit 1; }
}

app=(PROJECT="$work/app/LeakyApi.csproj" APP=LeakyApi.dll READY_URL=http://127.0.0.1:5080/health
  REQUEST_URL=http://127.0.0.1:5080/work REQUEST_METHOD=POST WARMUP_REQUESTS=200 REQUESTS=1000 LIMIT=1MB)
run no-leak 0 Compare "${app[@]}" Leaks__Enabled=none Clean__Enabled=true
says no-leak summary.md "Memory check passed"
says no-leak summary.md "matching rows grew by"
run leak 2 Compare "${app[@]}" Leaks__Enabled=StaticCache
says leak summary.md "Fixtures.Leaks.StaticCacheEntry"
says leak summary.md "Memory check failed: the app's memory grew by more than 1MB"
run refused-requests 1 "Warm up, then capture" "${app[@]}" REQUEST_URL=http://127.0.0.1:5080/missing Leaks__Enabled=none
says refused-requests log "was answered with status 404"
says refused-requests log "-- The app's output"
run no-number 1 Prepare "${app[@]}" REQUESTS=1,000 Leaks__Enabled=none
says no-number log "\"1,000\" is not a number of requests"
run no-size 64 Compare "${app[@]}" WARMUP_REQUESTS=10 REQUESTS=10 LIMIT="5 megs" Leaks__Enabled=none
says no-size summary.md "could not compare"
says no-size summary.md "is not a size"
echo "$workflow passes without a leak, fails with one and names its type, and says why it stops when it cannot check."
