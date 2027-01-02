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

using System.Runtime.InteropServices;
using System.Text;
using HeapScope.Core;

namespace HeapScope.Loaders.ClrMd.Tests;

/// <summary>What the two kinds of dump files record of a process's memory, from files written here and damaged ones.</summary>
public sealed class ProcessMemoryReadingTests : IDisposable
{
    private const int StackPointerAt = 112 + (19 * 8);

    private readonly string _folder = Directory.CreateTempSubdirectory("heapscope-memory-").FullName;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void A_minidump_lists_its_committed_regions_stacks_and_counters()
    {
        var memory = MinidumpMemory.Read(Write(Minidump()), Ct).ShouldNotBeNull();

        memory.Regions.ShouldBe(
        [
            new(0x1000, 0x2000, MemoryRegionKind.Private),
            new(0x9000, 0x1000, MemoryRegionKind.File),
            new(0xA000, 0x1000, MemoryRegionKind.Mapped, GeneratedCode: true),
            new(0xC000, 0x1000, MemoryRegionKind.Private, GeneratedCode: true),
        ]);
        memory.Stacks.ShouldBe([new(0x1800), new(0x2800)]);
        (memory.PeakWorkingSetBytes, memory.WorkingSetBytes, memory.PrivateBytes).ShouldBe((900L, 800L, 700L));
    }

    [Fact]
    public void A_minidump_without_the_region_list_gives_nothing() => MinidumpMemory.Read(Write(Minidump(regions: false)), Ct).ShouldBeNull();

    [Fact]
    public void An_elf_core_lists_its_ranges_files_and_stacks()
    {
        var memory = ElfCoreMemory.Read(Write(ElfCore()), StackPointerAt, Ct).ShouldNotBeNull();

        memory.Regions.ShouldBe(
        [
            new(0x1000, 0x3000, MemoryRegionKind.Private),
            new(0x8000, 0x1000, MemoryRegionKind.File),
            new(0x9000, 0x800, MemoryRegionKind.Private, GeneratedCode: true),
            new(0xA000, 0x1000, MemoryRegionKind.Private, GeneratedCode: true),
            new(0xD000, 0x1000, MemoryRegionKind.Private),
            new(0xE000, 0x1000, MemoryRegionKind.Mapped),
        ], "a range is split where its file ends or starts; the runtime's code pages have a name and no file behind it; a range without rights is reserved");
        memory.Evidence.ShouldContain("1 reserved ranges of 274877906944 bytes left out");
        memory.IsCut.ShouldBeFalse();
        ElfCoreMemory.Read(Write(ElfCore(cut: true)), StackPointerAt, Ct).ShouldNotBeNull().IsCut.ShouldBeTrue();
        memory.Stacks.ShouldBe([new(0x2345, 0x4000), new(0x3456, 0x4000)], "each ends with the page that holds its thread's own data");
        ElfCoreMemory.Read(Write(ElfCore()), null, Ct).ShouldNotBeNull().Stacks.ShouldBeEmpty("an architecture whose registers are not known");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_file_cut_or_changed_anywhere_is_answered_or_refused_and_never_crashes_the_read(bool windows)
    {
        var whole = windows ? Minidump() : ElfCore();
        var random = new Random(61);
        for (var i = 0; i < 400; i++)
        {
            var damaged = i < whole.Length ? whole[..(i * whole.Length / 400)] : [.. whole];
            if (i % 2 == 1 || damaged.Length == 0)
            {
                damaged = [.. whole];
                for (var change = 0; change < 4; change++)
                {
                    damaged[random.Next(damaged.Length)] = (byte)(random.Next(3) == 0 ? 0xFF : random.Next(256));
                }
            }

            var path = Write(damaged);
            Should.NotThrow(
                () =>
                {
                    ProcessMemoryMaps.WhyNot(path);
                    _ = windows ? (object?)MinidumpMemory.Read(path, Ct) : ElfCoreMemory.Read(path, StackPointerAt, Ct);
                },
                $"round {i}");
        }
    }

    private const ulong StackAt = 0x10000;

    /// <summary>A stack of 400 pages with a thread in page 380 that once reached page 300.</summary>
    private static readonly MemoryRegion[] s_stack = [new(StackAt, 400 * 4096, MemoryRegionKind.Private), new(0x900000, 4096, MemoryRegionKind.Private)];

    private static readonly ulong s_pointer = StackAt + (380 * 4096) + 8;

    private static readonly ProcessMemoryMaps.ReadMemory s_read = (address, buffer) =>
    {
        buffer.Clear();
        buffer[^1] = address >= StackAt + (300 * 4096) ? (byte)1 : (byte)0;
        return buffer.Length;
    };

    [Fact]
    public void A_linux_stack_counts_from_the_deepest_page_it_reached_and_a_windows_one_whole()
    {
        List<MemoryClaim> linux = [], windows = [], over = [];
        ProcessMemoryMaps.AddStacks(s_stack, [new(s_pointer), new(s_pointer + 64), new(0x5)], true, false, s_read, long.MaxValue, linux, Ct).ShouldBe(new(1, 0, 0, 0, 1, 0, 1));
        ProcessMemoryMaps.AddStacks(s_stack, [new(s_pointer)], false, false, s_read, long.MaxValue, windows, Ct).ShouldBe(new(1, 0, 0, 0, 0, 0, 0));
        ProcessMemoryMaps.AddStacks(s_stack, [new(s_pointer)], true, false, s_read, 3 * 4096, over, Ct).NotSearched.ShouldBe(1);

        linux.ShouldBe([new(StackAt, StackAt + (300 * 4096), MemoryUse.UntouchedStack), new(StackAt + (300 * 4096), StackAt + (400 * 4096), MemoryUse.Stack)]);
        windows.ShouldBe([new(StackAt, StackAt + (400 * 4096), MemoryUse.Stack)]);
        over[1].Start.ShouldBe(StackAt + (377 * 4096), "over the budget a stack counts as far as it was searched");
    }

    [Fact]
    public void The_search_of_a_stack_costs_what_the_thread_used_and_a_little_more()
    {
        var reads = 0;
        ProcessMemoryMaps.AddStacks([new(StackAt, 2048 * 4096, MemoryRegionKind.Private)], [new(StackAt + (2040 * 4096))], true, false, (_, buffer) =>
        {
            reads++;
            buffer.Clear();
            return buffer.Length;
        }, long.MaxValue, [], Ct);

        reads.ShouldBe(128 + ((2040 - 128) / 16), "an idle thread's 8 MB stack is not read whole, so a thousand threads fit the budget");
    }

    [Fact]
    public void A_stack_ends_where_its_thread_s_own_data_does_when_other_memory_lies_above_it()
    {
        List<MemoryClaim> claims = [];
        var high = StackAt + (390 * 4096);

        ProcessMemoryMaps.AddStacks(s_stack, [new(s_pointer, high)], true, false, s_read, long.MaxValue, claims, Ct).Bounded.ShouldBe(1);

        claims.ShouldBe([new(StackAt, StackAt + (300 * 4096), MemoryUse.UntouchedStack), new(StackAt + (300 * 4096), high, MemoryUse.Stack)]);
    }

    [Fact]
    public void Other_memory_below_a_stack_in_its_region_is_not_taken_for_never_used()
    {
        // A stack made from a larger native block: pages 0 to 50 of it hold something else.
        List<MemoryClaim> claims = [];
        ProcessMemoryMaps.ReadMemory read = static (address, buffer) => address < StackAt + (50 * 4096) ? Content(buffer) : s_read(address, buffer);

        ProcessMemoryMaps.AddStacks(s_stack, [new(s_pointer)], true, false, read, long.MaxValue, claims, Ct).Below.ShouldBe(1);

        // One page in 16 is looked at, from page 172 down: 60 was empty and 44 was not.
        claims.ShouldBe([new(StackAt + (60 * 4096), StackAt + (300 * 4096), MemoryUse.UntouchedStack), new(StackAt + (300 * 4096), StackAt + (400 * 4096), MemoryUse.Stack)]);

        static int Content(Span<byte> buffer)
        {
            buffer.Fill(1);
            return buffer.Length;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Two_stacks_in_one_region_are_each_claimed_whatever_their_order(bool upperFirst)
    {
        List<MemoryClaim> claims = [];
        ulong Page(int page) => StackAt + ((ulong)page * 4096);
        ThreadStack lower = new(Page(190), Page(200)), upper = new(Page(380), Page(400));
        ProcessMemoryMaps.ReadMemory read = (address, buffer) =>
        {
            buffer.Clear();
            buffer[0] = (address >= Page(180) && address < Page(200)) || address >= Page(350) ? (byte)1 : (byte)0;
            return buffer.Length;
        };

        ProcessMemoryMaps.AddStacks(s_stack, upperFirst ? [upper, lower] : [lower, upper], true, false, read, long.MaxValue, claims, Ct).ShouldBe(new(2, 1, 0, 0, 0, 0, 0));

        claims.ShouldBe(
        [
            new(Page(0), Page(180), MemoryUse.UntouchedStack), new(Page(180), Page(200), MemoryUse.Stack),
            new(Page(200), Page(350), MemoryUse.UntouchedStack), new(Page(350), Page(400), MemoryUse.Stack),
        ]);
    }

    [Fact]
    public void A_page_a_cut_dump_lost_ends_the_search_unsure_and_in_a_whole_dump_it_was_never_used()
    {
        ProcessMemoryMaps.ReadMemory nothing = static (_, _) => 0;

        ProcessMemoryMaps.AddStacks(s_stack, [new(s_pointer)], true, true, nothing, long.MaxValue, [], Ct).NotSearched.ShouldBe(1);
        ProcessMemoryMaps.AddStacks(s_stack, [new(s_pointer)], true, false, nothing, long.MaxValue, [], Ct).NotSearched.ShouldBe(0);
    }

    [Fact]
    public void A_dump_that_cannot_answer_says_so_from_its_file_alone()
    {
        var macOs = new byte[64];
        BitConverter.TryWriteBytes(macOs, 0xFEEDFACFu);
        BitConverter.TryWriteBytes(macOs.AsSpan(12), 4u);

        ProcessMemoryMaps.WhyNot(Write(macOs)).ShouldNotBeNull().ShouldContain("this dump is from macOS");
        ProcessMemoryMaps.WhyNot(Write(Minidump(regions: false))).ShouldNotBeNull().ShouldContain("Capture a new full dump");
        ProcessMemoryMaps.WhyNot(Write(Minidump())).ShouldBeNull();
        ProcessMemoryMaps.WhyNot(Write(ElfCore())).ShouldBeNull();
        ProcessMemoryMaps.WhyNot(Path.Combine(_folder, "gone.dmp")).ShouldBeNull("the query says what is wrong with a file that is gone");
    }

    [Fact]
    public void The_stack_pointer_is_known_for_x64_and_arm64_only()
    {
        ElfCoreMemory.StackPointerOffset(Architecture.X64).ShouldBe(StackPointerAt);
        ElfCoreMemory.StackPointerOffset(Architecture.Arm64).ShouldBe(360);
        ElfCoreMemory.StackPointerOffset(Architecture.X86).ShouldBeNull();
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Write(byte[] bytes)
    {
        var path = Path.Combine(_folder, Guid.NewGuid().ToString("N"));
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static byte[] Minidump(bool regions = true)
    {
        var threads = Bytes(w =>
        {
            w.Write(2u);
            foreach (var stack in new[] { 0x1800UL, 0x2800UL })
            {
                w.Write(new byte[24]);
                w.Write(stack);
                w.Write(new byte[16]);
            }
        });
        var list = Bytes(w =>
        {
            w.Write(16u);
            w.Write(48u);
            w.Write(6UL);
            Region(w, 0x1000, 0x2000, state: 0x1000, protect: 0x04, type: 0x20000);
            Region(w, 0x3000, 0x6000, state: 0x2000, protect: 0, type: 0x20000);
            Region(w, 0x9000, 0x1000, state: 0x1000, protect: 0x20, type: 0x1000000);
            Region(w, 0xA000, 0x1000, state: 0x1000, protect: 0x20, type: 0x40000);
            Region(w, 0xB000, 0x1000, state: 0x10000, protect: 0x01, type: 0);
            Region(w, 0xC000, 0x1000, state: 0x1000, protect: 0x40, type: 0x20000);
        });
        var counters = new byte[80];
        BitConverter.TryWriteBytes(counters.AsSpan(8), 900L);
        BitConverter.TryWriteBytes(counters.AsSpan(16), 800L);
        BitConverter.TryWriteBytes(counters.AsSpan(56), 700L);
        (uint Type, byte[] Content)[] streams = [(3, threads), (regions ? 16u : 99u, list), (22, counters)];
        return Bytes(w =>
        {
            w.Write(MinidumpHeader.MinidumpSignature);
            w.Write(0xA793u);
            w.Write((uint)streams.Length);
            w.Write(32u);
            w.Write(new byte[16]);
            var at = 32 + (streams.Length * 12);
            foreach (var (type, content) in streams)
            {
                w.Write(type);
                w.Write((uint)content.Length);
                w.Write((uint)at);
                at += content.Length;
            }

            foreach (var (_, content) in streams)
            {
                w.Write(content);
            }
        });

        static void Region(BinaryWriter w, ulong start, ulong length, uint state, uint protect, uint type)
        {
            w.Write(start);
            w.Write(start);
            w.Write(protect);
            w.Write(0u);
            w.Write(length);
            w.Write(state);
            w.Write(protect);
            w.Write(type);
            w.Write(0u);
        }
    }

    private static byte[] ElfCore(bool cut = false)
    {
        var notes = Bytes(w =>
        {
            foreach (var stack in new[] { 0x2345UL, 0x3456UL })
            {
                var status = new byte[336];
                BitConverter.TryWriteBytes(status.AsSpan(StackPointerAt), stack);
                BitConverter.TryWriteBytes(status.AsSpan(StackPointerAt + 16), 0x3700UL);
                Note(w, 1, status);
            }

            Note(w, 0x46494C45, Bytes(f =>
            {
                f.Write(3UL);
                f.Write(4096UL);
                foreach (var value in new ulong[] { 0x8000, 0x9000, 0, 0xA000, 0xB000, 0, 0xE000, 0xF000, 0 })
                {
                    f.Write(value);
                }

                f.Write(Encoding.UTF8.GetBytes("/usr/lib/libc.so.6\0/memfd:doublemapper (deleted)\0/dev/shm/cache\0"));
            }));
        });
        (ulong Start, ulong Length, uint Flags)[] loads = [(0x1000, 0x3000, 6), (0x8000, 0x1800, 5), (0xA000, 0x1000, 5), (0xD000, 0x2000, 6), (0x100000, 1UL << 38, 0)];
        return Bytes(w =>
        {
            w.Write([0x7F, (byte)'E', (byte)'L', (byte)'F', 2, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
            w.Write((ushort)4);
            w.Write((ushort)62);
            w.Write(1u);
            w.Write(0UL);
            w.Write(64UL);
            w.Write(0UL);
            w.Write(0u);
            w.Write((ushort)64);
            w.Write((ushort)56);
            w.Write((ushort)(loads.Length + 1));
            w.Write(new byte[6]);
            Header(w, 4, 4, 64UL + (56UL * ((ulong)loads.Length + 1)), 0, (ulong)notes.Length, (ulong)notes.Length);
            foreach (var (start, length, flags) in loads)
            {
                // Its content is not in this file, which says so, or claims it.
                Header(w, 1, flags, 0, start, length, cut ? length : 0);
            }

            w.Write(notes);
        });

        static void Header(BinaryWriter w, uint type, uint flags, ulong offset, ulong address, ulong size, ulong inFile)
        {
            w.Write(type);
            w.Write(flags);
            w.Write(offset);
            w.Write(address);
            w.Write(0UL);
            w.Write(inFile);
            w.Write(size);
            w.Write(4096UL);
        }

        static void Note(BinaryWriter w, uint type, byte[] content)
        {
            w.Write(5u);
            w.Write((uint)content.Length);
            w.Write(type);
            w.Write("CORE\0\0\0\0"u8);
            w.Write(content);
            w.Write(new byte[(4 - (content.Length % 4)) % 4]);
        }
    }

    private static byte[] Bytes(Action<BinaryWriter> write)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        write(writer);
        writer.Flush();
        return stream.ToArray();
    }
}
