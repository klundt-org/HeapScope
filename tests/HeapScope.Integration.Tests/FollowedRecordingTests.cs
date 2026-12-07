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

using HeapScope.Application.Allocations;
using HeapScope.Application.Jobs;
using HeapScope.Application.Sessions;
using HeapScope.Application.Workers;
using HeapScope.Capture;
using HeapScope.Contracts;
using HeapScope.Integration.Tests.Infrastructure;
using Microsoft.Extensions.Options;

namespace HeapScope.Integration.Tests;

/// <summary>A live recording followed by the real worker (ADR-037): it waits for a recording's start, so it runs alone.</summary>
[Trait("Category", "Integration")]
[Collection(nameof(LiveRecordingCollection))]
public sealed class FollowedRecordingTests : IAsyncDisposable
{
    private readonly TempFolder _scratch = new();
    private readonly WorkerHost _host = new(Options.Create(new WorkerHostOptions { WorkerPath = TestPaths.WorkerExe }), new ListLoggerProvider());
    private readonly AllocationSession _session;

    public FollowedRecordingTests()
    {
        // Never the user's session folders (tests must not write there).
        _session = new AllocationSession(_host, new JobTracker(TimeProvider.System), new TraceService(), new SessionLibrary(_scratch.File("sessions")));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Sprint 4.3 (ADR-037): the worker follows a recording, answers for it, follows it again after a restart, and ends with it.</summary>
    [Fact]
    public async Task A_recording_is_followed_while_it_goes_on_across_a_worker_restart_to_its_end()
    {
        using var api = await FixtureProcess.StartApiAsync();
        await api.PostWorkAsync(1, Ct);
        var path = _scratch.File("followed.nettrace");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var started = new TaskCompletionSource<LiveTraceStart>(TaskCreationOptions.RunContinuationsAsynchronously);
        var recording = new TraceService().RecordLiveAsync(api.ProcessId, path, TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(1), noNames: null, started.SetResult, stop.Token);
        var start = await LiveStart.WaitAsync(started.Task, recording, Ct);
        var live = await _session.OpenLiveAsync(path, start.NamesPath, Ct);
        _session.Traces.ShouldNotContain(live, "it is the Live page's own");

        var first = await FollowAsync(live, s => s.Samples > 20);
        (first.ProcessId, first.HasStacks, first.Completed, first.Problem).ShouldBe((api.ProcessId, true, false, null));
        first.DelaySeconds.ShouldNotBeNull();
        var types = await _session.QueryTypesAsync(live, AllocationScope.All, Ct);
        types.Result.Samples.ShouldBeGreaterThan(20);
        var stacks = await _session.QueryStacksAsync(live, AllocationScope.All, 20, Ct);
        stacks.Stacks.SelectMany(s => s.Frames).ShouldContain(f => f.Contains("Leak.Grow", StringComparison.Ordinal), "named by the rundown before the recording");
        (await _session.QueryTimelineAsync(live, 1, Ct)).Buckets.Sum(b => b.Samples).ShouldBeGreaterThan(20);

        // The worker is gone: the next question follows the file again, from its start.
        using (var worker = System.Diagnostics.Process.GetProcessById((await _host.InvokeAsync((service, ct) => service.GetInfoAsync(WorkerProtocol.Version, ct), Ct)).ProcessId))
        {
            worker.Kill();
            await worker.WaitForExitAsync(Ct);
        }

        var again = await FollowAsync(live, s => s.Samples >= first.Samples);
        again.StartUtc.ShouldBe(first.StartUtc, "the same recording");

        await stop.CancelAsync();
        var written = await recording;
        await _session.EndLiveAsync(live, Ct);
        var last = await FollowAsync(live, s => s.Completed, work: false);
        last.Problem.ShouldBeNull();
        var finished = await _session.StartOpen(written.Path).Result;
        (last.Samples, last.SampledBytes, last.LostEvents).ShouldBe((finished.Descriptor.Samples, finished.Descriptor.SampledBytes, finished.Descriptor.LostEvents));

        await _session.CloseLiveAsync(live, Ct);
        await Should.ThrowAsync<WorkerOperationException>(() => _session.QueryLiveAsync(live, Ct));

        async Task<LiveTraceDto> FollowAsync(TraceHandle handle, Func<LiveTraceDto, bool> until, bool work = true)
        {
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
            while (true)
            {
                LiveTraceDto? state = null;
                try
                {
                    state = await _session.QueryLiveAsync(handle, Ct);
                    if (until(state))
                    {
                        return state;
                    }
                }
                catch (WorkerCrashedException)
                {
                    // The killed worker's connection was still being used: the next question starts another.
                }

                DateTime.UtcNow.ShouldBeLessThan(deadline, $"the live trace stayed at {state}");
                if (work)
                {
                    await api.PostWorkAsync(5, Ct);
                }

                await Task.Delay(100, Ct);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        _scratch.Dispose();
    }
}
