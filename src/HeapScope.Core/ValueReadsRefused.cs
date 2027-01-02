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

namespace HeapScope.Core;

/// <summary>
/// Why a full dump's field values and strings are not read: its DAC was declined, or its index cache came from
/// an older loader because a rebuild could not reach a DAC. A snapshot that carries it has no <see cref="IObjectReader"/>;
/// every rule that offers or refuses a value read words its refusal with <see cref="Reason"/>.
/// </summary>
/// <param name="Reason">The user-facing reason, with a next step; never dump contents.</param>
/// <param name="MemoryReason">The same for the memory of the whole process, which needs the DAC too; null says it with <paramref name="Reason"/>.</param>
public sealed record ValueReadsRefused(string Reason, string? MemoryReason = null);
