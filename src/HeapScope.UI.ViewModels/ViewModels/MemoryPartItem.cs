// HeapScope
// Copyright (C) 2026 Ray Klundt
// https://github.com/klundt-org/HeapScope
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU Affero General Public License as published
// by the Free Software Foundation, version 3 only, with additional terms
// under Section 7 of that license.
//
// Additional terms, including attribution requirements, apply.
// See the ADDITIONAL-TERMS.md file distributed with this program.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU Affero General Public License for more details.
//
// You should have received a copy of the GNU Affero General Public License
// along with this program (see the LICENSE file). If not, see
// <https://www.gnu.org/licenses/>.
//
// Commercial licenses are available. See COMMERCIAL.md.

namespace HeapScope.UI.ViewModels;

/// <summary>A part of the process's memory as the Memory tab lists it.</summary>
/// <param name="Name">What the part is called.</param>
/// <param name="About">What it is, in a line.</param>
/// <param name="Size">Its size, and its share of the total.</param>
/// <param name="Fraction">Its share of the total, 0 to 1, for the bar.</param>
/// <param name="Change">How much it grew since the baseline; null without one.</param>
/// <param name="Grew">Whether that is growth, which is shown in the growth color.</param>
public sealed record MemoryPartItem(string Name, string About, string Size, double Fraction, string? Change, bool Grew);
