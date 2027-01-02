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

# Writes the three manifest files winget needs for a version (sprint 5.4, ADR-039): the release's own Windows zip, installed as
# portable programs. The app and the command line need the files beside them, so winget puts their folder on the PATH
# (ArchiveBinariesDependOnPath) instead of making links to them. An upgrade removes the old version first (UpgradeBehavior): otherwise
# winget, up to 1.29 at least, takes the old folder off the PATH and does not put the new one on it (microsoft/winget-cli#6461). The files go into a pull request to
# https://github.com/microsoft/winget-pkgs, which the owner sends (DEVELOPER.md 7).
# Usage: winget-manifest.sh <version> <SHA-256 of the zip> <empty output folder> [address of the zip, default the release's]
set -euo pipefail
[ $# -eq 3 ] || [ $# -eq 4 ] || { echo "Usage: winget-manifest.sh <version> <SHA-256 of the zip> <empty output folder> [address of the zip]" >&2; exit 64; }
version="$1"
sha=$(tr 'a-f' 'A-F' <<< "$2")
out="$3"
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "Not a version (X.Y.Z): $version" >&2; exit 64; }
[[ "$sha" =~ ^[0-9A-F]{64}$ ]] || { echo "Not a SHA-256: $2" >&2; exit 64; }
repository=https://github.com/klundt-org/HeapScope
url="${4:-$repository/releases/download/v$version/HeapScope-v$version-win-x64.zip}"
# The one folder in the zip carries the zip's name (build/archive.sh).
folder=$(basename "$url" .zip)
id=RayKlundt.HeapScope
# The format winget-pkgs' reviewers ask for (2027-01-01: 1.12 at least, 1.28.0 preferred). CI checks that its older winget can
# still install from it (build/check-winget.sh).
schema=1.28.0
mkdir -p "$out"
[ -z "$(ls -A "$out")" ] || { echo "Not empty: $out" >&2; exit 1; }

cat > "$out/$id.yaml" <<YAML
# yaml-language-server: \$schema=https://aka.ms/winget-manifest.version.$schema.schema.json

PackageIdentifier: $id
PackageVersion: $version
DefaultLocale: en-US
ManifestType: version
ManifestVersion: $schema
YAML

cat > "$out/$id.installer.yaml" <<YAML
# yaml-language-server: \$schema=https://aka.ms/winget-manifest.installer.$schema.schema.json

PackageIdentifier: $id
PackageVersion: $version
InstallerType: zip
NestedInstallerType: portable
NestedInstallerFiles:
- RelativeFilePath: $folder\\HeapScope.exe
- RelativeFilePath: $folder\\heapscope-cli.exe
ArchiveBinariesDependOnPath: true
UpgradeBehavior: uninstallPrevious
Commands:
- heapscope
- heapscope-cli
Installers:
- Architecture: x64
  InstallerUrl: $url
  InstallerSha256: $sha
ManifestType: installer
ManifestVersion: $schema
YAML

cat > "$out/$id.locale.en-US.yaml" <<YAML
# yaml-language-server: \$schema=https://aka.ms/winget-manifest.defaultLocale.$schema.schema.json

PackageIdentifier: $id
PackageVersion: $version
PackageLocale: en-US
Publisher: Ray Klundt
PublisherUrl: https://github.com/klundt-org
PublisherSupportUrl: $repository/issues
PackageName: HeapScope
PackageUrl: $repository
License: AGPL-3.0-only with additional terms
LicenseUrl: $repository/blob/v$version/ADDITIONAL-TERMS.md
Copyright: Copyright (C) 2026 Ray Klundt
ShortDescription: A free, open source memory profiler for .NET 6 to 11, as a desktop app and a command line tool.
Description: See what is filling your .NET heap, why it is still there, and what grew. HeapScope captures and opens memory dumps, and your dumps never leave your machine.
Moniker: heapscope
Tags:
- diagnostics
- dotnet
- memory
- memory-leak
- memory-profiler
- profiler
ReleaseNotesUrl: $repository/releases/tag/v$version
ManifestType: defaultLocale
ManifestVersion: $schema
YAML
echo "$out"
