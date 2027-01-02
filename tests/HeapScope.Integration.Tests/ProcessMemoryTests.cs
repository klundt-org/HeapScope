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
using Fixtures.Leaks;
using HeapScope.Application.Jobs;
using HeapScope.Application.Snapshots;
using HeapScope.Application.Workers;
using HeapScope.Contracts;
using HeapScope.Integration.Tests.Infrastructure;
using Microsoft.Extensions.Options;

namespace HeapScope.Integration.Tests;

/// <summary>What a real process used its memory for, against amounts the fixture took on purpose (ADR-047).</summary>
[Trait("Category", "Integration")]
public sealed class ProcessMemoryTests(ITestOutputHelper output)
{
    private const int NativeMegabytes = 64;
    private const int ParkedThreads = 24;
    private const long Mb = 1 << 20;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Native_memory_and_stacks_show_where_they_are_and_the_comparison_gives_what_was_added()
    {
        using var folder = new TempFolder();
        var (before, after) = (folder.File("before.dmp"), folder.File("after.dmp"));
        await Task.WhenAll(DumpAsync(before), DumpAsync(after, "--native", NativeMegabytes.ToString(CultureInfo.InvariantCulture), "--threads", ParkedThreads.ToString(CultureInfo.InvariantCulture)));

        var log = new ListLoggerProvider();
        await using var host = new WorkerHost(Options.Create(new WorkerHostOptions { WorkerPath = TestPaths.WorkerExe }), log);
        var session = TestSessions.Create(host, new JobTracker(TimeProvider.System));
        var earlier = await session.StartOpen(before).Result;
        var plain = await session.QueryProcessMemoryAsync(earlier, null, Ct);
        var grown = await session.QueryProcessMemoryAsync(await session.StartOpen(after).Result, null, Ct);
        foreach (var memory in new[] { plain, grown })
        {
            output.WriteLine(string.Join(", ", memory.Parts.Select(p => $"{p.Part} {p.Bytes:N0}")) + $"; total {memory.TotalBytes:N0}, files {memory.FileBytes:N0}, untouched {memory.UntouchedStackBytes:N0}, threads {memory.Threads}, working set {memory.WorkingSetBytes:N0}");
            memory.Parts.Sum(static p => p.Bytes).ShouldBe(memory.TotalBytes);
            memory.Parts.ShouldAllBe(static p => p.Bytes >= 0);
            memory.BytesOf(ProcessMemoryPartDto.Objects).ShouldBeGreaterThan(0);
            memory.BytesOf(ProcessMemoryPartDto.Runtime).ShouldBeGreaterThan(Mb / 2);
            memory.BytesOf(ProcessMemoryPartDto.CompiledCode).ShouldBeGreaterThan(0);
            memory.StacksNotSearched.ShouldBe(0);
            memory.MappedMemory.ShouldBe(!OperatingSystem.IsWindows());
            (memory.WorkingSetBytes is not null).ShouldBe(OperatingSystem.IsWindows(), "a Linux dump records none");
            (memory.CompleteGraph, memory.FreeSpaceRecorded).ShouldBe((true, true));

            // .NET 6 and 7 do not name what the GC keeps empty and uses itself, and the answer says so.
            memory.ListsGcMemory.ShouldBe(TestPaths.FixtureRuntimeMajor >= 8);
            (memory.BytesOf(ProcessMemoryPartDto.GcTables) > 0).ShouldBe(memory.ListsGcMemory);

            // The system's own count, which every classification has to agree with: the runtime's memory that is mapped comes on top.
            (memory.SystemPrivateBytes is not null).ShouldBe(OperatingSystem.IsWindows());
            if (memory.SystemPrivateBytes is { } counted)
            {
                output.WriteLine($"the system counted {counted:N0}");
                memory.TotalBytes.ShouldBeInRange(counted - (4 * Mb), counted + (16 * Mb));
            }

            // Each part's bytes are in the worker's log, so support can back up any of them.
            foreach (var part in memory.Parts)
            {
                log.Records.ShouldContain(r => r.Message.Contains("Process memory of snapshot") && r.Message.Contains($"{part.Part} {part.Bytes}"));
            }
        }

        var native = grown.BytesOf(ProcessMemoryPartDto.Other) - plain.BytesOf(ProcessMemoryPartDto.Other);
        native.ShouldBeInRange(NativeMegabytes * Mb, (NativeMegabytes + 12) * Mb);
        grown.Lead.ShouldBe(ProcessMemoryLeadDto.Other);

        (grown.Threads - plain.Threads).ShouldBeInRange(ParkedThreads - 2, ParkedThreads + 4);
        var stacks = grown.BytesOf(ProcessMemoryPartDto.Stacks) - plain.BytesOf(ProcessMemoryPartDto.Stacks);
        stacks.ShouldBeInRange((long)ParkedThreads * ProcessMemoryFixtures.StackBytesPerThread * 9 / 10, (long)ParkedThreads * ProcessMemoryFixtures.StackBytesPerThread * 2, "what a thread used and gave back counts: the system does not take it back");

        // The reader has the dump open already; each answer still checks that it is the file the snapshot opened.
        File.SetLastWriteTimeUtc(before, DateTime.UtcNow.AddMinutes(5));
        (await Should.ThrowAsync<WorkerOperationException>(() => session.QueryProcessMemoryAsync(earlier, null, Ct))).ErrorCode.ShouldBe(HeapScopeErrorCode.SnapshotChanged);
    }

    private static async Task DumpAsync(string path, params string[] arguments)
    {
        using var fixture = await FixtureProcess.StartConsoleAsync(["--leak", "none", .. arguments]);
        fixture.CaptureDump(path);
    }
}
