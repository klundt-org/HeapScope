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
/// WPF collection binding leaks: at least <see cref="MinCollections"/> collections of one type without change notification (no
/// INotifyCollectionChanged) that only WPF keeps, through the view its binding engine made of each in its view table (a
/// <c>ViewRecord</c> whose view's <c>_sourceCollection</c> is the collection). A collection the app still reaches (an items
/// control on screen) is not counted; nor is a notifying one, or an IBindingList (a DataView, a BindingList), which WPF watches
/// through its own change events and whose retention was not verified. A type whose interfaces cannot be read is not checked.
/// </summary>
internal sealed class WpfCollectionBindingLeaksDetector : WpfLeakDetector
{
    public const long MinCollections = 10;

    private const string BindingList = "System.ComponentModel.IBindingList";
    private const string Enumerable = "System.Collections.IEnumerable";

    public override string Name => "wpf-collection-binding-leaks";

    public override string Title => "WPF collection binding leaks";

    public override string Cause =>
        "Items controls bound to a collection without change notification (no INotifyCollectionChanged): WPF's binding engine keeps a view of the collection, and the collection, after the control is gone.";

    public override string Fix => "Bind to an ObservableCollection<T> (or another INotifyCollectionChanged collection), or set ItemsSource to null when the control is done.";

    public override string Parameters =>
        string.Create(CultureInfo.InvariantCulture, $"MinCollections={MinCollections};Holder={RuntimeLayouts.Wpf.ViewRecord};Counted=kept only by WPF;Excluded=INotifyCollectionChanged,IBindingList");

    public override InspectionResult Run(InspectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var graph = context.Graph;
        var reader = Readers.Of(context);
        var ct = context.CancellationToken;
        var reachable = DetectorGraph.Reachable(context);
        var holderTypes = DetectorGraph.TypesNamed(graph, RuntimeLayouts.Wpf.ViewRecord);

        // How a collection type notifies, read once per type: null when its interfaces could not be read.
        var kinds = new Dictionary<int, string?>();
        var excluded = new Dictionary<string, long>(StringComparer.Ordinal);
        var unknownTypes = new Dictionary<string, long>(StringComparer.Ordinal);
        var avoided = Reachability.NewMask(graph);
        var collections = new List<(int Record, int Collection, string View)>();
        long records = 0, unreadable = 0, stopped = 0, unknown = 0;
        foreach (var record in DetectorGraph.ReachableOf(graph, reachable, holderTypes, context, "Reading WPF collection views"))
        {
            if ((++records & 0x3FF) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            Reachability.Set(avoided, record);
            (ulong Address, string Type) view = (0, string.Empty);
            var held = Reference(reader, graph.Addresses[record], RuntimeLayouts.Wpf.RecordView, out view);
            (ulong Address, string Type) collection = (0, string.Empty);
            if (held == Held.Object)
            {
                held = Reference(reader, view.Address, RuntimeLayouts.Wpf.ViewSourceCollection, out collection);
            }

            if (held == Held.Null)
            {
                stopped++;
                continue;
            }

            if (held != Held.Object || !graph.TryGetIndex(collection.Address, out var index))
            {
                unreadable++;
                continue;
            }

            var type = graph.TypeIndices[index];
            if (!kinds.TryGetValue(type, out var kind))
            {
                kinds[type] = kind = KindOf(reader, collection.Address);
            }

            switch (kind)
            {
                case null:
                    unknown++;
                    unknownTypes[collection.Type] = unknownTypes.GetValueOrDefault(collection.Type) + 1;
                    continue;
                case "":
                    collections.Add((record, index, view.Type));
                    continue;
                default:
                    excluded[collection.Type] = excluded.GetValueOrDefault(collection.Type) + 1;
                    continue;
            }
        }

        var kept = new Kept(graph);
        long byApp = 0;
        if (collections.Count > 0)
        {
            var without = Without(context, avoided);
            foreach (var (record, collection, view) in collections)
            {
                if (without.IsReachable(collection))
                {
                    byApp++;
                    continue;
                }

                var type = graph.TypeIndices[collection];
                kept.Add(type, collection);
                kept.Held(record, type, view);
            }
        }

        var rows = kept.Rows(MinCollections, views => "in " + DetectorGraph.Top(views, 2));
        var reported = kept.HoldersReported(MinCollections);
        var basis = string.Create(
            CultureInfo.InvariantCulture,
            $"{records} reachable view records ({Census(graph, holderTypes, RuntimeLayouts.Wpf.ViewRecord, records)}), {unreadable} unreadable, {stopped} with no view or collection (left out), {excluded.Values.Sum()} of notifying collections or binding lists (left out: {Listed(excluded)}), {unknown} of types whose interfaces could not be read (not checked: {Listed(unknownTypes)}), {byApp} the app still reaches (left out); {kept.Objects} collections kept only by WPF: {kept.Listed(MinCollections)}; {Reachability.Describe(reachable)}");
        return new InspectionResult(
            rows.Length,
            rows.Sum(r => r.Bytes),
            null,
            null,
            DetectorTables.Types(rows, InspectionColumns.Views),
            basis,
            Counts: new(records, records - reported, ListsRows: true),
            Unread: new(unreadable + unknown, records, "WPF collection views"));
    }

    /// <summary>
    /// How a collection type notifies: "" for not at all, the interface it notifies by, or null when its interfaces could not be
    /// read (an answer without IEnumerable, which every bound collection has, is no answer: its metadata was missing).
    /// </summary>
    private static string? KindOf(IObjectReader reader, ulong address)
    {
        IReadOnlyList<string>? interfaces;
        try
        {
            interfaces = reader.ReadInterfaces(address);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or IOException)
        {
            return null;
        }

        if (interfaces is null || !interfaces.Contains(Enumerable, StringComparer.Ordinal))
        {
            return null;
        }

        return interfaces.Contains(RuntimeLayouts.Wpf.CollectionChanged, StringComparer.Ordinal) ? RuntimeLayouts.Wpf.CollectionChanged
            : interfaces.Contains(BindingList, StringComparer.Ordinal) ? BindingList
            : string.Empty;
    }

    private static string Listed(Dictionary<string, long> counts) =>
        counts.Count == 0 ? "none" : DetectorGraph.Listed(counts.OrderByDescending(c => c.Value).Select(c => string.Create(CultureInfo.InvariantCulture, $"{c.Key} {c.Value}")));
}
