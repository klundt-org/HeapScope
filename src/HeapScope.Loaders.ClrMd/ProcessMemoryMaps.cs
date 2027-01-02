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

using System.Globalization;
using System.Runtime.InteropServices;
using HeapScope.Core;
using Microsoft.Diagnostics.Runtime;

namespace HeapScope.Loaders.ClrMd;

/// <summary>Builds a dump's <see cref="ProcessMemoryMap"/> from the file's own tables and what the runtime says of its heaps.</summary>
internal static class ProcessMemoryMaps
{
    private const int PageSize = 4096;

    /// <summary>A range with a stack pointer in it that is larger is not taken for a stack: something else lies beside it.</summary>
    private const ulong MaxStack = 1UL << 30;

    /// <summary>The bytes of stacks searched for their untouched part; a process with thousands of threads stops there.</summary>
    private const long SearchBudget = 512L << 20;

    /// <exception cref="RequestRefusedException">The dump does not record its process's memory regions.</exception>
    public static ProcessMemoryMap Read(string path, DataTarget target, ClrRuntime runtime, CancellationToken cancellationToken, long searchBudget = SearchBudget)
    {
        IReadOnlyList<MemoryRegion> regions;
        IReadOnlyList<ulong> stackPointers;
        MinidumpMemory? windows = null;
        var reader = target.DataReader;
        if (reader.TargetPlatform == OSPlatform.Windows)
        {
            windows = MinidumpMemory.Read(path, cancellationToken) ?? throw new RequestRefusedException(
                "This dump does not list the process's memory regions, so what lies outside the .NET heap cannot be told. Capture a new full dump with HeapScope or dotnet-dump, which record them.");
            (regions, stackPointers) = (windows.Regions, windows.StackPointers);
        }
        else if (reader.TargetPlatform == OSPlatform.Linux)
        {
            var linux = ElfCoreMemory.Read(path, ElfCoreMemory.StackPointerOffset(reader.Architecture), cancellationToken) ?? throw new RequestRefusedException(
                "This core dump does not list the process's memory, so what lies outside the .NET heap cannot be told. Capture a new full dump with HeapScope or dotnet-dump.");
            (regions, stackPointers) = (linux.Regions, linux.StackPointers);
        }
        else
        {
            throw new RequestRefusedException("The memory of the whole process is read from Windows and Linux dumps only; this dump is from macOS.");
        }

        var claims = new List<MemoryClaim>();
        foreach (var segment in runtime.Heap.Segments)
        {
            claims.Add(new MemoryClaim(segment.CommittedMemory.Start, segment.CommittedMemory.End, MemoryUse.Heap));
        }

        var kinds = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var heap in runtime.EnumerateClrNativeHeaps())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (heap.MemoryRange.End > heap.MemoryRange.Start)
            {
                claims.Add(new MemoryClaim(heap.MemoryRange.Start, heap.MemoryRange.End, UseOf(heap.Kind)));
                kinds[heap.Kind.ToString()] = kinds.GetValueOrDefault(heap.Kind.ToString()) + (long)(heap.MemoryRange.End - heap.MemoryRange.Start);
            }
        }

        var (found, notSearched) = AddStacks(regions, stackPointers, windows is null, reader.Read, searchBudget, claims, cancellationToken);
        return new ProcessMemoryMap(
            regions,
            claims,
            windows?.WorkingSetBytes,
            windows?.PeakWorkingSetBytes,
            windows?.PrivateBytes,
            stackPointers.Count,
            notSearched,
            windows is null,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{reader.TargetPlatform} dump, {regions.Count} regions, {runtime.Heap.Segments.Length} heap segments, {found} stacks of {stackPointers.Count} threads ({notSearched} not searched for their untouched part), the runtime's own heaps as it lists them: {(kinds.Count == 0 ? "none" : string.Join(", ", kinds.Select(k => string.Create(CultureInfo.InvariantCulture, $"{k.Key} {k.Value}"))))}"));
    }

    internal delegate int ReadMemory(ulong address, Span<byte> buffer);

    /// <summary>
    /// Claims each thread's stack: the region its stack pointer lies in. Windows commits a stack as it grows, so all of it was used.
    /// Linux maps a stack whole (8 MB by default) and gives it memory as it is reached, so the pages below the deepest one reached are
    /// zero in the dump, and are claimed as untouched.
    /// </summary>
    internal static (int Found, int NotSearched) AddStacks(
        IReadOnlyList<MemoryRegion> regions,
        IReadOnlyList<ulong> stackPointers,
        bool mappedWhole,
        ReadMemory read,
        long searchBudget,
        List<MemoryClaim> claims,
        CancellationToken cancellationToken)
    {
        var sorted = regions.Where(static r => r.Kind == MemoryRegionKind.Private).OrderBy(static r => r.Start).ToArray();
        var starts = Array.ConvertAll(sorted, static r => r.Start);
        var seen = new HashSet<ulong>();
        var page = new byte[PageSize];
        int found = 0, notSearched = 0;
        foreach (var pointer in stackPointers)
        {
            var at = Array.BinarySearch(starts, pointer);
            at = at < 0 ? ~at - 1 : at;
            if (at < 0 || pointer - sorted[at].Start >= sorted[at].Length || sorted[at].Length > MaxStack || !seen.Add(sorted[at].Start))
            {
                continue;
            }

            found++;
            var (start, end) = (sorted[at].Start, sorted[at].Start + sorted[at].Length);
            var used = start;
            if (mappedWhole)
            {
                var deepest = pointer & ~(ulong)(PageSize - 1);
                while (used < deepest && searchBudget > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    searchBudget -= PageSize;

                    // A page the dump does not hold was never in memory either.
                    var got = read(used, page);
                    if (page.AsSpan(0, Math.Clamp(got, 0, PageSize)).ContainsAnyExcept((byte)0))
                    {
                        break;
                    }

                    used += PageSize;
                }

                if (used < deepest && searchBudget <= 0)
                {
                    used = deepest;
                    notSearched++;
                }

                claims.Add(new MemoryClaim(start, used, MemoryUse.UntouchedStack));
            }

            claims.Add(new MemoryClaim(used, end, MemoryUse.Stack));
        }

        return (found, notSearched);
    }

    private static MemoryUse UseOf(NativeHeapKind kind) => kind switch
    {
        NativeHeapKind.GCFreeRegion => MemoryUse.EmptyHeapRegion,
        NativeHeapKind.GCBookkeeping or NativeHeapKind.HandleTable => MemoryUse.GcTables,
        NativeHeapKind.LoaderCodeHeap or NativeHeapKind.HostCodeHeap => MemoryUse.CompiledCode,
        _ => MemoryUse.Runtime,
    };
}
