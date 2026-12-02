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

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;

namespace Fixtures.LeakyWpf;

/// <summary>
/// The WPF leaks, each made N times with nothing of the fixture's own keeping its objects: what stays alive is kept by WPF. Clean
/// does the same work the way that lets go. The types are named so a detector's row says which leak it found.
/// </summary>
internal static class WpfLeaks
{
    public static readonly string[] Names = ["binding", "collection", "dp", "xname", "pileup"];

    // The x:Name leak's host stays alive, as a window's root would; its elements leave the tree but stay in its name scope.
    private static StackPanel? s_nameHost;

    // The pile-up's element stays in use, as a main window would; the view models of views closed long ago still watch it.
    private static TextBlock? s_shell;

    public static bool Make(string name, int count, bool clean)
    {
        switch (name)
        {
            case "binding":
                Bindings(count, clean);
                return true;
            case "collection":
                CollectionBindings(count, clean);
                return true;
            case "dp":
                DescriptorHandlers(count, clean);
                return true;
            case "xname":
                Names_(count, clean);
                return true;
            case "pileup":
                PiledHandlers(count, clean);
                return true;
            default:
                return false;
        }
    }

    // The live look-alikes' host and subscribers, as an open window and its view models would keep them.
    private static StackPanel? s_liveHost;
    private static readonly List<TextWatcher> s_liveWatchers = [];
    private static TextBlock? s_liveShell;
    private static readonly List<OpenViewModel> s_openViewModels = [];

    /// <summary>The behaviors on the live shell that only their handlers keep: fewer than a pile-up.</summary>
    public const int ShellBehaviors = 5;

    /// <summary>
    /// The same patterns, each <paramref name="count"/> times, still in use: bound text blocks, items controls and watched text
    /// blocks in a host that stays alive. WPF holds them the same way it holds the leaks, but the app reaches them too, so a
    /// detector must not count them.
    /// </summary>
    public static void MakeLive(int count)
    {
        s_liveHost ??= new StackPanel();
        var descriptor = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        for (var i = 0; i < count; i++)
        {
            var bound = new TextBlock();
            BindingOperations.SetBinding(bound, TextBlock.TextProperty, new Binding("Name") { Source = new PlainCustomer { Name = "L" + i, View = bound }, Mode = BindingMode.OneWay });
            s_liveHost.Children.Add(bound);

            s_liveHost.Children.Add(new ItemsControl { ItemsSource = new OrderLines { new(i) } });

            var watched = new TextBlock();
            var watcher = new TextWatcher();
            descriptor.AddValueChanged(watched, watcher.OnTextChanged);
            s_liveHost.Children.Add(watched);
            s_liveWatchers.Add(watcher);

            // A helper made per shown element that only its handler keeps: live as long as its element is shown.
            var helped = new TextBlock();
            descriptor.AddValueChanged(helped, new TextWatcher().OnTextChanged);
            s_liveHost.Children.Add(helped);
        }

        // A shell in use watched by the view models of open views, which the app keeps, and by a few behaviors only their
        // handlers keep: neither has piled up.
        s_liveShell ??= new TextBlock();
        s_liveHost.Children.Add(s_liveShell);
        for (var i = 0; i < count; i++)
        {
            var open = new OpenViewModel();
            descriptor.AddValueChanged(s_liveShell, open.OnShellTextChanged);
            s_openViewModels.Add(open);
        }

        for (var i = 0; i < ShellBehaviors; i++)
        {
            descriptor.AddValueChanged(s_liveShell, new ShellBehavior().OnShellTextChanged);
        }

        // A toolbar the app keeps, whose buttons each watch the shell through a lambda made in a loop: a closure per button that
        // only its handler keeps, serving the live toolbar.
        s_liveToolbar ??= new LiveToolbar();
        s_liveToolbar.Watch(s_liveShell, descriptor, FanOut);

        // A grid in use with a helper per column, each watching the grid and holding its column: fan-out, not a pile-up.
        var grid = new DataGrid();
        s_liveHost.Children.Add(grid);
        var width = DependencyPropertyDescriptor.FromProperty(FrameworkElement.WidthProperty, typeof(DataGrid));
        for (var i = 0; i < FanOut; i++)
        {
            var column = new DataGridTextColumn();
            grid.Columns.Add(column);
            width.AddValueChanged(grid, new ColumnHelper(column).OnGridWidthChanged);
        }
    }

    private static LiveToolbar? s_liveToolbar;

    /// <summary>The closures and column helpers on one live element: over the pile-up threshold, and still not a leak.</summary>
    public const int FanOut = 12;

    /// <summary>Runs the dispatcher's queue down to idle.</summary>
    public static void Settle()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => frame.Continue = false);
        Dispatcher.PushFrame(frame);
    }

    /// <summary>A binding to a property of a source without change notification: WPF watches it through its property descriptor.</summary>
    private static void Bindings(int count, bool clean)
    {
        for (var i = 0; i < count; i++)
        {
            var view = new TextBlock();
            object source = clean ? new NotifyingCustomer { Name = "C" + i, View = view } : new PlainCustomer { Name = "C" + i, View = view };
            BindingOperations.SetBinding(view, TextBlock.TextProperty, new Binding("Name") { Source = source, Mode = BindingMode.OneWay });
        }
    }

    /// <summary>An ItemsControl's items from a list without change notification, or an ObservableCollection.</summary>
    private static void CollectionBindings(int count, bool clean)
    {
        for (var i = 0; i < count; i++)
        {
            var view = new ItemsControl();
            view.ItemsSource = clean ? new ObservableCollection<OrderLine> { new(i) } : new OrderLines { new(i) };
        }
    }

    /// <summary>A value-changed handler added through a dependency property's descriptor, and never removed (unless clean).</summary>
    private static void DescriptorHandlers(int count, bool clean)
    {
        var descriptor = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        for (var i = 0; i < count; i++)
        {
            var view = new TextBlock();
            var watcher = new TextWatcher();
            descriptor.AddValueChanged(view, watcher.OnTextChanged);
            if (clean)
            {
                descriptor.RemoveValueChanged(view, watcher.OnTextChanged);
            }
        }
    }

    /// <summary>
    /// A view model per view, each watching the shell (an element still in use) and never removing its handler when its view
    /// closes (unless clean): nothing of the app keeps the view models, but the shell's handlers do.
    /// </summary>
    private static void PiledHandlers(int count, bool clean)
    {
        s_shell ??= new TextBlock();
        var descriptor = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
        for (var i = 0; i < count; i++)
        {
            // Half through a method, half through a lambda made with a local (a closure made in the view model), so the pile is
            // counted under the view model either way.
            var closed = new ClosedViewModel();
            EventHandler handler = i % 2 == 0 ? closed.OnShellTextChanged : closed.Closure(i);
            descriptor.AddValueChanged(s_shell, handler);
            if (clean)
            {
                descriptor.RemoveValueChanged(s_shell, handler);
            }
        }
    }

    /// <summary>Elements registered by name in a host's name scope, then taken out of the tree without unregistering (unless clean).</summary>
    private static void Names_(int count, bool clean)
    {
        s_nameHost ??= new StackPanel();
        NameScope.SetNameScope(s_nameHost, new NameScope());
        for (var i = 0; i < count; i++)
        {
            var name = "OrderButton" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var element = new NamedOrderButton();
            s_nameHost.Children.Add(element);
            s_nameHost.RegisterName(name, element);
            s_nameHost.Children.Remove(element);
            if (clean)
            {
                s_nameHost.UnregisterName(name);
            }
        }
    }
}

/// <summary>A binding source without change notification.</summary>
internal sealed class PlainCustomer
{
    public string Name { get; set; } = string.Empty;

    /// <summary>The view that shows it: kept alive with it.</summary>
    public object? View { get; set; }
}

/// <summary>The same source with change notification, which WPF watches weakly.</summary>
internal sealed class NotifyingCustomer : INotifyPropertyChanged
{
    private string _name = string.Empty;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name
    {
        get => _name;
        set
        {
            _name = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
        }
    }

    public object? View { get; set; }
}

/// <summary>An item of the collection bindings.</summary>
internal sealed record OrderLine(int Number);

/// <summary>A list without change notification.</summary>
internal sealed class OrderLines : List<OrderLine>;

/// <summary>A subscriber to a dependency property's changes.</summary>
internal sealed class TextWatcher
{
    public int Changes { get; private set; }

    public void OnTextChanged(object? sender, EventArgs e) => Changes++;
}

/// <summary>The view model of a view closed long ago, still watching the shell: the pile-up.</summary>
internal sealed class ClosedViewModel
{
    private EventHandler? _handler;

    public int Changes { get; private set; }

    public void OnShellTextChanged(object? sender, EventArgs e) => Changes++;

    /// <summary>A handler from a lambda that captures a local and the view model: a closure made in it, which the view model keeps to remove it later.</summary>
    public EventHandler Closure(int weight) => _handler ??= (_, _) => Changes += weight;
}

/// <summary>The view model of an open view, which the app keeps, watching the shell.</summary>
internal sealed class OpenViewModel
{
    public int Changes { get; private set; }

    public void OnShellTextChanged(object? sender, EventArgs e) => Changes++;
}

/// <summary>A behavior on the shell that only its handler keeps, doing its job while the shell is in use.</summary>
internal sealed class ShellBehavior
{
    public int Changes { get; private set; }

    public void OnShellTextChanged(object? sender, EventArgs e) => Changes++;
}

/// <summary>A toolbar the app keeps, whose buttons watch the shell through lambdas made in a loop (a closure each).</summary>
internal sealed class LiveToolbar
{
    private readonly int[] _widths = new int[64];

    public void Watch(TextBlock shell, DependencyPropertyDescriptor descriptor, int buttons)
    {
        for (var i = 0; i < buttons; i++)
        {
            var button = i;
            descriptor.AddValueChanged(shell, (_, _) => _widths[button]++);
        }
    }
}

/// <summary>A helper per grid column, holding its column and watching the grid.</summary>
internal sealed class ColumnHelper(DataGridColumn column)
{
    public DataGridColumn Column { get; } = column;

    public void OnGridWidthChanged(object? sender, EventArgs e) => Column.Width = DataGridLength.Auto;
}

/// <summary>An element registered by name.</summary>
internal sealed class NamedOrderButton : Button;
