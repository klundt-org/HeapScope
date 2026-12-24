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
using HeapScope.Contracts;
using HeapScope.UI.Services;
using HeapScope.UI.ViewModels;

namespace HeapScope.UI.ViewModels.Tests;

/// <summary>The Inspections tab (sprint 1.6): runs when shown, tiles, unavailable reasons, rows, drill-down.</summary>
public sealed class InspectionsViewModelTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "HeapScopeTests", Guid.NewGuid().ToString("N"));
    private readonly FakeWorkerClient _worker = new();
    private readonly SnapshotsViewModel _snapshots;

    public InspectionsViewModelTests()
    {
        Directory.CreateDirectory(_folder);
        var operations = new WorkerOperations(_worker, new JobTracker(TimeProvider.System));
        _snapshots = new SnapshotsViewModel(TestSessions.Create(_worker, operations.Jobs), operations, new ImmediateUiDispatcher(), new FakeUserInteraction());
    }

    private InspectionsViewModel Inspections => _snapshots.Inspections;

    // Peer review 4.5 M7: an inspection that failed (the worker stopped) can be run again, with one snapshot open too.
    [Fact]
    public async Task A_failed_inspection_offers_try_again_which_runs_them_all_again()
    {
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        _worker.Service.InspectionFailure = new HeapScope.Application.Workers.WorkerCrashedException("The analysis worker stopped.");
        _snapshots.Tab = SnapshotTabs.Inspections;
        await Inspections.RunTask;
        (Inspections.CanTryAgain, Inspections.Tiles[0].Status).ShouldBe((true, "The analysis worker stopped."));

        Inspections.TryAgainCommand.Execute(null);
        await Inspections.RunTask;

        (Inspections.CanTryAgain, Inspections.Tiles[0].Status).ShouldBe((false, (string?)null));
        _worker.Service.InspectionRuns.Count(r => r == "duplicate-strings").ShouldBe(2);
    }

    [Fact]
    public async Task Inspections_run_only_once_the_tab_is_shown_and_fill_their_tiles()
    {
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        _worker.Service.InspectionRuns.ShouldBeEmpty("nothing runs before the tab is shown");

        _snapshots.Tab = SnapshotTabs.Inspections;
        await Inspections.RunTask;

        _worker.Service.InspectionRuns.ShouldBe(["duplicate-strings", "loh", "large-arrays", "fragmentation"], "unavailable inspections are not run");
        Inspections.Tiles.Select(t => t.Title).ShouldBe(["Duplicate strings", "Large object heap", "Empty collections", "Large arrays", "Fragmentation"]);
        var duplicates = Inspections.Tiles[0];
        (duplicates.Status, duplicates.HasFindings).ShouldBe((null, true));
        duplicates.Summary.ShouldNotBeNull().ShouldContain("wasted");
        duplicates.FirstRows.ShouldBe(["alpha"]);
        var empty = Inspections.Tiles[2];
        (empty.IsAvailable, empty.Summary).ShouldBe((false, "Field values are not stored in a gcdump."));

        Inspections.Selected.ShouldBeSameAs(duplicates, "the first inspection with findings is selected");
        Inspections.Columns.Select(c => c.Column.Name).ShouldBe(["Value", "Copies", "Bytes", "Wasted", InspectionColumns.Address], "hidden columns are not shown");
        Inspections.Rows.GetRow(0);
        await Inspections.Rows.WhenLoadedAsync();
        Inspections.Rows.GetRow(0).Display[1].ShouldBe(3.ToString("N0", System.Globalization.CultureInfo.CurrentCulture));

        _snapshots.Tab = SnapshotTabs.Snapshot;
        _snapshots.Tab = SnapshotTabs.Inspections;
        await Inspections.RunTask;
        _worker.Service.InspectionRuns.Count.ShouldBe(4, "a snapshot's inspections run once");

        // The fragmentation rows become bars.
        Inspections.HasFragments.ShouldBeTrue();
        Inspections.Fragments.Select(f => (f.Heap, f.Live, f.Free, f.PinnedObjects)).ShouldBe([("Gen0", 1000L, (long?)100, 0L), ("Gen2", 8000L, (long?)3000, 1L)]);
        Inspections.Fragments[1].FreeFraction.ShouldBe(3000.0 / 11000, 1e-9);
    }

    // Sprint 3.12 (B6): a fragmentation result without a column used to throw past the tile and end the whole run.
    [Fact]
    public async Task A_result_missing_a_column_fails_its_own_tile_only()
    {
        _worker.Service.ColumnsOfInspection = name => name == InspectionNames.Fragmentation
            ? [.. FakeWorkerService.InspectionColumnsFor(name).Where(c => c.Name != InspectionColumns.PinnedBytes)]
            : null;
        await _snapshots.OpenPathAsync(Dump("a.dmp"));

        _snapshots.Tab = SnapshotTabs.Inspections;
        await Inspections.RunTask;

        Inspections.Status.ShouldBeNull();
        var fragmentation = Inspections.Tiles.Single(t => t.Info.Name == InspectionNames.Fragmentation);
        fragmentation.Status.ShouldNotBeNull().ShouldStartWith("This result could not be shown: ");
        fragmentation.Status.ShouldContain(InspectionColumns.PinnedBytes);
        Inspections.Tiles.Where(t => t.IsAvailable && t != fragmentation).ShouldAllBe(t => t.Status == null && t.Run != null);
    }

    [Fact]
    public async Task Leak_detectors_come_first_and_the_growth_detector_compares_with_the_earlier_snapshot_of_the_process()
    {
        _worker.Service.Inspections.Insert(0, new InspectionInfo("growing-static-collections", "Growing static collections", "Grows.", "Bound it.", null, InspectionKinds.Leak, UsesBaseline: true));
        _worker.Service.Inspections.Insert(1, new InspectionInfo("timer-leaks", "Timer leaks", "Timers.", "Dispose them.", null, InspectionKinds.Leak));
        var earlier = DateTimeOffset.UtcNow.AddMinutes(-5);
        _worker.Service.CapturedAt = path => path.EndsWith("a.dmp", StringComparison.Ordinal) ? earlier : earlier.AddMinutes(2);
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        await _snapshots.OpenPathAsync(Dump("b.dmp"));

        _snapshots.Tab = SnapshotTabs.Inspections;
        await Inspections.RunTask;

        Inspections.Tiles.Select(t => (t.Title, t.GroupHeader)).Take(3).ShouldBe([("Growing static collections", "Leak detectors"), ("Timer leaks", null), ("Duplicate strings", "Memory waste")]);
        Inspections.UsesBaseline.ShouldBeTrue();
        Inspections.Baseline!.Snapshot!.Path.ShouldEndWith("a.dmp", Case.Sensitive, "the earlier snapshot of the same process");
        var growth = _worker.Service.InspectionRequests.Single(r => r.Name == "growing-static-collections");
        growth.BaselineSnapshotId.ShouldBe(Inspections.Baseline.Snapshot.Descriptor.SnapshotId);
        _worker.Service.InspectionRequests.Single(r => r.Name == "timer-leaks").BaselineSnapshotId.ShouldBeNull("only the growth detector uses a baseline");
        Inspections.Tiles[0].Summary!.ShouldContain("growth since a.dmp");

        Inspections.Baseline = Inspections.BaselineChoices[0];
        await Inspections.RunTask;

        _worker.Service.InspectionRequests.Last().ShouldBe(new InspectionRequest(growth.SnapshotId, "growing-static-collections"));
        _worker.Service.InspectionRuns.Count(n => n == "timer-leaks").ShouldBe(1, "choosing a baseline runs only the detectors that use one");
    }

    [Fact]
    public async Task A_detector_that_does_not_apply_is_not_run_says_why_and_comes_last_in_its_group()
    {
        _worker.Service.Inspections.Insert(0, new InspectionInfo("wpf-binding-leaks", "WPF binding leaks", "Bindings.", "Notify.", null, InspectionKinds.Leak, NotApplicable: "This process did not load WPF."));
        _worker.Service.Inspections.Insert(1, new InspectionInfo("timer-leaks", "Timer leaks", "Timers.", "Dispose them.", null, InspectionKinds.Leak));
        await _snapshots.OpenPathAsync(Dump("a.dmp"));

        _snapshots.Tab = SnapshotTabs.Inspections;
        await Inspections.RunTask;

        Inspections.Tiles.Select(t => t.Title).Take(3).ShouldBe(["Timer leaks", "WPF binding leaks", "Duplicate strings"]);
        var wpf = Inspections.Tiles[1];
        (wpf.IsAvailable, wpf.IsApplicable, wpf.Status, wpf.Summary, wpf.HasFindings).ShouldBe((false, false, null, "Does not apply. This process did not load WPF.", false));
        _worker.Service.InspectionRuns.ShouldNotContain("wpf-binding-leaks", "nothing to look for");
        _worker.Service.InspectionRuns.ShouldContain("timer-leaks");
    }

    [Fact]
    public async Task A_baseline_chosen_while_the_first_run_goes_on_reruns_the_growth_detector_and_no_tile_is_left_waiting()
    {
        _worker.Service.Inspections.Insert(0, new InspectionInfo("growing-static-collections", "Growing static collections", "Grows.", "Bound it.", null, InspectionKinds.Leak, UsesBaseline: true));
        var earlier = DateTimeOffset.UtcNow.AddMinutes(-5);
        _worker.Service.CapturedAt = path => path.EndsWith("a.dmp", StringComparison.Ordinal) ? earlier : earlier.AddMinutes(2);
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        await _snapshots.OpenPathAsync(Dump("b.dmp"));
        _worker.Service.InspectionGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        _snapshots.Tab = SnapshotTabs.Inspections;
        Inspections.Baseline = Inspections.BaselineChoices[0];
        _worker.Service.InspectionGate.SetResult();
        await Inspections.RunTask;

        Inspections.Tiles.ShouldAllBe(t => t.Status == null, "every tile finished (review H6)");
        var growth = _worker.Service.InspectionRequests.Where(r => r.Name == "growing-static-collections").ToList();
        growth.Count.ShouldBe(2, "run with the first baseline, then again with the one chosen meanwhile");
        growth[^1].BaselineSnapshotId.ShouldBeNull();
        Inspections.Tiles[0].Summary!.ShouldNotContain("growth since");
    }

    [Fact]
    public async Task A_row_naming_one_object_opens_that_object_and_a_tile_selected_while_running_fills_when_done()
    {
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        _worker.Service.InspectionGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _snapshots.Tab = SnapshotTabs.Inspections;
        await WaitUntilAsync(() => Inspections.Tiles.Count == 5);
        Inspections.Selected = Inspections.Tiles[3];
        Inspections.Rows.Count.ShouldBe(0, "not run yet");

        _worker.Service.InspectionGate.SetResult();
        await Inspections.RunTask;

        Inspections.Rows.Count.ShouldBe(1, "the selected tile shows its rows once its run is done");
        Inspections.Rows.GetRow(0);
        await Inspections.Rows.WhenLoadedAsync();
        Inspections.OpenRowCommand.Execute(Inspections.Rows.GetRow(0));
        _snapshots.Navigator.Current.ShouldBeOfType<ObjectViewModel>().Address.ShouldBe(0x20UL);
    }

    [Fact]
    public async Task Placeholder_rows_have_a_blank_cell_for_every_column()
    {
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        _snapshots.Tab = SnapshotTabs.Inspections;
        await Inspections.RunTask;

        Inspections.Rows.Cast<CellRowItem>().First().Display.Count.ShouldBe(8, "the view binds Display[i] before the page arrives");
    }

    [Fact]
    public async Task A_row_opens_its_objects_on_the_snapshot_tab_in_its_scope()
    {
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        _snapshots.Tab = SnapshotTabs.Inspections;
        await Inspections.RunTask;

        Inspections.Rows.GetRow(0);
        await Inspections.Rows.WhenLoadedAsync();
        Inspections.OpenRowCommand.Execute(Inspections.Rows.GetRow(0));

        _snapshots.Tab.ShouldBe(SnapshotTabs.Snapshot);
        var instances = _snapshots.Navigator.Current.ShouldBeOfType<InstancesViewModel>();
        (instances.TypeName, instances.Scope, instances.SameValueAs).ShouldBe(("System.String", InstanceScope.SameValue, 0x10UL));
        await instances.QueryTask;
        var query = _worker.Service.InstanceQueries.ShouldHaveSingleItem();
        (query.Scope, query.SameValueAs, query.Module).ShouldBe((InstanceScope.SameValue, 0x10UL, "System.Private.CoreLib.dll"));

        _snapshots.Tab = SnapshotTabs.Inspections;
        Inspections.Selected = Inspections.Tiles[1];
        Inspections.Rows.GetRow(0);
        await Inspections.Rows.WhenLoadedAsync();
        Inspections.OpenRowCommand.Execute(Inspections.Rows.GetRow(0));
        _snapshots.Navigator.Current.ShouldBeOfType<InstancesViewModel>().Title.ShouldBe("App.Buffer [App.dll] on the large object heap");
    }

    [Fact]
    public async Task A_detector_row_with_no_type_or_address_still_opens_its_objects()
    {
        // A timer's "(static method)" row: nothing to name, but the worker holds its members (the 3.10 review M26).
        _worker.Service.Inspections.Insert(0, new InspectionInfo("timer-leaks", "Timer leaks", "Timers.", "Dispose them.", null, InspectionKinds.Leak));
        _worker.Service.InspectionRows["timer-leaks"] = [["(static method)", "5", "100", string.Empty, null, null]];
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        _snapshots.Tab = SnapshotTabs.Inspections;
        await Inspections.RunTask;
        Inspections.Selected = Inspections.Tiles[0];
        Inspections.Rows.GetRow(0);
        await Inspections.Rows.WhenLoadedAsync();

        // What opens as a set can also be asked what it retains (M32).
        Inspections.RetainedBySetCommand.CanExecute(Inspections.Rows.GetRow(0)).ShouldBeTrue();

        Inspections.OpenRowCommand.Execute(Inspections.Rows.GetRow(0));

        var set = _snapshots.Navigator.Current.ShouldBeOfType<SetViewModel>();
        (set.Set.Spec.Kind, set.Set.Spec.Name, set.Set.Spec.Row).ShouldBe((ObjectSetKind.InspectionRow, "timer-leaks", 0));
    }

    [Fact]
    public async Task A_row_opens_as_a_set_named_by_its_inspection_and_row()
    {
        // Sprint 3.1: the objects a row stands for, with every set view; the worker resolves the row by its number.
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        _snapshots.Tab = SnapshotTabs.Inspections;
        await Inspections.RunTask;
        Inspections.Rows.GetRow(0);
        await Inspections.Rows.WhenLoadedAsync();

        Inspections.OpenAsSetCommand.Execute(Inspections.Rows.GetRow(0));

        _snapshots.Tab.ShouldBe(SnapshotTabs.Snapshot);
        var set = _snapshots.Navigator.Current.ShouldBeOfType<SetViewModel>();
        (set.Set.Spec.Kind, set.Set.Spec.Name, set.Set.Spec.Row).ShouldBe((ObjectSetKind.InspectionRow, Inspections.Tiles[0].Info.Name, 0));
        set.Title.ShouldStartWith(Inspections.Tiles[0].Title + ": ");
    }

    [Fact]
    public async Task A_scoped_rows_retention_is_its_own_set_and_a_row_with_an_address_shows_its_object_in_the_tree()
    {
        // The 2.4 review M14, done in 3.1: a scoped row's "Objects retained by this set" is its own objects, never the type's.
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        _snapshots.Tab = SnapshotTabs.Inspections;
        await Inspections.RunTask;
        var scoped = Inspections.Rows.GetRow(0);
        await Inspections.Rows.WhenLoadedAsync();

        Inspections.RetainedBySetCommand.Execute(scoped);
        _snapshots.Retainers.Set.SetQuery.ShouldNotBeNull().Spec.Kind.ShouldBe(ObjectSetKind.InspectionRow, "the row's strings, not every string");
        _snapshots.Tab = SnapshotTabs.Inspections;
        Inspections.ShowInRetainersCommand.CanExecute(scoped).ShouldBeTrue();
        Inspections.ShowInRetainersCommand.Execute(scoped);

        _snapshots.Tab.ShouldBe(SnapshotTabs.Retainers);
        _snapshots.Retainers.FocusAddress.ShouldBe(0x10UL, "the row names an object, so the tree shows it");
    }

    // Sprint 5.2 review: a runtime async method's calls are of a type many methods share, so there is no type to find in the tree.
    [Fact]
    public async Task A_row_of_no_type_or_object_cannot_be_shown_in_the_tree()
    {
        _worker.Service.ColumnsOfInspection = _ => [new("Method", ResultColumnKind.Text, true), new("Objects", ResultColumnKind.Integer), new("Bytes", ResultColumnKind.Bytes)];
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        _snapshots.Tab = SnapshotTabs.Inspections;
        await Inspections.RunTask;
        var row = Inspections.Rows.GetRow(0);
        await Inspections.Rows.WhenLoadedAsync();

        row.IsLoaded.ShouldBeTrue();
        Inspections.ShowInRetainersCommand.CanExecute(row).ShouldBeFalse();
        Inspections.ShowInRetainersCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task Another_snapshot_cancels_the_run_and_starts_its_own()
    {
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        _worker.Service.InspectionGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _snapshots.Tab = SnapshotTabs.Inspections;
        var first = Inspections.RunTask;
        var firstTiles = Inspections.Tiles.ToList();

        _worker.Service.InspectionGate = null;
        await _snapshots.OpenPathAsync(Dump("b.dmp"));
        await first;
        await Inspections.RunTask;

        firstTiles[0].Run.ShouldBeNull("the canceled run kept nothing");
        Inspections.Snapshot!.Path.ShouldEndWith("b.dmp");
        Inspections.Tiles.Count.ShouldBe(5);
        Inspections.Tiles[0].Run.ShouldNotBeNull();
        var kept = Inspections.Tiles.Where(t => t.Run is not null).Select(t => t.Run!.Rows.Info.Id).ToList();
        kept.ShouldAllBe(id => _worker.Service.LiveSets.Contains(id));

        // Each snapshot keeps its workspace (peer review 4.5 H13): nothing shown, b's results stay; closing b releases them.
        var b = _snapshots.Selected!;
        _snapshots.Selected = null;
        Inspections.Tiles.ShouldBeEmpty();
        kept.ShouldAllBe(id => _worker.Service.LiveSets.Contains(id));
        await _snapshots.CloseCommand.ExecuteAsync(b);
        await WaitUntilAsync(() => kept.All(id => !_worker.Service.LiveSets.Contains(id)));
    }

    [Fact]
    public async Task The_baseline_choices_follow_snapshots_opened_and_closed_and_keep_a_chosen_one()
    {
        // 2.6 review M12.
        _worker.Service.Inspections.Insert(0, new InspectionInfo("growing-static-collections", "Growing static collections", "Grows.", "Bound it.", null, InspectionKinds.Leak, UsesBaseline: true));
        var earlier = DateTimeOffset.UtcNow.AddMinutes(-5);
        _worker.Service.CapturedAt = path => path.EndsWith("a.dmp", StringComparison.Ordinal) ? earlier : earlier.AddMinutes(2);
        await _snapshots.OpenPathAsync(Dump("b.dmp"));
        _snapshots.Tab = SnapshotTabs.Inspections;
        await Inspections.RunTask;
        Inspections.BaselineChoices.ShouldHaveSingleItem().Text.ShouldBe("None");

        // The earlier capture opens: it is listed, chosen and the growth detector runs again with it.
        var current = _snapshots.Selected!;
        await _snapshots.OpenPathAsync(Dump("a.dmp"));
        _snapshots.Selected = current;
        await Inspections.RunTask;
        Inspections.BaselineChoices.Count.ShouldBe(2);
        Inspections.Baseline!.Snapshot!.Path.ShouldEndWith("a.dmp", Case.Sensitive);
        // b's workspace ran its growth detector again with a while a was shown (each snapshot keeps its workspace, H13).
        var mine = current.Handle.Descriptor.SnapshotId;
        await WaitUntilAsync(() => _worker.Service.InspectionRequests.Any(r => r.Name == "growing-static-collections" && r.SnapshotId == mine && r.BaselineSnapshotId is not null));
        _worker.Service.InspectionRequests.Last(r => r.Name == "growing-static-collections" && r.SnapshotId == mine).BaselineSnapshotId.ShouldBe(Inspections.Baseline.Snapshot.Descriptor.SnapshotId);

        // A baseline the person chose (None) stays while other snapshots close; a chosen snapshot that closes gives way.
        await _snapshots.OpenPathAsync(Dump("c.dmp"));
        _snapshots.Selected = current;
        Inspections.Baseline!.Snapshot!.Path.ShouldEndWith("a.dmp", Case.Sensitive, "b's workspace kept its default");
        Inspections.Baseline = Inspections.BaselineChoices[0];
        await Inspections.RunTask;
        await _snapshots.CloseCommand.ExecuteAsync(_snapshots.Snapshots.Single(s => s.Handle.Path.EndsWith("c.dmp", StringComparison.Ordinal)));
        Inspections.Baseline.Snapshot.ShouldBeNull("the person's choice stays");
        Inspections.BaselineChoices.Count.ShouldBe(2);
        Inspections.Baseline = Inspections.BaselineChoices.Single(c => c.Snapshot?.Path.EndsWith("a.dmp", StringComparison.Ordinal) == true);
        await Inspections.RunTask;
        await _snapshots.CloseCommand.ExecuteAsync(_snapshots.Snapshots.Single(s => s.Handle.Path.EndsWith("a.dmp", StringComparison.Ordinal)));
        await Inspections.RunTask;
        Inspections.BaselineChoices.ShouldNotContain(c => c.Snapshot != null && c.Snapshot.Path.EndsWith("a.dmp", StringComparison.Ordinal));
        Inspections.Baseline.Snapshot.ShouldBeNull("c.dmp is a later capture, so the default is none");
        _worker.Service.InspectionRequests.Last(r => r.Name == "growing-static-collections").BaselineSnapshotId.ShouldBeNull();
    }

    [Theory]
    [InlineData(42, "App", 42, "App", true)]
    [InlineData(43, "App", 42, "App", false)]
    [InlineData(null, "App", 42, "App", true)]
    [InlineData(null, "Other", null, "App", false)]
    [InlineData(42, null, 42, "App", true)]
    public void An_earlier_capture_of_the_same_process_matches_by_id_else_by_name(int? id, string? name, int? myId, string? myName, bool expected)
    {
        var now = DateTimeOffset.UtcNow;
        InspectionsViewModel.IsEarlierOfSameProcess(Descriptor(id, name, now.AddMinutes(-1)), Descriptor(myId, myName, now)).ShouldBe(expected);
        InspectionsViewModel.IsEarlierOfSameProcess(Descriptor(id, name, now.AddMinutes(1)), Descriptor(myId, myName, now)).ShouldBeFalse("a later capture never");
        InspectionsViewModel.IsEarlierOfSameProcess(Descriptor(id, name, now.AddMinutes(-1)) with { CaptureTimeFromFile = true }, Descriptor(myId, myName, now))
            .ShouldBeFalse("a file's time orders nothing");

        static SnapshotDescriptor Descriptor(int? id, string? name, DateTimeOffset at) =>
            new(Guid.NewGuid(), "x.dmp", SnapshotKindDto.FullDump, SnapshotFeatures.ObjectGraph, name, id, "10.0", at, 1, 1, 1, 1, 1, default, false, null, 0, []);
    }

    [Theory]
    [InlineData("NullSlots", "Null slots")]
    [InlineData("FreePercent", "Free %")]
    [InlineData("PinnedObjects", "Pinned objects")]
    [InlineData("Value", "Value")]
    [InlineData("LOHBytes", "LOH bytes")]
    [InlineData("POHObjects", "POH objects")]
    [InlineData("LOH", "LOH")]
    [InlineData("BytesOnLOH", "Bytes on LOH")]
    public void Column_headers_split_names_into_words(string name, string header)
    {
        ColumnHeaders.Header(name).ShouldBe(header);
    }

    [Theory]
    [InlineData("Share", HeapScope.Contracts.ResultColumnKind.Percent, 92)]
    [InlineData("Size", HeapScope.Contracts.ResultColumnKind.Bytes, 130)]
    [InlineData("Objects", HeapScope.Contracts.ResultColumnKind.Integer, 130)]
    [InlineData("Pinned objects and their bytes", HeapScope.Contracts.ResultColumnKind.Bytes, 234)]
    public void A_generated_number_column_holds_its_header_and_its_numbers(string header, HeapScope.Contracts.ResultColumnKind kind, double width) =>
        ColumnHeaders.NumberWidth(header, kind).ShouldBe(width);

    public void Dispose()
    {
        _snapshots.Dispose();
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!condition())
        {
            DateTime.UtcNow.ShouldBeLessThan(deadline, "condition not met in time");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    private string Dump(string name)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, [1, 2, 3]);
        return path;
    }
}
