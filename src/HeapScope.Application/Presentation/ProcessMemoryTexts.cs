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
        if (memory.Lead == ProcessMemoryLeadDto.EmptyHeap && !memory.CompleteGraph)
        {
            return "The heap of this dump was not read completely, so how much of it is without objects cannot be told. The snapshot's notes say what to do.";
        }

        var share = memory.TotalBytes == 0 ? 0 : (double)memory.LeadBytes / memory.TotalBytes;
        var text = memory switch
        {
            { Lead: ProcessMemoryLeadDto.Other, ListsGcMemory: false } => OtherWithGcMemory,
            { Lead: ProcessMemoryLeadDto.EmptyHeap } => $"The largest share, {{0}}, is the heap without its objects: {(memory.ListsGcMemory ? "free space, what the garbage collector keeps, and its own data" : "free space and what the garbage collector keeps")}. {EmptyHeapAdvice}",
            _ => Lead(memory.Lead),
        };
        return string.Format(provider, text, string.Create(provider, $"{100 * share:F0}%"));
    }

    private const string OtherWithGcMemory =
        "The largest part, {0}, is memory the runtime does not account for. Before .NET 8 that includes what the garbage collector keeps for later. The Fragmentation inspection and the types show what the heap holds; beyond that, look at native libraries, and at objects that hold native memory and are not disposed.";

    private const string EmptyHeapAdvice =
        "The Fragmentation inspection shows the gaps and what is pinned. Without many gaps, .NET is keeping the memory for later. Server GC keeps more than workstation GC, and the setting GCConserveMemory makes it keep less, at the cost of more collections.";

    private static string Lead(ProcessMemoryLeadDto lead) => lead switch
    {
        ProcessMemoryLeadDto.Objects => "The largest part, {0}, is .NET objects. Start with the types, then look at what keeps them alive.",
        ProcessMemoryLeadDto.Runtime => "The largest share, {0}, is the runtime's data and compiled code together. Look for code that keeps loading assemblies or generating types, such as serializers or compiled expressions created again and again.",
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
        if (memory.SystemPrivateBytes is { } counted)
        {
            yield return $"Private memory as Windows counted it: {size(counted)}";
        }

        yield return $"Mapped files, such as libraries, not counted above: {size(memory.FileBytes)}";
        if (memory.MappedBytes >= 1 << 20)
        {
            yield return $"Shared memory and mapped data files, not counted above: {size(memory.MappedBytes)}";
        }

        if (memory.UntouchedStackBytes > 0)
        {
            yield return $"Set aside for thread stacks and never used, not counted above: {size(memory.UntouchedStackBytes)}";
        }

        if (memory.StacksNotSearched > 0)
        {
            yield return string.Create(provider, $"The stacks of {memory.StacksNotSearched:N0} threads may have used more than is counted: they could not be searched to the end.");
        }

        if (memory.WorkingSetBytes is { } workingSet)
        {
            yield return $"In physical memory, files included: {size(workingSet)}{(memory.PeakWorkingSetBytes is { } peak ? $" (at most {size(peak)})" : string.Empty)}";
        }
    }

    /// <summary>What makes a part larger or smaller than it was, a sentence each; none for most dumps.</summary>
    public static IEnumerable<string> Limits(ProcessMemoryResult memory)
    {
        ArgumentNullException.ThrowIfNull(memory);
        if (!memory.CompleteGraph)
        {
            yield return "The heap of this dump was not read completely. Objects that are missing count as kept by the garbage collector.";
        }

        if (!memory.FreeSpaceRecorded)
        {
            yield return "This snapshot's index cache is older and does not record the free space between objects, which counts as kept by the garbage collector. To see it apart, open the dump once with heapscope-cli open and --rebuild.";
        }

        if (!memory.ListsGcMemory)
        {
            yield return "A dump of a .NET before 8 does not say which memory the garbage collector keeps empty or uses itself. It counts as everything else.";
        }
    }

    /// <summary>What <paramref name="part"/> grew by since <paramref name="baseline"/>; null without one, and when the two dumps do not count it alike.</summary>
    public static long? Change(ProcessMemoryResult memory, ProcessMemoryResult? baseline, ProcessMemoryPartDto part)
    {
        ArgumentNullException.ThrowIfNull(memory);
        return baseline is not null && CountAlike(memory, baseline, part) ? memory.BytesOf(part) - baseline.BytesOf(part) : null;
    }

    /// <summary>What the total grew by; null without a baseline, and when the two dumps are from different systems.</summary>
    public static long? TotalChange(ProcessMemoryResult memory, ProcessMemoryResult? baseline)
    {
        ArgumentNullException.ThrowIfNull(memory);
        return baseline is null || memory.MappedMemory != baseline.MappedMemory ? null : memory.TotalBytes - baseline.TotalBytes;
    }

    /// <summary>What does not compare between two dumps, and why; null when everything does.</summary>
    public static string? CompareNote(ProcessMemoryResult baseline, ProcessMemoryResult current)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(current);
        List<string> notes = [];
        if (baseline.MappedMemory != current.MappedMemory)
        {
            notes.Add("One dump is from Windows and the other from Linux, which count memory differently. Only the object sizes compare.");
        }
        else
        {
            if (baseline.ListsGcMemory != current.ListsGcMemory)
            {
                notes.Add("One dump is of a .NET before 8, which does not say which memory is the garbage collector's. What it keeps, its own data and everything else do not compare.");
            }

            if (baseline.FreeSpaceRecorded != current.FreeSpaceRecorded)
            {
                notes.Add("One dump's index cache does not record the free space between objects. That and what the garbage collector keeps do not compare.");
            }
        }

        if (!baseline.CompleteGraph || !current.CompleteGraph)
        {
            notes.Add("The heap of at least one of the dumps was not read completely, so a change in its parts can come from objects that are missing.");
        }

        return notes.Count == 0 ? null : string.Join(' ', notes);
    }

    private static bool CountAlike(ProcessMemoryResult memory, ProcessMemoryResult baseline, ProcessMemoryPartDto part) => part switch
    {
        ProcessMemoryPartDto.Objects => true,
        _ when memory.MappedMemory != baseline.MappedMemory => false,
        ProcessMemoryPartDto.FreeInHeap => memory.FreeSpaceRecorded == baseline.FreeSpaceRecorded,
        ProcessMemoryPartDto.KeptByGc => memory.FreeSpaceRecorded == baseline.FreeSpaceRecorded && memory.ListsGcMemory == baseline.ListsGcMemory,
        ProcessMemoryPartDto.GcTables or ProcessMemoryPartDto.Other => memory.ListsGcMemory == baseline.ListsGcMemory,
        _ => true,
    };
}
