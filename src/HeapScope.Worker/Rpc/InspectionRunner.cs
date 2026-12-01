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
using HeapScope.Analysis.Inspections;
using HeapScope.Contracts;
using HeapScope.Core;
using HeapScope.Worker.Snapshots;
using Microsoft.Extensions.Logging;

namespace HeapScope.Worker.Rpc;

/// <summary>
/// Runs an inspection and keeps a leak detector's rows in the snapshot's object set cache, for the inspection RPC and for
/// an inspection row resolved as a set. It writes to the cache and never resolves sets, so the set resolver can depend on it.
/// </summary>
internal sealed class InspectionRunner(SnapshotStore snapshots, SnapshotAccess access, DerivedQueries derived, ILogger<InspectionRunner> logger)
{
    /// <summary>
    /// Runs an inspection and logs its answer; the caller owns the returned lease (a set's row resolution,
    /// disposes it at once; the RPC keeps it with the rows).
    /// </summary>
    public async Task<(InspectionResult Result, string Name, Guid? BaselineId, SnapshotLease Lease, double Seconds)> RunAsync(
        InspectionRequest request, IProgress<JobProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var inspection = InspectionCatalog.Find(request.Name)
            ?? throw new RequestRefusedException($"Unknown inspection {request.Name}. Inspections: {string.Join(", ", InspectionCatalog.All.Select(i => i.Name))}.");
        var stopwatch = Stopwatch.StartNew();

        // The set keeps the lease: its rows read the graph while it lives.
        var (snapshot, lease) = access.Lease(request.SnapshotId);
        SnapshotLease? baselineLease = null;
        try
        {
            // Nothing to look for: answered with why, no rows and no baseline, and logged as the list logs it.
            if (inspection.NotApplicable(snapshot.Graph) is { } notApplicable)
            {
                logger.LogInformation(
                    "Inspection {Inspection} v{Version} on snapshot {Id} does not apply: {Reason}",
                    inspection.Name, inspection.Version, request.SnapshotId, notApplicable);
                return (InspectionResult.DoesNotApply(notApplicable), inspection.Name, null, lease, stopwatch.Elapsed.TotalSeconds);
            }

            if (InspectionAvailability.Explain(inspection, snapshot) is { } why)
            {
                throw new CapabilityNotSupportedException(why);
            }

            snapshot.TryGetService<IObjectReader>(out var reader);
            var throttled = new ThrottledProgress<JobProgress>(progress);

            // A baseline only for the inspections that use one, held for the run only.
            InspectionBaseline? baseline = null;
            string? baselineName = null;
            var baselineId = inspection.UsesBaseline ? request.BaselineSnapshotId : null;
            if (baselineId is { } id)
            {
                if (id == request.SnapshotId)
                {
                    throw new RequestRefusedException("The baseline must be another snapshot: an earlier one of the same process.");
                }

                var (earlier, held) = access.Lease(id);
                baselineLease = held;

                // A baseline the detector cannot read (a gcdump) is refused, never silently ignored.
                if (InspectionAvailability.Explain(inspection, earlier) is { } unusable)
                {
                    throw new RequestRefusedException($"The baseline {System.IO.Path.GetFileName(earlier.Info.SourcePath)} cannot be used: {unusable} Choose a full dump of the same process, captured earlier.");
                }

                // What a dump lacks depends on its heap count at that moment, so two that lack some differ too.
                if (inspection.UsesReachable && (Unchecked(snapshot) ?? Unchecked(earlier)) is { } roots)
                {
                    var (side, step) = Unchecked(snapshot) is null ? ($"the baseline {System.IO.Path.GetFileName(earlier.Info.SourcePath)}", "Choose another baseline, or none.") : ("this snapshot", "Choose no baseline.");
                    throw new RequestRefusedException($"Growth cannot be measured: {roots.Reason.Replace("this snapshot", side, StringComparison.Ordinal).Replace("this dump", side, StringComparison.Ordinal)} (see its notes), so objects held only by {roots.HeldBy} could be counted on one side only. {step}");
                }

                earlier.TryGetService<IObjectReader>(out var baselineReader);
                var baselineReachable = inspection.UsesReachable ? await derived.GetReachableAsync(id, cancellationToken).ConfigureAwait(false) : null;
                baseline = new InspectionBaseline(earlier.Graph, earlier.Info, baselineReader, baselineReachable);
                baselineName = $"{id} ({System.IO.Path.GetFileName(earlier.Info.SourcePath)}, captured {earlier.Info.CapturedAtUtc?.ToString("u", System.Globalization.CultureInfo.InvariantCulture) ?? "at an unknown time"})";
            }

            // The incoming references for the inspections that follow references back.
            HeapScope.Core.Graph.ReverseReferences? referrers = null;
            if (inspection.UsesReferrers)
            {
                var (index, _) = await derived.GetReverseAsync(request.SnapshotId, throttled, cancellationToken).ConfigureAwait(false);
                referrers = index.References;
            }

            // The reachable objects for the detectors that count only those, walked once per snapshot and shared.
            var reachable = inspection.UsesReachable ? await derived.GetReachableAsync(request.SnapshotId, cancellationToken).ConfigureAwait(false) : null;
            var context = new InspectionContext(
                snapshot.Graph,
                snapshot.Info,
                reader,
                new CallbackProgress<InspectionProgress>(p => throttled.Report(new JobProgress(p.Phase, p.Done, p.Total))),
                cancellationToken,
                baseline,
                referrers,
                reachable);
            InspectionResult result;
            try
            {
                // Inside a reservation of what it may hold: refused with a next step rather than run
                // into the worker's memory limit.
                var working = inspection.WorkingBytes(snapshot.Graph);
                IDisposable? reservation;
                try
                {
                    reservation = snapshots.Reserve(request.SnapshotId, working, $"Running {inspection.Title}") ?? throw SnapshotAccess.NotLoaded(request.SnapshotId);
                }
                catch (InsufficientMemoryException)
                {
                    var memory = HeapScope.Core.SystemMemory.Current();
                    logger.LogWarning(
                        "Inspection {Inspection} v{Version} on snapshot {Id} refused for memory: it may hold {Working:N0} bytes ({Objects:N0} objects); the machine has {Available:N0} of {Total:N0} bytes available ({Source}), the worker holds {Held:N0}",
                        inspection.Name, inspection.Version, request.SnapshotId, working, snapshot.Graph.ObjectCount, memory.AvailableBytes, memory.TotalBytes, memory.Source, HeapScope.Core.ProcessMemory.PrivateBytes());
                    throw;
                }

                using var held = reservation;
                result = await Task.Run(() => inspection.Run(context), cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                baselineLease?.Dispose();
                baselineLease = null;
            }

            throttled.Flush();

            // What could not be read was not checked: a clean answer means checked.
            if (result.Unread is { Count: > 0 } unread)
            {
                // With the rule and its basis, which names what was probed: a refusal below is backed up by this line.
                logger.LogInformation(
                    "Inspection {Inspection} v{Version} ({Parameters}) on snapshot {Id} could not read {Count} of {Of} {What}; basis: {Basis}",
                    inspection.Name,
                    inspection.Version,
                    inspection.Parameters.Length == 0 ? "no thresholds" : inspection.Parameters,
                    request.SnapshotId,
                    unread.Count,
                    unread.Of,
                    unread.What,
                    (result.Counts is { } counted ? counted + "; " : string.Empty) + (result.Basis ?? "not recorded"));
                result = Checked(inspection.Title, snapshot.Info.RuntimeVersion, result);
            }

            if (inspection.UsesReachable && Unchecked(snapshot) is { } missing)
            {
                var note = $"{missing.Sentence} (see its notes), so objects held only by {missing.HeldBy} may not all be counted.";
                result = result with { Note = result.Note is null ? note : result.Note + " " + note };
            }

            // The rule and what the answer rests on; the guard logs the totals too.
            logger.LogInformation(
                "Inspection {Inspection} v{Version} ({Parameters}) on snapshot {Id} with baseline {Baseline}: {Count} findings, {Bytes} bytes, {Wasted} wasted, {Rows} rows in {Seconds:F2} s; basis: {Basis}; note: {Note}",
                inspection.Name,
                inspection.Version,
                inspection.Parameters.Length == 0 ? "no thresholds" : inspection.Parameters,
                request.SnapshotId,
                baselineName ?? "none",
                result.Count,
                result.Bytes,
                result.WastedBytes?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "n/a",
                result.Rows.Count,
                stopwatch.Elapsed.TotalSeconds,
                (result.Counts is { } counts ? counts + "; " : string.Empty) + (result.Basis ?? "not recorded"),
                result.Note ?? "none");
            // Kept so a detector's row opens as a set without running the inspection again.
            if (result.Rows.HasMembers)
            {
                snapshots.Sets.AddTable(request.SnapshotId, inspection.Name, baselineId, result.Rows);
            }

            return (result, inspection.Name, baselineId, lease, stopwatch.Elapsed.TotalSeconds);
        }
        catch
        {
            baselineLease?.Dispose();
            lease.Dispose();
            throw;
        }
    }

    /// <summary>The answer with what it could not read in its note; refused when it could read none of it.</summary>
    /// <exception cref="RequestRefusedException">Nothing of what the inspection needs could be read.</exception>
    internal static InspectionResult Checked(string title, string? runtimeVersion, InspectionResult result)
    {
        if (result.Unread is not { Count: > 0 } unread)
        {
            return result;
        }

        if (unread.Count >= unread.Of)
        {
            throw new RequestRefusedException(string.Create(CultureInfo.InvariantCulture, $"{title} checked nothing: none of the {unread.Of:N0} {unread.What} in this snapshot could be read. The .NET {runtimeVersion ?? "version"} of this dump may lay them out differently from the versions HeapScope knows; HeapScope's log has what was probed, for an issue on HeapScope's site."));
        }

        var notChecked = string.Create(CultureInfo.InvariantCulture, $"{unread.Count:N0} of {unread.Of:N0} {unread.What} could not be read, so they were not checked.");
        return result with { Note = result.Note is null ? notChecked : result.Note + " " + notChecked };
    }

    private static Snapshots.UncheckedRoots? Unchecked(ISnapshot snapshot) => Snapshots.SnapshotKinds.Describe(snapshot.Info.Kind).Unchecked(snapshot.Info);
}
