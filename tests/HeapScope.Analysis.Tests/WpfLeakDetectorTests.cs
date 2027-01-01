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
    public void Handlers_piling_up_on_an_element_in_use_count_and_a_few_helpers_or_live_subscribers_do_not()
    {
        // Review of 4.12 L29: closed views' view models still watching the main window, which the app keeps.
        var builder = new SyntheticGraphBuilder();
        var reader = new FakeReader();
        var descriptor = Holder(builder, "System.Collections.Generic.Dictionary<System.Windows.DependencyObject, MS.Internal.ComponentModel.PropertyChangeTracker>");
        var window = Holder(builder, "App.MainWindow");
        SyntheticObject Shown(string type)
        {
            var element = Element(builder, type, 400);
            builder.Reference(window, element);
            return element;
        }

        (SyntheticObject, string)[] Only(string type, int count) =>
            [.. Enumerable.Range(0, count).Select(_ => (builder.Object(type, 48, module: "App.dll"), type))];

        // The pile-up: 12 view models only WPF keeps on one shell in use.
        Tracker(builder, reader, descriptor, Shown("App.Shell"), "App.Shell", Only("App.ClosedViewModel", 12));

        // Under the threshold: 9 behaviors on one element in use, and 6 and 6 of two types on another.
        Tracker(builder, reader, descriptor, Shown("System.Windows.Controls.TextBox"), "System.Windows.Controls.TextBox", Only("App.Behavior", WpfValueChangedHandlersDetector.MinPerElement - 1));
        Tracker(builder, reader, descriptor, Shown("System.Windows.Controls.Grid"), "System.Windows.Controls.Grid", [.. Only("App.First", 6), .. Only("App.Second", 6)]);

        // 15 open views' view models the app keeps, on another shell in use.
        var open = Only("App.OpenViewModel", 15);
        foreach (var (model, _) in open)
        {
            builder.Reference(window, model);
        }

        Tracker(builder, reader, descriptor, Shown("App.Shell"), "App.Shell", open);

        var graph = builder.Build();
        var result = Run("wpf-value-changed-handlers", graph, reader);

        Rows(result).Select(r => string.Join(" | ", r.Take(4))).ShouldBe(["App.ClosedViewModel | 12 | 576 | on App.Shell, still in use (1)"], "the detail counts elements");
        result.Counts.ShouldBe(new InspectionCounts(4, 3, ListsRows: true), "only the shell's tracker is reported");
        result.Unread.ShouldBe(new InspectionUnread(0, 4, "WPF change trackers"));
        var basis = result.Basis.ShouldNotBeNull();
        basis.ShouldContain("12 subscribers (12 handlers) piled up in 1 groups on 1 elements (10+ of one type on one element): App.ClosedViewModel x12 (12 handlers) on App.Shell 0x");
        basis.ShouldContain("21 handlers in 3 groups under 10 (live, left out), largest first: App.Behavior x9 (9 handlers) on System.Windows.Controls.TextBox 0x");
        basis.ShouldContain("15 whose element the app still reaches with its subscriber or a static method (live, left out)");

        // The rule's provenance, logged with every run.
        var inspection = InspectionCatalog.Find("wpf-value-changed-handlers").ShouldNotBeNull();
        (inspection.Version, inspection.Parameters).ShouldBe((3, "MinObjects=10;MinPerElement=10;MaxHandlers=1024;Holder=" + RuntimeLayouts.Wpf.PropertyChangeTracker + ";Counted=kept only by WPF"));
    }

    [Fact]
    public void The_wpf_detectors_need_the_statics_since_every_holder_hangs_off_one()
    {
        // A heap dump of .NET 7 or 8 taken on Windows has no statics: every holder would look unreachable and the answer be "0 found".
        InspectionCatalog.All.Where(i => i.Name.StartsWith("wpf-", StringComparison.Ordinal))
            .ShouldAllBe(i => i.RequiresFacts == SnapshotFacts.StaticsChecked && i.ReadsThroughStatics == "finds what WPF keeps through its static fields");
    }

    [Fact]
    public void Where_wpf_interfaces_cannot_be_read_helpers_holding_live_objects_are_unread_not_piled()
    {
        // A dump opened where PresentationCore's metadata is missing: the reader answers without WPF's interfaces, not with null.
        var builder = new SyntheticGraphBuilder();
        var reader = new FakeReader();
        var descriptor = Holder(builder, "System.Collections.Generic.Dictionary<System.Windows.DependencyObject, MS.Internal.ComponentModel.PropertyChangeTracker>");
        var window = Holder(builder, "App.MainWindow");
        var shell = Element(builder, "App.Shell", 400);
        builder.Reference(window, shell);
        reader.TypeOf[shell.Address] = "App.Shell";
        reader.Interfaces["App.Shell"] = [];
        reader.Interfaces["App.ItemView"] = [];

        // 12 helpers each holding a live item view, which cannot be told from an element; 12 holding a live column, known by name.
        var grid = Element(builder, "System.Windows.Controls.DataGrid", 400);
        builder.Reference(window, grid);
        Tracker(builder, reader, descriptor, shell, "App.Shell", [.. Enumerable.Range(0, 12).Select(_ =>
        {
            var view = builder.Object("App.ItemView", 200, module: "App.dll");
            builder.Reference(window, view);
            reader.TypeOf[view.Address] = "App.ItemView";
            var helper = builder.Object("App.ItemHelper", 32, module: "App.dll");
            builder.Reference(helper, view);
            return (helper, "App.ItemHelper");
        })]);
        Tracker(builder, reader, descriptor, grid, "System.Windows.Controls.DataGrid", [.. Enumerable.Range(0, 12).Select(_ =>
        {
            var column = builder.Object("System.Windows.Controls.DataGridTextColumn", 96, module: "PresentationFramework.dll");
            builder.Reference(grid, column);
            var helper = builder.Object("App.ColumnWidthHelper", 32, module: "App.dll");
            builder.Reference(helper, column);
            return (helper, "App.ColumnWidthHelper");
        })]);

        var result = Run("wpf-value-changed-handlers", builder.Build(), reader);

        Rows(result).ShouldBeEmpty();
        var basis = result.Basis.ShouldNotBeNull();
        basis.ShouldContain("0 whose closure or delegate could not be traced to its object and 12 whose object holds a type whose interfaces could not be read (unread; WPF's interfaces not readable in this dump, 2 watched elements asked)");
        basis.ShouldContain(", holding System.Windows.Controls.DataGridTextColumn x12");
        result.Note.ShouldNotBeNull().ShouldContain("12 handlers on elements still in use could not be traced");
        result.Note.ShouldContain("WPF's type information could not be read in this dump, so helpers could not be told from handlers piling up. Open the dump with HeapScope on Windows");
    }

    [Fact]
    public void On_an_element_in_use_a_subscriber_is_judged_by_its_owner_and_one_serving_another_live_element_or_watching_twice_is_not_piled()
    {
        var builder = new SyntheticGraphBuilder();
        var reader = new FakeReader();
        var descriptor = Holder(builder, "System.Collections.Generic.Dictionary<System.Windows.DependencyObject, MS.Internal.ComponentModel.PropertyChangeTracker>");
        var window = Holder(builder, "App.MainWindow");
        SyntheticObject Shown(string type)
        {
            var element = Element(builder, type, 400);
            builder.Reference(window, element);
            return element;
        }

        SyntheticObject Closure(SyntheticObject? owner)
        {
            // A closure holds what it captures: a local, and the object it was made in unless made in a static method.
            var closure = builder.Object("App.ToolbarView+<>c__DisplayClass4_0", 32, module: "App.dll");
            reader.Fields[(closure.Address, "index")] = new ObjectValue(ObjectValueKind.Integer) { Integer = 1 };
            if (owner is { } o)
            {
                builder.Reference(closure, o);
                reader.Fields[(closure.Address, "<>4__this")] = Ref(o, "App.ToolbarView");
            }

            return closure;
        }

        // 12 closures made in a loop of a view the app still shows: live.
        var toolbar = builder.Object("App.ToolbarView", 64, module: "App.dll");
        builder.Reference(window, toolbar);
        Tracker(builder, reader, descriptor, Shown("App.Shell"), "App.Shell", [.. Enumerable.Range(0, 12).Select(_ => (Closure(toolbar), "App.ToolbarView+<>c__DisplayClass4_0"))]);

        // 12 closures, each made in a view model of a view closed long ago: the view models piled up, counted under their type.
        Tracker(builder, reader, descriptor, Shown("App.Shell"), "App.Shell", [.. Enumerable.Range(0, 12).Select(_ => (Closure(builder.Object("App.ToolbarView", 64, module: "App.dll")), "App.ToolbarView+<>c__DisplayClass4_0"))]);

        // 12 closures made in a static method: nothing to name, left out.
        Tracker(builder, reader, descriptor, Shown("App.Shell"), "App.Shell", [.. Enumerable.Range(0, 12).Select(_ => (Closure(null), "App.ToolbarView+<>c__DisplayClass4_0"))]);

        // 12 helpers, one per column of a grid the app shows: each holds its live column, so each serves it.
        var grid = Shown("System.Windows.Controls.DataGrid");
        var helpers = Enumerable.Range(0, 12).Select(_ =>
        {
            var column = builder.Object("System.Windows.Controls.DataGridTextColumn", 96, module: "PresentationFramework.dll");
            builder.Reference(grid, column);
            var helper = builder.Object("App.ColumnWidthHelper", 32, module: "App.dll");
            builder.Reference(helper, column);
            return (helper, "App.ColumnWidthHelper");
        });
        Tracker(builder, reader, descriptor, grid, "System.Windows.Controls.DataGrid", [.. helpers]);

        // 6 view models each watching twice (12 handlers): 6 subscribers, under the threshold.
        var twice = Enumerable.Range(0, 6).Select(_ => builder.Object("App.TwiceViewModel", 48, module: "App.dll")).ToList();
        Tracker(builder, reader, descriptor, Shown("App.Shell"), "App.Shell", [.. twice.Concat(twice).Select(m => (m, "App.TwiceViewModel"))]);

        // One type on both sides: 20 open view models the app keeps and 11 closed ones only WPF keeps, on one shell.
        var mixed = Enumerable.Range(0, 31).Select(_ => builder.Object("App.OrderViewModel", 40, module: "App.dll")).ToList();
        foreach (var open in mixed.Take(20))
        {
            builder.Reference(window, open);
        }

        Tracker(builder, reader, descriptor, Shown("App.Shell"), "App.Shell", [.. mixed.Select(m => (m, "App.OrderViewModel"))]);

        // 12 closures whose object could not be read: unread, never taken for "made without an object".
        Tracker(builder, reader, descriptor, Shown("App.Shell"), "App.Shell", [.. Enumerable.Range(0, 12).Select(_ =>
        {
            var closure = builder.Object("App.ToolbarView+<>c__DisplayClass4_0", 32, module: "App.dll");
            reader.Fields[(closure.Address, "<>4__this")] = new ObjectValue(ObjectValueKind.Unknown);
            return (closure, "App.ToolbarView+<>c__DisplayClass4_0");
        })]);

        // 12 closures whose fields could not be read at all (a type the reader cannot resolve): unread too.
        Tracker(builder, reader, descriptor, Shown("App.Shell"), "App.Shell", [.. Enumerable.Range(0, 12).Select(_ => (builder.Object("App.ToolbarView+<>c__DisplayClass4_0", 32, module: "App.dll"), "App.ToolbarView+<>c__DisplayClass4_0"))]);

        // 12 helpers each holding a live object whose interfaces could not be read, and 12 whose reader fails: not checked, not piled.
        foreach (var (type, fails) in new[] { ("App.Mystery", false), ("App.Broken", true) })
        {
            Tracker(builder, reader, descriptor, Shown("App.Shell"), "App.Shell", [.. Enumerable.Range(0, 12).Select(_ =>
            {
                var held = builder.Object(type, 40, module: "App.dll");
                builder.Reference(window, held);
                reader.TypeOf[held.Address] = type;
                var helper = builder.Object(type + "Helper", 32, module: "App.dll");
                builder.Reference(helper, held);
                return (helper, type + "Helper");
            })]);
            if (fails)
            {
                reader.Failing.Add(type);
            }
        }

        // 12 closed view models each holding a shared brush the app keeps, and the shell they watch (an input element itself):
        // neither is another element, so they still pile up.
        var brush = builder.Object("System.Windows.Media.SolidColorBrush", 64, module: "PresentationCore.dll");
        builder.Reference(window, brush);
        reader.TypeOf[brush.Address] = "System.Windows.Media.SolidColorBrush";
        reader.Interfaces["System.Windows.Media.SolidColorBrush"] = ["System.ComponentModel.ISupportInitialize", "System.Windows.Media.Animation.IAnimatable"];
        var watchedShell = Shown("App.Shell");
        reader.TypeOf[watchedShell.Address] = "App.Shell";
        reader.Interfaces["App.Shell"] = ["System.Windows.IInputElement"];
        Tracker(builder, reader, descriptor, watchedShell, "App.Shell", [.. Enumerable.Range(0, 12).Select(_ =>
        {
            var model = builder.Object("App.StatusViewModel", 48, module: "App.dll");
            builder.Reference(model, brush).Reference(model, watchedShell);
            return (model, "App.StatusViewModel");
        })]);

        // 12 helpers each holding an item view of the app's own (an input element by its interfaces, not by its library): serving.
        Tracker(builder, reader, descriptor, Shown("App.Shell"), "App.Shell", [.. Enumerable.Range(0, 12).Select(_ =>
        {
            var view = builder.Object("App.ItemView", 200, module: "App.dll");
            builder.Reference(window, view);
            reader.TypeOf[view.Address] = "App.ItemView";
            var helper = builder.Object("App.ItemHelper", 32, module: "App.dll");
            builder.Reference(helper, view);
            return (helper, "App.ItemHelper");
        })]);
        reader.Interfaces["App.ItemView"] = ["System.Windows.IInputElement"];

        // 12 delegates wrapped as targets, each calling a closed view model: judged by the view model.
        Tracker(builder, reader, descriptor, Shown("App.Shell"), "App.Shell", [.. Enumerable.Range(0, 12).Select(_ =>
        {
            var model = builder.Object("App.EditorViewModel", 48, module: "App.dll");
            var inner = builder.Object("System.Action", 64, typeKind: TypeKind.Delegate);
            builder.Reference(inner, model);
            reader.Fields[(inner.Address, "_target")] = Ref(model, "App.EditorViewModel");
            return (inner, "System.Action");
        })]);

        var result = Run("wpf-value-changed-handlers", builder.Build(), reader);

        Rows(result).Select(r => string.Join(" | ", r.Take(4))).ShouldBe(
        [
            "App.EditorViewModel | 12 | 576 | on App.Shell, still in use (1)",
            "App.StatusViewModel | 12 | 576 | on App.Shell, still in use (1)",
            "App.ToolbarView | 12 | 768 | on App.Shell, still in use (1)",
            "App.OrderViewModel | 11 | 440 | on App.Shell, still in use (1)",
        ]);
        var basis = result.Basis.ShouldNotBeNull();
        basis.ShouldContain("24 whose closure or delegate could not be traced to its object and 24 whose object holds a type whose interfaces could not be read (unread; WPF's interfaces read, ");
        basis.ShouldContain("closures or delegates whose object the app reaches 12 (App.ToolbarView on App.Shell 0x");
        basis.ShouldContain("holding another WPF element the app reaches 24 (");
        basis.ShouldContain(", holding System.Windows.Controls.DataGridTextColumn x12");
        basis.ShouldContain(", holding App.ItemView x12");
        basis.ShouldContain("closures made without an object or delegates to a static method 12 (App.ToolbarView+<>c__DisplayClass4_0 on App.Shell 0x");
        basis.ShouldContain("47 subscribers (47 handlers) piled up in 4 groups on 4 elements");
        basis.ShouldContain("12 handlers in 1 groups under 10 (live, left out), largest first: App.TwiceViewModel x6 (12 handlers)");
        basis.ShouldContain("20 whose element the app still reaches with its subscriber or a static method");
        result.Note.ShouldNotBeNull().ShouldContain("48 handlers on elements still in use could not be traced to the object they were made in, or what it holds could not be read, so they were not checked.");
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

        /// <summary>An array's elements, or an object's fields from <see cref="Fields"/> (a closure's, as the detector lists them).</summary>
        public IReadOnlyList<ObjectField> ReadFields(ulong address, int maxElements, int maxText, CancellationToken cancellationToken) =>
            Arrays.TryGetValue(address, out var items)
                ? [.. items.Take(maxElements).Select((v, i) => new ObjectField($"[{i}]", "System.Object", v, []))]
                : [.. Fields.Where(f => f.Key.Address == address).Select(f => new ObjectField(f.Key.Path, "System.Object", f.Value, []))];

        public ObjectValue? ReadField(ulong address, string path, int maxText = 1000) => Fields.GetValueOrDefault((address, path));

        /// <summary>Types whose interfaces the reader fails to read, as ClrMD can on odd metadata.</summary>
        public HashSet<string> Failing { get; } = new(StringComparer.Ordinal);

        public IReadOnlyList<string>? ReadInterfaces(ulong address) =>
            TypeOf.TryGetValue(address, out var type) && Failing.Contains(type) ? throw new InvalidOperationException("metadata")
            : TypeOf.TryGetValue(address, out type) && Interfaces.TryGetValue(type, out var interfaces) ? interfaces : null;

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
