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

/// <summary>The warning of <c>set --compared-with</c> when the dumps look reversed by their files' times (sprint 5.3).</summary>
public sealed class SetOrderTests
{
    [Theory]
    [InlineData(1, true, true)]
    [InlineData(1, false, false)]
    [InlineData(-1, true, false)]
    [InlineData(0, true, false)]
    public void A_later_baseline_is_warned_about_only_when_its_time_is_a_files(int hoursLater, bool fromFile, bool warned)
    {
        var noon = new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

        (CliCommands.OrderWarning(Dump(noon.AddHours(hoursLater), fromFile), Dump(noon, fromFile)) is not null).ShouldBe(warned);
        CliCommands.OrderWarning(Dump(null, fromFile), Dump(noon, fromFile)).ShouldBeNull("nothing is known of an unknown time");
    }

    /// <summary>A compared set of dumps of .NET 6 or 7 says that they may be of two runs with one process id.</summary>
    [Fact]
    public void Dumps_that_do_not_tell_two_runs_apart_are_warned_about()
    {
        var (known, unknown) = (Dump(null, true), Dump(null, true) with { RunUnknown = true });

        CliCommands.RunWarning(unknown, known).ShouldNotBeNull().ShouldContain("take both dumps from one run");
        CliCommands.RunWarning(known, unknown).ShouldBeNull("the earlier dump's objects decide");
        CliCommands.RunWarning(unknown, known with { ProcessId = 7 }).ShouldBeNull("the worker refuses another process");
    }

    private static SnapshotDescriptor Dump(DateTimeOffset? captured, bool fromFile) => new(
        Guid.NewGuid(), "app.dmp", SnapshotKindDto.FullDump, default, "dotnet", 1, "10.0.16", captured,
        1000, 3000, 10, 5, 48_000, SnapshotMemoryMode.InMemory, false, "app.dmp.hsidx", 1.5, [],
        CaptureTimeFromFile: fromFile);
}
