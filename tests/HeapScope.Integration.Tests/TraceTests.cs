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

using System.Diagnostics;
using System.Globalization;
using HeapScope.Application.Sessions;
using HeapScope.Capture;
using HeapScope.Integration.Tests.Infrastructure;
using Microsoft.Diagnostics.Tracing;

namespace HeapScope.Integration.Tests;

/// <summary>Sprint 1.5: EventPipe traces of a real process, through the recorder, the service and the CLI.</summary>
[Trait("Category", "Integration")]
[Collection(nameof(LiveRecordingCollection))]
public sealed class TraceTests(RunningApi shared) : IClassFixture<RunningApi>, IDisposable
{
    // Provider ids as EventPipe writes them (Microsoft-DotNETCore-SampleProfiler, Microsoft-Windows-DotNETRuntimeRundown).
    private static readonly Guid s_sampleProfiler = new("3c530d44-97ae-513a-1e6d-783e8f8e03a9");
    private static readonly Guid s_rundown = new("a669021c-c450-4609-a035-5af59af4df18");

    // An event source's id, from its name.
    private static readonly Guid s_systemRuntime = System.Diagnostics.Tracing.EventSource.GetGuid(typeof(SystemRuntimeName));

    private readonly TempFolder _root = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_cpu_trace_of_LeakyApi_is_written_whole_and_readable_with_samples_and_rundown()
    {
        var path = _root.File("cpu.nettrace");

        var recording = TraceRecorder.RecordAsync(shared.Api.ProcessId, path, TraceProfile.Cpu, TimeSpan.FromSeconds(2), Ct);
        await shared.Api.PostWorkAsync(3, Ct);
        var result = await recording;

        result.StoppedEarly.ShouldBeFalse();
        result.Path.ShouldBe(path);
        result.Bytes.ShouldBe(new FileInfo(path).Length);
        Directory.GetFiles(Path.GetDirectoryName(path)!, "*.partial").ShouldBeEmpty("the partial file is renamed when complete");
        var events = Read(path);
        events.GetValueOrDefault(s_sampleProfiler).ShouldBeGreaterThan(0, "CPU samples");
        events.GetValueOrDefault(s_rundown).ShouldBeGreaterThan(0, "the rundown that names methods");
    }

    /// <summary>Sprint 4.3 (ADR-037): the live file grows under its final name, can be read and deleted meanwhile, and ends whole.</summary>
    [Fact]
    public async Task A_live_trace_can_be_read_beside_its_recording_and_ends_whole()
    {
        var path = _root.File("live.nettrace");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var started = new TaskCompletionSource<LiveTraceStart>(TaskCreationOptions.RunContinuationsAsynchronously);
        var recording = TraceRecorder.RecordLiveAsync(shared.Api.ProcessId, path, TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(1), noNames: null, started.SetResult, stop.Token);

        var start = await LiveStart.WaitAsync(started.Task, recording, Ct);
        start.Path.ShouldBe(path);
        start.NamesProblem.ShouldBeNull();
        // Under load a stop may be let go or the names given up; these steps are there whatever the load.
        StepNames(start.Steps).Where(static s => s is "names session asked" or "recording session asked" or "recording session started").ShouldBe(
            ["names session asked", "recording session asked", "recording session started"],
            "each step of the start is timed for the log, in order (sprint 5.1): " + start.Steps);
        var names = Read(start.NamesPath.ShouldNotBeNull());
        names.GetValueOrDefault(s_rundown).ShouldBeGreaterThan(0, "the methods compiled before the recording");
        names.Keys.ShouldNotContain(s_systemRuntime);

        using (var beside = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
            var first = 0L;
            var grown = Stopwatch.StartNew();
            while (beside.Length == 0 || beside.Length == first || grown.Elapsed < TimeSpan.FromSeconds(3))
            {
                DateTime.UtcNow.ShouldBeLessThan(deadline, "the file did not grow beside its recording");
                first = first == 0 ? beside.Length : first;
                await shared.Api.PostWorkAsync(2, Ct);
            }
        }

        await stop.CancelAsync();
        var result = await recording;

        (result.Path, result.Bytes).ShouldBe((path, new FileInfo(path).Length));
        Directory.GetFiles(Path.GetDirectoryName(path)!, "*.partial").ShouldBeEmpty("the names are deleted with the recording's end");
        var events = Read(path);
        events.GetValueOrDefault(s_rundown).ShouldBeGreaterThan(0, "the finished file names its methods by itself");
        events.GetValueOrDefault(s_systemRuntime).ShouldBeGreaterThan(0, "the counter that makes the runtime send what it holds");
    }

    [Fact]
    public async Task A_live_trace_canceled_before_its_session_starts_keeps_nothing()
    {
        var path = _root.File("live-never-started.nettrace");
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await cancel.CancelAsync();

        // Caught here, not by Shouldly: a canceled task's own exception, which carries the steps, is what the caller sees.
        OperationCanceledException? stopped = null;
        try
        {
            await new TraceService().RecordLiveAsync(shared.Api.ProcessId, path, TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(1), noNames: null, _ => Assert.Fail("started"), cancel.Token);
        }
        catch (OperationCanceledException ex)
        {
            stopped = ex;
        }

        stopped.ShouldNotBeNull("a canceled start throws");

        Directory.EnumerateFiles(_root.Path, "live-never-started*").ShouldBeEmpty();
        StepNames(TraceRecorder.StartStepsOf(stopped)).ShouldContain("stopped while starting", "a stopped start says how far it got (sprint 5.1)");
    }

    // Sprint 5.1: a start the target never answers (frozen, as in a debugger) gives up, and its steps say the target was alive.
    [Fact]
    public async Task A_start_the_target_never_answers_gives_up_with_its_steps()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Suspends the process with ntdll (Windows).");
        using var api = await FixtureProcess.StartApiAsync();
        using var process = Process.GetProcessById(api.ProcessId);
        var path = _root.File("never-answered.nettrace");
        CaptureFailedException failure;
        var clock = Stopwatch.StartNew();
        using (ProcessSuspension.Suspend(process))
        {
            failure = await Should.ThrowAsync<CaptureFailedException>(
                () => new TraceService().RecordLiveAsync(api.ProcessId, path, TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(1), noNames: null, _ => Assert.Fail("started"), Ct));
        }

        clock.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(60), "the names' 15 s, then the recording's 30 s");
        failure.Message.ShouldContain("did not answer the start of a recording");
        var steps = TraceRecorder.StartStepsOf(failure);
        StepNames(steps).ShouldBe(["names session asked", "names given up", "recording session asked", "recording session given up"], steps);
        steps.ShouldNotBeNull().ShouldContain("recording session given up (target alive; this process: ");
        Directory.EnumerateFiles(_root.Path, "never-answered*").ShouldBeEmpty();
    }

    [Fact]
    public async Task Canceling_stops_the_trace_early_and_keeps_a_readable_file()
    {
        // A cancel can land before EventPipe has started the session (2026-11-03: under CI load, 1 s was not enough). Then
        // the recording is canceled and nothing is left behind; the test checks that and tries again a little later, until
        // a cancel lands on a running session, which stops it early and keeps a readable file.
        foreach (var after in new[] { 1, 3, 10 })
        {
            var path = _root.File($"canceled-{after}s.nettrace");
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            cancel.CancelAfter(TimeSpan.FromSeconds(after));
            var stopwatch = Stopwatch.StartNew();

            TraceResult result;
            try
            {
                result = await new TraceService().RecordAsync(shared.Api.ProcessId, path, TraceKind.Gc, TimeSpan.FromMinutes(5), cancel.Token);
            }
            catch (OperationCanceledException) when (!Ct.IsCancellationRequested)
            {
                File.Exists(path).ShouldBeFalse("a recording canceled before its session started keeps no file");
                Directory.EnumerateFiles(_root.Path, TraceRecorder.PartialPattern(path)).ShouldBeEmpty();
                continue;
            }

            stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(60));
            result.StoppedEarly.ShouldBeTrue();
            File.Exists(path).ShouldBeTrue();
            Read(path).Values.Sum().ShouldBeGreaterThan(0);
            return;
        }

        Assert.Fail("Every cancel (after 1, 3 and 10 s) landed before the trace session started.");
    }

    [Fact]
    public async Task A_trace_canceled_before_its_session_starts_keeps_nothing()
    {
        var path = _root.File("never-started.nettrace");
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await cancel.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            () => new TraceService().RecordAsync(shared.Api.ProcessId, path, TraceKind.Gc, TimeSpan.FromMinutes(5), cancel.Token));

        File.Exists(path).ShouldBeFalse();
        Directory.EnumerateFiles(_root.Path, TraceRecorder.PartialPattern(path)).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_existing_file_is_refused_and_left_untouched()
    {
        var path = _root.File("exists.nettrace");
        await File.WriteAllTextAsync(path, "keep me", Ct);

        var ex = await Should.ThrowAsync<CaptureFailedException>(
            () => new TraceService().RecordAsync(shared.Api.ProcessId, path, TraceKind.Cpu, TimeSpan.FromSeconds(1), Ct));

        ex.Reason.ShouldBe(CaptureFailure.FileExists);
        (await File.ReadAllTextAsync(path, Ct)).ShouldBe("keep me");
    }

    [Fact]
    public async Task Cli_trace_writes_the_file_and_fails_for_a_missing_process()
    {
        var path = _root.File("cli.nettrace");
        using var cli = ChildProcess.Start(TestPaths.CliExe, "trace", "--pid", shared.Api.ProcessId.ToString(CultureInfo.InvariantCulture), "--duration", "1", "--out", path);
        (await cli.WaitForExitAsync(TimeSpan.FromSeconds(120))).ShouldBeTrue(cli.Output);
        cli.Process.ExitCode.ShouldBe(0, cli.Output);
        cli.Output.ShouldContain("Trace written: " + path);
        cli.Output.ShouldContain("Keep it private");
        File.Exists(path).ShouldBeTrue();

        using var missing = ChildProcess.Start(TestPaths.CliExe, "trace", "--pid", "1", "--duration", "1", "--out", _root.File("none.nettrace"));
        (await missing.WaitForExitAsync(TimeSpan.FromSeconds(60))).ShouldBeTrue(missing.Output);
        missing.Process.ExitCode.ShouldBe(1, missing.Output);
        File.Exists(_root.File("none.nettrace")).ShouldBeFalse();
    }

    public void Dispose() => _root.Dispose();

    /// <summary>Events per provider, read back with TraceEvent (what PerfView uses).</summary>
    private static Dictionary<Guid, int> Read(string path)
    {
        var counts = new Dictionary<Guid, int>();
        using var source = new EventPipeEventSource(path);
        source.AllEvents += e => counts[e.ProviderGuid] = counts.GetValueOrDefault(e.ProviderGuid) + 1;
        source.Process();
        return counts;
    }

    /// <summary>The steps of a live start's log text ("names session asked at 0 ms, ..."), without their times or the situation of a give-up.</summary>
    internal static string[] StepNames(string? steps) =>
        [.. System.Text.RegularExpressions.Regex.Matches(steps ?? string.Empty, @"(?:^|, )(.+?)(?: \([^)]*\))? at [\d,]+ ms").Select(m => m.Groups[1].Value)];

    [System.Diagnostics.Tracing.EventSource(Name = "System.Runtime")]
    private sealed class SystemRuntimeName : System.Diagnostics.Tracing.EventSource;
}
