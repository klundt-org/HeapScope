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

/// <summary>What a full dump records of its process's memory.</summary>
/// <param name="Regions">The memory the process was given.</param>
/// <param name="Claims">Who uses it, as far as the runtime and the threads tell.</param>
/// <param name="WorkingSetBytes">What was in physical memory, when the dump records it.</param>
/// <param name="PeakWorkingSetBytes">The most that ever was, when the dump records it.</param>
/// <param name="SystemPrivateBytes">The private bytes the system itself counted, when the dump records them.</param>
/// <param name="Threads">The threads the dump holds, the runtime's and native ones included.</param>
/// <param name="StacksNotSearched">Stacks not searched to the end (too many threads, or a dump cut short), so what they count is a lower bound.</param>
/// <param name="IsMapped">Whether the regions are memory the process was promised and need not have used (Linux), rather than committed (Windows).</param>
/// <param name="ListsGcMemory">
/// Whether the runtime names the memory the GC keeps empty and uses itself. .NET 6 and 7 do not, so nothing claims it there.
/// </param>
/// <param name="Evidence">How it was read, for the log; no memory contents.</param>
public sealed record ProcessMemoryMap(
    IReadOnlyList<MemoryRegion> Regions,
    IReadOnlyList<MemoryClaim> Claims,
    long? WorkingSetBytes,
    long? PeakWorkingSetBytes,
    long? SystemPrivateBytes,
    int Threads,
    int StacksNotSearched,
    bool IsMapped,
    bool ListsGcMemory,
    string Evidence);
