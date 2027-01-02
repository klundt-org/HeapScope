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

using System.IO;
using HeapScope.Application;
using HeapScope.Application.Jobs;
using HeapScope.Application.Snapshots;
using HeapScope.Application.Workers;
using HeapScope.Contracts;
using HeapScope.UI.Services;

namespace HeapScope.UI.ViewModels.Tests;

/// <summary>The Memory tab (ADR-047): read when shown, compared with an earlier dump, and honest about what it cannot read.</summary>
public sealed class ProcessMemoryViewModelTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "HeapScopeTests", Guid.NewGuid().ToString("N"));
    private readonly FakeWorkerClient _worker = new();
    private readonly SnapshotsViewModel _snapshots;

    public ProcessMemoryViewModelTests()
    {
        Directory.CreateDirectory(_folder);
        var operations = new WorkerOperations(_worker, new JobTracker(TimeProvider.System));
        _snapshots = new SnapshotsViewModel(TestSessions.Create(_worker, operations.Jobs), operations, new ImmediateUiDispatcher(), new FakeUserInteraction());
    }

    private ProcessMemoryViewModel Memory => _snapshots.Memory;

    [Fact]
    public async Task It_reads_once_when_its_tab_is_shown_and_lists_every_part()
    {
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        _worker.Service.MemoryQueries.ShouldBeEmpty("nothing is read before the tab is shown");

        await ShowAsync();
        _snapshots.Tab = SnapshotTabs.Snapshot;
        await ShowAsync();

        _worker.Service.MemoryQueries.Count.ShouldBe(1);
        Memory.Parts.Count.ShouldBe(Enum.GetValues<ProcessMemoryPartDto>().Length);
        Memory.Parts[0].Name.ShouldBe("Objects");
        Memory.Parts[0].Fraction.ShouldBe(0.6);
        Memory.Parts.ShouldAllBe(p => p.Change == null && p.About.Length > 0);
        Memory.Lead.ShouldNotBeNull().ShouldContain("60%");
        (Memory.Total, Memory.Status, Memory.HasBaselines, Memory.CanTryAgain).ShouldBe((Format.Bytes(1000), null, false, false));
        Memory.Facts.ShouldContain("Threads: 12");
    }

    [Fact]
    public async Task An_earlier_dump_of_the_process_is_the_baseline_and_another_choice_stays()
    {
        var first = DateTimeOffset.UtcNow.AddMinutes(-9);
        _worker.Service.CapturedAt = path => first.AddMinutes(path[^5] - 'a');
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        await _snapshots.OpenPathAsync(Dump("b.dmp"));
        await ShowAsync();

        Memory.Baseline!.Snapshot!.Path.ShouldEndWith("a.dmp");
        _worker.Service.MemoryQueries.Count.ShouldBe(2);
        Memory.Parts.ShouldAllBe(p => p.Change == Format.SignedBytes(0) && !p.Grew);

        // None is a choice: it stays when another dump opens, and needs no reading again.
        Memory.Baseline = Memory.BaselineChoices[0];
        await Memory.LoadTask;
        Memory.Parts.ShouldAllBe(p => p.Change == null);
        await _snapshots.OpenPathAsync(Dump("0.dmp"));
        _snapshots.Selected = _snapshots.Snapshots.Single(s => s.Handle.Path.EndsWith("b.dmp", StringComparison.Ordinal));
        await Memory.LoadTask;

        Memory.Baseline!.Snapshot.ShouldBeNull();
        Memory.BaselineChoices.Count.ShouldBe(3);
    }

    [Fact]
    public async Task Growth_shows_per_part_with_its_sign()
    {
        var first = DateTimeOffset.UtcNow.AddMinutes(-9);
        _worker.Service.CapturedAt = path => first.AddMinutes(path[^5] - 'a');
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        await _snapshots.OpenPathAsync(Dump("b.dmp"));
        Memory.Baseline = Memory.BaselineChoices[0];
        await ShowAsync();

        // The current dump is read already; the baseline answers with other figures.
        _worker.Service.MemoryParts = [500, 50, 130, 20, 80, 10, 40, 100];
        Memory.Baseline = Memory.BaselineChoices[1];
        await Memory.LoadTask;

        (Memory.Parts[0].Change, Memory.Parts[0].Grew).ShouldBe((Format.SignedBytes(100), true));
        (Memory.Parts[2].Change, Memory.Parts[2].Grew).ShouldBe((Format.SignedBytes(-30), false));
        Memory.Total.ShouldBe($"{Format.Bytes(1000)} ({Format.SignedBytes(70)})");
    }

    [Fact]
    public async Task A_failure_says_why_and_Try_again_reads_again()
    {
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        _worker.Service.QueryFailure = new WorkerCrashedException("The analysis worker stopped.");
        await ShowAsync();
        (Memory.Status, Memory.CanTryAgain, Memory.HasParts).ShouldBe(("The analysis worker stopped.", true, false));

        _worker.Service.QueryFailure = null;
        Memory.TryAgainCommand.Execute(null);
        await Memory.LoadTask;

        (Memory.Status, Memory.CanTryAgain, Memory.HasParts).ShouldBe((null, false, true));
    }

    [Fact]
    public async Task A_gcdump_says_what_it_needs_and_asks_the_worker_nothing()
    {
        await _snapshots.OpenPathAsync(Dump("a.gcdump"));
        await ShowAsync();

        Memory.Status.ShouldNotBeNull().ShouldContain("full dump");
        Memory.HasParts.ShouldBeFalse();
        _worker.Service.MemoryQueries.ShouldBeEmpty();
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover temp folder is harmless.
        }
    }

    private async Task ShowAsync()
    {
        _snapshots.Tab = SnapshotTabs.Memory;
        await Memory.LoadTask;
    }

    private string Dump(string name)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, [1, 2, 3]);
        return path;
    }
}
