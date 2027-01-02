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

namespace HeapScope.Contracts;

/// <summary>A process's private memory by part, and what the dump records beside it.</summary>
/// <param name="Parts">Every part once, in <see cref="ProcessMemoryPartDto"/>'s order; they add up to <paramref name="TotalBytes"/>.</param>
/// <param name="TotalBytes">The private memory the system gave the process, without reserved addresses and untouched stacks.</param>
/// <param name="FileBytes">Files mapped into the process, such as libraries: not in the total.</param>
/// <param name="MappedBytes">Memory mapped as data, shared with other processes or a data file: not in the total. A Windows dump does not say which of the two.</param>
/// <param name="UntouchedStackBytes">Set aside for thread stacks and never used: not in the total. 0 on Windows, which gives a stack memory as it grows.</param>
/// <param name="Threads">The threads in the dump, native ones included.</param>
/// <param name="StacksNotSearched">Threads whose stack counts as a lower bound, because it could not be searched to the end: too many threads, or a dump cut short.</param>
/// <param name="WorkingSetBytes">What was in physical memory, files included; null when the dump does not record it (Linux).</param>
/// <param name="PeakWorkingSetBytes">The most that ever was; null like <paramref name="WorkingSetBytes"/>.</param>
/// <param name="SystemPrivateBytes">The process's private memory as the system counted it; null when the dump does not record it (Linux).</param>
/// <param name="Lead">The largest group of parts.</param>
/// <param name="LeadBytes">The bytes of that group.</param>
/// <param name="MappedMemory">
/// Whether the total is memory the process was promised, which it need not have used (a Linux dump, which records no more);
/// false when the system had committed it (Windows).
/// </param>
/// <param name="ListsGcMemory">
/// Whether the runtime names the memory the GC keeps empty and uses itself; false for .NET 6 and 7, where it counts as everything else.
/// </param>
/// <param name="CompleteGraph">Whether the whole heap was read; when not, objects that were not count as kept by the GC.</param>
/// <param name="FreeSpaceRecorded">Whether the gaps between objects are known; when not (an older index cache), they count as kept by the GC.</param>
public sealed record ProcessMemoryResult(
    IReadOnlyList<ProcessMemoryPartBytes> Parts,
    long TotalBytes,
    long FileBytes,
    long MappedBytes,
    long UntouchedStackBytes,
    int Threads,
    int StacksNotSearched,
    long? WorkingSetBytes,
    long? PeakWorkingSetBytes,
    long? SystemPrivateBytes,
    ProcessMemoryLeadDto Lead,
    long LeadBytes,
    bool MappedMemory,
    bool ListsGcMemory,
    bool CompleteGraph,
    bool FreeSpaceRecorded,
    double ElapsedSeconds)
{
    /// <summary>The bytes of <paramref name="part"/>.</summary>
    public long BytesOf(ProcessMemoryPartDto part) => Parts.FirstOrDefault(p => p.Part == part)?.Bytes ?? 0;
}
