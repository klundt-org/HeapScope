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
/// The WPF leak detectors: each reads a holder WPF keeps in its own tables (verified field by field in dumps of the WPF fixture)
/// and counts an object only when WPF's holders alone keep it: reachable from the roots, but not when the walk avoids the
/// holders. A live binding, an items control on screen or a handler on a shown element keeps the same holder, but its objects
/// are reachable through the window too, so they are never counted. They apply only to a process that loaded WPF; elsewhere
/// they say so instead of "0 found".
/// </summary>
internal abstract class WpfLeakDetector : IInspection
{
    /// <summary>How the reason an inspection does not apply starts (the rest says what was checked and what to do).</summary>
    public const string NotWpfStart = "No object in this snapshot is of a WPF type";

    /// <summary>
    /// Types only WPF defines, found by name: a snapshot whose loader recorded no module file for a type (a single-file app, a
    /// gcdump without module names) still shows WPF by them. Every WPF process has a dispatcher and dependency properties.
    /// </summary>
    private static readonly string[] s_wpfTypes =
    [
        "System.Windows.Threading.Dispatcher",
        "System.Windows.DependencyProperty",
        "MS.Internal.WeakEventTable",
        RuntimeLayouts.Wpf.ValueChangedRecord,
        RuntimeLayouts.Wpf.ViewRecord,
        RuntimeLayouts.Wpf.PropertyChangeTracker,
    ];

    /// <summary>What a holder's reference field held.</summary>
    protected enum Held
    {
        /// <summary>An object.</summary>
        Object,

        /// <summary>Null: WPF let go of it (a record that stopped watching, a tracker closed).</summary>
        Null,

        /// <summary>The field could not be read.</summary>
        Unreadable,
    }

    public abstract string Name { get; }

    public abstract string Title { get; }

    public abstract string Cause { get; }

    public abstract string Fix { get; }

    public SnapshotCapabilities Requires => SnapshotCapabilities.FieldValues;

    /// <summary>
    /// The statics read: every holder hangs off a static (WPF's thread statics, the descriptors' map), so a dump without them (a heap
    /// dump of .NET 7 or 8 taken on Windows) would make every holder look unreachable and answer "0 found"; it is refused with what to capture.
    /// </summary>
    public SnapshotFacts RequiresFacts => SnapshotFacts.StaticsChecked;

    public string ReadsThroughStatics => "finds what WPF keeps through its static fields";

    public InspectionKind Kind => InspectionKind.Leak;

    public bool UsesReachable => true;

    public abstract string Parameters { get; }

    /// <summary>The rule's version, logged with each run: raised when what a detector counts changes.</summary>
    public virtual int Version => 1;

    /// <summary>A byte per object by default, and the walk that avoids the holders: its bits, its stack and the holders' mask.</summary>
    public long WorkingBytes(HeapGraph graph) =>
        graph.ObjectCount + (long)Math.Ceiling(graph.ObjectCount * (Reachability.WalkBytesPerObject + Reachability.BytesPerObject));

    public string? NotApplicable(HeapGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        long noModule = 0;
        for (var t = 0; t < graph.Types.Count; t++)
        {
            var module = graph.Types.GetModule(t);
            if (string.IsNullOrEmpty(module))
            {
                noModule++;
            }
            else if (IsBaseModule(module))
            {
                return null;
            }

            if (Array.IndexOf(s_wpfTypes, graph.Types.GetName(t)) >= 0)
            {
                return null;
            }
        }

        var missing = noModule > 0 ? string.Create(CultureInfo.InvariantCulture, $"; {noModule:N0} of them have no module name") : string.Empty;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{NotWpfStart} ({graph.Types.Count:N0} types checked: none from WindowsBase.dll, WPF's base library, and none named as one of WPF's own{missing}), so this detector has nothing to look at. If the app uses WPF, capture a full dump after its first window has opened; if it still says this, report it with HeapScope's log.");
    }

    public abstract InspectionResult Run(InspectionContext context);

    /// <summary>A module path whose file is WPF's base library, compared without allocating.</summary>
    private static bool IsBaseModule(string module)
    {
        var name = RuntimeLayouts.Wpf.BaseModule;
        return module.EndsWith(name, StringComparison.OrdinalIgnoreCase)
            && (module.Length == name.Length || module[^(name.Length + 1)] is '\\' or '/');
    }

    /// <summary>A reference field of a holder: the object, null (let go), or unreadable; never a null read as unreadable.</summary>
    protected static Held Reference(IObjectReader reader, ulong address, string field, out (ulong Address, string Type) value) =>
        Reference(reader.ReadField(address, field), out value);

    protected static Held Reference(ObjectValue? read, out (ulong Address, string Type) value)
    {
        value = default;
        switch (read)
        {
            case null:
                return Held.Unreadable;
            case { Kind: ObjectValueKind.Null }:
                return Held.Null;
            case { Kind: ObjectValueKind.Reference or ObjectValueKind.Array } found when found.Address == 0:
                return Held.Null;
            case { Kind: ObjectValueKind.Reference or ObjectValueKind.Array } found:
                value = (found.Address, found.TypeName ?? "?");
                return Held.Object;
            default:
                return Held.Unreadable;
        }
    }

    /// <summary>"holder T: N objects, M unreachable (left out)", or "holder T absent": whether the holder was there at all.</summary>
    protected static string Census(HeapGraph graph, bool[] holderTypes, string type, long reachable)
    {
        long total = 0;
        var typeIndices = graph.TypeIndices.Span;
        for (var i = 0; i < typeIndices.Length; i++)
        {
            if (holderTypes[typeIndices[i]])
            {
                total++;
            }
        }

        return total == 0
            ? $"holder {type} absent"
            : string.Create(CultureInfo.InvariantCulture, $"holder {type}: {total} objects, {total - reachable} unreachable (left out)");
    }

    /// <summary>What a root reaches without passing through <paramref name="avoided"/>: what is reachable only through them is kept by WPF alone.</summary>
    protected static Reachability Without(InspectionContext context, ulong[] avoided) =>
        Reachability.ComputeAvoiding(context.Graph, avoided, context.CancellationToken);

    /// <summary>
    /// The objects counted per row key (a type index), the holders behind each key, and the detail per key; rows for the keys
    /// with at least a threshold of objects. Left out is counted in holders, the unit scanned.
    /// </summary>
    protected sealed class Kept(HeapGraph graph)
    {
        private readonly TypeTally _objects = new();
        private readonly HashSet<(int Key, int Object)> _seen = [];
        private readonly List<(int Holder, int Key)> _holders = [];
        private readonly Dictionary<int, Dictionary<string, long>> _details = [];

        /// <summary>Kept objects counted.</summary>
        public int Objects => _seen.Count;

        /// <summary>Counts <paramref name="obj"/> under <paramref name="key"/>, once per key.</summary>
        public void Add(int key, int obj)
        {
            if (_seen.Add((key, obj)))
            {
                _objects.Add(key, obj, graph.GetSize(obj));
            }
        }

        /// <summary>
        /// Records that <paramref name="holder"/> keeps objects counted under <paramref name="key"/>, with a detail word counted once
        /// per call; a null detail records the holder only.
        /// </summary>
        public void Held(int holder, int key, string? detail)
        {
            _holders.Add((holder, key));
            var details = _details.GetValueOrDefault(key) ?? (_details[key] = new Dictionary<string, long>(StringComparer.Ordinal));
            if (detail is not null)
            {
                details[detail] = details.GetValueOrDefault(detail) + 1;
            }
        }

        /// <summary>The rows: keys with at least <paramref name="min"/> objects, most first.</summary>
        public DetectorTypeRow[] Rows(long min, Func<Dictionary<string, long>, string> detail) =>
            [.. _objects.Types
                .Where(t => t.Objects >= min)
                .Select(t =>
                {
                    var name = graph.Types.GetName(t.Type);
                    return new DetectorTypeRow(name, detail(_details[t.Type]), t.Objects, t.Bytes, name, DetectorGraph.Module(graph, t.Type), [.. t.Members]);
                })
                .OrderByDescending(r => r.Objects).ThenBy(r => r.Key, StringComparer.Ordinal)];

        /// <summary>Holders behind at least one reported key.</summary>
        public long HoldersReported(long min)
        {
            var reported = _objects.Types.Where(t => t.Objects >= min).Select(t => t.Type).ToHashSet();
            return _holders.Where(h => reported.Contains(h.Key)).Select(h => h.Holder).Distinct().LongCount();
        }

        /// <summary>"Type objects" for each key, most first, cut for the log; then the keys under the threshold.</summary>
        public string Listed(long min)
        {
            var types = _objects.Types.OrderByDescending(t => t.Objects).ToList();
            var below = types.Where(t => t.Objects < min).ToList();
            return string.Create(
                CultureInfo.InvariantCulture,
                $"{DetectorGraph.Listed(types.Select(t => $"{graph.Types.GetName(t.Type)} {t.Objects}"))}; under the threshold of {min}: {below.Sum(t => t.Objects)} objects of {below.Count} types");
        }
    }
}
