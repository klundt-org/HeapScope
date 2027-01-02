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

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HeapScope.Application.Presentation;
using HeapScope.Application.Snapshots;
using HeapScope.Application.Workers;
using HeapScope.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace HeapScope.UI.ViewModels;

/// <summary>
/// The Memory tab (ADR-047): what the snapshot's whole process used its memory for, and what each part grew by since an earlier
/// open snapshot. It is read the first time the tab is shown, and again only for another baseline.
/// </summary>
public sealed partial class ProcessMemoryViewModel(SnapshotSession session, ILogger? logger = null) : ObservableObject
{
    private readonly SnapshotSession _session = session ?? throw new ArgumentNullException(nameof(session));
    private readonly ILogger _logger = logger ?? NullLogger.Instance;
    private CancellationTokenSource? _running;
    private ProcessMemoryResult? _memory;
    private SnapshotHandle? _comparedWith;
    private bool _answered;
    private bool _choosing;
    private bool _chosen;

    /// <summary>What is going on, or why there is nothing to show.</summary>
    [ObservableProperty]
    private string? _status;

    [ObservableProperty]
    private bool _canTryAgain;

    /// <summary>The total, and its change when compared.</summary>
    [ObservableProperty]
    private string? _total;

    /// <summary>What the total counts.</summary>
    [ObservableProperty]
    private string? _totalAbout;

    /// <summary>What is largest and where to look next.</summary>
    [ObservableProperty]
    private string? _lead;

    /// <summary>Why the two dumps do not compare, when they do not.</summary>
    [ObservableProperty]
    private string? _compareNote;

    [ObservableProperty]
    private IReadOnlyList<MemoryPartItem> _parts = [];

    /// <summary>What the dump records beside the total, a line each.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _facts = [];

    [ObservableProperty]
    private bool _isActive;

    [ObservableProperty]
    private BaselineChoice? _baseline;

    public SnapshotHandle? Snapshot { get; private set; }

    /// <summary>"None" and the other open full dumps.</summary>
    public ObservableCollection<BaselineChoice> BaselineChoices { get; } = [];

    /// <summary>Whether there is a dump to compare with, so the picker shows.</summary>
    public bool HasBaselines => BaselineChoices.Count > 1;

    public bool HasParts => Parts.Count > 0;

    /// <summary>The reading in progress (tests and smoke runs await it).</summary>
    public Task LoadTask { get; private set; } = Task.CompletedTask;

    /// <summary>Points the tab at <paramref name="snapshot"/>; null clears it.</summary>
    public void Show(SnapshotHandle? snapshot)
    {
        Stop();
        Snapshot = snapshot;
        _memory = null;
        _chosen = false;
        Clear();
        RefreshBaselines();
        Start();
    }

    /// <summary>Stops what has not finished, for a snapshot that is no longer shown; it is read when shown again.</summary>
    public void Suspend() => Stop();

    /// <summary>
    /// Lists the dumps to compare with again, after snapshots opened or closed. A baseline the person chose stays while it is open;
    /// otherwise the latest earlier dump of the same process is chosen.
    /// </summary>
    public void RefreshBaselines()
    {
        var kept = Baseline?.Snapshot;
        _choosing = true;
        try
        {
            BaselineChoices.Clear();
            foreach (var choice in BaselineChoice.For(Snapshot, _session.Snapshots.Where(static s => s.Descriptor.IsAvailable(SnapshotFeatureIds.ProcessMemory))))
            {
                BaselineChoices.Add(choice);
            }

            var same = _chosen ? BaselineChoices.FirstOrDefault(c => c.Snapshot == kept) : null;
            _chosen = same is not null;
            Baseline = same ?? BaselineChoice.Default(Snapshot, BaselineChoices);
        }
        finally
        {
            _choosing = false;
        }

        OnPropertyChanged(nameof(HasBaselines));
        Start();
    }

    partial void OnBaselineChanged(BaselineChoice? value)
    {
        if (!_choosing)
        {
            _chosen = true;
            Start();
        }
    }

    partial void OnIsActiveChanged(bool value) => Start();

    partial void OnPartsChanged(IReadOnlyList<MemoryPartItem> value) => OnPropertyChanged(nameof(HasParts));

    [RelayCommand]
    private void TryAgain()
    {
        _answered = false;
        Start();
    }

    // Reads only while shown, and only what is not shown already.
    private void Start()
    {
        if (!IsActive || Snapshot is not { } snapshot || (_answered && _comparedWith == Baseline?.Snapshot))
        {
            return;
        }

        Stop();
        if (snapshot.Descriptor.WhyUnavailable(SnapshotFeatureIds.ProcessMemory) is { } why)
        {
            Clear();
            (Status, _answered, _comparedWith) = (why, true, Baseline?.Snapshot);
            _logger.LogInformation("{Section} shown as: {Message}", $"Memory of {snapshot.Path}", why);
            return;
        }

        _running = new CancellationTokenSource();
        LoadTask = LoadAsync(snapshot, Baseline?.Snapshot, _running.Token);
    }

    // A reading stopped before its answer leaves nothing answered, so it is read when shown again.
    private void Stop()
    {
        if (_running is not null && !LoadTask.IsCompleted)
        {
            _answered = false;
        }

        _running?.Cancel();
        _running?.Dispose();
        _running = null;
    }

    private void Clear()
    {
        (Status, CanTryAgain, Total, TotalAbout, Lead, CompareNote, _answered, _comparedWith) = (null, false, null, null, null, null, false, null);
        (Parts, Facts) = ([], []);
    }

    private async Task LoadAsync(SnapshotHandle snapshot, SnapshotHandle? baseline, CancellationToken cancellationToken)
    {
        // Marked first: a failure is an answer too, and Try again asks for another.
        (_answered, _comparedWith) = (true, baseline);
        using var activity = QueryRunner.StartActivity("section", "Memory");
        if (_memory is not { } memory)
        {
            (Status, CanTryAgain) = ("Reading the process's memory...", false);
            var (read, why) = await ReadAsync(snapshot, "The process's memory could not be read. Details are in the log; press Try again.", cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (read is null)
            {
                Clear();
                (Status, CanTryAgain, _answered, _comparedWith) = (why, true, true, baseline);
                return;
            }

            _memory = memory = read;
        }

        // The snapshot's own figures first: they stand whatever becomes of the baseline.
        (Status, CanTryAgain) = (null, false);
        Fill(memory, null);
        ProcessMemoryResult? before = null;
        if (baseline is not null)
        {
            CompareNote = "Reading the dump to compare with...";
            (before, var why) = await ReadAsync(baseline, "It could not be read. Details are in the log; press Try again.", cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (before is null)
            {
                CompareNote = $"Not compared with {Path.GetFileName(baseline.Path)}: {why} Choose another dump or None.";
                CanTryAgain = true;
                return;
            }

            Fill(memory, before);
        }

        _logger.LogInformation(
            "Memory of {Path} shown, {Total} bytes, compared with {Baseline} of {BaselineTotal} bytes; changes: {Changes}; note: {Note}",
            snapshot.Path,
            memory.TotalBytes,
            baseline?.Path ?? "none",
            before?.TotalBytes,
            before is null ? "none" : string.Join(", ", memory.Parts.Select(p => $"{p.Part} {ProcessMemoryTexts.Change(memory, before, p.Part)?.ToString(CultureInfo.InvariantCulture) ?? "not compared"}")),
            CompareNote ?? "none");
    }

    // An answer, or why there is none as the person is told it; neither when canceled.
    private async Task<(ProcessMemoryResult? Memory, string? Why)> ReadAsync(SnapshotHandle snapshot, string failure, CancellationToken cancellationToken)
    {
        try
        {
            return (await _session.QueryProcessMemoryAsync(snapshot, null, cancellationToken), null);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            // Hidden, closed or asked for another baseline.
            return (null, null);
        }
        catch (Exception ex) when (ex is WorkerException or OperationCanceledException)
        {
            QueryRunner.LogShown(_logger, $"Memory of {snapshot.Path}", ex);
            return (null, ex.Message);
        }
        catch (Exception ex)
        {
            // Not awaited by anyone: logged and shown, never lost.
            _logger.LogError(ex, "Reading the memory of {Path} failed", snapshot.Path);
            return (null, failure);
        }
    }

    private void Fill(ProcessMemoryResult memory, ProcessMemoryResult? before)
    {
        var culture = CultureInfo.CurrentCulture;
        Total = Format.Bytes(memory.TotalBytes) + (ProcessMemoryTexts.TotalChange(memory, before) is { } all ? $" ({Format.SignedBytes(all)})" : string.Empty);
        TotalAbout = ProcessMemoryTexts.Total(memory.MappedMemory);
        Lead = ProcessMemoryTexts.Lead(memory, culture);
        CompareNote = before is null ? null : ProcessMemoryTexts.NotComparable(before, memory);
        Parts = [.. memory.Parts.Select(p =>
        {
            var share = memory.TotalBytes == 0 ? 0 : (double)p.Bytes / memory.TotalBytes;
            var change = ProcessMemoryTexts.Change(memory, before, p.Part);
            return new MemoryPartItem(
                ProcessMemoryTexts.Name(p.Part),
                ProcessMemoryTexts.About(p.Part),
                string.Create(culture, $"{Format.Bytes(p.Bytes)} ({share:P1})"),
                share,
                change is { } bytes ? Format.SignedBytes(bytes) : null,
                change > 0);
        })];
        Facts = [.. ProcessMemoryTexts.Facts(memory, Format.Bytes, culture), .. ProcessMemoryTexts.Limits(memory)];
    }
}
