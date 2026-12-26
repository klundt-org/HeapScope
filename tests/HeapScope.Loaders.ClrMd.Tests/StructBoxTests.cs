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

using HeapScope.Loaders.ClrMd;

namespace HeapScope.Loaders.ClrMd.Tests;

/// <summary>
/// The box of a struct static, found by its method table as a number (5.5.1). A .NET 9 thread's struct lies in native memory: asking ClrMD for
/// the object before it asked the DAC for a method table at a random address, which crashed the process on about 1 in 100 Linux dumps.
/// </summary>
public sealed class StructBoxTests
{
    private const ulong Struct = 0x7f00_0000_1000;

    [Fact]
    public void The_object_a_method_table_before_the_data_is_the_box() =>
        Find(0x5008, new() { [0x5000] = Struct, [0x5008] = 0x9000, [0x9000] = Struct }).ShouldBe(0x5000UL);

    [Fact]
    public void The_object_the_slot_points_to_is_the_box() =>
        Find(0x5008, new() { [0x5000] = 0x1234, [0x5008] = 0x9000, [0x9000] = Struct }).ShouldBe(0x9000UL);

    [Theory]
    [InlineData(0x7efef0005590UL, 0x9000UL)]
    [InlineData(0UL, 0UL)]
    [InlineData(Struct + 1, 0x5000UL)]
    public void Data_in_native_memory_has_no_box_whatever_lies_before_it(ulong before, ulong first) =>
        Find(0x5008, new() { [0x5000] = before, [0x5008] = first, [0x9000] = 0x4444 }).ShouldBe(0UL);

    [Theory]
    [InlineData(0UL)]
    [InlineData(4UL)]
    [InlineData(0x5008UL)]
    public void No_data_or_none_in_the_dump_has_no_box(ulong data) => Find(data, []).ShouldBe(0UL);

    [Fact]
    public void A_type_without_a_method_table_has_no_box() =>
        ClrMdDumpLoader.BoxAddress(0x5008, 0, 8, static _ => 0).ShouldBe(0UL);

    private static ulong Find(ulong data, Dictionary<ulong, ulong> memory) =>
        ClrMdDumpLoader.BoxAddress(data, Struct, 8, at => memory.GetValueOrDefault(at));
}
