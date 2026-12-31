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
/// Collections a static field holds directly that only grow: with a baseline snapshot, those that grew by at
/// least <see cref="MinGrowth"/> elements and <see cref="MinGrowthShare"/>; without one, those of at least
/// <see cref="MinLarge"/> elements (large; growth unknown). Matched across snapshots by the static field's name.
/// </summary>
internal sealed class GrowingStaticCollectionsDetector : IInspection
{
    public const long MinGrowth = 1_000;
    public const double MinGrowthShare = 0.10;
    public const long MinLarge = 10_000;

    private static readonly InspectionColumn[] s_columns =
    [
        new(InspectionColumns.Field, InspectionColumnKind.Text, IsKey: true),
        new(InspectionColumns.Type, InspectionColumnKind.Text),
        new(InspectionColumns.Count, InspectionColumnKind.Integer),
        new(InspectionColumns.Baseline, InspectionColumnKind.Integer),
        new(InspectionColumns.Growth, InspectionColumnKind.Integer),
        new(InspectionColumns.Bytes, InspectionColumnKind.Bytes),
        new(InspectionColumns.Address, InspectionColumnKind.Address),
    ];

    public string Name => "growing-static-collections";

    public string Title => "Growing static collections";

    public string Cause => "A collection held by a static field only grows: what is added is never removed, so it all stays alive for the life of the process.";

    public string Fix => "Bound it: evict old entries, cap its size or use a cache with expiration (MemoryCache), or remove entries when their work is done.";

    public SnapshotCapabilities Requires => SnapshotCapabilities.FieldValues | SnapshotCapabilities.RootDetails;

    // It finds collections by the static fields that hold them: on a dump whose statics could not be read it would find none and
    // say nothing, so it is refused there.
    public SnapshotFacts RequiresFacts => SnapshotFacts.StaticsChecked;

    public InspectionKind Kind => InspectionKind.Leak;

    public bool UsesBaseline => true;

    /// <summary>The collections counted, by their generic definition's name (the rest are listed as not counted).</summary>
    internal const string Counted = "List,Queue,Stack,ArrayList,Dictionary,HashSet,Hashtable,ConcurrentDictionary,reference arrays";

    public string Parameters => string.Create(CultureInfo.InvariantCulture, $"MinGrowth={MinGrowth};MinGrowthShare={MinGrowthShare:P0};MinLargeWithoutBaseline={MinLarge};Counted={Counted}");

    public InspectionResult Run(InspectionContext context)
    {
        var ct = context.CancellationToken;
        var skipped = new Exclusions();
        var current = Collections(context.Graph, Readers.Of(context), ct, skipped, out var unread, out var countable);
        var baselineSkipped = new Exclusions();

        // The worker refuses a baseline it cannot read: one without a reader here is a caller's mistake.
        var baseline = context.Baseline is { } b
            ? Collections(b.Graph, b.Reader ?? throw new InvalidOperationException("The baseline snapshot has no field values; choose a full dump."), ct, baselineSkipped, out _, out _)
            : null;
        var rows = new List<Row>();
        var nearMisses = new List<Row>();
        foreach (var (field, found) in current)
        {
            if (baseline is null)
            {
                // Without growth to go on, the runtime's and the framework's own large tables are by design.
                if (found.Count >= MinLarge && DetectorGraph.IsFramework(field))
                {
                    skipped.Add("framework static without a baseline", field);
                }
                else if (found.Count >= MinLarge)
                {
                    rows.Add(new Row(field, found, null, null));
                }

                continue;
            }

            // A count the baseline could not read is no growth from 0: not checked, and said so.
            if (baselineSkipped.Has("count unreadable", field))
            {
                unread++;
                skipped.Add("count unreadable in the baseline", field);
                continue;
            }

            var before = baseline.TryGetValue(field, out var then) ? then.Count : 0;
            var growth = found.Count - before;
            if (growth >= MinGrowth && growth >= MinGrowthShare * Math.Max(before, 1))
            {
                rows.Add(new Row(field, found, before, growth));
            }
            else if (growth > 0)
            {
                nearMisses.Add(new Row(field, found, before, growth));
            }
        }

        var ordered = rows.OrderByDescending(r => r.Growth ?? r.Collection.Count).ThenBy(r => r.Field, StringComparer.Ordinal).ToArray();
        var (unnamed, unnamedTypes) = Unnamed(context.Graph, Readers.Of(context), baseline is null ? MinLarge : MinGrowth, ct);
        RunCheck? run = null;
        var note = baseline is null
            ? string.Create(CultureInfo.InvariantCulture, $"No baseline snapshot: these are the application's static collections of at least {MinLarge:N0} elements (the framework's own are left out); whether they grow is unknown. Choose an earlier snapshot of the same process as the baseline (in the CLI, --baseline) to see growth.")
            : BaselineWarning(context, context.Baseline!, out run);
        if (unnamed > 0)
        {
            // Statics of closed generic types are in the runtime's storage, but no static field names them.
            var notChecked = string.Create(CultureInfo.InvariantCulture, $"{unnamed:N0} collections in the runtime's storage of static fields, large enough to report, have no field HeapScope can name (such as statics of generic types), so they were not checked.");
            note = note is null ? notChecked : note + " " + notChecked;
        }

        var basis = string.Create(
            CultureInfo.InvariantCulture,
            $"{unnamed} collections in static storage without a named field ({unnamedTypes}); {current.Count} static collections counted{(baseline is null ? string.Empty : $", {baseline.Count} in the baseline; {RunBasis(run, context)}")}; {skipped}; reported: {Describe(ordered)}; largest growth below the thresholds: {Describe(nearMisses.OrderByDescending(r => r.Growth).Take(5))}");
        return new InspectionResult(
            ordered.Length,
            ordered.Sum(r => r.Collection.Bytes),
            null,
            note,
            new RowTable<Row>(s_columns, ordered, 120, (row, cells) =>
            {
                cells[0] = row.Field;
                cells[1] = row.Collection.Type;
                cells[2] = InspectionRows.Number(row.Collection.Count);
                cells[3] = row.Before is { } before ? InspectionRows.Number(before) : null;
                cells[4] = row.Growth is { } growth ? InspectionRows.Number(growth) : null;
                cells[5] = InspectionRows.Number(row.Collection.Bytes);
                cells[6] = InspectionRows.Hex(row.Collection.Address);
            }),
            basis, Counts: new(current.Count, skipped.Total, ListsRows: true), Unread: new(unread, countable, "static collections"));
    }

    /// <summary>
    /// Why a growth comparison may mislead: a baseline captured later, from another process, or from another run with the same process id,
    /// or one HeapScope cannot tell from another run. <paramref name="run"/> is null when the order of the dumps or the process ids already say it.
    /// </summary>
    internal static string? BaselineWarning(InspectionContext context, InspectionBaseline baselineContext, out RunCheck? run)
    {
        run = null;
        var (current, baseline) = (context.Info, baselineContext.Info);
        if (baseline.CapturedAfter(current))
        {
            return "The baseline was captured after this snapshot, so what grew shows as shrinking and is not reported. Choose an earlier snapshot as the baseline.";
        }

        // Both can be so: two containers' dumps, copied out in any order.
        var order = baseline.FileIsLater(current)
            ? "Going by their files' times, the baseline is the later dump, but copying a file can change its time. Make sure the baseline is the earlier one: if it is not, what grew shows as shrinking."
            : null;
        return AnotherProcess(context, baselineContext, out run) is { } another ? order is null ? another : order + " " + another : order;
    }

    /// <summary>The run check for a detector's basis, which goes to the log.</summary>
    internal static string RunBasis(RunCheck? run, InspectionContext context) => "run check: " + (run?.Basis
        ?? (context.Baseline?.Info.CapturedAfter(context.Info) == true ? "not made (the baseline was captured later)" : "not made (the dumps are of two processes)"));

    private static string? AnotherProcess(InspectionContext context, InspectionBaseline baselineContext, out RunCheck? run)
    {
        run = null;
        var (current, baseline) = (context.Info, baselineContext.Info);
        if (current.ProcessId is { } pid && baseline.ProcessId is { } basePid && (pid != basePid || current.ProcessName != baseline.ProcessName))
        {
            return string.Create(CultureInfo.InvariantCulture, $"The baseline is from another process ({baseline.ProcessName} {basePid}; this one is {current.ProcessName} {pid}): growth compares two runs, not one process over time.");
        }

        var check = RunCheck.Of(baselineContext.Graph, context.Graph);
        run = check;
        var name = current.ProcessName ?? "the process";
        if (check.IsAnotherRun)
        {
            // A dump can lack its process id: then the ids say nothing, and the frozen objects still do.
            var ids = current.ProcessId is { } same && baseline.ProcessId is not null
                ? string.Create(CultureInfo.InvariantCulture, $"though both have process id {same}, as every container's main process does")
                : "and not both dumps record a process id";
            return $"The baseline looks like another run of {name}, {ids}: its frozen objects, which never move, are not at their addresses here. Growth compares two runs, not one process over time.";
        }

        return check.CannotTell
            ? $"HeapScope cannot tell whether both dumps are of one run of {name}: the baseline has too few objects that never move to check by (a dump of .NET 6 or 7 has none). Check that the process or its container did not restart between them. If it did, growth compares two runs: take both dumps from one run instead."
            : null;
    }

    private static string Describe(IEnumerable<Row> rows)
    {
        var text = DetectorGraph.Listed(rows.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Field} {r.Collection.Type} {r.Collection.Count}{(r.Before is { } before ? $" (was {before})" : string.Empty)}")));
        return text.Length == 0 ? "none" : text;
    }

    /// <summary>
    /// The collections the runtime's static storage holds that no static field root names (such as statics of generic types), of at least
    /// <paramref name="minimum"/> elements (a framework's empty arrays could never be a finding), with their most common types for the log.
    /// </summary>
    internal static (long Count, string Types) Unnamed(HeapGraph graph, IObjectReader reader, long minimum, CancellationToken cancellationToken)
    {
        var named = new HashSet<int>();
        var storage = new List<int>();
        foreach (var root in graph.Roots.Roots.Span)
        {
            if (root.Kind == RootKind.StaticField)
            {
                named.Add(root.ObjectIndex);
            }
            else if (root.Kind == RootKind.StrongHandle && graph.Strings[root.DetailId] == StaticStorage)
            {
                storage.Add(root.ObjectIndex);
            }
        }

        var seen = new HashSet<int>();
        var types = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var bucket in storage.Distinct())
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var held in graph.GetReferences(bucket))
            {
                var type = graph.Types.GetName(graph.TypeIndices[held]);
                if (!named.Contains(held) && seen.Add(held) && Count(graph, reader, held, type, cancellationToken) >= minimum)
                {
                    types[type] = types.GetValueOrDefault(type) + 1;
                }
            }
        }

        return (types.Values.Sum(), DetectorGraph.Top(types, 5));
    }

    /// <summary>The detail of the runtime's static storage roots (the loader's).</summary>
    private const string StaticStorage = "static storage";

    /// <summary>The collections static fields hold, by "DeclaringType.field", with their element counts.</summary>
    /// <param name="unread">Static collections of a counted type whose count could not be read: not checked.</param>
    /// <param name="countable">Static collections of a counted type.</param>
    internal static Dictionary<string, Collection> Collections(HeapGraph graph, IObjectReader reader, CancellationToken cancellationToken, Exclusions skipped, out long unread, out long countable)
    {
        var found = new Dictionary<string, Collection>(StringComparer.Ordinal);
        (unread, countable) = (0, 0);
        foreach (var root in graph.Roots.Roots.Span)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (root.Kind != RootKind.StaticField || graph.Strings[root.DetailId] is not { Length: > 0 } field)
            {
                continue;
            }

            var obj = root.ObjectIndex;
            var type = graph.Types.GetName(graph.TypeIndices[obj]);
            var counted = IsCounted(graph, obj, type);
            countable += counted ? 1 : 0;
            if (found.ContainsKey(field))
            {
                skipped.Add("field name seen twice", field);
            }
            else if (Count(graph, reader, obj, type, cancellationToken) is { } count)
            {
                found[field] = new Collection(type, count, Bytes(graph, reader, obj, type), graph.Addresses[obj]);
            }
            else if (counted)
            {
                // A type it counts whose count could not be read: not checked, and said so, never "not counted".
                unread++;
                skipped.Add("count unreadable", field);
            }
            else if (type.Contains("Collection", StringComparison.Ordinal) || type.Contains("Concurrent", StringComparison.Ordinal) || type.Contains("Linked", StringComparison.Ordinal) || type.Contains("Sorted", StringComparison.Ordinal))
            {
                // A collection the detector does not count (Backlog): named, so its absence is explained.
                var open = type.IndexOf('<', StringComparison.Ordinal);
                skipped.Add("collection type not counted", open < 0 ? type : type[..open]);
            }
        }

        return found;
    }

    /// <summary>The collection object and the arrays it holds directly; a ConcurrentDictionary's through its tables.</summary>
    private static long Bytes(HeapGraph graph, IObjectReader reader, int obj, string type)
    {
        var bytes = (long)graph.GetSize(obj);
        foreach (var child in graph.GetReferences(obj))
        {
            if (InspectionRows.IsArray(graph, child))
            {
                bytes += (long)graph.GetSize(child);
            }
        }

        if (type.StartsWith("System.Collections.Concurrent.ConcurrentDictionary<", StringComparison.Ordinal)
            && Fields.Reference(reader, graph.Addresses[obj], "_tables._buckets") is { } buckets
            && graph.TryGetIndex(buckets.Address, out var index))
        {
            bytes += (long)graph.GetSize(index);
        }

        return bytes;
    }

    /// <summary>
    /// A collection's element count from its own fields; null for an object that is not a known collection. Lists,
    /// queues, stacks, dictionaries, sets, hash tables, concurrent dictionaries and reference arrays are counted; the
    /// other collections are not (Backlog).
    /// </summary>
    // Whether Count reads this object's count: a reference array, or one of the collections it knows.
    private static bool IsCounted(HeapGraph graph, int obj, string type)
    {
        if (InspectionRows.IsArray(graph, obj))
        {
            return graph.Types.Kinds[graph.TypeIndices[obj]].HasFlag(TypeKind.ReferenceArray);
        }

        var open = type.IndexOf('<', StringComparison.Ordinal);
        return (open < 0 ? type : type[..open]) is "System.Collections.Generic.List" or "System.Collections.Generic.Queue" or "System.Collections.Generic.Stack"
            or "System.Collections.ArrayList" or "System.Collections.Generic.Dictionary" or "System.Collections.Generic.HashSet" or "System.Collections.Hashtable"
            or "System.Collections.Concurrent.ConcurrentDictionary";
    }

    private static long? Count(HeapGraph graph, IObjectReader reader, int obj, string type, CancellationToken cancellationToken)
    {
        var address = graph.Addresses[obj];
        if (InspectionRows.IsArray(graph, obj))
        {
            // An array of values holds no objects: only reference arrays are collections that keep things alive.
            return graph.Types.Kinds[graph.TypeIndices[obj]].HasFlag(TypeKind.ReferenceArray) ? InspectionRows.ArrayLength(graph, obj) : null;
        }

        var open = type.IndexOf('<', StringComparison.Ordinal);
        var name = open < 0 ? type : type[..open];
        switch (name)
        {
            case "System.Collections.Generic.List":
            case "System.Collections.Generic.Queue":
            case "System.Collections.Generic.Stack":
            case "System.Collections.ArrayList":
                return Fields.Integer(reader, address, RuntimeLayouts.Collections.Size);
            case "System.Collections.Generic.Dictionary":
            case "System.Collections.Generic.HashSet":
                return Fields.Integer(reader, address, RuntimeLayouts.Collections.Count) is { } count ? count - (Fields.Integer(reader, address, RuntimeLayouts.Collections.FreeCount) ?? 0) : null;
            case "System.Collections.Hashtable":
                return Fields.Integer(reader, address, RuntimeLayouts.Collections.Count);
            case "System.Collections.Concurrent.ConcurrentDictionary":
                if (Fields.Reference(reader, address, "_tables._countPerLock") is not { } counts)
                {
                    return null;
                }

                long total = 0;
                foreach (var element in reader.ReadFields(counts.Address, 4096, 0, cancellationToken))
                {
                    total += element.Value.Kind == ObjectValueKind.Integer ? element.Value.Integer : 0;
                }

                return total;
            default:
                return null;
        }
    }

    internal sealed record Collection(string Type, long Count, long Bytes, ulong Address);

    private sealed record Row(string Field, Collection Collection, long? Before, long? Growth);
}
