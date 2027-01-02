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
// A lesson's video is a link to YouTube. A press on it puts YouTube's player in its place, so nothing is asked of YouTube before that.
// From disk the link opens YouTube itself: its player refuses a page that has no web address.
for (const link of document.querySelectorAll("a[data-video]")) link.addEventListener("click", e => {
  if (e.ctrlKey || e.metaKey || e.shiftKey || e.altKey || !location.protocol.startsWith("http")) return;
  e.preventDefault();
  const player = document.createElement("iframe");
  player.src = `https://www.youtube-nocookie.com/embed/${link.dataset.video}?autoplay=1&rel=0`;
  player.title = link.getAttribute("aria-label").replace("Play the video: ", "Video: ");
  player.allow = "autoplay; encrypted-media; fullscreen; picture-in-picture";
  player.allowFullscreen = true;
  player.referrerPolicy = "strict-origin-when-cross-origin";
  link.replaceWith(player);
  player.focus();
});
