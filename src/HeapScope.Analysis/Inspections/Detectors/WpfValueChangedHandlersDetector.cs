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
/// WPF value-changed handlers never removed: at least <see cref="MinObjects"/> objects, counted under the handlers' type, that only
/// WPF keeps because handlers were added with <c>DependencyPropertyDescriptor.AddValueChanged</c> and not removed. The descriptor,
/// cached by WPF for the life of the process, keeps a <c>PropertyChangeTracker</c> per element (in its <c>_trackers</c> table,
/// keyed by the element) holding the element and the handlers; RemoveValueChanged drops it with its last handler. A handler counts
/// only when its element is kept by WPF alone: a handler on an element the app still reaches is live, whatever keeps its
/// subscriber. A subscriber WPF alone keeps is counted under its own type; otherwise (a static method, a cached lambda, a live
/// service) the element is, under the element's type, so a row holds objects of one type.
/// </summary>
internal sealed class WpfValueChangedHandlersDetector : WpfLeakDetector
{
    public const long MinObjects = 10;

    /// <summary>The most handlers read from one tracker's invocation list; one cut is said in the basis.</summary>
    public const int MaxHandlers = 1_024;

    private const string Trackers = "System.Collections.Generic.Dictionary<System.Windows.DependencyObject, MS.Internal.ComponentModel.PropertyChangeTracker>";

    public override string Name => "wpf-value-changed-handlers";

    public override string Title => "WPF value-changed handlers never removed";

    public override string Cause =>
        "Handlers added with DependencyPropertyDescriptor.AddValueChanged and never removed: WPF keeps each element and each handler's object alive for the life of the process.";

    public override string Fix => "Call RemoveValueChanged with the same element and handler when the subscriber is done, typically in its Dispose or Unloaded.";

    public override string Parameters =>
        string.Create(CultureInfo.InvariantCulture, $"MinObjects={MinObjects};MaxHandlers={MaxHandlers};Holder={RuntimeLayouts.Wpf.PropertyChangeTracker};Counted=kept only by WPF");

    public override InspectionResult Run(InspectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var graph = context.Graph;
        var reader = Readers.Of(context);
        var ct = context.CancellationToken;
        var reachable = DetectorGraph.Reachable(context);
        var holderTypes = DetectorGraph.TypesNamed(graph, RuntimeLayouts.Wpf.PropertyChangeTracker);

        // The trackers, and the descriptors' tables keyed by the element, are what WPF keeps them by: the walk avoids them all.
        var avoided = Reachability.NewMask(graph);
        long tables = 0;
        foreach (var table in DetectorGraph.ReachableOf(graph, reachable, DetectorGraph.TypesNamed(graph, Trackers), context, "Reading WPF descriptor tables"))
        {
            Reachability.Set(avoided, table);
            tables++;
        }

        var handlers = new List<(int Tracker, int Element, int Subscriber)>();
        long trackers = 0, unreadable = 0, partly = 0, stopped = 0, cut = 0, notRead = 0, unreadTargets = 0, statics = 0;
        var targets = new List<(Held Kind, (ulong Address, string Type) Target)>();
        foreach (var tracker in DetectorGraph.ReachableOf(graph, reachable, holderTypes, context, "Reading WPF value-changed handlers"))
        {
            if ((++trackers & 0x3FF) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            Reachability.Set(avoided, tracker);
            var address = graph.Addresses[tracker];
            var element = Reference(reader, address, RuntimeLayouts.Wpf.TrackerElement, out var elementRef);
            var changed = Reference(reader, address, RuntimeLayouts.Wpf.TrackerHandlers, out var handler);
            if (element == Held.Null || changed == Held.Null)
            {
                stopped++;
                continue;
            }

            if (element != Held.Object || changed != Held.Object || !graph.TryGetIndex(elementRef.Address, out var elementIndex))
            {
                unreadable++;
                continue;
            }

            targets.Clear();
            var listed = Targets(reader, handler.Address, targets, ct);
            if (listed > MaxHandlers)
            {
                cut++;
                notRead += listed - MaxHandlers;
            }

            var lost = 0;
            foreach (var (kind, target) in targets)
            {
                // A static method's or a cached lambda's handler keeps only the element.
                if (kind == Held.Null || (kind == Held.Object && target.Type.EndsWith("+<>c", StringComparison.Ordinal)))
                {
                    statics++;
                    handlers.Add((tracker, elementIndex, -1));
                }
                else if (kind == Held.Object && graph.TryGetIndex(target.Address, out var subscriber))
                {
                    handlers.Add((tracker, elementIndex, subscriber));
                }
                else
                {
                    lost++;
                }
            }

            // A handler that could not be read was not checked: its tracker is unread, in whole or in part.
            unreadTargets += lost;
            if (lost > 0)
            {
                if (lost == targets.Count)
                {
                    unreadable++;
                }
                else
                {
                    partly++;
                }
            }
        }

        var kept = new Kept(graph);
        long byApp = 0;
        if (handlers.Count > 0)
        {
            var without = Without(context, avoided);
            foreach (var (tracker, element, subscriber) in handlers)
            {
                // A handler on an element the app still reaches is live, whatever keeps its subscriber (a helper made per element
                // that only its handler keeps does its job while the element is shown).
                if (without.IsReachable(element))
                {
                    byApp++;
                    continue;
                }

                // A subscriber only WPF keeps is its own row; otherwise the element is what is kept, a row of its own type,
                // with who watches it (a static method, a cached lambda, or a live subscriber as a service).
                if (subscriber >= 0 && !without.IsReachable(subscriber))
                {
                    var key = graph.TypeIndices[subscriber];
                    kept.Add(key, subscriber);
                    kept.Held(tracker, key, "on " + graph.Types.GetName(graph.TypeIndices[element]));
                }
                else
                {
                    var key = graph.TypeIndices[element];
                    kept.Add(key, element);
                    kept.Held(tracker, key, "by " + (subscriber >= 0 ? graph.Types.GetName(graph.TypeIndices[subscriber]) : "a static method or cached lambda"));
                }
            }
        }

        var rows = kept.Rows(MinObjects, details => DetectorGraph.Top(details, 2));
        var reported = kept.HoldersReported(MinObjects);
        var basis = string.Create(
            CultureInfo.InvariantCulture,
            $"{trackers} reachable change trackers ({Census(graph, holderTypes, RuntimeLayouts.Wpf.PropertyChangeTracker, trackers)}), {unreadable} unreadable, {partly} read in part, {stopped} closed (no element or handlers, left out); {tables} descriptor tables avoided; {handlers.Count} handlers read, {statics} on a static method or cached lambda (counted by their element), {unreadTargets} whose target could not be read or is not in the snapshot (unread), {cut} lists cut at {MaxHandlers} with {notRead} handlers not read, {byApp} whose element the app still reaches (live, left out); {kept.Objects} objects kept only by WPF: {kept.Listed(MinObjects)}; {Reachability.Describe(reachable)}");
        var notes = new List<string>();
        if (cut > 0)
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture, $"{cut:N0} elements have more than {MaxHandlers:N0} handlers; only the first {MaxHandlers:N0} of each were read."));
        }

        // A tracker read in part was checked for the handlers read: its unread handlers are said in handlers, not as a whole tracker.
        if (partly > 0)
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture, $"{unreadTargets:N0} handlers on {unreadable + partly:N0} elements could not be read, so they were not checked."));
        }

        // Without the table that keeps the elements, the walk reaches them through it: none was checked, so all are unread.
        var notChecked = tables == 0 ? trackers : unreadable;

        return new InspectionResult(
            rows.Length,
            rows.Sum(r => r.Bytes),
            null,
            notes.Count == 0 ? null : string.Join(" ", notes),
            DetectorTables.Types(rows, InspectionColumns.Elements),
            basis,
            Counts: new(trackers, trackers - reported, ListsRows: true),
            Unread: new(notChecked, trackers, "WPF change trackers"));
    }

    /// <summary>
    /// The handlers of a delegate, each as its target (an object), a static method (null) or unreadable, as <see cref="Held"/>
    /// says them: a target that could not be read is never taken for a static method. Reads at most <see cref="MaxHandlers"/> of
    /// a multicast delegate's list and answers how many it has.
    /// </summary>
    private static long Targets(IObjectReader reader, ulong address, List<(Held Kind, (ulong Address, string Type) Target)> targets, CancellationToken ct)
    {
        switch (Reference(reader, address, RuntimeLayouts.Delegates.InvocationList, out var list))
        {
            case Held.Null:
                targets.Add(Target(reader, address));
                return 1;
            case Held.Object when list.Type.EndsWith("[]", StringComparison.Ordinal):
                if (Fields.Integer(reader, address, RuntimeLayouts.Delegates.InvocationCount) is not { } count)
                {
                    targets.Add((Held.Unreadable, default));
                    return 1;
                }

                var items = reader.ReadFields(list.Address, (int)Math.Min(count, MaxHandlers), 0, ct);
                foreach (var item in items)
                {
                    targets.Add(item.Value is { Kind: ObjectValueKind.Reference, Address: not 0 } single ? Target(reader, single.Address) : (Held.Unreadable, default));
                }

                // Items the list should hold but did not give are unread too.
                for (var i = items.Count; i < Math.Min(count, MaxHandlers); i++)
                {
                    targets.Add((Held.Unreadable, default));
                }

                return count;
            case Held.Object:
                // A wrapper delegate holds the delegate it calls in its invocation list.
                targets.Add(Target(reader, list.Address));
                return 1;
            default:
                targets.Add((Held.Unreadable, default));
                return 1;
        }
    }

    /// <summary>
    /// A single delegate's target: the runtime stores the delegate itself in <c>_target</c> for a static or open delegate and marks it
    /// in <c>_methodPtrAux</c>, so either says static (null); a field that could not be read says unreadable.
    /// </summary>
    private static (Held Kind, (ulong Address, string Type) Target) Target(IObjectReader reader, ulong address)
    {
        var held = Reference(reader, address, RuntimeLayouts.Delegates.Target, out var target);
        if (held != Held.Object)
        {
            return (held, default);
        }

        if (target.Address == address)
        {
            return (Held.Null, default);
        }

        return Fields.Integer(reader, address, RuntimeLayouts.Delegates.MethodPtrAux) switch
        {
            0 => (Held.Object, target),
            null when reader.ReadField(address, RuntimeLayouts.Delegates.MethodPtrAux) is null => (Held.Object, target),
            null => (Held.Unreadable, default),
            _ => (Held.Null, default),
        };
    }
}
