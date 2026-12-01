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

using HeapScope.Analysis.Inspections;
using HeapScope.Analysis.Retention;
using HeapScope.Core;
using HeapScope.Core.Graph;
using HeapScope.Core.Synthetic;

namespace HeapScope.Analysis.Tests;

/// <summary>
/// The WPF leak detectors on synthetic graphs laid out as .NET 10's WPF keeps its holders, with a fake reader: an object counts
/// only when WPF's holders alone keep it, a live look-alike the app reaches never does, and they apply only to a process that
/// loaded WPF.
/// </summary>
public sealed class WpfLeakDetectorTests
{
    private const string WindowsBase = @"C:\Program Files\dotnet\shared\Microsoft.WindowsDesktop.App\10.0.0\WindowsBase.dll";
    private const string Framework = @"C:\Program Files\dotnet\shared\Microsoft.WindowsDesktop.App\10.0.0\PresentationFramework.dll";

    private static readonly SnapshotInfo s_info = new(SnapshotKind.FullDump, "synthetic.dmp");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void The_wpf_detectors_do_not_apply_to_a_process_without_wpf_and_the_others_always_apply()
    {
        var builder = new SyntheticGraphBuilder();
        builder.Root(builder.Object("App.Order", module: "App.dll"));
        builder.Root(builder.Object("App.Unnamed"));
        var withoutWpf = builder.Build();
        var wpf = new SyntheticGraphBuilder();
        wpf.Root(wpf.Object("System.Windows.Controls.TextBlock", module: Framework));
        wpf.Root(wpf.Object("System.Windows.Threading.DispatcherObject", module: WindowsBase));
        var withWpf = wpf.Build();

        // A single-file app's loader may record no module file: WPF's own types still show it.
        var single = new SyntheticGraphBuilder();
        single.Root(single.Object("System.Windows.Threading.Dispatcher"));
        var singleFile = single.Build();

        var wpfDetectors = InspectionCatalog.All.Where(i => i.Name.StartsWith("wpf-", StringComparison.Ordinal)).ToList();
        wpfDetectors.Select(i => i.Name).ShouldBe(["wpf-binding-leaks", "wpf-collection-binding-leaks", "wpf-value-changed-handlers"]);
        foreach (var detector in wpfDetectors)
        {
            var why = detector.NotApplicable(withoutWpf).ShouldNotBeNull(detector.Name);
            why.ShouldStartWith(WpfLeakDetector.NotWpfStart);
            why.ShouldContain("2 types checked");
            why.ShouldContain("1 of them have no module name");
            why.ShouldContain("capture a full dump after its first window has opened");
            detector.NotApplicable(withWpf).ShouldBeNull(detector.Name);
            detector.NotApplicable(singleFile).ShouldBeNull(detector.Name);
        }

        InspectionCatalog.All.Except(wpfDetectors).ShouldAllBe(i => i.NotApplicable(withoutWpf) == null);
    }

    [Fact]
    public void The_answer_of_an_inspection_that_does_not_apply_has_no_rows_and_says_why()
    {
        var result = InspectionResult.DoesNotApply("Nothing to look at.");

        (result.Count, result.Bytes, result.Rows.Count, result.NotApplicable).ShouldBe((0L, 0L, 0, "Nothing to look at."));
    }

    [Fact]
    public void Binding_sources_only_wpf_keeps_are_counted_once_each_and_live_ones_garbage_and_released_ones_are_not()
    {
        var builder = new SyntheticGraphBuilder();
        var reader = new FakeReader();
        var table = Holder(builder, "MS.Internal.WeakEventTable");
        var window = Holder(builder, "App.MainWindow");

        // 12 customers only WPF keeps, the first watched on two properties, kept by its descriptor's handler table too.
        var descriptor = builder.Object("System.ComponentModel.ReflectPropertyDescriptor", 248, module: "System.ComponentModel.TypeConverter.dll");
        var handlers = builder.Object("System.Collections.Concurrent.ConcurrentDictionary<System.Object, System.EventHandler>", 64);
        builder.Root(descriptor, detail: "System.ComponentModel.ReflectTypeDescriptionProvider.s_propertyCache").Reference(descriptor, handlers);
        reader.Fields[(descriptor.Address, "_valueChangedHandlers")] = Ref(handlers, "System.Collections.Concurrent.ConcurrentDictionary<System.Object, System.EventHandler>");
        for (var i = 0; i < 12; i++)
        {
            var customer = builder.Object("App.Customer", 32, module: "App.dll");
            builder.Reference(handlers, customer);
            Record(builder, reader, table, customer, "App.Customer", descriptor);
            if (i == 0)
            {
                Record(builder, reader, table, customer, "App.Customer", descriptor);
            }
        }

        // 20 live look-alikes the window still reaches; 5 of a type below the threshold; one record unreadable, one released.
        for (var i = 0; i < 20; i++)
        {
            var live = builder.Object("App.Customer", 32, module: "App.dll");
            builder.Reference(window, live);
            Record(builder, reader, table, live, "App.Customer", descriptor);
        }

        for (var i = 0; i < 5; i++)
        {
            Record(builder, reader, table, builder.Object("App.Rare", module: "App.dll"), "App.Rare", descriptor);
        }

        builder.Reference(table, builder.Object(RuntimeLayouts.Wpf.ValueChangedRecord, 64, module: Framework));
        var released = builder.Object(RuntimeLayouts.Wpf.ValueChangedRecord, 64, module: Framework);
        builder.Reference(table, released);
        reader.Fields[(released.Address, "_source")] = new ObjectValue(ObjectValueKind.Null);

        // A record no root reaches: garbage, not counted.
        var garbage = builder.Object(RuntimeLayouts.Wpf.ValueChangedRecord, 64, module: Framework);
        reader.Fields[(garbage.Address, "_source")] = Ref(builder.Object("App.Customer", 32, module: "App.dll"), "App.Customer");

        var result = Run("wpf-binding-leaks", builder.Build(), reader);

        Rows(result).ShouldHaveSingleItem().ShouldBe(["App.Customer", "12", "384", "13 watched properties", "App.Customer", "App.dll", "Reachable"]);
        result.Rows.MembersOf(0).ShouldNotBeNull().Count.ShouldBe(12);
        result.Counts.ShouldBe(new InspectionCounts(40, 27, ListsRows: true), "13 records reported of 40 scanned");
        result.Unread.ShouldBe(new InspectionUnread(1, 40, "WPF binding records"));
        var basis = result.Basis.ShouldNotBeNull();
        basis.ShouldContain("40 reachable value-changed records (holder " + RuntimeLayouts.Wpf.ValueChangedRecord + ": 41 objects, 1 unreachable (left out))");
        basis.ShouldContain("1 unreadable, 1 with no source");
        basis.ShouldContain("20 whose source the app still reaches");
        basis.ShouldContain("17 sources kept only by WPF");
        basis.ShouldContain("under the threshold of 10: 5 objects of 1 types");
    }

    [Fact]
    public void Collections_only_wpf_keeps_without_change_notification_are_counted_and_notifying_live_and_unknown_ones_are_not()
    {
        var builder = new SyntheticGraphBuilder();
        var reader = new FakeReader();
        var engine = Holder(builder, "MS.Internal.Data.DataBindEngine");
        var window = Holder(builder, "App.MainWindow");
        for (var i = 0; i < 10; i++)
        {
            View(builder, reader, engine, builder.Object("App.Lines", 32, module: "App.dll"), "App.Lines");
            View(builder, reader, engine, builder.Object("App.ObservableLines", 48, module: "App.dll"), "App.ObservableLines");
            View(builder, reader, engine, builder.Object("System.Data.DataView", 64, module: "System.Data.Common.dll"), "System.Data.DataView");
            var live = builder.Object("App.Lines", 32, module: "App.dll");
            builder.Reference(window, live);
            View(builder, reader, engine, live, "App.Lines");
        }

        // A type whose interfaces cannot be read, or come back empty (its metadata missing), is not checked.
        View(builder, reader, engine, builder.Object("App.Unknown", module: "App.dll"), "App.Unknown");
        View(builder, reader, engine, builder.Object("App.NoMetadata", module: "App.dll"), "App.NoMetadata");
        reader.Interfaces["App.Lines"] = ["System.Collections.ICollection", "System.Collections.IEnumerable", "System.Collections.IList"];
        reader.Interfaces["App.ObservableLines"] = ["System.Collections.IEnumerable", "System.Collections.IList", RuntimeLayouts.Wpf.CollectionChanged];
        reader.Interfaces["System.Data.DataView"] = ["System.Collections.IEnumerable", "System.ComponentModel.IBindingList"];
        reader.Interfaces["App.NoMetadata"] = [];

        var result = Run("wpf-collection-binding-leaks", builder.Build(), reader);

        Rows(result).ShouldHaveSingleItem().ShouldBe(["App.Lines", "10", "320", "in System.Windows.Data.ListCollectionView (10)", "App.Lines", "App.dll", "Reachable"]);
        result.Counts.ShouldBe(new InspectionCounts(42, 32, ListsRows: true));
        result.Unread.ShouldBe(new InspectionUnread(2, 42, "WPF collection views"));
        var basis = result.Basis.ShouldNotBeNull();
        basis.ShouldContain("20 of notifying collections or binding lists (left out: App.ObservableLines 10; System.Data.DataView 10)");
        basis.ShouldContain("2 of types whose interfaces could not be read (not checked: App.Unknown 1; App.NoMetadata 1)");
        basis.ShouldContain("10 the app still reaches");
    }

    [Fact]
    public void Value_changed_handlers_count_elements_gone_from_the_app_by_a_kept_subscribers_type_or_else_by_the_elements_own()
    {
        var builder = new SyntheticGraphBuilder();
        var reader = new FakeReader();
        var descriptor = Holder(builder, "System.Collections.Generic.Dictionary<System.Windows.DependencyObject, MS.Internal.ComponentModel.PropertyChangeTracker>");
        var window = Holder(builder, "App.MainWindow");

        // 10 watchers on elements gone from the window: both only WPF's.
        for (var i = 0; i < 10; i++)
        {
            var watcher = builder.Object("App.Watcher", 24, module: "App.dll");
            Tracker(builder, reader, descriptor, Element(builder, "System.Windows.Controls.TextBlock", 200), "System.Windows.Controls.TextBlock", [(watcher, "App.Watcher")]);
        }

        // 10 live ones: the window reaches the element and the watcher; and 10 helpers made per shown element that only their
        // handler keeps, live as long as the element is shown.
        for (var i = 0; i < 10; i++)
        {
            var watcher = builder.Object("App.Watcher", 24, module: "App.dll");
            var element = Element(builder, "System.Windows.Controls.TextBlock", 200);
            builder.Reference(window, element).Reference(window, watcher);
            Tracker(builder, reader, descriptor, element, "System.Windows.Controls.TextBlock", [(watcher, "App.Watcher")]);
            var shown = Element(builder, "System.Windows.Controls.TextBox", 300);
            builder.Reference(window, shown);
            Tracker(builder, reader, descriptor, shown, "System.Windows.Controls.TextBox", [(builder.Object("App.WatermarkHelper", 32, module: "App.dll"), "App.WatermarkHelper")]);
        }

        // 10 elements gone, watched by a cached lambda (a static singleton): the elements are what is kept.
        var cache = builder.Object("App.View+<>c", 24, module: "App.dll");
        builder.Root(cache, detail: "App.View+<>c.<>9");
        for (var i = 0; i < 10; i++)
        {
            Tracker(builder, reader, descriptor, Element(builder, "System.Windows.Controls.Border", 100), "System.Windows.Controls.Border", [(cache, "App.View+<>c")]);
        }

        // 10 elements gone, each watched by two handlers of one live service: the elements, under their own type.
        var service = builder.Object("App.ThemeService", 40, module: "App.dll");
        builder.Reference(window, service);
        for (var i = 0; i < 10; i++)
        {
            Tracker(builder, reader, descriptor, Element(builder, "System.Windows.Controls.Image", 150), "System.Windows.Controls.Image", [(service, "App.ThemeService"), (service, "App.ThemeService")]);
        }

        var result = Run("wpf-value-changed-handlers", builder.Build(), reader);

        Rows(result).Select(r => string.Join(" | ", r.Take(4))).ShouldBe(
        [
            "App.Watcher | 10 | 240 | on System.Windows.Controls.TextBlock (10)",
            "System.Windows.Controls.Border | 10 | 1000 | by a static method or cached lambda (10)",
            "System.Windows.Controls.Image | 10 | 1500 | by App.ThemeService (20)",
        ]);
        result.Counts.ShouldBe(new InspectionCounts(50, 20, ListsRows: true), "the 20 live trackers are left out");
        result.Unread.ShouldBe(new InspectionUnread(0, 50, "WPF change trackers"));
        result.Basis.ShouldNotBeNull().ShouldContain("1 descriptor tables avoided");
        result.Basis.ShouldNotBeNull().ShouldContain("10 on a static method or cached lambda");
        result.Note.ShouldBeNull();
    }

    [Fact]
    public void A_handler_list_longer_than_the_cap_is_read_in_part_and_said_and_a_target_not_in_the_snapshot_is_unread()
    {
        var builder = new SyntheticGraphBuilder();
        var reader = new FakeReader();
        var descriptor = Holder(builder, "System.Collections.Generic.Dictionary<System.Windows.DependencyObject, MS.Internal.ComponentModel.PropertyChangeTracker>");
        var element = Element(builder, "System.Windows.Controls.TextBlock", 200);
        var watchers = Enumerable.Range(0, WpfValueChangedHandlersDetector.MaxHandlers + 76).Select(_ => (builder.Object("App.Watcher", 24, module: "App.dll"), "App.Watcher")).ToArray();
        var tracker = Tracker(builder, reader, descriptor, element, "System.Windows.Controls.TextBlock", watchers);

        // One more tracker whose handler's object is not in the snapshot (a damaged dump).
        var lost = builder.Object("System.EventHandler", 64, typeKind: TypeKind.Delegate);
        var other = builder.Object(RuntimeLayouts.Wpf.PropertyChangeTracker, 48, module: WindowsBase);
        builder.Reference(descriptor, other).Reference(other, lost);
        reader.Fields[(other.Address, "_object")] = Ref(Element(builder, "System.Windows.Controls.TextBlock", 200), "System.Windows.Controls.TextBlock");
        reader.Fields[(other.Address, "Changed")] = Ref(lost, "System.EventHandler");
        reader.Fields[(lost.Address, "_target")] = new ObjectValue(ObjectValueKind.Reference) { Address = 0xDEAD_0000, TypeName = "App.Watcher" };
        reader.Fields[(lost.Address, "_invocationList")] = new ObjectValue(ObjectValueKind.Null);

        // And one whose handler's target cannot be read: unread, never taken for a static method.
        var unknown = builder.Object("System.EventHandler", 64, typeKind: TypeKind.Delegate);
        var third = builder.Object(RuntimeLayouts.Wpf.PropertyChangeTracker, 48, module: WindowsBase);
        builder.Reference(descriptor, third).Reference(third, unknown);
        reader.Fields[(third.Address, "_object")] = Ref(Element(builder, "System.Windows.Controls.Border", 100), "System.Windows.Controls.Border");
        reader.Fields[(third.Address, "Changed")] = Ref(unknown, "System.EventHandler");
        reader.Fields[(unknown.Address, "_invocationList")] = new ObjectValue(ObjectValueKind.Null);

        // And one read in part: of its two handlers, the second's target cannot be read. Its first still counts.
        var fourth = Tracker(builder, reader, descriptor, Element(builder, "System.Windows.Controls.TextBlock", 200), "System.Windows.Controls.TextBlock", [(builder.Object("App.Watcher", 24, module: "App.dll"), "App.Watcher"), (builder.Object("App.Watcher", 24, module: "App.dll"), "App.Watcher")]);
        var fourthList = reader.Fields[(reader.Fields[(fourth.Address, "Changed")].Address, "_invocationList")].Address;
        reader.Fields.Remove((reader.Arrays[fourthList][1].Address, "_target"));

        var result = Run("wpf-value-changed-handlers", builder.Build(), reader);

        Rows(result).ShouldHaveSingleItem()[1].ShouldBe("1025", "the first 1,024 handlers of the long list are read, and the readable one of the list read in part");
        result.Note.ShouldNotBeNull().ShouldContain("1 elements have more than 1,024 handlers");
        result.Note.ShouldContain("3 handlers on 3 elements could not be read, so they were not checked.");
        var basis = result.Basis.ShouldNotBeNull();
        basis.ShouldContain("1 lists cut at 1024 with 76 handlers not read");
        basis.ShouldContain("3 whose target could not be read or is not in the snapshot (unread)");
        basis.ShouldContain("2 unreadable, 1 read in part");
        basis.ShouldContain("0 on a static method or cached lambda");
        result.Unread.ShouldBe(new InspectionUnread(2, 4, "WPF change trackers"), "a tracker read in part is said in handlers, not counted unread");
    }

    [Fact]
    public void Without_the_descriptor_table_no_tracker_is_checked_and_a_binding_without_its_table_is_unread()
    {
        // The walk would reach the elements through a table it could not avoid and take them for live: unread, never "0 found".
        var builder = new SyntheticGraphBuilder();
        var reader = new FakeReader();
        var descriptor = Holder(builder, "MS.Internal.ComponentModel.DependencyObjectPropertyDescriptor");
        for (var i = 0; i < 10; i++)
        {
            Tracker(builder, reader, descriptor, Element(builder, "System.Windows.Controls.TextBlock", 200), "System.Windows.Controls.TextBlock", [(builder.Object("App.Watcher", 24, module: "App.dll"), "App.Watcher")]);
        }

        Run("wpf-value-changed-handlers", builder.Build(), reader).Unread.ShouldBe(new InspectionUnread(10, 10, "WPF change trackers"));

        var bindings = new SyntheticGraphBuilder();
        var bindingReader = new FakeReader();
        var table = Holder(bindings, "MS.Internal.WeakEventTable");
        for (var i = 0; i < 10; i++)
        {
            Record(bindings, bindingReader, table, bindings.Object("App.Customer", module: "App.dll"), "App.Customer", null);
        }

        var result = Run("wpf-binding-leaks", bindings.Build(), bindingReader);
        (result.Count, result.Unread).ShouldBe((0L, new InspectionUnread(10, 10, "WPF binding records")));
        result.Basis.ShouldNotBeNull().ShouldContain("10 records whose descriptor or its table could not be read (unread)");
    }

    [Fact]
    public void A_wpf_detector_below_its_threshold_reports_nothing()
    {
        var builder = new SyntheticGraphBuilder();
        var reader = new FakeReader();
        var table = Holder(builder, "MS.Internal.WeakEventTable");
        var descriptor = Holder(builder, "System.ComponentModel.ReflectPropertyDescriptor");
        var handlers = builder.Object("System.Collections.Concurrent.ConcurrentDictionary<System.Object, System.EventHandler>", 64);
        builder.Reference(descriptor, handlers);
        reader.Fields[(descriptor.Address, "_valueChangedHandlers")] = Ref(handlers, "System.Collections.Concurrent.ConcurrentDictionary<System.Object, System.EventHandler>");
        for (var i = 0; i < WpfBindingLeaksDetector.MinSources - 1; i++)
        {
            Record(builder, reader, table, builder.Object("App.Customer", module: "App.dll"), "App.Customer", descriptor);
        }

        var result = Run("wpf-binding-leaks", builder.Build(), reader);

        (result.Count, result.Unread!.Count).ShouldBe((0L, 0L));
        result.Basis.ShouldNotBeNull().ShouldContain($"{WpfBindingLeaksDetector.MinSources - 1} sources kept only by WPF");
        result.Counts.ShouldBe(new InspectionCounts(WpfBindingLeaksDetector.MinSources - 1, WpfBindingLeaksDetector.MinSources - 1, ListsRows: true));
    }

    /// <summary>A rooted object: a static WPF table that keeps the holders, or the app's window.</summary>
    private static SyntheticObject Holder(SyntheticGraphBuilder builder, string type)
    {
        var holder = builder.Object(type, module: type.StartsWith("App.", StringComparison.Ordinal) ? "App.dll" : WindowsBase);
        builder.Root(holder, detail: type + "._current");
        return holder;
    }

    private static SyntheticObject Element(SyntheticGraphBuilder builder, string type, ulong size) => builder.Object(type, size, module: Framework);

    private static void Record(SyntheticGraphBuilder builder, FakeReader reader, SyntheticObject table, SyntheticObject source, string sourceType, SyntheticObject? descriptor)
    {
        var record = builder.Object(RuntimeLayouts.Wpf.ValueChangedRecord, 64, module: Framework);
        builder.Reference(table, record).Reference(record, source);
        reader.Fields[(record.Address, "_source")] = Ref(source, sourceType);
        if (descriptor is { } pd)
        {
            builder.Reference(record, pd);
            reader.Fields[(record.Address, "_pd")] = Ref(pd, "System.ComponentModel.ReflectPropertyDescriptor");
        }
    }

    private static void View(SyntheticGraphBuilder builder, FakeReader reader, SyntheticObject engine, SyntheticObject collection, string collectionType)
    {
        var record = builder.Object(RuntimeLayouts.Wpf.ViewRecord, 32, module: Framework);
        var view = builder.Object("System.Windows.Data.ListCollectionView", 320, module: Framework);
        builder.Reference(engine, record).Reference(record, view).Reference(view, collection);
        reader.Fields[(record.Address, "_view")] = Ref(view, "System.Windows.Data.ListCollectionView");
        reader.Fields[(view.Address, "_sourceCollection")] = Ref(collection, collectionType);
        reader.TypeOf[collection.Address] = collectionType;
    }

    /// <summary>A tracker on <paramref name="element"/> with one handler per subscriber (a multicast delegate for more than one).</summary>
    private static SyntheticObject Tracker(SyntheticGraphBuilder builder, FakeReader reader, SyntheticObject descriptor, SyntheticObject element, string elementType, (SyntheticObject Target, string Type)[] subscribers)
    {
        var tracker = builder.Object(RuntimeLayouts.Wpf.PropertyChangeTracker, 48, module: WindowsBase);
        var changed = builder.Object("System.EventHandler", 64, typeKind: TypeKind.Delegate);
        builder.Reference(descriptor, tracker).Reference(tracker, element).Reference(tracker, changed);
        reader.Fields[(tracker.Address, "_object")] = Ref(element, elementType);
        reader.Fields[(tracker.Address, "Changed")] = Ref(changed, "System.EventHandler");
        if (subscribers.Length == 1)
        {
            reader.Fields[(changed.Address, "_invocationList")] = new ObjectValue(ObjectValueKind.Null);
            builder.Reference(changed, subscribers[0].Target);
            reader.Fields[(changed.Address, "_target")] = Ref(subscribers[0].Target, subscribers[0].Type);
            return tracker;
        }

        var list = builder.Array("System.Object[]", subscribers.Length, 8, references: true);
        builder.Reference(changed, list);
        reader.Fields[(changed.Address, "_invocationList")] = new ObjectValue(ObjectValueKind.Array) { Address = list.Address, TypeName = "System.Object[]" };
        reader.Fields[(changed.Address, "_invocationCount")] = new ObjectValue(ObjectValueKind.Integer) { Integer = subscribers.Length };
        var items = new List<ObjectValue>();
        foreach (var (target, type) in subscribers)
        {
            var single = builder.Object("System.EventHandler", 64, typeKind: TypeKind.Delegate);
            builder.Reference(list, single).Reference(single, target);
            reader.Fields[(single.Address, "_target")] = Ref(target, type);
            items.Add(Ref(single, "System.EventHandler"));
        }

        reader.Arrays[list.Address] = [.. items];
        return tracker;
    }

    private static InspectionResult Run(string name, HeapGraph graph, IObjectReader reader)
    {
        var inspection = InspectionCatalog.Find(name).ShouldNotBeNull();
        inspection.NotApplicable(graph).ShouldBeNull();
        return inspection.Run(new InspectionContext(graph, s_info, reader, null, Ct, Reachable: Reachability.Compute(graph, Ct)));
    }

    private static List<string?[]> Rows(InspectionResult result)
    {
        var rows = new List<string?[]>();
        for (var i = 0; i < result.Rows.Count; i++)
        {
            var cells = new string?[result.Rows.Columns.Count];
            result.Rows.FormatRow(i, cells);
            rows.Add(cells);
        }

        return rows;
    }

    private static ObjectValue Ref(SyntheticObject target, string type) => new(ObjectValueKind.Reference) { Address = target.Address, TypeName = type };

    /// <summary>Answers fields, array elements and interfaces from tables; a field not in its table cannot be read.</summary>
    private sealed class FakeReader : IObjectReader
    {
        public Dictionary<(ulong Address, string Path), ObjectValue> Fields { get; } = [];

        /// <summary>The elements of an array of references.</summary>
        public Dictionary<ulong, ObjectValue[]> Arrays { get; } = [];

        /// <summary>The type of an object whose interfaces are asked for.</summary>
        public Dictionary<ulong, string> TypeOf { get; } = [];

        /// <summary>The interfaces of a type; a type missing here cannot be read.</summary>
        public Dictionary<string, string[]> Interfaces { get; } = new(StringComparer.Ordinal);

        public IReadOnlyList<ObjectField> ReadFields(ulong address, int maxElements, int maxText, CancellationToken cancellationToken) =>
            [.. (Arrays.GetValueOrDefault(address) ?? []).Take(maxElements).Select((v, i) => new ObjectField($"[{i}]", "System.Object", v, []))];

        public ObjectValue? ReadField(ulong address, string path, int maxText = 1000) => Fields.GetValueOrDefault((address, path));

        public IReadOnlyList<string>? ReadInterfaces(ulong address) =>
            TypeOf.TryGetValue(address, out var type) && Interfaces.TryGetValue(type, out var interfaces) ? interfaces : null;

        public string? ReadString(ulong address, int maxLength) => null;

        public void ReadStrings(IReadOnlyList<ulong> addresses, int maxLength, Action<int, string?> onEach, CancellationToken cancellationToken)
        {
            for (var i = 0; i < addresses.Count; i++)
            {
                onEach(i, null);
            }
        }

        public void ReadStringPieces(IReadOnlyList<ulong> addresses, StringPieceHandler onPiece, CancellationToken cancellationToken)
        {
        }

        public IReadOnlyDictionary<ulong, string> ReadReferencePaths(ulong address, int maxElements, CancellationToken cancellationToken) => new Dictionary<ulong, string>();
    }
}
