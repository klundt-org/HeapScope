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

# Builds the fixtures for .NET 11 with the .NET 11 SDK (sprint 5.2), for the known answers on .NET 11: HeapScope itself is built
# by the .NET 10 SDK that global.json names, which cannot build for it. Run after the solution's build; it changes neither its
# output nor its lock files. Needs a .NET 11 SDK beside the .NET 10 one (build/net11/global.json).
# Usage: net11-fixtures.sh [Release|Debug]
set -euo pipefail
configuration="${1:-Release}"
cd "$(dirname "$0")/net11"
dotnet --version > /dev/null || { echo "The .NET 11 fixtures need a .NET 11 SDK: https://dotnet.microsoft.com/download/dotnet/11.0" >&2; exit 1; }
for fixture in LeakyConsole LeakyApi LeakyWpf; do
  dotnet build "../../fixtures/$fixture" -c "$configuration" -p:HeapScopeFixtureSdk11=true
done
