/*
  HeapScope
  Copyright (C) 2026 Ray Klundt
  https://github.com/klundt-org/HeapScope

  This program is free software: you can redistribute it and/or modify
  it under the terms of the GNU Affero General Public License as published
  by the Free Software Foundation, version 3 only, with additional terms
  under Section 7 of that license.

  Additional terms, including attribution requirements, apply.
  See the ADDITIONAL-TERMS.md file distributed with this program.

  This program is distributed in the hope that it will be useful,
  but WITHOUT ANY WARRANTY; without even the implied warranty of
  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
  GNU Affero General Public License for more details.

  You should have received a copy of the GNU Affero General Public License
  along with this program (see the LICENSE file). If not, see
  <https://www.gnu.org/licenses/>.

  Commercial licenses are available. See COMMERCIAL.md.
*/
"use strict";
// A click on a picture opens it over the page. Without this script, or with Ctrl or the middle button, the link opens the file itself.
(function () {
  const viewer = document.createElement("dialog");
  viewer.className = "viewer";
  viewer.innerHTML = '<button type="button" aria-label="Close"><svg viewBox="0 0 16 16" aria-hidden="true"><path d="M2 2 14 14M14 2 2 14"/></svg></button><img alt="">';
  const large = viewer.querySelector("img");
  document.body.append(viewer);

  for (const link of document.querySelectorAll("a.shot")) link.addEventListener("click", e => {
    if (e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
    e.preventDefault();
    const small = link.querySelector("img");
    // The one shown on the page, so a dark page opens the dark picture.
    large.src = small.currentSrc || link.href;
    large.alt = small.alt;
    large.width = small.getAttribute("width");
    large.height = small.getAttribute("height");
    viewer.setAttribute("aria-label", small.alt);
    viewer.showModal();
  });
  // Esc closes a dialog by itself; so do the button and a click beside the picture.
  viewer.addEventListener("click", e => { if (e.target !== large) viewer.close(); });
})();
