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
using HeapScope.Core.Loading;
using Microsoft.Diagnostics.Runtime;

namespace HeapScope.Loaders.ClrMd;

/// <summary>Builds a dump's <see cref="ProcessMemoryMap"/> from the file's own tables and what the runtime says of its heaps.</summary>
internal static class ProcessMemoryMaps
{
    private const int PageSize = 4096;

    /// <summary>A range with a stack pointer in it that is larger is not taken for a stack: something else lies beside it.</summary>
    private const ulong MaxStack = 1UL << 30;

    /// <summary>
    /// The pages without content after which the search down a stack stops: half a megabyte. What lies below was never reached, or only by a
    /// method with that much unused room in it.
    /// </summary>
    private const int UntouchedRun = 128;

    /// <summary>
    /// Below that run one page in every 64 KB is looked at: a stack made from a larger block, or without a guard page, can have other memory
    /// below it, which must not count as never used.
    /// </summary>
    private const ulong SampleStep = 64 * 1024;

    /// <summary>
    /// The bytes of stacks searched for their untouched part. Each thread costs what it used and about a megabyte of an 8 MB stack
    /// (<see cref="UntouchedRun"/> and the samples), so this is enough for about a thousand threads; the rest count from where they were.
    /// </summary>
    private const long SearchBudget = 1L << 30;

    private const string NoWindowsRegions =
        "This dump does not list the process's memory regions, so what lies outside the .NET heap cannot be told. Capture a new full dump with HeapScope or dotnet-dump, which record them.";

    private const string NoLinuxRegions =
        "This core dump does not list the process's memory, so what lies outside the .NET heap cannot be told. Capture a new full dump with HeapScope or dotnet-dump.";

    private const string MacOs =
        "The memory of the whole process is read from Windows and Linux dumps only, and this dump is from macOS. The other tabs and commands work with it.";

    /// <summary>Why <paramref name="path"/> cannot answer, known from its first bytes and its directory; null when it can, or when the file cannot be read now.</summary>
    public static string? WhyNot(string path)
    {
        try
        {
            Span<byte> start = stackalloc byte[32];
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                start = start[..stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false)];
            }

            return SnapshotFileSignature.IsMinidump(start) ? MinidumpMemory.ListsRegions(path) ? null : NoWindowsRegions
                : SnapshotFileSignature.IsCoreFile(start) && start[0] != 0x7F ? MacOs
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The query says what is wrong with the file when it is asked.
            return null;
        }
    }

    /// <exception cref="RequestRefusedException">The dump does not record its process's memory regions.</exception>
    public static ProcessMemoryMap Read(string path, DataTarget target, ClrRuntime runtime, CancellationToken cancellationToken, long searchBudget = SearchBudget)
    {
        IReadOnlyList<MemoryRegion> regions;
        IReadOnlyList<ThreadStack> threads;
        MinidumpMemory? windows = null;
        ElfCoreMemory? linux = null;
        var reader = target.DataReader;
        if (reader.TargetPlatform == OSPlatform.Windows)
        {
            windows = MinidumpMemory.Read(path, cancellationToken) ?? throw new RequestRefusedException(NoWindowsRegions);
            (regions, threads) = (windows.Regions, windows.Stacks);
        }
        else if (reader.TargetPlatform == OSPlatform.Linux)
        {
            linux = ElfCoreMemory.Read(path, ElfCoreMemory.StackPointerOffset(reader.Architecture), cancellationToken) ?? throw new RequestRefusedException(NoLinuxRegions);
            (regions, threads) = (linux.Regions, linux.Stacks);
        }
        else
        {
            throw new RequestRefusedException(MacOs);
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

        var stacks = AddStacks(regions, threads, windows is null, linux?.IsCut ?? false, reader.Read, searchBudget, claims, cancellationToken);
        var listsGcMemory = claims.Exists(static c => c.Use == MemoryUse.GcTables);
        return new ProcessMemoryMap(
            regions,
            claims,
            windows?.WorkingSetBytes,
            windows?.PeakWorkingSetBytes,
            windows?.PrivateBytes,
            threads.Count,
            stacks.NotSearched,
            windows is null,
            listsGcMemory,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{reader.TargetPlatform} dump, {regions.Count} regions, {runtime.Heap.Segments.Length} heap segments, {stacks.Found} stacks of {threads.Count} threads ({stacks.Bounded} with other memory joined above, {stacks.NotSearched} not searched to the end, {stacks.Below} with other memory below, {stacks.NoRegion} in no private range, {stacks.TooLarge} in one too large, {stacks.Shared} on the stack of another thread){(linux is null ? string.Empty : ", " + linux.Evidence)}, the runtime's own heaps as it lists them: {(kinds.Count == 0 ? "none" : string.Join(", ", kinds.Select(k => string.Create(CultureInfo.InvariantCulture, $"{k.Key} {k.Value}"))))}"));
    }

    internal delegate int ReadMemory(ulong address, Span<byte> buffer);

    /// <summary>What became of the threads' stacks: claimed, and of those with other memory above or below them in one region; not searched to the end; and why others were not claimed.</summary>
    internal readonly record struct StackCounts(int Found, int Bounded, int Below, int NotSearched, int NoRegion, int TooLarge, int Shared);

    /// <summary>
    /// Claims each thread's stack: the region its stack pointer lies in, up to the stack's end where the dump
    /// tells it: Linux can place other memory right above a stack, which the dump joins to it. Windows commits a stack as it
    /// grows, so all of it was used. Linux maps a stack whole (8 MB by default) and gives it memory as it is reached, so the pages below the
    /// deepest one reached are zero in the dump, and are claimed as untouched. Several stacks can lie in one region: each starts where the one
    /// below it ends.
    /// </summary>
    /// <param name="isCut">Whether a page the dump does not hold may have been in use, so that it ends no search.</param>
    internal static StackCounts AddStacks(
        IReadOnlyList<MemoryRegion> regions,
        IReadOnlyList<ThreadStack> threads,
        bool mappedWhole,
        bool isCut,
        ReadMemory read,
        long searchBudget,
        List<MemoryClaim> claims,
        CancellationToken cancellationToken)
    {
        var sorted = regions.Where(static r => r.Kind == MemoryRegionKind.Private).OrderBy(static r => r.Start).ToArray();
        var starts = Array.ConvertAll(sorted, static r => r.Start);
        var page = new byte[PageSize];
        int found = 0, bounded = 0, other = 0, notSearched = 0, noRegion = 0, tooLarge = 0, shared = 0;

        // Lowest first, so each stack knows where the one below it ends.
        var floor = 0UL;
        foreach (var (pointer, top) in threads.OrderBy(static t => t.Pointer))
        {
            var at = Array.BinarySearch(starts, pointer);
            at = at < 0 ? ~at - 1 : at;
            if (at < 0 || pointer - sorted[at].Start >= sorted[at].Length)
            {
                noRegion++;
                continue;
            }

            if (pointer < floor)
            {
                shared++;
                continue;
            }

            var (start, end) = (Math.Max(floor, sorted[at].Start), sorted[at].Start + sorted[at].Length);
            var isBounded = top > pointer && top < end;
            end = isBounded ? top : end;
            if (end - start > MaxStack)
            {
                tooLarge++;
                continue;
            }

            floor = end;
            found++;
            bounded += isBounded ? 1 : 0;
            var (used, untouched) = (start, start);
            if (mappedWhole)
            {
                used = Math.Max(start, pointer & ~(ulong)(PageSize - 1));
                if (!SearchDown())
                {
                    notSearched++;
                }

                // What lies below the lowest empty page seen is not the stack's: left for everything else.
                other += untouched > start ? 1 : 0;
                claims.Add(new MemoryClaim(untouched, used, MemoryUse.UntouchedStack));
            }

            claims.Add(new MemoryClaim(used, end, MemoryUse.Stack));

            // Moves used down to the deepest page with content, and untouched up past other memory below; false when it had to stop before it was sure.
            bool SearchDown()
            {
                var (below, empty) = (used, 0);
                while (below > start && empty < UntouchedRun)
                {
                    below = below - start < PageSize ? start : below - PageSize;
                    if (HasContent(below) is not { } content)
                    {
                        return false;
                    }

                    (used, empty) = content ? (below, 0) : (used, empty + 1);
                }

                while (below - start >= SampleStep)
                {
                    if (HasContent(below - SampleStep) is not { } content)
                    {
                        return false;
                    }

                    if (content)
                    {
                        untouched = below;
                        return true;
                    }

                    below -= SampleStep;
                }

                return true;
            }

            // Null when it cannot be told: the budget is spent, or a dump cut short may have lost the page. One a whole dump does not hold was never in memory.
            bool? HasContent(ulong address)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (searchBudget <= 0)
                {
                    return null;
                }

                searchBudget -= PageSize;
                var got = read(address, page);
                return got <= 0 && isCut ? null : page.AsSpan(0, Math.Clamp(got, 0, PageSize)).ContainsAnyExcept((byte)0);
            }
        }

        return new StackCounts(found, bounded, other, notSearched, noRegion, tooLarge, shared);
    }

    private static MemoryUse UseOf(NativeHeapKind kind) => kind switch
    {
        NativeHeapKind.GCFreeRegion => MemoryUse.EmptyHeapRegion,
        NativeHeapKind.GCBookkeeping or NativeHeapKind.HandleTable => MemoryUse.GcTables,
        NativeHeapKind.LoaderCodeHeap or NativeHeapKind.HostCodeHeap => MemoryUse.CompiledCode,
        _ => MemoryUse.Runtime,
    };
}
