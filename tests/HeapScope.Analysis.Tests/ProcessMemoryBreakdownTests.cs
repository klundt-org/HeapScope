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

using HeapScope.Core;
using static HeapScope.Analysis.ProcessMemoryPart;

namespace HeapScope.Analysis.Tests;

/// <summary>A process's memory split into parts that add up (ADR-047).</summary>
public sealed class ProcessMemoryBreakdownTests
{
    [Fact]
    public void The_parts_add_up_to_the_private_memory_and_files_stay_apart()
    {
        var parts = Compute(
            [Own(0, 1000), Own(5000, 500), new(10_000, 300, MemoryRegionKind.File)],
            [new(0, 600, MemoryUse.Heap), new(600, 700, MemoryUse.EmptyHeapRegion), new(700, 750, MemoryUse.GcTables), new(750, 800, MemoryUse.Runtime), new(5000, 5100, MemoryUse.Stack)],
            objects: 400,
            free: 50);

        parts.Bytes.ShouldBe([400, 50, 250, 50, 50, 0, 100, 600]);
        parts.TotalBytes.ShouldBe(1500);
        parts.HeapBytes.ShouldBe(700);
        parts.FileBytes.ShouldBe(300);
    }

    [Fact]
    public void A_byte_two_claim_counts_once_and_a_heap_segment_wins_it()
    {
        var parts = Compute(
            [Own(0, 1000)],
            [new(0, 1000, MemoryUse.Runtime), new(0, 400, MemoryUse.Heap), new(200, 600, MemoryUse.GcTables), new(500, 700, MemoryUse.CompiledCode), new(0, 400, MemoryUse.Heap)],
            objects: 400);

        parts.Bytes.ShouldBe([400, 0, 0, 200, 300, 100, 0, 0]);
    }

    [Fact]
    public void Reserved_addresses_never_count()
    {
        // The runtime lists its bookkeeping as the whole reserved range, gigabytes of it on a small process.
        var parts = Compute([Own(0, 100)], [new(0, 1UL << 40, MemoryUse.GcTables), new(1UL << 41, 1UL << 42, MemoryUse.Heap)]);

        parts[GcTables].ShouldBe(100);
        parts.TotalBytes.ShouldBe(100);
        parts.Evidence.ShouldContain($"GcTables {(1L << 40) - 100}");
    }

    [Fact]
    public void A_stacks_untouched_part_is_not_in_the_total()
    {
        var parts = Compute([Own(0, 8000)], [new(0, 7000, MemoryUse.UntouchedStack), new(7000, 8000, MemoryUse.Stack)]);

        parts.TotalBytes.ShouldBe(1000);
        parts[Stacks].ShouldBe(1000);
        parts.UntouchedStackBytes.ShouldBe(7000);
    }

    [Fact]
    public void The_runtimes_memory_counts_when_it_is_mapped_and_so_does_code_nobody_listed()
    {
        var parts = Compute(
            [Own(0, 100), new(1000, 500, MemoryRegionKind.File), new(2000, 200, MemoryRegionKind.File, GeneratedCode: true), new(3000, 50, MemoryRegionKind.Private, GeneratedCode: true)],
            [new(1000, 1400, MemoryUse.Runtime), new(2000, 2100, MemoryUse.Runtime)]);

        parts[Runtime].ShouldBe(500);
        parts[CompiledCode].ShouldBe(150);
        parts[Other].ShouldBe(100);
        parts.FileBytes.ShouldBe(100);
    }

    [Fact]
    public void Objects_larger_than_the_heap_memory_are_cut_to_it_and_the_log_says_so()
    {
        var parts = Compute([Own(0, 100)], [new(0, 100, MemoryUse.Heap)], objects: 90, free: 30);

        parts.Bytes.Take(3).ShouldBe([90, 10, 0]);
        parts.Evidence.ShouldContain("cut to fit");
    }

    [Theory]
    [InlineData(500, 0, 0, 0, 499, ProcessMemoryLead.Objects)]
    [InlineData(100, 500, 0, 0, 400, ProcessMemoryLead.EmptyHeap)]
    [InlineData(100, 0, 500, 0, 400, ProcessMemoryLead.Runtime)]
    [InlineData(100, 0, 0, 500, 400, ProcessMemoryLead.Stacks)]
    [InlineData(100, 0, 0, 0, 400, ProcessMemoryLead.Other)]
    [InlineData(0, 0, 0, 0, 0, ProcessMemoryLead.Objects)]
    public void The_lead_is_the_largest_group(int objects, int kept, int runtime, int stacks, int other, ProcessMemoryLead expected)
    {
        ulong heap = (ulong)(objects + kept), code = heap + (ulong)runtime, stack = code + (ulong)stacks;
        var parts = Compute(
            [Own(0, stack + (ulong)other)],
            [new(0, heap, MemoryUse.Heap), new(heap, code, MemoryUse.Runtime), new(code, stack, MemoryUse.Stack)],
            objects);

        parts.Lead.ShouldBe(expected);
    }

    [Fact]
    public void A_damaged_dumps_regions_neither_overflow_nor_throw()
    {
        var parts = Compute(
            [Own(ulong.MaxValue - 10, 100), Own(0x10000, 1UL << 63), Own(50, 0), Own(0, 20), Own(10, 20)],
            [new(30, 10, MemoryUse.Heap), new(0, ulong.MaxValue, MemoryUse.Runtime), new(0x10000, 0x20000, MemoryUse.Heap)]);

        parts.TotalBytes.ShouldBe(30);
        parts[Runtime].ShouldBe(30);
        parts.Evidence.ShouldContain("2 past any address left out");
    }

    [Fact]
    public void Mapped_data_is_named_apart_and_the_log_has_every_part_with_its_bytes()
    {
        var parts = Compute(
            [Own(0, 1000), new(5000, 300, MemoryRegionKind.File), new(7000, 200, MemoryRegionKind.Mapped)],
            [new(0, 400, MemoryUse.Heap), new(900, 1000, MemoryUse.Stack), new(7000, 7050, MemoryUse.Runtime)],
            objects: 300,
            free: 60);

        (parts.TotalBytes, parts.FileBytes, parts.MappedBytes).ShouldBe((1050, 300, 150));
        parts.Evidence.ShouldStartWith("Objects 300, FreeInHeap 60, KeptByGc 40, GcTables 0, Runtime 50, CompiledCode 0, Stacks 100, Other 500;");
        parts.Evidence.ShouldContain("the largest of 1 stacks 100 at 0x384");
        parts.Evidence.ShouldContain("unexplained in 1 ranges, the largest 500 at 0x190");
    }

    [Fact]
    public void Range_sets_agree_with_sets_of_single_addresses()
    {
        var random = new Random(61);
        for (var round = 0; round < 500; round++)
        {
            var (a, inA) = Some(random);
            var (b, inB) = Some(random);

            Members(a.Union(b)).ShouldBe(inA.Union(inB).Order());
            Members(a.Intersect(b)).ShouldBe(inA.Intersect(inB).Order());
            Members(a.Except(b)).ShouldBe(inA.Except(inB).Order());
            a.Except(b).Bytes.ShouldBe(inA.Except(inB).Count());
        }

        static (AddressRanges Ranges, HashSet<ulong> Members) Some(Random random)
        {
            var ranges = Enumerable.Range(0, random.Next(6)).Select(_ => (Start: (ulong)random.Next(60), Length: (ulong)random.Next(12))).Select(r => (r.Start, End: r.Start + r.Length)).ToList();
            return (AddressRanges.Of(ranges), [.. ranges.SelectMany(r => Addresses().Where(x => x >= r.Start && x < r.End))]);
        }

        static IEnumerable<ulong> Members(AddressRanges ranges) => Addresses().Where(x => ranges.Intersect(AddressRanges.Of([(x, x + 1)])).Bytes == 1);

        static IEnumerable<ulong> Addresses() => Enumerable.Range(0, 80).Select(static x => (ulong)x);
    }

    private static MemoryRegion Own(ulong start, ulong length) => new(start, length, MemoryRegionKind.Private);

    private static ProcessMemoryBreakdown Compute(MemoryRegion[] regions, MemoryClaim[] claims, long objects = 0, long free = 0) =>
        ProcessMemoryBreakdown.Compute(new ProcessMemoryMap(regions, claims, null, null, null, 1, 0, false, true, "test"), objects, free);
}
