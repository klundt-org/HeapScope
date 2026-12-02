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
using System.Windows.Threading;
using Fixtures.Leaks;

namespace Fixtures.LeakyWpf;

/// <summary>
/// Usage: LeakyWpf [--leak all|none|binding,collection,dp,xname,pileup] [--count N] [--clean] [--live] [--parent-pid PID]. Makes each WPF leak
/// N times on its own dispatcher (an STA thread, no window shown), or with --clean the same work done right, and with --live the
/// same patterns N times still in use (look-alikes no detector may count), then prints
/// "READY pid=&lt;pid&gt;" and keeps its dispatcher running until killed or its parent exits, so a test can capture a dump.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ParentWatch.ExitWhenParentExits(Arg(args, "--parent-pid") is { } parent ? int.Parse(parent, CultureInfo.InvariantCulture) : null);
        var count = Arg(args, "--count") is { } n ? int.Parse(n, CultureInfo.InvariantCulture) : 1000;
        var clean = args.Contains("--clean");
        var names = (Arg(args, "--leak") ?? "all") switch
        {
            "all" => WpfLeaks.Names,
            "none" => [],
            var list => list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        };

        foreach (var name in names)
        {
            if (!WpfLeaks.Make(name, count, clean))
            {
                Console.Error.WriteLine($"Unknown leak '{name}'. Known: {string.Join(", ", WpfLeaks.Names)}.");
                return 64;
            }
        }

        if (args.Contains("--live"))
        {
            WpfLeaks.MakeLive(count);
        }

        // Bindings attach and weak event managers clean up on the dispatcher: let it run its queue before collecting.
        WpfLeaks.Settle();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        WpfLeaks.Settle();
        Console.WriteLine($"READY pid={Environment.ProcessId}");
        Dispatcher.Run();
        return 0;
    }

    private static string? Arg(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
