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

namespace HeapScope.Analysis;

/// <summary>Where to look next: the largest group of parts.</summary>
public enum ProcessMemoryLead
{
    /// <summary>The objects: the heap is the place to look.</summary>
    Objects = 0,

    /// <summary>Heap memory without objects: free, kept or the GC's tables.</summary>
    EmptyHeap = 1,

    /// <summary>The runtime's data and compiled code.</summary>
    Runtime = 2,

    /// <summary>The threads' stacks.</summary>
    Stacks = 3,

    /// <summary>Memory .NET does not manage.</summary>
    Other = 4,
}
