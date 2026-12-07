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
using HeapScope.Application.Jobs;
using HeapScope.Application.Monitoring;
using HeapScope.Application.Sessions;
using HeapScope.Capture;
using HeapScope.Integration.Tests.Infrastructure;
using Microsoft.Extensions.Logging;

namespace HeapScope.Integration.Tests;

/// <summary>
/// Sprint 5.1: the live recording's start on a busy machine, the churn test's steps repeated beside a CPU load. It runs only when
/// <c>HEAPSCOPE_LOAD_REPRO</c> is set: "runs[,busy units per processor[,processors[,threads|processes]]]", for example "10,4,2,threads".
/// With processors given, the test process, and so the processes it starts, runs on that many processors only (Windows), as on a
/// small CI runner; its own runtime still sees every processor unless <c>DOTNET_PROCESSOR_COUNT</c> was set before it started (the
/// report says what it saw). The load is busy threads inside the test process (<c>threads</c>, as CI's tests beside each other) or
/// busy processes outside it (<c>processes</c>, the default, as other jobs on the machine). Each run starts the churn sample, a monitoring run that records allocations (every other one also asks for a gcdump while the start is under way),
/// then two gcdumps 5 s apart and the CLI's <c>diff --allocated</c> between them, as the churn test does. It reports, per run, how
/// long the recording took to start and each step of its start, the first counter sample, the early gcdump and the diff; it fails
/// when any recording did not start. The report goes to the test's output and to <c>artifacts/load-repro/</c>.
/// </summary>
[Trait("Category", "Integration")]
[Collection(nameof(LiveRecordingCollection))]
public sealed class LoadedStartTests : IDisposable
{
    private readonly TempFolder _root = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_live_recording_starts_beside_a_cpu_load()
    {
        var setting = Environment.GetEnvironmentVariable("HEAPSCOPE_LOAD_REPRO");
        Assert.SkipWhen(string.IsNullOrEmpty(setting), "Runs on request: set HEAPSCOPE_LOAD_REPRO to \"runs[,busy units per processor[,processors[,threads|processes]]]\".");
        var parts = setting!.Split(',');
        var iterations = int.Parse(parts[0], CultureInfo.InvariantCulture);
        var perProcessor = parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : 2;
        var processors = parts.Length > 2 ? int.Parse(parts[2], CultureInfo.InvariantCulture) : Environment.ProcessorCount;
        var inside = parts.Length > 3 && parts[3].Trim() switch
        {
            "threads" => true,
            "processes" => false,
            var other => throw new ArgumentException($"HEAPSCOPE_LOAD_REPRO: the load is \"threads\" or \"processes\", not \"{other}\"."),
        };
        using var self = Process.GetCurrentProcess();
        var affinity = OperatingSystem.IsWindows() ? self.ProcessorAffinity : 0;
        if (OperatingSystem.IsWindows() && processors < Environment.ProcessorCount)
        {
            // Processes started from here keep this mask, the sample and the CLI among them.
            self.ProcessorAffinity = (1 << processors) - 1;
        }

        var report = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture, $"Load reproduction {DateTime.Now:yyyy-MM-dd HH:mm}: {iterations} runs, {perProcessor} busy {(inside ? "threads in the test process" : "processes")} per processor on {(OperatingSystem.IsWindows() ? processors.ToString(CultureInfo.InvariantCulture) : "all (not pinned: Windows only)")} of the machine's processors; the test process's runtime sees {Environment.ProcessorCount}"),
        };
        var failed = 0;
        try
        {
            using var load = new CpuLoad(perProcessor * processors, inside);
            for (var i = 1; i <= iterations; i++)
            {
                var line = await RunOnceAsync(i, early: i % 2 == 0);
                failed += line.StartsWith("FAILED", StringComparison.Ordinal) ? 1 : 0;
                report.Add(string.Create(CultureInfo.InvariantCulture, $"{i}: {line}"));
                TestContext.Current.TestOutputHelper?.WriteLine(report[^1]);
            }
        }
        finally
        {
            if (OperatingSystem.IsWindows())
            {
                self.ProcessorAffinity = affinity;
            }
        }

        report.Add(string.Create(CultureInfo.InvariantCulture, $"{failed} of {iterations} recordings did not start"));
        var folder = Path.Combine(TestPaths.RepoRoot, "artifacts", "load-repro");
        Directory.CreateDirectory(folder);
        await File.WriteAllLinesAsync(Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"load-repro-{DateTime.Now:yyyyMMdd-HHmmss}.txt")), report, Ct);
        TestContext.Current.TestOutputHelper?.WriteLine(report[^1]);
        failed.ShouldBe(0, string.Join(Environment.NewLine, report));
    }

    public void Dispose() => _root.Dispose();

    /// <summary>One churn run; its line of the report ("FAILED ..." when the recording did not start).</summary>
    private async Task<string> RunOnceAsync(int index, bool early)
    {
        using var sample = await FixtureProcess.StartSampleAsync("--scenarios", "Churn");
        using var logs = new ListLoggerProvider();
        var library = new SessionLibrary(_root.File(string.Create(CultureInfo.InvariantCulture, $"run{index}")));
        var capture = new CaptureService(new ProcessDiscovery(), new DumpCapturer(), library, new JobTracker(TimeProvider.System));
        var recording = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sampled = new TaskCompletionSource<TimeSpan>(TaskCreationOptions.RunContinuationsAsynchronously);
        var since = Stopwatch.StartNew();
        var dumps = new List<string>();
        string? earlyDump = null;
        string started;
        await using (var run = new MonitorService(capture, logger: new Logger<MonitorService>(logs)).Start(
            sample.ProcessId,
            new MonitorOptions(TimeSpan.FromSeconds(1), MonitorRules.None, RecordAllocations: true),
            r =>
            {
                r.TraceStarted += (_, _) => recording.TrySetResult();
                r.TraceStopped += (_, why) => stopped.TrySetResult(why);
                r.SampleReceived += (_, _) => sampled.TrySetResult(since.Elapsed);
            }))
        {
            if (early)
            {
                // Asked while the start is under way: a capture that waits behind a rundown shows here.
                await Task.Delay(TimeSpan.FromSeconds(1), Ct);
                var asked = since.Elapsed;
                try
                {
                    await capture.StartCapture(sample.ProcessId, kind: HeapScope.Contracts.SnapshotKindDto.GcDump).Result;
                    earlyDump = string.Create(CultureInfo.InvariantCulture, $"early gcdump {(since.Elapsed - asked).TotalSeconds:N1} s");
                }
                catch (Exception ex) when (ex is CaptureFailedException or InvalidOperationException)
                {
                    earlyDump = "early gcdump failed: " + ex.Message;
                }
            }

            var first = await Task.WhenAny(recording.Task, stopped.Task, run.Completion, Task.Delay(TimeSpan.FromSeconds(120), Ct));
            started = string.Create(CultureInfo.InvariantCulture, $"{since.Elapsed.TotalSeconds:N1} s");
            if (first != recording.Task)
            {
                run.Stop();
                await run.Completion.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                var why = stopped.Task.IsCompleted ? await stopped.Task : "no start, no stop";
                return string.Create(CultureInfo.InvariantCulture, $"FAILED after {started}: {why}; {Steps(logs)}");
            }

            dumps.Add((await capture.StartCapture(sample.ProcessId, kind: HeapScope.Contracts.SnapshotKindDto.GcDump).Result).Path);
            await Task.Delay(TimeSpan.FromSeconds(5), Ct);
            dumps.Add((await capture.StartCapture(sample.ProcessId, kind: HeapScope.Contracts.SnapshotKindDto.GcDump).Result).Path);
            run.Stop();
            await run.Completion;
        }

        var diff = Stopwatch.StartNew();
        using var child = ChildProcess.Start(TestPaths.CliExe, "diff", dumps[0], dumps[1], "--allocated", "--filter", "HeapScope.Sample", "--sort", "allocated", "--top", "1", "--format", "json");
        var ended = await child.WaitForExitAsync(TimeSpan.FromMinutes(5));
        var firstSample = sampled.Task.IsCompletedSuccessfully ? await sampled.Task : (TimeSpan?)null;
        var sampledAt = firstSample is { } at ? string.Create(CultureInfo.InvariantCulture, $"{at.TotalSeconds:N1} s") : "none";
        var failure = ended && child.Process.ExitCode != 0 ? " (" + child.Output.Trim().Replace(Environment.NewLine, " ", StringComparison.Ordinal)[^Math.Min(400, child.Output.Trim().Length)..] + ")" : string.Empty;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"started after {started}; first counter sample {sampledAt}; {earlyDump ?? "no early gcdump"}; diff {(ended ? $"{diff.Elapsed.TotalSeconds:N1} s, exit {child.Process.ExitCode}{failure}" : "over 5 min")}; {Steps(logs)}");
    }

    /// <summary>What the run logged about its recording's start: its steps, whether it started or gave up.</summary>
    private static string Steps(ListLoggerProvider logs) =>
        logs.Records.Select(r => r.Message).LastOrDefault(m => m.Contains("its start: ", StringComparison.Ordinal) || m.Contains("start took these steps: ", StringComparison.Ordinal)) is { } line
            ? line[(line.IndexOf("its start: ", StringComparison.Ordinal) is var at and >= 0 ? at : line.IndexOf("start took these steps: ", StringComparison.Ordinal))..]
            : "no steps logged";

    /// <summary>
    /// Keeps the processors busy until disposed: threads inside the test process, so HeapScope's side of a start competes with
    /// them as with CI's tests beside it, or processes of their own outside it, so only the machine is busy. Processes started after
    /// the test process's processor mask is set keep it, and each ends by itself once the test process is gone (a run that was
    /// stopped or crashed leaves none behind).
    /// </summary>
    private sealed class CpuLoad : IDisposable
    {
        private readonly List<Process> _processes = [];
        private readonly List<Thread> _threads = [];
        private volatile bool _stop;

        public CpuLoad(int units, bool inside)
        {
            try
            {
                for (var i = 0; i < units; i++)
                {
                    if (inside)
                    {
                        var thread = new Thread(Spin) { IsBackground = true, Name = "Load reproduction spin" };
                        thread.Start();
                        _threads.Add(thread);
                    }
                    else
                    {
                        _processes.Add(Process.Start(SpinOutside(Environment.ProcessId))!);
                    }
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            _stop = true;
            foreach (var thread in _threads)
            {
                thread.Join(TimeSpan.FromSeconds(10));
            }

            foreach (var process in _processes)
            {
                try
                {
                    process.Kill();
                    process.WaitForExit(10_000);
                }
                catch (Exception ex)
                {
                    // Cleanup only: one that cannot be killed (it is exiting, or exited) must not keep the others running.
                    TestContext.Current.TestOutputHelper?.WriteLine($"A load process was not killed: {ex.Message}");
                }

                process.Dispose();
            }
        }

        private static ProcessStartInfo SpinOutside(int parent)
        {
            // Busy, and checking now and then that the test process is still there.
            var start = OperatingSystem.IsWindows()
                ? new ProcessStartInfo("powershell", ["-NoProfile", "-NonInteractive", "-Command", string.Create(CultureInfo.InvariantCulture, $"$i = 0; while ($true) {{ if ((++$i % 200000) -eq 0 -and -not (Get-Process -Id {parent} -ErrorAction SilentlyContinue)) {{ break }} }}")])
                : new ProcessStartInfo("sh", ["-c", string.Create(CultureInfo.InvariantCulture, $"while kill -0 {parent} 2>/dev/null; do :; done")]);
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            return start;
        }

        private void Spin()
        {
            while (!_stop)
            {
            }
        }
    }
}
