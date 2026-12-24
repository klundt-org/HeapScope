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
/// when its element is kept by WPF alone: a subscriber WPF alone keeps is counted under its own type; otherwise (a static method,
/// a cached lambda, a live service) the element is, under the element's type, so a row holds objects of one type. On an element
/// the app still reaches, a handler counts only when handlers pile up: at least <see cref="MinPerElement"/> subscribers of one
/// type that only WPF keeps, on one element, such as closed views' view models still watching the main window. There a subscriber
/// is judged by what it stands for: a closure by the object it was made in, a delegate by its target. Left out as live: fewer than
/// that on one element (helpers doing their job, one per element as a behavior makes), one the app reaches, one that holds
/// another WPF element the app still reaches (a helper per column or item), and a closure made without an object; one that could
/// not be traced is unread.
/// </summary>
internal sealed class WpfValueChangedHandlersDetector : WpfLeakDetector
{
    public const long MinObjects = 10;

    /// <summary>Subscribers of one type that only WPF keeps, on one element the app still reaches, that count as piled up.</summary>
    public const int MinPerElement = 10;

    /// <summary>The most handlers read from one tracker's invocation list; one cut is said in the basis.</summary>
    public const int MaxHandlers = 1_024;

    private const string Trackers = "System.Collections.Generic.Dictionary<System.Windows.DependencyObject, MS.Internal.ComponentModel.PropertyChangeTracker>";

    /// <summary>The interface every WPF input element implements: a subscriber holding a live one serves that element.</summary>
    private const string InputElement = "System.Windows.IInputElement";

    /// <summary>Version 2: handlers piling up on an element the app still reaches count too (<see cref="MinPerElement"/>). 3: .NET 11's invocation lists are read.</summary>
    public override int Version => 3;

    public override string Name => "wpf-value-changed-handlers";

    public override string Title => "WPF value-changed handlers never removed";

    public override string Cause =>
        "Handlers added with DependencyPropertyDescriptor.AddValueChanged and never removed: WPF keeps each element and each handler's object alive for the life of the process.";

    public override string Fix => "Call RemoveValueChanged with the same element and handler when the subscriber is done, typically in its Dispose or Unloaded.";

    public override string Parameters =>
        string.Create(CultureInfo.InvariantCulture, $"MinObjects={MinObjects};MinPerElement={MinPerElement};MaxHandlers={MaxHandlers};Holder={RuntimeLayouts.Wpf.PropertyChangeTracker};Counted=kept only by WPF");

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
        var layouts = new DelegateLayouts();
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
            var listed = Targets(reader, handler.Address, targets, layouts, ct);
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
        long byApp = 0, ownerUnread = 0, heldUnread = 0;
        (bool Known, int Probed) probed = (true, 0);
        var leftOut = new Dictionary<string, Dictionary<string, long>>(StringComparer.Ordinal) { ["object live"] = [], ["serving"] = [], ["no object"] = [] };
        var piles = new List<(int Subscribers, string Text)>();
        var under = new List<(int Subscribers, string Text)>();
        long piledSubscribers = 0, piledHandlers = 0, fewerHandlers = 0;
        var piledElements = new HashSet<int>();
        if (handlers.Count > 0)
        {
            var without = Without(context, avoided);
            var elementTypes = new Dictionary<int, bool?>();

            // Whether WPF's own interfaces can be read in this dump: a watched element in use must say it is an input element. Where
            // PresentationCore's metadata is missing, the reader answers without them, and every element would look like none.
            probed = ProbeElements(graph, reader, without, handlers, elementTypes);
            if (!probed.Known)
            {
                foreach (var type in elementTypes.Keys.ToList())
                {
                    elementTypes[type] = null;
                }
            }

            // On an element the app still reaches: the subscribers only WPF keeps, by element and subscriber type.
            var onLive = new Dictionary<(int Element, int Type), List<(int Tracker, int Subscriber)>>();
            foreach (var (tracker, element, subscriber) in handlers)
            {
                // A handler on an element the app still reaches is live when the app reaches its subscriber too, or it is a static
                // method's; one whose subscriber only WPF keeps is weighed below, with the others on its element.
                if (without.IsReachable(element))
                {
                    if (subscriber < 0 || without.IsReachable(subscriber))
                    {
                        byApp++;
                        continue;
                    }

                    // What the subscriber stands for: the object a closure was made in, the target of a delegate. Each reason it
                    // is left out for is grouped by type and element in the basis, so a missed pile-up is traced from the log.
                    var on = string.Create(CultureInfo.InvariantCulture, $" on {graph.Types.GetName(graph.TypeIndices[element])} 0x{graph.Addresses[element]:x}");
                    var (found, owner) = Owner(graph, reader, subscriber, ct);
                    if (found == Traced.Unread)
                    {
                        ownerUnread++;
                    }
                    else if (found == Traced.None)
                    {
                        Count(leftOut["no object"], graph.Types.GetName(graph.TypeIndices[subscriber]) + on);
                    }
                    else if (without.IsReachable(owner))
                    {
                        Count(leftOut["object live"], graph.Types.GetName(graph.TypeIndices[owner]) + on);
                    }
                    else if (LiveElementHeld(graph, reader, without, owner, element, elementTypes, probed.Known) is var (held, unknown) && held >= 0)
                    {
                        Count(leftOut["serving"], graph.Types.GetName(graph.TypeIndices[owner]) + on + ", holding " + graph.Types.GetName(graph.TypeIndices[held]));
                    }
                    else if (unknown)
                    {
                        // What it holds could not be told apart from an element: not checked, never counted as a pile.
                        heldUnread++;
                    }
                    else
                    {
                        var pile = (element, graph.TypeIndices[owner]);
                        (onLive.GetValueOrDefault(pile) ?? (onLive[pile] = [])).Add((tracker, owner));
                    }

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

            // Many subscribers of one type on one element in use have piled up; fewer are helpers doing their job (live, left out).
            // Each group is named in the basis with its element's address, so a contested row or a missed one is traced.
            foreach (var ((element, type), members) in onLive)
            {
                var subscribers = members.Select(m => m.Subscriber).Distinct().Count();
                var elementType = graph.Types.GetName(graph.TypeIndices[element]);
                var text = string.Create(CultureInfo.InvariantCulture, $"{graph.Types.GetName(type)} x{subscribers} ({members.Count} handlers) on {elementType} 0x{graph.Addresses[element]:x}");
                if (subscribers < MinPerElement)
                {
                    fewerHandlers += members.Count;
                    under.Add((subscribers, text));
                    continue;
                }

                piles.Add((subscribers, text));
                piledSubscribers += subscribers;
                piledHandlers += members.Count;
                piledElements.Add(element);

                // The detail counts elements: one per pile, under the column of elements.
                var detail = "on " + elementType + ", still in use";
                kept.Held(members[0].Tracker, type, detail);
                foreach (var (tracker, subscriber) in members)
                {
                    kept.Add(type, subscriber);
                    kept.Held(tracker, type, null);
                }
            }
        }

        var largestUnder = DetectorGraph.Listed(under.OrderByDescending(u => u.Subscribers).ThenBy(u => u.Text, StringComparer.Ordinal).Select(u => u.Text));
        string Reason(string reason) => leftOut[reason].Count == 0 ? "0" : string.Create(
            CultureInfo.InvariantCulture,
            $"{leftOut[reason].Values.Sum()} ({DetectorGraph.Listed(leftOut[reason].OrderByDescending(g => g.Value).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} x{g.Value}"))})");
        var rows = kept.Rows(MinObjects, details => DetectorGraph.Top(details, 2));
        var reported = kept.HoldersReported(MinObjects);
        var basis = string.Create(
            CultureInfo.InvariantCulture,
            $"{trackers} reachable change trackers ({Census(graph, holderTypes, RuntimeLayouts.Wpf.PropertyChangeTracker, trackers)}), {unreadable} unreadable, {partly} read in part, {stopped} closed (no element or handlers, left out); {tables} descriptor tables avoided; {handlers.Count} handlers read, {layouts}, {statics} on a static method or cached lambda (counted by their element), {unreadTargets} whose target could not be read or is not in the snapshot (unread), {cut} lists cut at {MaxHandlers} with {notRead} handlers not read, {byApp} whose element the app still reaches with its subscriber or a static method (live, left out); on elements still in use, handlers whose subscriber only WPF keeps: {ownerUnread} whose closure or delegate could not be traced to its object and {heldUnread} whose object holds a type whose interfaces could not be read (unread; WPF's interfaces {(probed.Known ? "read" : "not readable in this dump")}, {probed.Probed} watched elements asked), live and left out: closures or delegates whose object the app reaches {Reason("object live")}, holding another WPF element the app reaches {Reason("serving")}, closures made without an object or delegates to a static method {Reason("no object")}; {piledSubscribers} subscribers ({piledHandlers} handlers) piled up in {piles.Count} groups on {piledElements.Count} elements ({MinPerElement}+ of one type on one element): {(piles.Count == 0 ? "none" : DetectorGraph.Listed(piles.OrderByDescending(p => p.Subscribers).ThenBy(p => p.Text, StringComparer.Ordinal).Select(p => p.Text)))}, {fewerHandlers} handlers in {under.Count} groups under {MinPerElement} (live, left out), largest first: {(under.Count == 0 ? "none" : largestUnder)}; {kept.Objects} objects kept only by WPF: {kept.Listed(MinObjects)}; {Reachability.Describe(reachable)}");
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

        // A subscriber that could not be traced to its object was not checked.
        if (ownerUnread + heldUnread > 0)
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture, $"{ownerUnread + heldUnread:N0} handlers on elements still in use could not be traced to the object they were made in, or what it holds could not be read, so they were not checked."));
        }

        // Why most of them were not checked, and what to do, when WPF's own type information is missing from the dump.
        if (!probed.Known && heldUnread > 0)
        {
            notes.Add("WPF's type information could not be read in this dump, so helpers could not be told from handlers piling up. Open the dump with HeapScope on Windows, where the app's .NET desktop runtime is installed, or capture a full dump.");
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

    private static void Count(Dictionary<string, long> groups, string key) => groups[key] = groups.GetValueOrDefault(key) + 1;

    /// <summary>What <see cref="Owner"/> found.</summary>
    private enum Traced
    {
        /// <summary>The object the subscriber stands for.</summary>
        Owner,

        /// <summary>None by construction: a closure made without an object, a delegate to a static method.</summary>
        None,

        /// <summary>A field on the way could not be read, or led out of the snapshot: not checked.</summary>
        Unread,
    }

    /// <summary>
    /// What a subscriber stands for: itself, or for a closure the object it was made in (<c>&lt;&gt;4__this</c>, through the closures
    /// it is nested in, <c>CS$&lt;&gt;8__locals*</c>), or for a delegate the target it calls. A closure without such a field, or a
    /// static method's delegate, has none; a field that could not be read is unread, never taken for none.
    /// </summary>
    private static (Traced Found, int Owner) Owner(HeapGraph graph, IObjectReader reader, int subscriber, CancellationToken ct)
    {
        var current = subscriber;
        for (var depth = 0; depth < 8; depth++)
        {
            var type = graph.TypeIndices[current];
            var address = graph.Addresses[current];
            ulong next;
            if (graph.Types.Kinds[type].HasFlag(TypeKind.Delegate))
            {
                var (held, target) = Target(reader, address);
                if (held != Held.Object)
                {
                    return (held == Held.Null ? Traced.None : Traced.Unread, -1);
                }

                next = target.Address;
            }
            else if (DetectorGraph.IsCompilerGenerated(graph.Types.GetName(type)))
            {
                // A closure always has fields (one capturing nothing is the cached lambda, left out earlier): none read is unread.
                var fields = reader.ReadFields(address, 0, 0, ct);
                if (fields.Count == 0)
                {
                    return (Traced.Unread, -1);
                }

                var own = fields.FirstOrDefault(f => f.Name == "<>4__this")
                    ?? fields.FirstOrDefault(f => f.Name.StartsWith("CS$<>8__locals", StringComparison.Ordinal));
                switch (own?.Value)
                {
                    case null:
                        return (Traced.None, -1);
                    case { Kind: ObjectValueKind.Null }:
                        return (Traced.None, -1);
                    case { Kind: ObjectValueKind.Reference, Address: not 0 } value:
                        next = value.Address;
                        break;
                    default:
                        return (Traced.Unread, -1);
                }
            }
            else
            {
                return (Traced.Owner, current);
            }

            if (!graph.TryGetIndex(next, out current))
            {
                return (Traced.Unread, -1);
            }
        }

        return (Traced.Unread, -1);
    }

    /// <summary>
    /// A WPF element the app still reaches that <paramref name="owner"/> holds, other than the one it watches (a helper serving it), or
    /// -1. An element is an input element (<c>IInputElement</c>: UIElement, ContentElement, UIElement3D) or a column of a grid or list
    /// view; a shared brush, image, style or command is not, so a view model holding one still piles up.
    /// </summary>
    private static (int Held, bool Unknown) LiveElementHeld(HeapGraph graph, IObjectReader reader, Reachability without, int owner, int watched, Dictionary<int, bool?> elementTypes, bool interfacesKnown)
    {
        var unknown = false;
        foreach (var target in graph.GetReferences(owner))
        {
            if (target == watched || !without.IsReachable(target))
            {
                continue;
            }

            // Per type: an element, not one, or unknown (its interfaces could not be read), which is asked again of the next object.
            var type = graph.TypeIndices[target];
            if (!elementTypes.TryGetValue(type, out var element) || element is null)
            {
                var name = graph.Types.GetName(type);
                element = (name.StartsWith("System.Windows.Controls.", StringComparison.Ordinal) && name.EndsWith("Column", StringComparison.Ordinal))
                    ? true
                    : !interfacesKnown ? null
                    : Interfaces(reader, graph.Addresses[target]) is { } interfaces ? interfaces.Contains(InputElement) : null;
                elementTypes[type] = element;
            }

            if (element == true)
            {
                return (target, false);
            }

            unknown |= element is null;
        }

        return (-1, unknown);
    }

    /// <summary>The most watched elements asked whether WPF's interfaces can be read in this dump.</summary>
    private const int MaxProbes = 256;

    /// <summary>
    /// Whether WPF's interfaces can be read: true once a watched element the app still reaches says it is an input element (its type's
    /// answer cached), false when none of those asked does (PresentationCore's metadata missing), true with none to ask.
    /// </summary>
    private static (bool Known, int Probed) ProbeElements(HeapGraph graph, IObjectReader reader, Reachability without, List<(int Tracker, int Element, int Subscriber)> handlers, Dictionary<int, bool?> elementTypes)
    {
        var asked = new HashSet<int>();
        foreach (var (_, element, _) in handlers)
        {
            if (asked.Count >= MaxProbes || !without.IsReachable(element) || !asked.Add(element))
            {
                continue;
            }

            if (Interfaces(reader, graph.Addresses[element]) is { } interfaces && interfaces.Contains(InputElement))
            {
                elementTypes[graph.TypeIndices[element]] = true;
                return (true, asked.Count);
            }
        }

        return (asked.Count == 0, asked.Count);
    }

    /// <summary>An object's interfaces, or null when they could not be read (the reader's answer, or a type it cannot resolve).</summary>
    private static IReadOnlyList<string>? Interfaces(IObjectReader reader, ulong address)
    {
        try
        {
            return reader.ReadInterfaces(address);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// The handlers of a delegate, each as its target (an object), a static method (null) or unreadable, as <see cref="Held"/>
    /// says them: a target that could not be read is never taken for a static method. Reads at most <see cref="MaxHandlers"/> of
    /// a multicast delegate's list and answers how many it has.
    /// </summary>
    private static long Targets(IObjectReader reader, ulong address, List<(Held Kind, (ulong Address, string Type) Target)> targets, DelegateLayouts layouts, CancellationToken ct)
    {
        switch (Reference(Fields.InvocationList(reader, address, layouts), out var list))
        {
            case Held.Null:
                targets.Add(Target(reader, address));
                return 1;
            case Held.Object when list.Type.EndsWith("[]", StringComparison.Ordinal):
                if (Fields.InvocationCount(reader, address) is not { } count)
                {
                    targets.Add((Held.Unreadable, default));
                    return 1;
                }

                var items = reader.ReadFields(list.Address, (int)Math.Min(count, MaxHandlers), 0, ct);
                foreach (var item in items)
                {
                    targets.Add(Fields.Invoked(item) is { } single ? Target(reader, single.Address) : (Held.Unreadable, default));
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
