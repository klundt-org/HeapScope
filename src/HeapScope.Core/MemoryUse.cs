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

/// <summary>Who uses a range of memory.</summary>
public enum MemoryUse
{
    /// <summary>A segment or region of the GC heap.</summary>
    Heap = 0,

    /// <summary>A heap region the GC emptied and keeps for later.</summary>
    EmptyHeapRegion = 1,

    /// <summary>The GC's own tables: its bookkeeping and the handle tables.</summary>
    GcTables = 2,

    /// <summary>The used part of a thread's stack.</summary>
    Stack = 3,

    /// <summary>A stack's part no method ever reached: set aside, and not in use.</summary>
    UntouchedStack = 4,

    /// <summary>The runtime's own data on the program's types and methods.</summary>
    Runtime = 5,

    /// <summary>Machine code the runtime compiled while the program ran.</summary>
    CompiledCode = 6,
}
