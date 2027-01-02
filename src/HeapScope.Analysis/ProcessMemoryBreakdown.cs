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
using HeapScope.Core;

namespace HeapScope.Analysis;

/// <summary>A process's private memory split into <see cref="ProcessMemoryPart"/>s that add up to it.</summary>
/// <param name="Bytes">The bytes of each part, indexed by <see cref="ProcessMemoryPart"/>.</param>
/// <param name="FileBytes">Files mapped into the process, such as libraries, which are not part of the total.</param>
/// <param name="MappedBytes">Memory mapped as data, shared or a data file (<see cref="MemoryRegionKind.Mapped"/>), which is not part of the total.</param>
/// <param name="UntouchedStackBytes">What the system set aside for stacks and no thread ever used, which is not part of the total.</param>
/// <param name="Evidence">What did not fit, for the log.</param>
public sealed record ProcessMemoryBreakdown(IReadOnlyList<long> Bytes, long FileBytes, long MappedBytes, long UntouchedStackBytes, string Evidence)
{
    // Who wins a byte two of them claim. A heap segment is certain; the runtime lists some of its heaps as whole reserved ranges.
    private static readonly MemoryUse[] s_order =
        [MemoryUse.Heap, MemoryUse.EmptyHeapRegion, MemoryUse.GcTables, MemoryUse.Stack, MemoryUse.UntouchedStack, MemoryUse.CompiledCode, MemoryUse.Runtime];

    /// <summary>
    /// No process has memory at this address or past it (57 bits of address, the widest any system gives one), so a region that reaches it is
    /// damaged. It also keeps every sum of sizes here far from overflowing.
    /// </summary>
    private const ulong AddressLimit = 1UL << 57;

    /// <summary>All parts together.</summary>
    public long TotalBytes => Bytes.Sum();

    /// <summary>The GC heap: objects, gaps and what the GC keeps.</summary>
    public long HeapBytes => this[ProcessMemoryPart.Objects] + this[ProcessMemoryPart.FreeInHeap] + this[ProcessMemoryPart.KeptByGc];

    public long this[ProcessMemoryPart part] => Bytes[(int)part];

    /// <summary>The largest group; of equal ones the first.</summary>
    public ProcessMemoryLead Lead => Enum.GetValues<ProcessMemoryLead>().MaxBy(Of);

    /// <summary>The bytes of a group of parts.</summary>
    public long Of(ProcessMemoryLead group) => group switch
    {
        ProcessMemoryLead.Objects => this[ProcessMemoryPart.Objects],
        ProcessMemoryLead.EmptyHeap => this[ProcessMemoryPart.FreeInHeap] + this[ProcessMemoryPart.KeptByGc] + this[ProcessMemoryPart.GcTables],
        ProcessMemoryLead.Runtime => this[ProcessMemoryPart.Runtime] + this[ProcessMemoryPart.CompiledCode],
        ProcessMemoryLead.Stacks => this[ProcessMemoryPart.Stacks],
        _ => this[ProcessMemoryPart.Other],
    };

    /// <param name="map">What the dump records.</param>
    /// <param name="objectBytes">The bytes of the snapshot's objects.</param>
    /// <param name="freeBytes">The bytes of the gaps between them; 0 when not recorded, which leaves them with what the GC keeps.</param>
    public static ProcessMemoryBreakdown Compute(ProcessMemoryMap map, long objectBytes, long freeBytes)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentOutOfRangeException.ThrowIfNegative(objectBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(freeBytes);
        var regions = map.Regions.Where(static r => r.Start < AddressLimit && r.Length <= AddressLimit - r.Start).ToList();
        var ownMemory = Of(MemoryRegionKind.Private);
        var files = Of(MemoryRegionKind.File).Except(ownMemory);
        var mapped = Of(MemoryRegionKind.Mapped).Except(ownMemory).Except(files);

        // The runtime can keep its heaps in mapped memory (its code pages are mapped twice), so a claim counts wherever it lies.
        var given = ownMemory.Union(files).Union(mapped);
        var taken = AddressRanges.Empty;
        var stacks = AddressRanges.Empty;
        var used = new long[s_order.Length];
        var outside = new long[s_order.Length];
        foreach (var use in s_order)
        {
            var claimed = AddressRanges.Of(map.Claims.Where(c => c.Use == use).Select(static c => (c.Start, c.End)));
            var held = claimed.Intersect(given);
            outside[(int)use] = claimed.Bytes - held.Bytes;
            held = held.Except(taken);
            used[(int)use] = held.Bytes;
            taken = taken.Union(held);
            stacks = use == MemoryUse.Stack ? held : stacks;
        }

        // Code the runtime did not list (on Linux it lists none), or that another library generated.
        var unlisted = AddressRanges.Of(regions.Where(static r => r.GeneratedCode).Select(Range)).Except(taken);
        taken = taken.Union(unlisted);

        var heap = used[(int)MemoryUse.Heap];
        var objects = Math.Min(objectBytes, heap);
        var unexplained = ownMemory.Except(taken);
        var free = Math.Min(freeBytes, heap - objects);
        var bytes = new long[Enum.GetValues<ProcessMemoryPart>().Length];
        bytes[(int)ProcessMemoryPart.Objects] = objects;
        bytes[(int)ProcessMemoryPart.FreeInHeap] = free;
        bytes[(int)ProcessMemoryPart.KeptByGc] = heap - objects - free + used[(int)MemoryUse.EmptyHeapRegion];
        bytes[(int)ProcessMemoryPart.GcTables] = used[(int)MemoryUse.GcTables];
        bytes[(int)ProcessMemoryPart.Runtime] = used[(int)MemoryUse.Runtime];
        bytes[(int)ProcessMemoryPart.CompiledCode] = used[(int)MemoryUse.CompiledCode] + unlisted.Bytes;
        bytes[(int)ProcessMemoryPart.Stacks] = used[(int)MemoryUse.Stack];
        bytes[(int)ProcessMemoryPart.Other] = unexplained.Bytes;
        return new ProcessMemoryBreakdown(
            bytes,
            files.Except(taken).Bytes,
            mapped.Except(taken).Bytes,
            used[(int)MemoryUse.UntouchedStack],
            string.Create(
                CultureInfo.InvariantCulture,
                $"{string.Join(", ", bytes.Select((b, i) => string.Create(CultureInfo.InvariantCulture, $"{(ProcessMemoryPart)i} {b}")))}; {ownMemory.Count} private ranges of {ownMemory.Bytes} bytes, {files.Count} file ranges of {files.Bytes}, {mapped.Count} mapped data ranges of {mapped.Bytes}{(regions.Count < map.Regions.Count ? string.Create(CultureInfo.InvariantCulture, $", {map.Regions.Count - regions.Count} past any address left out") : string.Empty)}; objects {objectBytes} and gaps {freeBytes} in heap memory of {heap}{(objectBytes + freeBytes > heap ? ", which is less: cut to fit" : string.Empty)}; claimed past the process's memory: {string.Join(", ", s_order.Where(u => outside[(int)u] > 0).Select(u => string.Create(CultureInfo.InvariantCulture, $"{u} {outside[(int)u]}")).DefaultIfEmpty("none"))}; code not listed {unlisted.Bytes}; the largest of {stacks.Count} stacks {Largest(stacks)}; unexplained in {unexplained.Count} ranges, the largest {Largest(unexplained)}"));

        AddressRanges Of(MemoryRegionKind kind) => AddressRanges.Of(regions.Where(r => r.Kind == kind).Select(Range));

        static (ulong Start, ulong End) Range(MemoryRegion region) => (region.Start, region.Start + region.Length);

        static string Largest(AddressRanges ranges) =>
            ranges.Count == 0 ? "none" : string.Join(", ", ranges.Largest(8).Select(static r => string.Create(CultureInfo.InvariantCulture, $"{r.Length} at 0x{r.Start:x}")));
    }
}
