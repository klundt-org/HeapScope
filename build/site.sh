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

# Puts the website (docs/site) together as GitHub Pages serves it: the pages, their styles and script, and the pictures of docs/images they show.
# In the repository a page takes a picture from ../images/, which works when it is opened from disk; a website has nothing above
# its root, so the pictures go into images/ and the pages point there. Refuses a file in docs/site that is not part of a page (notes
# would become public) and a link to a page or file the website does not have. Changes nothing in the repository.
# Usage: site.sh <empty output folder>
set -euo pipefail
[ $# -eq 1 ] || { echo "Usage: site.sh <empty output folder>" >&2; exit 64; }
mkdir -p "$1"
out=$(cd "$1" && pwd)
[ -z "$(ls -A "$out")" ] || { echo "Not empty: $out" >&2; exit 64; }
cd "$(dirname "${BASH_SOURCE[0]}")/../docs"

other=$(find site -type f ! -name '*.html' ! -name '*.css' ! -name '*.js' ! -name '*.svg')
[ -z "$other" ] || { printf 'Not part of a page, and it would be published:\n%s\n' "$other" >&2; exit 1; }

cp -r site/. "$out/"
mkdir "$out/images"
for picture in $(grep -ohE '\.\./images/[A-Za-z0-9._-]+' site/*.html | sort -u); do
  cp "images/${picture##*/}" "$out/images/"
done
sed -i 's|\.\./images/|images/|g' "$out"/*.html

bad=0
for page in "$out"/*.html; do
  for link in $(grep -oE '(href|src)="[^"]*"' "$page" | sed -E 's/^[a-z]+="([^"#?]*).*/\1/' | sort -u); do
    case "$link" in
      https://*) ;;
      *) [ -f "$out/$link" ] && [[ "$link" != ../* ]] || { echo "${page##*/}: no such file on the website: $link" >&2; bad=1; } ;;
    esac
  done
done
[ "$bad" -eq 0 ] || exit 1
echo "The website: $(find "$out" -type f | wc -l | tr -d ' ') files, $(du -sk "$out" | cut -f1) KB, in $out"
