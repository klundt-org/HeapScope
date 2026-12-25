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


using HeapScope.Core.Loading;
using Microsoft.Diagnostics.Runtime;

namespace HeapScope.Loaders.ClrMd.Tests;

/// <summary>How the handle tables are counted, and what is said of the walk (peer review 4.5). Real dumps: the integration tests' HandleTablesTests.</summary>
public sealed class HandleTablesTests
{
    private const ulong List = 0x1000;
    private const ulong OtherList = 0x8000;

    /// <summary>What is said of a walk of every table counted: whole unless the process has more heaps or the dump records more processors.</summary>
    [Theory]
    [InlineData(24, 4, 24, 5, HandleWalkOutcome.Recovered)]
    [InlineData(25, 24, 24, 0, HandleWalkOutcome.Complete)]
    [InlineData(18, 4, 24, 5, HandleWalkOutcome.Unknown)]
    [InlineData(18, 18, 24, 0, HandleWalkOutcome.Unknown)]
    [InlineData(25, 4, null, 5, HandleWalkOutcome.Recovered)]
    [InlineData(25, 25, null, 0, HandleWalkOutcome.Complete)]
    [InlineData(8, 24, null, 0, HandleWalkOutcome.Unknown)]
    public void A_walk_of_fewer_tables_than_processors_or_heaps_is_not_complete(int tables, int heaps, int? processors, int added, HandleWalkOutcome expected) =>
        HandleTables.Judge(tables, heaps, processors, added).ShouldBe(expected);

    /// <summary>
    /// The count ends at the last table, whatever lies past it: the library takes that for a table and can follow it in a circle for ever,
    /// so a count that is one too large fills the machine's memory.
    /// </summary>
    [Theory]
    [InlineData(1, 1, 8)]
    [InlineData(4, 24, 8)]
    [InlineData(24, 24, 8)]
    [InlineData(1, 6, 4)]
    public void The_tables_are_counted_by_their_marks_from_the_ones_the_walk_read(int walked, int tables, int pointerSize)
    {
        foreach (ulong past in new ulong[] { 0, 0x21, 0xDEAD0000, Table(0) })
        {
            var memory = Lists(tables, pointerSize, past, List, OtherList);

            HandleTables.Count(Read(memory, walked, pointerSize, List, OtherList), pointerSize, a => Pointer(memory, a), IsTable)
                .ShouldBe(new HandleTables.Counted(walked, tables, 2, null), $"0x{past:x} follows the last table");
        }
    }

    [Fact]
    public void A_count_that_cannot_be_relied_on_says_why()
    {
        // A runtime whose tables do not start with the marks known.
        HandleTables.Count(new Dictionary<ulong, ulong>(), 8, static _ => null, IsTable).Doubt.ShouldBe("the walk read no handle table by its marks");

        // The memory past the last table is not in the dump: there may be more tables.
        var memory = Lists(4, 8, 0, List);
        memory.Remove(List + 32);
        HandleTables.Count(Read(memory, 2, 8, List), 8, a => Pointer(memory, a), IsTable).Doubt.ShouldBe("the dump does not have the list of handle tables after 4");

        // A table whose memory is not in the dump, and one after a gap: without the processors, which a core file does not record,
        // nothing else would show that the count is too small.
        memory = Lists(4, 8, 0, List);
        memory[List + 16] = Missing;
        HandleTables.Count(Read(memory, 2, 8, List), 8, a => Pointer(memory, a), IsTable).Doubt.ShouldBe("the dump does not have what can be a handle table after 2, at 0xf000000");
        memory[List + 16] = 0;
        HandleTables.Count(Read(memory, 2, 8, List), 8, a => Pointer(memory, a), IsTable).Doubt.ShouldBe("a handle table follows 1 entries after the 2 counted");

        // Lists of another length, and one of which another part was walked.
        memory = Lists(4, 8, 0, List);
        foreach (var (at, value) in Lists(3, 8, 0, OtherList))
        {
            memory[at] = value;
        }

        HandleTables.Count(Read(memory, 2, 8, List, OtherList), 8, a => Pointer(memory, a), IsTable).Doubt.ShouldBe("a list of 3 handle tables, 2 of them walked, beside one of 4, 2 walked");
        memory = Lists(4, 8, 0, List, OtherList);
        var read = Read(memory, 2, 8, List, OtherList);
        read.Remove(OtherList + 8);
        HandleTables.Count(read, 8, a => Pointer(memory, a), IsTable).Doubt.ShouldBe("a list of 4 handle tables, 1 of them walked, beside one of 4, 2 walked");
    }

    /// <summary>A walk past the last table may never end, so none is asked for.</summary>
    [Theory]
    [InlineData(1, 24)]
    [InlineData(4, 24)]
    [InlineData(23, 24)]
    public void The_place_of_the_number_is_found_without_a_walk_past_the_tables(int walked, int tables)
    {
        var most = 0;
        HandleTables.Reading Shown(ulong place, int count)
        {
            most = Math.Max(most, count);
            return place switch
            {
                // Turns the walk off and on, fails, is another number, and is the one.
                0x10 => new([.. Enumerable.Repeat(Handle(1), count == 0 ? 0 : 1)], count == 0 ? 0 : walked),
                0x20 => new([], 0, "made up"),
                0x30 => new([Handle(1), Handle(2)], walked),
                _ => new([.. Enumerable.Range(1, count).Select(static i => Handle((ulong)i))], count),
            };
        }

        var (place, found, why) = HandleTables.Find([0x10, 0x20, 0x30, 0x40, 0x50], new(walked, tables, 1, null), Shown, static walk => HandleTables.Sort(walk, [1], static _ => true));

        (place, found!.LeftOut.Count, why).ShouldBe((0x40UL, tables - 1, (string?)null));
        most.ShouldBe(tables);

        // None is, with what each did instead.
        (_, found, why) = HandleTables.Find([0x10, 0x20, 0x30], new(4, 24, 1, null), Shown, static walk => HandleTables.Sort(walk, [1], static _ => true));
        found.ShouldBeNull();
        why.ShouldBe($"none of 3 places is the number of tables walked (0x10 {(walked == 1 ? "shown as 24 read 1 tables" : $"shown as 1 read {walked} tables")}, 0x20 shown as 0 failed: made up, 0x30 shown as 0 left 2 handles)");
        most.ShouldBe(tables);
        HandleTables.Find([], new(4, 24, 1, null), Shown, static walk => HandleTables.Sort(walk, [1], static _ => true)).Why.ShouldBe("none of 0 places is the number of tables walked");
        HandleTables.Find([0x40], new(4, 24, 1, null), Shown, static walk => HandleTables.Sort(walk, [1, 99], static _ => true)).Why
            .ShouldBe("none of 1 places is the number of tables walked (0x40 shown as 24 gave 1 of the runtime's own 2, 23 more, 0 of no object)");
        HandleTables.Find([.. Enumerable.Repeat(0x20UL, 7)], new(4, 24, 1, null), Shown, static walk => HandleTables.Sort(walk, [1], static _ => true)).Why!.ShouldEndWith(" and 2 more)");
    }

    [Fact]
    public void A_walk_gives_the_handles_left_out_and_not_those_of_no_object_or_kind()
    {
        LeftOutHandle[] walk = [Handle(1), Handle(2), Handle(1000), Handle(1001) with { Kind = (ClrHandleKind)99 }, Handle(1002) with { Object = 7 }];
        var sorted = HandleTables.Sort(walk, [1, 2], static address => address != 7);

        (sorted.LeftOut.Count, sorted.LeftOut[0].Address, sorted.Unnamed, sorted.Dropped, sorted.Doubt).ShouldBe((1, 1000UL, 1, 1, (string?)null));

        // Some of the runtime's own missing, and mostly handles of no object.
        HandleTables.Sort([Handle(1)], [1, 2], static _ => true).Doubt.ShouldBe("1 of the runtime's own 2, 0 more, 0 of no object");
        HandleTables.Sort([Handle(1), .. Enumerable.Range(10, 17).Select(static i => Handle((ulong)i) with { Object = 7 })], [1], static address => address != 7)
            .Doubt.ShouldBe("1 of the runtime's own 1, 0 more, 17 of no object");
    }

    private static LeftOutHandle Handle(ulong address) => new(address, ClrHandleKind.Strong, 0, 0, true);

    // Tables lie from 0x100000 on; each list points to its own.
    private static ulong Table(int index) => 0x100000 + ((ulong)index * 0x1000);

    private const ulong Missing = 0xF000000;

    private static bool? IsTable(ulong address) => address == Missing ? null : address is >= 0x100000 and < 0x1000000 && address % 0x1000 == 0;

    private static ulong? Pointer(Dictionary<ulong, ulong> memory, ulong address) => memory.TryGetValue(address, out var value) ? value : null;

    // A pointer that repeats the first list's first table is no further table of it.
    private static Dictionary<ulong, ulong> Lists(int tables, int pointerSize, ulong past, params ulong[] starts)
    {
        var memory = new Dictionary<ulong, ulong>();
        for (var list = 0; list < starts.Length; list++)
        {
            for (var i = 0; i < tables; i++)
            {
                memory[starts[list] + (ulong)(i * pointerSize)] = Table((list * 100) + i);
            }

            memory[starts[list] + (ulong)(tables * pointerSize)] = past == Table(0) ? Table(list * 100) : past;
        }

        return memory;
    }

    private static Dictionary<ulong, ulong> Read(Dictionary<ulong, ulong> memory, int walked, int pointerSize, params ulong[] starts) =>
        starts.SelectMany(s => Enumerable.Range(0, walked).Select(i => s + (ulong)(i * pointerSize))).ToDictionary(static a => a, a => memory[a]);
}
