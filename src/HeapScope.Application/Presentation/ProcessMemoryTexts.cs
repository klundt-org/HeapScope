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

using HeapScope.Contracts;

namespace HeapScope.Application.Presentation;

/// <summary>What the parts of a process's memory are called and mean, said the same way by the app and the CLI.</summary>
public static class ProcessMemoryTexts
{
    public static string Name(ProcessMemoryPartDto part) => part switch
    {
        ProcessMemoryPartDto.Objects => "Objects",
        ProcessMemoryPartDto.FreeInHeap => "Free space between objects",
        ProcessMemoryPartDto.KeptByGc => "Kept by the garbage collector",
        ProcessMemoryPartDto.GcTables => "Garbage collector's own data",
        ProcessMemoryPartDto.Runtime => "Runtime data",
        ProcessMemoryPartDto.CompiledCode => "Compiled code",
        ProcessMemoryPartDto.Stacks => "Thread stacks",
        ProcessMemoryPartDto.Other => "Everything else",
        _ => part.ToString(),
    };

    public static string About(ProcessMemoryPartDto part) => part switch
    {
        ProcessMemoryPartDto.Objects => "The .NET objects, including garbage not collected yet.",
        ProcessMemoryPartDto.FreeInHeap => "Gaps that collected objects left. Pinned objects can keep gaps from closing.",
        ProcessMemoryPartDto.KeptByGc => "Heap memory with no objects in it, which .NET keeps for the next ones.",
        ProcessMemoryPartDto.GcTables => "What the garbage collector needs to do its work.",
        ProcessMemoryPartDto.Runtime => "What .NET keeps about types, methods and assemblies. It grows when a program keeps loading or generating them.",
        ProcessMemoryPartDto.CompiledCode => "Machine code .NET compiled while the program ran.",
        ProcessMemoryPartDto.Stacks => "The used part of each thread's stack. It grows with the number of threads.",
        ProcessMemoryPartDto.Other => "Memory the runtime does not account for: native libraries, what code asked the system for directly, and some of .NET's own working memory.",
        _ => string.Empty,
    };

    /// <summary>What is largest, with its share of the total, and what to do about it.</summary>
    public static string Lead(ProcessMemoryResult memory, IFormatProvider provider)
    {
        ArgumentNullException.ThrowIfNull(memory);
        var share = memory.TotalBytes == 0 ? 0 : (double)memory.LeadBytes / memory.TotalBytes;
        return string.Format(provider, Lead(memory.Lead), string.Create(provider, $"{100 * share:F0}%"));
    }

    private static string Lead(ProcessMemoryLeadDto lead) => lead switch
    {
        ProcessMemoryLeadDto.Objects => "The largest part, {0}, is .NET objects. Start with the types, then look at what keeps them alive.",
        ProcessMemoryLeadDto.EmptyHeap => "The largest part, {0}, is heap memory without objects. The Fragmentation inspection shows the gaps and what is pinned. Without many gaps, .NET is keeping the memory for later, and a lower heap limit makes it keep less.",
        ProcessMemoryLeadDto.Runtime => "The largest part, {0}, is the runtime's own data and compiled code. Look for code that keeps loading assemblies or generating types, such as serializers or compiled expressions created again and again.",
        ProcessMemoryLeadDto.Stacks => "The largest part, {0}, is thread stacks. Look for code that starts threads and never ends them, or that blocks thread pool threads.",
        _ => "The largest part, {0}, is memory the runtime does not account for, so the object views do not explain it. Look at native libraries, and at objects that hold native memory and are not disposed.",
    };

    /// <summary>What the total counts, which differs by system.</summary>
    public static string Total(bool mappedMemory) => mappedMemory
        ? "Memory mapped by the process, without mapped files. A Linux dump does not record how much of it was in use, so the system can show a smaller number."
        : "Memory committed by the process, without mapped files.";

    /// <summary>What the dump records beside the total, a line each, with sizes written by <paramref name="size"/>.</summary>
    public static IEnumerable<string> Facts(ProcessMemoryResult memory, Func<long, string> size, IFormatProvider provider)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(size);
        yield return string.Create(provider, $"Threads: {memory.Threads:N0}");
        yield return $"Mapped files, such as libraries, not counted above: {size(memory.FileBytes)}";
        if (memory.UntouchedStackBytes > 0)
        {
            yield return $"Set aside for thread stacks and never used, not counted above: {size(memory.UntouchedStackBytes)}";
        }

        if (memory.StacksNotSearched > 0)
        {
            yield return string.Create(provider, $"The stacks of {memory.StacksNotSearched:N0} threads may have used more than is counted: there were too many to search.");
        }

        if (memory.WorkingSetBytes is { } workingSet)
        {
            yield return $"In physical memory, files included: {size(workingSet)}{(memory.PeakWorkingSetBytes is { } peak ? $" (at most {size(peak)})" : string.Empty)}";
        }
    }

    /// <summary>Why two dumps' totals do not compare, or null when they do.</summary>
    public static string? NotComparable(ProcessMemoryResult baseline, ProcessMemoryResult current)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(current);
        return baseline.MappedMemory == current.MappedMemory
            ? null
            : "One dump is from Windows and the other from Linux, which count memory differently. Only the object sizes compare.";
    }
}
