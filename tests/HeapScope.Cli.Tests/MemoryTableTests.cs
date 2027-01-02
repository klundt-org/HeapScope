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

using HeapScope.Application.Presentation;
using HeapScope.Contracts;

namespace HeapScope.Cli.Tests;

/// <summary>The <c>memory</c> command's table, as it is printed.</summary>
public sealed class MemoryTableTests
{
    [Fact]
    public async Task It_lists_every_part_its_share_and_what_it_grew_by()
    {
        var text = await TableAsync(Memory(600 << 20, windows: true), Memory(100 << 20, windows: true));

        text.ShouldContain("The largest part, 60%, is .NET objects.");
        text.ShouldContain("""
                       Bytes       %           Change  Part
                 629,145,600   60.00     +524,288,000  Objects
            """.ReplaceLineEndings());
        text.ShouldContain("Change in all: +524,288,000 bytes");
        text.ShouldContain("In physical memory, files included: 50.0 MB (at most 60.0 MB)");
        text.ShouldContain("Private memory as Windows counted it: 990.0 MB");
        text.ShouldNotContain("never used");
    }

    [Fact]
    public async Task Dumps_of_two_systems_compare_by_their_objects_only()
    {
        var text = await TableAsync(Memory(600 << 20, windows: true), Memory(100 << 20, windows: false));

        text.ShouldContain("+524,288,000  Objects");
        text.ShouldNotContain("Change in all");
        text.Split('\n').Single(static l => l.Contains("Everything else")).ShouldNotContain("+");
    }

    [Fact]
    public void Parts_two_runtimes_count_differently_have_no_change_and_the_note_says_why()
    {
        var (current, older) = (Memory(600 << 20, windows: true), Memory(100 << 20, windows: true) with { ListsGcMemory = false });

        NotCompared(current, older).ShouldBe([ProcessMemoryPartDto.KeptByGc, ProcessMemoryPartDto.GcTables, ProcessMemoryPartDto.Other]);
        ProcessMemoryTexts.TotalChange(current, older).ShouldNotBeNull();
        ProcessMemoryTexts.CompareNote(older, current).ShouldNotBeNull().ShouldContain("before 8");

        // Two dumps of the older runtime count alike.
        NotCompared(older, older).ShouldBeEmpty();
        ProcessMemoryTexts.CompareNote(older, older).ShouldBeNull();
    }

    [Fact]
    public void A_dump_whose_gaps_are_not_recorded_compares_without_them()
    {
        var (current, older) = (Memory(600 << 20, windows: true), Memory(100 << 20, windows: true) with { FreeSpaceRecorded = false });

        NotCompared(current, older).ShouldBe([ProcessMemoryPartDto.FreeInHeap, ProcessMemoryPartDto.KeptByGc]);
        ProcessMemoryTexts.CompareNote(older, current).ShouldNotBeNull().ShouldContain("free space");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_heap_read_in_part_is_said_beside_the_changes(bool baselineInPart)
    {
        var (current, older) = (Memory(600 << 20, windows: true), Memory(100 << 20, windows: true));
        (current, older) = (current with { CompleteGraph = baselineInPart }, older with { CompleteGraph = !baselineInPart });

        ProcessMemoryTexts.CompareNote(older, current).ShouldNotBeNull().ShouldContain("objects that are missing");
        NotCompared(current, older).ShouldBeEmpty();
    }

    private static ProcessMemoryPartDto[] NotCompared(ProcessMemoryResult memory, ProcessMemoryResult baseline) =>
        [.. memory.Parts.Select(static p => p.Part).Where(p => ProcessMemoryTexts.Change(memory, baseline, p) is null)];

    [Fact]
    public async Task What_limits_the_figures_is_said_under_them()
    {
        var memory = Memory(600 << 20, windows: true) with { ListsGcMemory = false, CompleteGraph = false, FreeSpaceRecorded = false, MappedBytes = 5 << 20 };

        var text = await TableAsync(memory, null);

        text.ShouldContain("The heap of this dump was not read completely.");
        text.ShouldContain("does not record the free space between objects");
        text.ShouldContain("A dump of a .NET before 8 does not say");
        text.ShouldContain("Shared memory and mapped data files, not counted above: 5.0 MB");
    }

    [Theory]
    [InlineData(ProcessMemoryLeadDto.Other, false, true, "Before .NET 8 that includes what the garbage collector keeps")]
    [InlineData(ProcessMemoryLeadDto.Other, true, true, "so the object views do not explain it")]
    [InlineData(ProcessMemoryLeadDto.EmptyHeap, true, true, "free space, what the garbage collector keeps, and its own data")]
    [InlineData(ProcessMemoryLeadDto.EmptyHeap, false, true, "without its objects: free space and what the garbage collector keeps. The Fragmentation")]
    [InlineData(ProcessMemoryLeadDto.EmptyHeap, true, false, "how much of it is without objects cannot be told")]
    public async Task The_lead_says_only_what_the_dump_can_tell(ProcessMemoryLeadDto lead, bool listsGcMemory, bool complete, string expected)
    {
        var memory = Memory(600 << 20, windows: true) with { Lead = lead, ListsGcMemory = listsGcMemory, CompleteGraph = complete };

        (await TableAsync(memory, null)).ShouldContain(expected);
    }

    [Fact]
    public async Task A_linux_dump_says_what_its_total_means_and_has_no_change_column_without_a_baseline()
    {
        var text = await TableAsync(Memory(600 << 20, windows: false), null);

        text.ShouldContain("A Linux dump does not record how much of it was in use");
        text.ShouldContain("Set aside for thread stacks and never used, not counted above: 72.0 MB");
        text.ShouldContain("The stacks of 3 threads may have used more");
        text.ShouldNotContain("Change");
        text.ShouldNotContain("In physical memory");
    }

    private static ProcessMemoryResult Memory(long objects, bool windows)
    {
        long[] bytes = [objects, 0, 0, 0, 0, 0, 0, 400 << 20];
        return new(
            [.. bytes.Select(static (b, i) => new ProcessMemoryPartBytes((ProcessMemoryPartDto)i, b))],
            bytes.Sum(),
            10 << 20,
            0,
            windows ? 0 : 72 << 20,
            9,
            windows ? 0 : 3,
            windows ? 50 << 20 : null,
            windows ? 60 << 20 : null,
            windows ? 990 << 20 : null,
            ProcessMemoryLeadDto.Objects,
            objects,
            !windows,
            true,
            true,
            true,
            0.1);
    }

    private static async Task<string> TableAsync(ProcessMemoryResult memory, ProcessMemoryResult? before)
    {
        using var output = new StringWriter();
        await CliCommands.WriteMemoryTableAsync(output, memory, before);
        return output.ToString();
    }
}
