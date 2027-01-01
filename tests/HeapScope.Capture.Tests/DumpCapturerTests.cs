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

using Microsoft.Diagnostics.NETCore.Client;

namespace HeapScope.Capture.Tests;

/// <summary>Capture preflight, failure handling and cancellation with fake elevation, disk and writer (sprint 1.1).</summary>
public sealed class DumpCapturerTests : IDisposable
{
    private const long Gb = 1024L * 1024 * 1024;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "HeapScopeTests", Guid.NewGuid().ToString("N"));
    private readonly FakeElevation _elevation = new();
    private readonly FakeDisk _disk = new() { Available = 100 * Gb };
    private readonly FakeWriter _writer = new();
    private long _estimate = 100L * 1024 * 1024;

    public DumpCapturerTests() => Directory.CreateDirectory(_folder);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DumpCapturer Capturer => new(_elevation, _disk, _writer, _ => _estimate);

    // Review M9: capture runs on Windows, Linux and macOS (ADR-025); elsewhere it refuses first, so these tests skip there.
    private static void CaptureSupported() =>
        Assert.SkipUnless(CapturePlatform.IsSupported, "Capture runs on Windows, Linux and macOS (ADR-025): elsewhere it refuses before the writer is called.");

    [Fact]
    public async Task An_elevated_target_from_an_unelevated_HeapScope_asks_to_run_as_administrator()
    {
        CaptureSupported();
        var ex = await Should.ThrowAsync<ElevationRequiredException>(() => Capturer.CaptureAsync(Process(ElevationState.Elevated), Dump(), null, Ct));

        ex.Message.ShouldContain(OperatingSystem.IsMacOS() ? "Run HeapScope as that user and" : OperatingSystem.IsLinux() ? "Run HeapScope as that user, or as root (sudo)" : "Run HeapScope as administrator");
        ex.Message.ShouldContain("pid 4242");
        _writer.Calls.ShouldBe(0, "refused before the runtime is asked");
    }

    [Fact]
    public async Task An_elevated_HeapScope_may_capture_an_elevated_target()
    {
        CaptureSupported();
        _elevation.Current = true;

        await Capturer.CaptureAsync(Process(ElevationState.Elevated), Dump(), null, Ct);

        _writer.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task Too_little_disk_space_is_refused_before_capture_with_both_numbers_and_the_reserve()
    {
        CaptureSupported();
        _estimate = 4 * Gb;
        _disk.Available = 4 * Gb + (DumpCapturer.ReserveFor(4 * Gb) / 2);

        var ex = await Should.ThrowAsync<InsufficientDiskSpaceException>(() => Capturer.CaptureAsync(Process(), Dump(), null, Ct));

        ex.NeededBytes.ShouldBe(4 * Gb);
        // The system's 1 GB and the caches the dump will need, 0.9 of it (peer review 4.5 M11, sprint 4.7).
        ex.Message.ShouldContain("keeps 4.6 GB free for its index caches and the system");
        _writer.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task Unknown_free_space_does_not_block_the_capture()
    {
        CaptureSupported();
        _disk.Available = null;

        await Capturer.CaptureAsync(Process(), Dump(), null, Ct);

        _writer.Calls.ShouldBe(1);
    }

    [Fact]
    public void The_fallback_estimate_covers_images_and_errs_high()
    {
        DumpSizeEstimator.FromPrivateBytes(100L * 1024 * 1024).ShouldBeGreaterThan(450L * 1024 * 1024, "images and mapped files are not in private bytes");
        DumpSizeEstimator.FromPrivateBytes(null).ShouldBe(DumpSizeEstimator.FallbackImageBytes + DumpSizeEstimator.StreamBytes);
    }

    [Fact]
    public void The_measured_estimate_of_this_process_is_its_committed_readable_memory()
    {
        CaptureSupported();
        var self = new DotNetProcess(Environment.ProcessId, "self", null, null, ElevationState.NotElevated, null, null, null);
        using var current = System.Diagnostics.Process.GetCurrentProcess();

        var committed = DumpSizeEstimator.CommittedReadableBytes(Environment.ProcessId);

        committed.ShouldNotBeNull();
        committed.Value.ShouldBeGreaterThan(current.PrivateMemorySize64 / 2);
        // The process grows between the two walks, so allow some drift.
        var expected = DumpSizeEstimator.Choose(committed, null, CapturePlatform.ProcessFacts().WalkMayEndEarly, CapturePlatform.ProcessFacts().UncountedBytes).Bytes;
        Math.Abs(DumpSizeEstimator.Estimate(self).Bytes - expected).ShouldBeLessThan(64L * 1024 * 1024);
    }

    [Fact]
    public async Task The_dump_is_written_to_a_partial_name_and_renamed_on_success()
    {
        CaptureSupported();
        var dump = Dump();

        await Capturer.CaptureAsync(Process(), dump, null, Ct);

        _writer.LastPath.ShouldBe(dump + DumpCapturer.PartialSuffix);
        File.Exists(dump).ShouldBeTrue();
        File.Exists(dump + DumpCapturer.PartialSuffix).ShouldBeFalse();
    }

    /// <summary>Sprint 4.4: the heap is as of the dump's last write, in the target's pause; a file that says less gives the answer's time.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_heap_s_time_is_the_dump_s_last_write(bool ownTime)
    {
        CaptureSupported();
        DateTime written = default;
        _writer.Behavior = async path =>
        {
            // File times can be a few milliseconds coarse (Linux).
            await Task.Delay(50, Ct);
            await File.WriteAllTextAsync(path, "MDMP", Ct);
            if (!ownTime)
            {
                File.SetLastWriteTimeUtc(path, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            }

            written = File.GetLastWriteTimeUtc(path);
            await Task.Delay(50, Ct);
        };
        var started = DateTimeOffset.UtcNow;

        var heap = await Capturer.CaptureAsync(Process(), Dump(), null, Ct);

        if (ownTime)
        {
            (heap.Utc.UtcDateTime, heap.Source).ShouldBe((written, "the dump's last write"));
        }
        else
        {
            heap.Utc.ShouldBeGreaterThanOrEqualTo(started);
            heap.Source.ShouldStartWith("the runtime's answer");
        }
    }

    [Fact]
    public async Task Canceling_waits_for_the_runtime_then_removes_the_whole_dump()
    {
        CaptureSupported();
        using var cancellation = new CancellationTokenSource();
        var phases = new List<string>();
        _writer.Behavior = async path =>
        {
            // The runtime keeps writing after the cancel; the capturer must not abandon it.
            await cancellation.CancelAsync();
            await Task.Delay(100, Ct);
            await File.WriteAllTextAsync(path, "complete dump", Ct);
        };
        var dump = Dump();

        await Should.ThrowAsync<OperationCanceledException>(() => Capturer.CaptureAsync(Process(), dump, new SyncProgress(p => phases.Add(p.Phase)), cancellation.Token));

        File.Exists(dump).ShouldBeFalse();
        File.Exists(dump + DumpCapturer.PartialSuffix).ShouldBeFalse("the finished file is deleted once the runtime released it");
        phases.ShouldContain("Canceling");
    }

    [Fact]
    public async Task Writing_reports_that_the_target_is_paused()
    {
        CaptureSupported();
        var messages = new List<string?>();

        await Capturer.CaptureAsync(Process(), Dump(), new SyncProgress(p => messages.Add(p.Message)), Ct);

        messages.ShouldContain(m => m != null && m.Contains("is paused", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Access_denied_from_the_runtime_becomes_the_administrator_message()
    {
        CaptureSupported();
        _writer.Behavior = _ => throw new UnauthorizedAccessException("Access is denied.");

        var ex = await Should.ThrowAsync<ElevationRequiredException>(() => Capturer.CaptureAsync(Process(ElevationState.Unknown), Dump(), null, Ct));

        ex.Message.ShouldContain(OperatingSystem.IsMacOS() ? "Run HeapScope as that user" : OperatingSystem.IsLinux() ? "or as root (sudo)" : "administrator");
    }

    [Fact]
    public async Task A_runtime_error_explains_that_the_target_writes_the_dump_under_its_own_account()
    {
        CaptureSupported();
        _writer.Behavior = _ => throw new ServerErrorException("Writing dump failed (HRESULT: 0x80070005)");

        var ex = await Should.ThrowAsync<DumpWriteFailedException>(() => Capturer.CaptureAsync(Process(), Dump(), null, Ct));

        ex.Message.ShouldContain("cannot write to");
        ex.Message.ShouldContain("--out");
    }

    [Fact]
    public async Task A_full_disk_during_the_write_is_named()
    {
        CaptureSupported();
        _writer.Behavior = _ => throw new ServerErrorException("Writing dump failed (HRESULT: 0x80070070)");

        var ex = await Should.ThrowAsync<DumpWriteFailedException>(() => Capturer.CaptureAsync(Process(), Dump(), null, Ct));

        ex.Message.ShouldContain("the disk is full");
    }

    [Fact]
    public async Task An_exited_target_gives_a_plain_message()
    {
        Assert.SkipUnless(CapturePlatform.IsSupported, "Capture runs on Windows, Linux and macOS (ADR-025): elsewhere it refuses before the writer is called.");
        _writer.Behavior = _ => throw new ServerNotAvailableException("gone");

        var ex = await Should.ThrowAsync<TargetUnavailableException>(() => Capturer.CaptureAsync(Process(), Dump(), null, Ct));

        ex.Message.ShouldContain("may have exited");
        (ex.Evidence is null).ShouldBe(!HeapScope.Core.HostSystems.RightsGoByUser(HeapScope.Core.HostSystems.Current), "the log keeps what the system says of it, the message does not guess");
    }

    [Fact]
    public async Task An_existing_file_is_never_overwritten()
    {
        CaptureSupported();
        var dump = Dump();
        await File.WriteAllTextAsync(dump, "keep", Ct);

        await Should.ThrowAsync<DumpFileExistsException>(() => Capturer.CaptureAsync(Process(), dump, null, Ct));

        (await File.ReadAllTextAsync(dump, Ct)).ShouldBe("keep");
        _writer.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task A_root_path_is_refused_with_a_message()
    {
        CaptureSupported();
        await Should.ThrowAsync<ArgumentException>(() => Capturer.CaptureAsync(Process(), Path.GetPathRoot(_folder)!, null, Ct));
    }

    [Fact]
    public void The_real_probe_answers_for_this_process()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The Windows probe asks the Windows kernel.");
        WindowsElevationProbe.Instance.GetState(Environment.ProcessId)
            .ShouldBe(WindowsElevationProbe.Instance.IsCurrentProcessElevated ? ElevationState.Elevated : ElevationState.NotElevated);
    }

    [Fact]
    public void Volume_free_space_is_read_for_local_and_missing_folders()
    {
        VolumeDiskSpace.Instance.AvailableBytes(_folder).ShouldNotBeNull().ShouldBeGreaterThan(0);
        VolumeDiskSpace.Instance.AvailableBytes(Path.Combine(_folder, "does", "not", "exist")).ShouldBeNull();
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public async Task Memory_refused_by_chance_is_asked_for_once_more_and_never_blamed_on_the_folder(int refusals, bool written)
    {
        CaptureSupported();
        var path = Dump();
        _writer.Behavior = partial => _writer.Calls <= refusals
            ? throw new DiagnosticsClientException("open(/proc/4242/mem) FAILED Permission denied (13)")
            : File.WriteAllTextAsync(partial, "MDMP", Ct);
        var capturer = new DumpCapturer(_elevation, _disk, _writer, _ => _estimate) { Rules = new FixedRules(new("refused by chance", "the evidence", ByChance: true)) };
        var retries = new List<string>();

        var capture = capturer.CaptureAsync(Process(), path, null, Ct, retried: retries.Add);

        if (written)
        {
            await capture;
        }
        else
        {
            var ex = await Should.ThrowAsync<DumpWriteFailedException>(() => capture);
            ex.Message.ShouldBe("The dump of App (pid 4242) could not be written: refused by chance. Details: open(/proc/4242/mem) FAILED Permission denied (13)");
            ex.Evidence.ShouldBe("the evidence");
        }

        (_writer.Calls, File.Exists(path)).ShouldBe((2, written));
        retries.ShouldBe(["open(/proc/4242/mem) FAILED Permission denied (13) (the evidence)"]);
    }

    [Fact]
    public async Task A_failure_without_a_reason_is_tried_once_more_and_the_folder_is_still_named()
    {
        CaptureSupported();
        _writer.Behavior = _ => throw new DiagnosticsClientException("Write dump failed - HRESULT: 0x80004005.");
        var capturer = new DumpCapturer(_elevation, _disk, _writer, _ => _estimate) { Rules = new FixedRules(new("the runtime gave no reason", null, TryAgain: true)) };

        (await Should.ThrowAsync<DumpWriteFailedException>(() => capturer.CaptureAsync(Process(), Dump(), null, Ct))).Message.ShouldContain("gave no reason. The target process writes the dump itself");
        _writer.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task A_write_failure_with_a_cause_or_a_canceled_capture_is_not_tried_again()
    {
        CaptureSupported();
        _writer.Behavior = _ => throw new DiagnosticsClientException("refused");
        var cause = new DumpCapturer(_elevation, _disk, _writer, _ => _estimate) { Rules = new FixedRules(new("the disk is full", null)) };
        (await Should.ThrowAsync<DumpWriteFailedException>(() => cause.CaptureAsync(Process(), Dump(), null, Ct))).Message.ShouldContain("the disk is full. The target process writes the dump itself");
        _writer.Calls.ShouldBe(1);

        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _writer.Behavior = async _ =>
        {
            await cancel.CancelAsync();
            throw new DiagnosticsClientException("refused");
        };
        var chance = new DumpCapturer(_elevation, _disk, _writer, _ => _estimate) { Rules = new FixedRules(new("refused by chance", null, ByChance: true)) };
        await Should.ThrowAsync<Exception>(() => chance.CaptureAsync(Process(), Dump(), null, cancel.Token));
        _writer.Calls.ShouldBe(2, "the user stopped waiting for it");
    }

    private sealed class FixedRules(WriteFailureExplanation answer) : ICaptureRules
    {
        public NotFoundExplanation WhyNotFound(int processId) => new(null, null);

        public WriteFailureExplanation WhyNotWritten(string message, string account, string directory) => answer;

        public string? LibraryRefusal(string name, int processId) => null;
    }

    private static DotNetProcess Process(ElevationState elevation = ElevationState.NotElevated) =>
        new(4242, "App", "App.exe", "10.0.13", elevation, 1, 100L * 1024 * 1024, null);

    private string Dump() => Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".dmp");

    private sealed class SyncProgress(Action<CaptureProgress> report) : IProgress<CaptureProgress>
    {
        public void Report(CaptureProgress value) => report(value);
    }

    private sealed class FakeElevation : IElevationProbe
    {
        public bool Current { get; set; }

        public bool IsCurrentProcessElevated => Current;

        public ElevationState GetState(int processId) => ElevationState.NotElevated;
    }

    private sealed class FakeDisk : IDiskSpace
    {
        public long? Available { get; set; }

        public long? AvailableBytes(string directory) => Available;
    }

    private sealed class FakeWriter : IDumpWriter
    {
        public int Calls { get; private set; }

        public string? LastPath { get; private set; }

        public Func<string, Task> Behavior { get; set; } = path => File.WriteAllTextAsync(path, "MDMP");

        public Task WriteAsync(int processId, string path)
        {
            Calls++;
            LastPath = path;
            return Behavior(path);
        }
    }
}
