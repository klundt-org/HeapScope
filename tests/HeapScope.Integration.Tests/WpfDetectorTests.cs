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
using HeapScope.Application.Jobs;
using HeapScope.Application.Snapshots;
using HeapScope.Application.Workers;
using HeapScope.Contracts;
using HeapScope.Integration.Tests.Infrastructure;
using Microsoft.Extensions.Options;

namespace HeapScope.Integration.Tests;

/// <summary>
/// Two LeakyWpf runs for the WPF leak detectors: every leak, and the same work done the way that lets go (clean), each with the
/// same patterns still in use beside it (live look-alikes WPF holds the same way), dumped once ready. Windows only: off Windows
/// nothing is captured and the tests skip.
/// </summary>
public sealed class WpfRuns : IAsyncLifetime
{
    /// <summary>Each leak's count: well above the detectors' thresholds, small enough for a quick run.</summary>
    public const int Count = 300;

    private readonly TempFolder _folder = new();

    public string Leaky => _folder.File("wpf-leaky.dmp");

    public string Clean => _folder.File("wpf-clean.dmp");

    public async ValueTask InitializeAsync()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        await CaptureAsync(Leaky, "--live");
        await CaptureAsync(Clean, "--clean", "--live");
    }

    public ValueTask DisposeAsync()
    {
        _folder.Dispose();
        return ValueTask.CompletedTask;
    }

    private static async Task CaptureAsync(string path, params string[] arguments)
    {
        using var wpf = await FixtureProcess.StartWpfAsync(["--leak", "all", "--count", Count.ToString(System.Globalization.CultureInfo.InvariantCulture), .. arguments]);
        wpf.CaptureDump(path);
    }
}

/// <summary>The WPF fixture and the WPF leak detectors, through the real worker, against the known answers.</summary>
[Trait("Category", "Integration")]
public sealed class WpfDetectorTests : IClassFixture<WpfRuns>, IAsyncDisposable
{
    private const string WindowsOnly = "WPF runs on Windows only; the fixture builds elsewhere but cannot start.";

    private readonly WpfRuns _runs;
    private readonly WorkerHost _host = new(Options.Create(new WorkerHostOptions { WorkerPath = TestPaths.WorkerExe }), new ListLoggerProvider());
    private readonly SnapshotSession _session;

    public WpfDetectorTests(WpfRuns runs)
    {
        _runs = runs;
        _session = TestSessions.Create(_host, new JobTracker(TimeProvider.System));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    // The holders the leaks are kept by, the same in the WPF of .NET 8, 9 and 10.
    private const string BindingRecord = "MS.Internal.Data.ValueChangedEventManager+ValueChangedRecord";
    private const string ViewRecord = "MS.Internal.Data.ViewRecord";
    private const string ChangeTracker = "MS.Internal.ComponentModel.PropertyChangeTracker";

    // The behaviors on the live shell (under the pile-up threshold), and the closures and column helpers on one live element (over
    // it, and still not a leak), as the fixture's WpfLeaks.ShellBehaviors and FanOut make them.
    private const int ShellBehaviors = 5;
    private const int FanOut = 12;

    [Theory]
    [InlineData("binding")]
    [InlineData("collection")]
    [InlineData("dp")]
    [InlineData("xname")]
    [InlineData("pileup")]
    [InlineData("none")]
    public async Task The_fixture_starts_and_is_ready_with_each_leak(string leak)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        using var wpf = await FixtureProcess.StartWpfAsync("--leak", leak, "--count", "10");
        wpf.HasExited.ShouldBeFalse(wpf.Output);
        wpf.Output.ShouldContain($"READY pid={wpf.ProcessId}");
    }

    [Fact]
    public async Task The_fixture_refuses_an_unknown_leak()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var error = await Should.ThrowAsync<InvalidOperationException>(() => FixtureProcess.StartWpfAsync("--leak", "nothing"));
        error.Message.ShouldContain("Unknown leak 'nothing'");
    }

    [Fact]
    public void The_fixture_holds_its_known_leaks_and_look_alikes_and_the_clean_run_only_the_look_alikes()
    {
        // Raw ClrMD, independent of HeapScope: each leaked object is reachable, kept by the holder each detector reads, and the live
        // look-alikes double every holder; the clean run keeps only the look-alikes.
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var live = WpfRuns.Count;
        using (var dump = DumpAnalysis.Open(_runs.Leaky))
        {
            // The WPF of the runtime under test (HEAPSCOPE_FIXTURE_RUNTIME, as CI runs each), not always .NET 10's.
            dump.Runtime.ClrInfo.Version.Major.ShouldBe(TestPaths.FixtureRuntimeMajor);
            var reachable = dump.ReachableFromRoots();
            int Reachable(string type) => dump.Instances(type).Count(o => reachable.Contains(o.Address));
            Reachable("Fixtures.LeakyWpf.PlainCustomer").ShouldBe(WpfRuns.Count + live);
            Reachable("Fixtures.LeakyWpf.OrderLines").ShouldBe(WpfRuns.Count + live);
            Reachable("Fixtures.LeakyWpf.TextWatcher").ShouldBe(WpfRuns.Count + (2 * live), "the live watchers and helpers too");
            Reachable("Fixtures.LeakyWpf.NamedOrderButton").ShouldBe(WpfRuns.Count);
            Reachable("Fixtures.LeakyWpf.ClosedViewModel").ShouldBe(WpfRuns.Count);
            Reachable("Fixtures.LeakyWpf.OpenViewModel").ShouldBe(live);
            Reachable("Fixtures.LeakyWpf.ShellBehavior").ShouldBe(ShellBehaviors);
            Reachable(BindingRecord).ShouldBe(WpfRuns.Count + live);
            Reachable(ViewRecord).ShouldBe(WpfRuns.Count + live);
            Reachable("Fixtures.LeakyWpf.ColumnHelper").ShouldBe(FanOut);
            Reachable(ChangeTracker).ShouldBe(WpfRuns.Count + (2 * live) + 3, "a tracker per watched element, the two shells and the grid included");

            // The known answer's roots: each reaches its item type, thread statics read on the dispatcher's thread.
            foreach (var root in KnownAnswer.Load("Wpf").Roots!)
            {
                var value = root.DeclaringType.StartsWith("Fixtures.", StringComparison.Ordinal) || root.Field == "_propertyMap"
                    ? dump.ReadStatic(root.DeclaringType, root.Field)
                    : dump.ReadThreadStatic(root.DeclaringType, root.Field);
                dump.CountReachable(value, root.ItemType!, followDependentHandles: false).ShouldBeGreaterThanOrEqualTo(WpfRuns.Count, $"{root.DeclaringType}.{root.Field}");
            }
        }

        using (var dump = DumpAnalysis.Open(_runs.Clean))
        {
            var reachable = dump.ReachableFromRoots();
            int Reachable(string type) => dump.Instances(type).Count(o => reachable.Contains(o.Address));
            Reachable("Fixtures.LeakyWpf.NotifyingCustomer").ShouldBe(0);
            Reachable("Fixtures.LeakyWpf.TextWatcher").ShouldBe(2 * live);
            Reachable("Fixtures.LeakyWpf.NamedOrderButton").ShouldBe(0);
            Reachable("Fixtures.LeakyWpf.ClosedViewModel").ShouldBe(0);
            Reachable("Fixtures.LeakyWpf.OpenViewModel").ShouldBe(live);
            Reachable(BindingRecord).ShouldBe(live);
            Reachable(ViewRecord).ShouldBe(live);
            Reachable(ChangeTracker).ShouldBe((2 * live) + 2, "the live shell's and the grid's trackers too");
        }
    }

    [Fact]
    public async Task Acceptance_each_wpf_leak_is_detected_with_its_known_answer()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var leaky = await _session.StartOpen(_runs.Leaky).Result;
        var listed = await _session.ListInspectionsAsync(leaky, Ct);
        listed.Where(i => i.Name.StartsWith("wpf-", StringComparison.Ordinal)).ShouldAllBe(i => i.NotApplicable == null && i.Unavailable == null);

        var misses = new List<string>();
        var detections = KnownAnswer.Load("Wpf").Detections!;
        foreach (var detection in detections)
        {
            var rows = await RowsAsync(leaky, detection.Detector);
            var row = rows.FirstOrDefault(r => r["Type"] == detection.Key);
            var expected = (long)(detection.PerItem * WpfRuns.Count);
            if (row is null)
            {
                misses.Add($"{detection.Detector} has no row {detection.Key} (rows: {string.Join(", ", rows.Select(r => r["Type"]))})");
            }
            else if (long.Parse(row["Objects"]!, CultureInfo.InvariantCulture) != expected)
            {
                misses.Add($"{detection.Detector} counts {row["Objects"]} for {detection.Key}, expected {expected}");
            }

            // One row per leak: nothing else of the process is reported, the live look-alikes included.
            if (rows.Count != detections.Count(d => d.Detector == detection.Detector))
            {
                misses.Add($"{detection.Detector} has {rows.Count} rows: {string.Join(", ", rows.Select(r => r["Type"] + " " + r["Objects"]))}");
            }
        }

        misses.ShouldBeEmpty();
    }

    [Fact]
    public async Task Acceptance_no_wpf_detector_fires_on_the_clean_run()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var clean = await _session.StartOpen(_runs.Clean).Result;
        var fired = new List<string>();
        foreach (var detector in (await _session.ListInspectionsAsync(clean, Ct)).Where(i => i.Name.StartsWith("wpf-", StringComparison.Ordinal)))
        {
            detector.NotApplicable.ShouldBeNull(detector.Name);
            fired.AddRange((await RowsAsync(clean, detector.Name)).Select(r => $"{detector.Name}: {string.Join(" | ", r.Values)}"));
        }

        fired.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_wpf_detector_row_opens_exactly_the_objects_it_counted()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        var leaky = await _session.StartOpen(_runs.Leaky).Result;
        await RowsAsync(leaky, "wpf-binding-leaks");

        var set = await _session.QueryInstancesAsync(leaky, new InstancesQuery(string.Empty, null, Set: new ObjectSetQuery(ObjectSetSpec.OfInspectionRow("wpf-binding-leaks", 0))), null, Ct);

        (set.Result.TotalObjects, set.Result.MatchedTypes).ShouldBe((WpfRuns.Count, 1));
    }

    [Fact]
    public async Task Cli_inspect_names_the_wpf_leaks()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), WindowsOnly);
        using var cli = ChildProcess.Start(TestPaths.CliExe, "inspect", _runs.Leaky);
        (await cli.WaitForExitAsync(TimeSpan.FromSeconds(300))).ShouldBeTrue(cli.Output);
        cli.Process.ExitCode.ShouldBe(0, cli.Output);
        cli.Output.ShouldContain("wpf-binding-leaks");
        cli.Output.ShouldNotContain("does not apply");

        using var one = ChildProcess.Start(TestPaths.CliExe, "inspect", _runs.Leaky, "wpf-collection-binding-leaks", "--format", "json");
        (await one.WaitForExitAsync(TimeSpan.FromSeconds(300))).ShouldBeTrue(one.Output);
        one.Process.ExitCode.ShouldBe(0, one.Output);
        one.Output.ShouldContain("\"Fixtures.LeakyWpf.OrderLines\"");
    }

    private async Task<List<Dictionary<string, string?>>> RowsAsync(SnapshotHandle snapshot, string detector)
    {
        var run = await _session.RunInspectionAsync(snapshot, detector, null, Ct);
        var rows = await RetainedSizesTests.AllRowsAsync(run.Rows);
        await run.Rows.ReleaseAsync(Ct);
        return rows;
    }
}
