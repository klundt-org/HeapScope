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
/// <c>HEAPSCOPE_LOAD_REPRO</c> is set: "iterations[,busy threads per processor]", for example "10,2". Each run starts the
/// churn sample, a monitoring run that records allocations (every other one also asks for a gcdump while the start is under way),
/// then two gcdumps 5 s apart and the CLI's <c>diff --allocated</c> between them, as the churn test does. It reports, per run, how
/// long the recording took to start and each step of its start, the first counter sample, the early gcdump and the diff; it fails
/// when any recording did not start. The report goes to the test's output and to <c>artifacts/load-repro/</c>.
/// </summary>
[Trait("Category", "Integration")]
public sealed class LoadedStartTests : IDisposable
{
    private readonly TempFolder _root = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_live_recording_starts_beside_a_cpu_load()
    {
        var setting = Environment.GetEnvironmentVariable("HEAPSCOPE_LOAD_REPRO");
        Assert.SkipWhen(string.IsNullOrEmpty(setting), "Runs on request: set HEAPSCOPE_LOAD_REPRO to \"iterations[,busy threads per processor]\".");
        var parts = setting!.Split(',');
        var iterations = int.Parse(parts[0], CultureInfo.InvariantCulture);
        var perProcessor = parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : 2;

        var report = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture, $"Load reproduction {DateTime.Now:yyyy-MM-dd HH:mm}: {iterations} runs, {perProcessor} busy threads per processor ({Environment.ProcessorCount} processors)"),
        };
        var failed = 0;
        using (var load = new CpuLoad(perProcessor * Environment.ProcessorCount))
        {
            for (var i = 1; i <= iterations; i++)
            {
                var line = await RunOnceAsync(i, early: i % 2 == 0);
                failed += line.StartsWith("FAILED", StringComparison.Ordinal) ? 1 : 0;
                report.Add(string.Create(CultureInfo.InvariantCulture, $"{i}: {line}"));
                TestContext.Current.TestOutputHelper?.WriteLine(report[^1]);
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
        return string.Create(
            CultureInfo.InvariantCulture,
            $"started after {started}; first counter sample {sampledAt}; {earlyDump ?? "no early gcdump"}; diff {(ended ? $"{diff.Elapsed.TotalSeconds:N1} s, exit {child.Process.ExitCode}" : "over 5 min")}; {Steps(logs)}");
    }

    /// <summary>What the run logged about its recording's start: its steps, whether it started or gave up.</summary>
    private static string Steps(ListLoggerProvider logs) =>
        logs.Records.Select(r => r.Message).LastOrDefault(m => m.Contains("its start: ", StringComparison.Ordinal) || m.Contains("start took these steps: ", StringComparison.Ordinal)) is { } line
            ? line[(line.IndexOf("its start: ", StringComparison.Ordinal) is var at and >= 0 ? at : line.IndexOf("start took these steps: ", StringComparison.Ordinal))..]
            : "no steps logged";

    /// <summary>Threads that keep the processors busy until disposed, as parallel test processes do in CI.</summary>
    private sealed class CpuLoad : IDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private readonly List<Thread> _threads = [];

        public CpuLoad(int threads)
        {
            for (var i = 0; i < threads; i++)
            {
                var thread = new Thread(() =>
                {
                    var x = 0UL;
                    while (!_stop.IsCancellationRequested)
                    {
                        x = (x * 6364136223846793005UL) + 1442695040888963407UL;
                    }

                    GC.KeepAlive(x);
                })
                { IsBackground = true, Name = "load" };
                thread.Start();
                _threads.Add(thread);
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
            foreach (var thread in _threads)
            {
                thread.Join();
            }

            _stop.Dispose();
        }
    }
}
