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
/// WPF binding leaks: at least <see cref="MinSources"/> binding sources of one type, without change notification, that only
/// WPF keeps. WPF watches such a source's property through its property descriptor (a <c>ValueChangedRecord</c>, whose
/// <c>_source</c> is the source, and the descriptor's <c>_valueChangedHandlers</c> table, keyed by the source); when the
/// source refers to its view, as a view model often does, the pair is kept for the life of the process. A source the app
/// still reaches (a window's data context) is a live binding and is not counted. A source with INotifyPropertyChanged, or a
/// dependency object, is watched without a record and never counted.
/// </summary>
internal sealed class WpfBindingLeaksDetector : WpfLeakDetector
{
    public const long MinSources = 10;

    public override string Name => "wpf-binding-leaks";

    public override string Title => "WPF binding leaks";

    public override string Cause =>
        "Bindings to a property of a source without change notification (no INotifyPropertyChanged): WPF watches the property through its property descriptor, which keeps the source, and often its view, alive after the view is gone.";

    public override string Fix => "Implement INotifyPropertyChanged on the source class (or bind OneTime), and clear the binding when its view is done.";

    public override string Parameters =>
        string.Create(CultureInfo.InvariantCulture, $"MinSources={MinSources};Holder={RuntimeLayouts.Wpf.ValueChangedRecord};Counted=kept only by WPF");

    public override InspectionResult Run(InspectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var graph = context.Graph;
        var reader = Readers.Of(context);
        var ct = context.CancellationToken;
        var reachable = DetectorGraph.Reachable(context);
        var holderTypes = DetectorGraph.TypesNamed(graph, RuntimeLayouts.Wpf.ValueChangedRecord);

        // The records and each descriptor's handler table are what WPF keeps the source by: the walk avoids them all.
        var avoided = Reachability.NewMask(graph);
        var descriptors = new HashSet<ulong>();
        var sources = new List<(int Record, int Source)>();
        long records = 0, unreadable = 0, stopped = 0, tables = 0, tablesUnread = 0;
        var tableRead = new Dictionary<ulong, bool>();
        foreach (var record in DetectorGraph.ReachableOf(graph, reachable, holderTypes, context, "Reading WPF bindings"))
        {
            if ((++records & 0x3FF) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            Reachability.Set(avoided, record);
            var address = graph.Addresses[record];
            var held = Reference(reader, address, RuntimeLayouts.Wpf.RecordSource, out var source);
            if (held == Held.Null)
            {
                stopped++;
                continue;
            }

            if (held != Held.Object || !graph.TryGetIndex(source.Address, out var index))
            {
                unreadable++;
                continue;
            }

            // Each descriptor's table once. A record whose table cannot be read is unread: the walk would reach its source through
            // the table and take it for live.
            var avoidedTable = false;
            if (Reference(reader, address, RuntimeLayouts.Wpf.RecordDescriptor, out var descriptor) == Held.Object)
            {
                descriptors.Add(descriptor.Address);
                if (!tableRead.TryGetValue(descriptor.Address, out avoidedTable))
                {
                    if (Reference(reader, descriptor.Address, RuntimeLayouts.Wpf.DescriptorHandlers, out var handlers) == Held.Object
                        && graph.TryGetIndex(handlers.Address, out var table))
                    {
                        Reachability.Set(avoided, table);
                        tables++;
                        avoidedTable = true;
                    }

                    tableRead[descriptor.Address] = avoidedTable;
                }
            }

            if (avoidedTable)
            {
                sources.Add((record, index));
            }
            else
            {
                tablesUnread++;
            }
        }

        var kept = new Kept(graph);
        long byApp = 0;
        if (sources.Count > 0)
        {
            var without = Without(context, avoided);
            foreach (var (record, source) in sources)
            {
                if (without.IsReachable(source))
                {
                    byApp++;
                    continue;
                }

                var type = graph.TypeIndices[source];
                kept.Add(type, source);
                kept.Held(record, type, "watched");
            }
        }

        var rows = kept.Rows(MinSources, details => string.Create(CultureInfo.InvariantCulture, $"{details.Values.Sum():N0} watched properties"));
        var reported = kept.HoldersReported(MinSources);
        var basis = string.Create(
            CultureInfo.InvariantCulture,
            $"{records} reachable value-changed records ({Census(graph, holderTypes, RuntimeLayouts.Wpf.ValueChangedRecord, records)}), {unreadable} unreadable, {stopped} with no source (stopped watching, left out), {byApp} whose source the app still reaches (live bindings, left out), {descriptors.Count} descriptors, {tables} handler tables avoided, {tablesUnread} records whose descriptor or its table could not be read (unread); {kept.Objects} sources kept only by WPF: {kept.Listed(MinSources)}; {Reachability.Describe(reachable)}");
        return new InspectionResult(
            rows.Length,
            rows.Sum(r => r.Bytes),
            null,
            null,
            DetectorTables.Types(rows, InspectionColumns.Bindings),
            basis,
            Counts: new(records, records - reported, ListsRows: true),
            Unread: new(unreadable + tablesUnread, records, "WPF binding records"));
    }
}
