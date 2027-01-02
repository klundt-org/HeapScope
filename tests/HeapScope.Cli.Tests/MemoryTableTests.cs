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
        text.ShouldNotContain("never used");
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
            windows ? 0 : 72 << 20,
            9,
            windows ? 0 : 3,
            windows ? 50 << 20 : null,
            windows ? 60 << 20 : null,
            ProcessMemoryLeadDto.Objects,
            objects,
            !windows,
            0.1);
    }

    private static async Task<string> TableAsync(ProcessMemoryResult memory, ProcessMemoryResult? before)
    {
        using var output = new StringWriter();
        await CliCommands.WriteMemoryTableAsync(output, memory, before);
        return output.ToString();
    }
}
