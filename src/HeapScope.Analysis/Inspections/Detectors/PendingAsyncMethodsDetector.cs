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
using HeapScope.Analysis.Retention;
using HeapScope.Core;
using HeapScope.Core.Graph;

namespace HeapScope.Analysis.Inspections;

/// <summary>
/// Async methods that never complete: at least <see cref="MinPending"/> reachable state machines of one
/// application async method whose task has not ended. An await on a task nothing completes (a TaskCompletionSource never
/// set, a channel never written) keeps the method's state machine, and everything its locals hold, alive. The
/// framework's own methods (a server's connection loops, readers) wait by design and are left out.
/// A method compiled as .NET 11's runtime async has no state machine: each suspended call is a continuation object, dropped
/// when the call ends, and the reader names its method. One it cannot name is unread, never "none found".
/// </summary>
internal sealed class PendingAsyncMethodsDetector : IInspection
{
    public const long MinPending = 1_000;

    // Task.m_stateFlags: the task ran to completion, faulted or was canceled.
    private const long Ended = 0x1000000 | 0x200000 | 0x400000;

    public string Name => "pending-async-methods";

    public string Title => "Async methods that never complete";

    public string Cause => "Many calls of one async method wait on something that never happens: each waiting call keeps its state machine and what its locals hold alive.";

    public string Fix => "Complete or cancel what the method awaits (set the TaskCompletionSource, pass a CancellationToken, add a timeout), and do not keep tasks of abandoned work.";

    public SnapshotCapabilities Requires => SnapshotCapabilities.FieldValues;

    public InspectionKind Kind => InspectionKind.Leak;

    // 2: runtime async's suspended calls count too.
    public int Version => 2;

    public bool UsesReachable => true;

    public string Parameters => string.Create(CultureInfo.InvariantCulture, $"MinPending={MinPending};Ended=m_stateFlags & 0x1600000;RuntimeAsync=ResumeInfo.DiagnosticIP;Framework=left out");

    public InspectionResult Run(InspectionContext context)
    {
        var graph = context.Graph;
        var reader = Readers.Of(context);
        var reachable = DetectorGraph.Reachable(context);
        var methods = new string?[graph.Types.Count];
        for (var t = 0; t < methods.Length; t++)
        {
            methods[t] = AsyncMethods.MethodOf(graph.Types.GetName(t));
        }

        // The runtime makes these types itself, so a dump may give them no module: only one known to be another's is left out, and said.
        var named = DetectorGraph.TypeMask(graph, t => AsyncMethods.IsSuspendedCall(graph.Types.GetName(t)));
        var suspended = DetectorGraph.TypeMask(graph, t => named[t] && (string.IsNullOrEmpty(graph.Types.GetModule(t)) || FrameworkTypes.IsFrameworkModule(graph.Types.GetModule(t))));
        var lookalikes = Enumerable.Range(0, named.Length).Where(t => named[t] && !suspended[t]).Select(t => $"{graph.Types.GetName(t)} of {DetectorGraph.Module(graph, t)}").ToList();
        var calls = DetectorGraph.TypeMask(graph, t => methods[t] is not null || suspended[t]);
        var boxTypes = methods.Count(m => m is not null);
        var suspendedTypes = suspended.Count(s => s);
        var found = new Dictionary<string, Method>(StringComparer.Ordinal);
        var skipped = new Exclusions();
        var unnamed = new Dictionary<string, long>(StringComparer.Ordinal);
        long ended = 0, unreadable = 0, scanned = 0, suspendedCalls = 0;
        foreach (var obj in DetectorGraph.ReachableOf(graph, reachable, calls, context, "Reading async state machines"))
        {
            if ((++scanned & 0xFFFF) == 0)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                context.Report("Reading async state machines", scanned, 0);
            }

            var type = graph.TypeIndices[obj];
            string key;
            string? module = null;
            if (suspended[type])
            {
                suspendedCalls++;
                if (reader.ReadSuspendedMethod(graph.Addresses[obj], out var why) is not { } call)
                {
                    var reason = why ?? "no reason given";
                    unnamed[reason] = unnamed.GetValueOrDefault(reason) + 1;
                    continue;
                }

                (key, module) = call;
            }
            else
            {
                // Set for every box type above, and obj is one of them.
                key = methods[type]!;
                var flags = Fields.Integer(reader, graph.Addresses[obj], RuntimeLayouts.Tasks.StateFlags);
                if (flags is null)
                {
                    unreadable++;
                    continue;
                }

                if ((flags.Value & Ended) != 0)
                {
                    ended++;
                    continue;
                }
            }

            if (DetectorGraph.IsFramework(key))
            {
                skipped.Add("framework method waiting by design", key);
                continue;
            }

            if (!found.TryGetValue(key, out var method))
            {
                found[key] = method = new Method(graph.Types.GetName(type), suspended[type] ? TypeGroups.ModuleKey(module) : DetectorGraph.Module(graph, type), opensType: !suspended[type]);
            }

            method.Members.Add(obj);
            method.Bytes += (long)graph.GetSize(obj);
        }

        var ordered = found.OrderByDescending(m => m.Value.Members.Count).ThenBy(m => m.Key, StringComparer.Ordinal).ToList();
        var reported = ordered.Where(m => m.Value.Members.Count >= MinPending).ToList();

        // A continuation type is a layout many methods share, so its row opens the calls it counted and never that type.
        var rows = reported
            .Select(m => new DetectorTypeRow(m.Key, m.Value.BoxType, m.Value.Members.Count, m.Value.Bytes, m.Value.OpensType ? m.Value.BoxType : string.Empty, m.Value.Module, [.. m.Value.Members]))
            .ToArray();
        var notes = new List<string>();
        if (rows.Length > 0)
        {
            notes.Add("Calls in flight wait by design (requests being served, background loops): compare these counts with the work in flight when the dump was taken. The bytes are the waiting calls' own; open a row's retained size to see what their locals hold.");
        }

        var pending = found.Sum(m => (long)m.Value.Members.Count);
        var unnamedCalls = unnamed.Values.Sum();
        var reasons = unnamed.Count == 0 ? string.Empty : " (" + string.Join(", ", unnamed.OrderByDescending(u => u.Value).ThenBy(u => u.Key, StringComparer.Ordinal).Select(u => string.Create(CultureInfo.InvariantCulture, $"{u.Value} {u.Key}"))) + ")";
        var basis = string.Create(
            CultureInfo.InvariantCulture,
            $"{boxTypes} state machine box types; {pending} reachable application async calls waiting in {found.Count} methods, {ended} ended but still referenced, {unreadable} unreadable; {skipped}; runtime async: {suspendedTypes} continuation types, {suspendedCalls} suspended calls, {unnamedCalls} whose method could not be read{reasons}, left out as another module's: {(lookalikes.Count == 0 ? "none" : DetectorGraph.Listed(lookalikes))}; reported: {Describe(reported)}; largest below the threshold: {Describe(ordered.Skip(reported.Count).Take(5))}; {Reachability.Describe(reachable)}");
        return new InspectionResult(rows.Length, rows.Sum(r => r.Bytes), null, notes.Count == 0 ? null : string.Join(" ", notes), DetectorTables.Types(rows, "StateMachine"), basis, Counts: new(scanned, unreadable + unnamedCalls + skipped.Total, ListsRows: true), Unread: new(unreadable + unnamedCalls, scanned, "reachable async state machines"));
    }

    private static string Describe(IEnumerable<KeyValuePair<string, Method>> methods)
    {
        var text = DetectorGraph.Listed(methods.Select(m => string.Create(CultureInfo.InvariantCulture, $"{m.Key} {m.Value.Members.Count} ({m.Value.Bytes} bytes)")));
        return text.Length == 0 ? "none" : text;
    }

    private sealed class Method(string boxType, string module, bool opensType)
    {
        /// <summary>Whether the row's type is the method's own, as a state machine's box is.</summary>
        public bool OpensType { get; } = opensType;

        public string BoxType { get; } = boxType;

        public string Module { get; } = module;

        public List<int> Members { get; } = [];

        public long Bytes { get; set; }
    }
}
