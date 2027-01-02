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

/// <summary>A part of a process's memory. Every byte counted is in exactly one.</summary>
public enum ProcessMemoryPart
{
    /// <summary>The .NET objects, garbage not collected yet included.</summary>
    Objects = 0,

    /// <summary>The gaps between objects in the heap.</summary>
    FreeInHeap = 1,

    /// <summary>Heap memory with no object in it yet, or no longer, that the GC keeps.</summary>
    KeptByGc = 2,

    /// <summary>The GC's own tables.</summary>
    GcTables = 3,

    /// <summary>The runtime's own data on types and methods.</summary>
    Runtime = 4,

    /// <summary>Compiled code.</summary>
    CompiledCode = 5,

    /// <summary>The used part of the threads' stacks.</summary>
    Stacks = 6,

    /// <summary>Private memory nothing above explains: native libraries, and what the program took without the GC.</summary>
    Other = 7,
}
