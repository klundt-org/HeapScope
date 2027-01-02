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
    private readonly SingleThreadUiDispatcher _ui = new();
    private readonly SnapshotsViewModel _snapshots;

    public ProcessMemoryViewModelTests()
    {
        Directory.CreateDirectory(_folder);
        var operations = new WorkerOperations(_worker, new JobTracker(TimeProvider.System));
        _snapshots = _ui.Invoke(() => new SnapshotsViewModel(TestSessions.Create(_worker, operations.Jobs), operations, _ui, new FakeUserInteraction()));
        _ui.WatchPage(_snapshots);
    }

    private ProcessMemoryViewModel Memory => _snapshots.Memory;

    [Fact]
    public Task It_reads_once_when_its_tab_is_shown_and_lists_every_part() => _ui.RunCheckedAsync(async () =>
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
    });

    [Fact]
    public Task An_earlier_dump_of_the_process_is_the_baseline_and_another_choice_stays() => _ui.RunCheckedAsync(async () =>
    {
        await OpenTwoAsync();
        await ShowAsync();

        Memory.Baseline!.Snapshot!.Path.ShouldEndWith("a.dmp");
        _worker.Service.MemoryQueries.Count.ShouldBe(2);
        Memory.Parts.ShouldAllBe(p => p.Change == Format.SignedBytes(0) && !p.Grew);

        // None is a choice: it stays when another dump opens, and needs no reading again.
        Memory.Baseline = Memory.BaselineChoices[0];
        await Memory.LoadTask;
        Memory.Parts.ShouldAllBe(p => p.Change == null);
        _worker.Service.MemoryQueries.Count.ShouldBe(2, "None needs no reading");
        await _snapshots.OpenPathAsync(Dump("0.dmp"));
        _snapshots.Selected = _snapshots.Snapshots.Single(s => s.Handle.Path.EndsWith("b.dmp", StringComparison.Ordinal));
        await Memory.LoadTask;

        Memory.Baseline!.Snapshot.ShouldBeNull();
        Memory.BaselineChoices.Count.ShouldBe(3);
    });

    [Fact]
    public Task Growth_shows_per_part_with_its_sign() => _ui.RunCheckedAsync(async () =>
    {
        await OpenTwoAsync();
        Memory.Baseline = Memory.BaselineChoices[0];
        await ShowAsync();

        // The current dump is read already; the baseline answers with other figures.
        _worker.Service.MemoryParts = [500, 50, 130, 20, 80, 10, 40, 100];
        Memory.Baseline = Memory.BaselineChoices[1];
        await Memory.LoadTask;

        (Memory.Parts[0].Change, Memory.Parts[0].Grew).ShouldBe((Format.SignedBytes(100), true));
        (Memory.Parts[2].Change, Memory.Parts[2].Grew).ShouldBe((Format.SignedBytes(-30), false));
        Memory.Total.ShouldBe($"{Format.Bytes(1000)} ({Format.SignedBytes(70)})");
    });

    [Fact]
    public Task A_failure_says_why_and_Try_again_reads_again() => _ui.RunCheckedAsync(async () =>
    {
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        _worker.Service.QueryFailure = new WorkerCrashedException("The analysis worker stopped.");
        await ShowAsync();
        (Memory.Status, Memory.CanTryAgain, Memory.HasParts).ShouldBe(("The analysis worker stopped.", true, false));

        _worker.Service.QueryFailure = null;
        Memory.TryAgainCommand.Execute(null);
        await Memory.LoadTask;

        (Memory.Status, Memory.CanTryAgain, Memory.HasParts).ShouldBe((null, false, true));
    });

    [Fact]
    public Task A_gcdump_says_what_it_needs_and_asks_the_worker_nothing() => _ui.RunCheckedAsync(async () =>
    {
        await _snapshots.OpenPathAsync(Dump("a.gcdump"));
        await ShowAsync();

        Memory.Status.ShouldNotBeNull().ShouldContain("full dump");
        Memory.HasParts.ShouldBeFalse();
        _worker.Service.MemoryQueries.ShouldBeEmpty();
    });

    [Fact]
    public Task A_baseline_that_fails_leaves_the_dump_s_own_figures_and_is_named() => _ui.RunCheckedAsync(async () =>
    {
        await OpenTwoAsync();
        var baseline = Memory.Baseline!.Snapshot!.Descriptor.SnapshotId;
        _worker.Service.MemoryFailure = id => id == baseline ? new WorkerCrashedException("This dump does not list its memory.") : null;
        await ShowAsync();

        Memory.Parts.Count.ShouldBe(8);
        Memory.Parts.ShouldAllBe(p => p.Change == null);
        (Memory.Status, Memory.CanTryAgain).ShouldBe((null, true));
        Memory.CompareNote.ShouldBe("Not compared with a.dmp: This dump does not list its memory. Choose another dump or None.");

        _worker.Service.MemoryFailure = null;
        Memory.TryAgainCommand.Execute(null);
        await Memory.LoadTask;

        (Memory.CompareNote, Memory.CanTryAgain).ShouldBe((null, false));
        Memory.Parts.ShouldAllBe(p => p.Change != null);
        _worker.Service.MemoryQueries.Count(q => q.SnapshotId != baseline).ShouldBe(1, "the dump's own figures are kept");
    });

    [Fact]
    public Task Dumps_of_two_systems_compare_by_their_objects_only() => _ui.RunCheckedAsync(async () =>
    {
        await OpenTwoAsync();
        var baseline = Memory.Baseline!.Snapshot!.Descriptor.SnapshotId;
        _worker.Service.MemoryMapped = id => id == baseline;
        await ShowAsync();

        Memory.CompareNote.ShouldNotBeNull().ShouldContain("Only the object sizes compare");
        Memory.Total.ShouldBe(Format.Bytes(1000));
        Memory.Parts[0].Change.ShouldNotBeNull();
        Memory.Parts.Skip(1).ShouldAllBe(p => p.Change == null && !p.Grew);
    });

    [Fact]
    public Task A_reading_left_behind_shows_nothing_and_is_read_again_when_its_tab_is() => _ui.RunCheckedAsync(async () =>
    {
        await OpenTwoAsync();
        Memory.Baseline = Memory.BaselineChoices[0];
        var gate = _worker.Service.MemoryGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _snapshots.Tab = SnapshotTabs.Memory;
        var (left, reading) = (Memory, Memory.LoadTask);
        left.Status.ShouldNotBeNull();

        // Another snapshot is selected while the first is read.
        _snapshots.Selected = _snapshots.Snapshots.Single(s => s.Handle.Path.EndsWith("a.dmp", StringComparison.Ordinal));
        gate.SetResult();
        await reading;
        left.HasParts.ShouldBeFalse();

        _snapshots.Selected = _snapshots.Snapshots.Single(s => s.Handle.Path.EndsWith("b.dmp", StringComparison.Ordinal));
        await ShowAsync();
        (Memory.Status, Memory.HasParts).ShouldBe((null, true));
    });

    [Fact]
    public Task The_last_baseline_chosen_wins_whichever_answers_last() => _ui.RunCheckedAsync(async () =>
    {
        await OpenTwoAsync();
        Memory.Baseline = Memory.BaselineChoices[0];
        await ShowAsync();
        _worker.Service.MemoryParts = [1, 1, 1, 1, 1, 1, 1, 1];
        var gate = _worker.Service.MemoryGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Memory.Baseline = Memory.BaselineChoices[1];
        var late = Memory.LoadTask;
        Memory.Baseline = Memory.BaselineChoices[0];
        await Memory.LoadTask;
        gate.SetResult();
        await late;

        Memory.Parts.ShouldAllBe(p => p.Change == null);
        Memory.CompareNote.ShouldBeNull();
    });

    [Fact]
    public Task A_baseline_closed_while_it_is_read_is_dropped() => _ui.RunCheckedAsync(async () =>
    {
        await OpenTwoAsync();
        var earlier = Memory.Baseline;
        Memory.Baseline = Memory.BaselineChoices[0];
        await ShowAsync();
        var gate = _worker.Service.MemoryGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Memory.Baseline = earlier;
        var (memory, reading) = (Memory, Memory.LoadTask);

        // The dump's own figures stand while its baseline is read.
        (memory.HasParts, memory.CompareNote).ShouldBe((true, "Reading the dump to compare with..."));
        memory.Parts.ShouldAllBe(p => p.Change == null);

        // Selected away and closed; its workspace is the other's baseline no more.
        _snapshots.Selected = _snapshots.Snapshots.Single(s => s.Handle.Path.EndsWith("a.dmp", StringComparison.Ordinal));
        await _snapshots.CloseCommand.ExecuteAsync(null);
        _snapshots.Selected = _snapshots.Snapshots.ShouldHaveSingleItem();
        memory.ShouldBeSameAs(Memory);
        gate.SetResult();
        await reading;
        await ShowAsync();

        memory.HasBaselines.ShouldBeFalse();
        (memory.Status, memory.HasParts, memory.CompareNote).ShouldBe((null, true, null));
    });

    public void Dispose()
    {
        try
        {
            _ui.Check();
        }
        finally
        {
            _ui.Invoke(() =>
            {
                _snapshots.Dispose();
                return true;
            });
            _ui.Dispose();
            TestFolders.Delete(_folder);
        }
    }

    // Two dumps of one process, the later one shown and compared with the earlier.
    private async Task OpenTwoAsync()
    {
        var first = DateTimeOffset.UtcNow.AddMinutes(-9);
        _worker.Service.CapturedAt = path => first.AddMinutes(path[^5] - 'a');
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        await _snapshots.OpenPathAsync(Dump("b.dmp"));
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
