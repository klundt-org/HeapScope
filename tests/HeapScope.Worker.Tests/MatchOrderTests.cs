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
using HeapScope.Core;
using HeapScope.Core.Graph;
using HeapScope.Core.Synthetic;
using HeapScope.Loaders.ClrMd;
using HeapScope.Storage;
using HeapScope.Worker.Rpc;
using HeapScope.Worker.Snapshots;
using HeapScope.Worker.Traces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace HeapScope.Worker.Tests;

/// <summary>
/// New and dead objects against a baseline that is the later dump (sprint 5.3): refused when the dumps recorded their times, matched with a
/// caution when a time is only the file's, as for every Linux dump.
/// </summary>
public sealed class MatchOrderTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "HeapScopeTests", Guid.NewGuid().ToString("N"));
    private ServiceProvider? _services;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(SnapshotFacts.None, 1, false, "the baseline was captured after the current one")]
    [InlineData(SnapshotFacts.CaptureTimeFromFile, 1, true, "Make sure the baseline is the earlier one: if it is not, new objects show as dead")]
    [InlineData(SnapshotFacts.CaptureTimeFromFile, -1, true, null)]
    [InlineData(SnapshotFacts.CaptureTimeFromFile, -1, true, "HeapScope cannot tell whether these dumps are of one run of the process", 0)]
    [InlineData(SnapshotFacts.CaptureTimeFromFile, 1, true, "new objects show as dead and dead ones as new. HeapScope cannot tell whether", 0)]
    public async Task A_baseline_that_is_later_only_by_its_files_time_is_matched_with_a_caution(SnapshotFacts facts, int baselineHours, bool matched, string? note, int frozen = 20)
    {
        Directory.CreateDirectory(_folder);
        var options = new WorkerOptions("unused", null) { DataFolder = _folder };
        var locator = new IndexCacheLocator(options.Folders.Cache);
        _services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(options)
            .AddSingleton(new ResultSetStore())
            .AddSingleton(locator)
            .AddSingleton(IndexCacheSigner.None)
            .AddSingleton(_ => new SnapshotStore(options, locator, IndexCacheSigner.None, NullLogger<SnapshotStore>.Instance))
            .AddSingleton<TraceStore>()
            .AddSingleton<IHostApplicationLifetime, NoLifetime>()
            .AddWorkerRpcTargets()
            .BuildServiceProvider();
        var noon = new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
        var baseline = await OpenAsync("baseline.dmp", 1, noon.AddHours(baselineHours));
        var current = await OpenAsync("current.dmp", 3, noon);

        var result = await _services.GetRequiredService<HeapQueryHandler>().QueryTypeDiffAsync(new TypeDiffRequest(baseline, current, MatchObjects: true), null, Ct);

        result.ObjectsMatched.ShouldBe(matched);
        if (note is null)
        {
            result.IdentityNote.ShouldBeNull();
        }
        else
        {
            result.IdentityNote.ShouldNotBeNull().ShouldContain(note);
        }

        async Task<Guid> OpenAsync(string name, int orders, DateTimeOffset captured)
        {
            var dump = Path.Combine(_folder, name);
            File.WriteAllBytes(dump, [.. "MDMP"u8, 0x93, 0xA7, 0, 0, (byte)orders]);
            var builder = new SyntheticGraphBuilder();
            for (var i = 0; i < frozen; i++)
            {
                builder.Object("System.String", 32, HeapKind.Frozen);
            }

            for (var i = 0; i < orders; i++)
            {
                builder.Object("App.Order", 40, module: "App.dll", methodTable: 0x10);
            }

            using (var graph = builder.Build())
            {
                var metadata = new IndexCacheMetadata(
                    new SnapshotInfo(SnapshotKind.FullDump, dump, "dotnet", 1, CapturedAtUtc: captured, Facts: facts),
                    SnapshotCapabilities.FullDump,
                    IndexCacheMetadata.CurrentWriterVersion,
                    LoaderVersion: ClrMdDumpLoader.CurrentVersion);
                IndexCacheWriter.Write(locator.GetCachePath(dump), IndexCacheSigner.None, graph, metadata, SnapshotFingerprint.Compute(dump), cancellationToken: Ct);
            }

            return (await _services!.GetRequiredService<SnapshotStore>().OpenAsync(new OpenSnapshotRequest(dump), null, Ct)).SnapshotId;
        }
    }

    public void Dispose()
    {
        _services?.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private sealed class NoLifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => default;

        public CancellationToken ApplicationStopping => default;

        public CancellationToken ApplicationStopped => default;

        public void StopApplication()
        {
        }
    }
}
