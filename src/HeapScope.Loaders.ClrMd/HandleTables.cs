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

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using HeapScope.Core;
using HeapScope.Core.Loading;
using Microsoft.Diagnostics.Runtime;

namespace HeapScope.Loaders.ClrMd;

/// <summary>A GC handle the runtime's own walk leaves out, by address only: it was read through another target.</summary>
/// <param name="IsStrong">Whether a ref-counted handle holds its object.</param>
internal readonly record struct LeftOutHandle(ulong Address, ClrHandleKind Kind, ulong Object, ulong Dependent, bool IsStrong);

/// <summary>
/// The GC handles of a Server GC process whose heap count changed. The runtime keeps one handle table per
/// processor and the debugging library walks one per heap the process has at that moment; since DATAS (on by default in .NET 9 and 10
/// with Server GC) the heap count goes up and down, so a handle made while there were more heaps was left out, with everything only
/// it holds (a quarter of 12,000, measured at 18 of 24 heaps). The walk is repeated with a reader that shows the number of tables as the
/// heap count for its length. The tables are counted first, by the marks each starts with, and no walk is asked to go past them: the
/// library takes what lies there for a table, and can follow it in a circle for ever, keeping all it reads. The number that drives the
/// walk is found by what it does: shown as none it leaves no handle, and shown as another the walk reads that many tables.
/// .NET 11 walks one table per processor itself, so its own walk reaches the last table.
/// </summary>
internal static class HandleTables
{
    /// <summary>More tables than any target has.</summary>
    private const int MostTables = 1024;

    /// <summary>Entries looked at past the end of a list, for a table after a gap.</summary>
    private const int EntriesPast = 64;

    /// <summary>Places named with their reason when none is the number of tables, for the log.</summary>
    private const int MostReasons = 5;

    /// <summary>Handles of no object a walk may give and still be one: a damaged object, not a place that is no table.</summary>
    private const int MostBadHandles = 16;

    /// <summary>
    /// What a table starts with: a 32-bit flag per kind of handle, 1 for the kinds with a second value (variable, dependent, sized and the
    /// native weak ones), the same for these nine kinds in .NET 8 to 11.
    /// </summary>
    private static ReadOnlySpan<int> Marks => [0, 0, 0, 0, 1, 0, 1, 0, 1];

    /// <summary>The handles left out, and what was done, for the log.</summary>
    internal sealed record Result(IReadOnlyList<LeftOutHandle> LeftOut, HandleWalk Walk);

    /// <param name="processors">The processors the dump records, or null.</param>
    /// <param name="off">Whether the second walk is turned off (<see cref="ClrMdLoaderOptions.SecondHandleWalk"/>).</param>
    public static Result Read(ClrRuntime runtime, string? dacPath, int? processors, bool off, IProgress<LoadProgress>? progress, CancellationToken cancellationToken)
    {
        if (!runtime.Heap.IsServer)
        {
            // Workstation GC has one heap and one table.
            return new Result([], new HandleWalk(HandleWalkOutcome.Complete, 1, 1, processors, 0, "workstation GC, one table"));
        }

        var heaps = runtime.Heap.SubHeaps.Length;
        if (off || dacPath is null)
        {
            return new Result([], new HandleWalk(HandleWalkOutcome.Unknown, heaps, heaps, processors, 0, off ? "the second walk is turned off (Worker:SecondHandleWalk)" : "no second walk without the DAC's file"));
        }

        try
        {
            progress?.Report(new LoadProgress("Reading GC handles", 0, null));
            return Walk(runtime, dacPath, heaps, processors, cancellationToken);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            return new Result([], new HandleWalk(HandleWalkOutcome.Unknown, heaps, heaps, processors, 0, "failed: " + Describe(ex)));
        }
    }

    private static Result Walk(ClrRuntime runtime, string dacPath, int heaps, int? processors, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        var walks = 0;
        var reader = new HeapCountReader(runtime.DataTarget.DataReader);
        using var target = new DataTarget(reader, new DataTargetOptions { FileLocator = LocalOnlyFileLocator.Instance });
        var clr = target.ClrVersions[0];

        // The file the first runtime was created with, which accepted it: the version check was done, or skipped for a build id, there.
        using var second = clr.CreateRuntime(dacPath, ignoreMismatch: true);
        reader.Watch(1, MostTables, IsReadTable);
        ulong[] known = [.. Handles().Select(static h => h.Address).Distinct().Order()];
        var tables = Count(reader.SeenPointers(), reader.PointerSize, Pointer, IsTable);
        if ((known.Length == 0 ? "the walk gave no handle, and a running process has some" : tables.Doubt) is { } uncounted)
        {
            return Told(HandleWalkOutcome.Unknown, heaps, [], "in doubt: " + uncounted);
        }

        if (tables.Walked == tables.Count)
        {
            return Ended([], "its own walk reads them all");
        }

        // The number of tables walked is one of the runtime's own module, or of its GC's, that the walk reads.
        var modules = target.DataReader.EnumerateModules().Where(static m => Path.GetFileName(m.FileName) is { } name
            && (name.Contains("coreclr", StringComparison.OrdinalIgnoreCase) || name.Contains("clrgc", StringComparison.OrdinalIgnoreCase))).Append(clr.ModuleInfo).ToList();
        var places = reader.Seen().Where(p => p.Value == tables.Walked && modules.Any(m => p.Key >= m.ImageBase && p.Key < m.ImageBase + (ulong)Math.Max(0, m.ImageSize))).Select(static p => p.Key).Order().ToList();
        var (at, found, why) = Find(places, tables, Shown, walk => Sort(walk, known, IsObject));
        return found is null
            ? Told(HandleWalkOutcome.Unknown, tables.Walked, [], "in doubt: " + why)
            : Ended(found.LeftOut, string.Create(CultureInfo.InvariantCulture, $"walked again at 0x{at:x}, added {Kinds(found.LeftOut)}; {found.Unnamed} of a kind without a name and {found.Dropped} of no object not used"));

        // A walk of every table counted; with fewer than the processors or the heaps, which each have one, the count is in doubt.
        Result Ended(IReadOnlyList<LeftOutHandle> leftOut, string how) => Told(Judge(tables.Count, heaps, processors, leftOut.Count), tables.Count, leftOut, how
            + (tables.Count < processors ? string.Create(CultureInfo.InvariantCulture, $", in doubt: {tables.Count} tables, fewer than the {processors} processors")
            : tables.Count < heaps ? string.Create(CultureInfo.InvariantCulture, $", in doubt: {tables.Count} tables, fewer than the {heaps} heaps") : string.Empty));

        Result Told(HandleWalkOutcome outcome, int walked, IReadOnlyList<LeftOutHandle> leftOut, string how) => new(
            leftOut,
            new HandleWalk(outcome, heaps, walked, processors, leftOut.Count, string.Create(
                CultureInfo.InvariantCulture,
                $"{known.Length} by the runtime's own walk, which reads {tables.Walked} of {tables.Count} tables in {tables.Arrays} lists; {how}; {walks} walks, {clock.Elapsed.TotalSeconds:N1} s")));

        // Every handle by the count shown, the walk and the token counted.
        IEnumerable<ClrHandle> Handles()
        {
            cancellationToken.ThrowIfCancellationRequested();
            walks++;
            second.FlushCachedData();
            var read = 0;
            foreach (var handle in second.EnumerateHandles())
            {
                if ((++read & 0xFFFF) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                yield return handle;
            }
        }

        // The handles with a count shown, and how many tables the walk read.
        Reading Shown(ulong place, int count)
        {
            try
            {
                reader.Show(place, count);
                reader.Watch(1, MostTables, IsReadTable);
                List<LeftOutHandle> handles = [.. Handles().Select(static h => new LeftOutHandle(h.Address, h.HandleKind, h.Object.Address, h.Dependent.Address, h.IsStrong))];
                return new Reading(handles, Count(reader.SeenPointers(), reader.PointerSize, Pointer, IsTable).Walked);
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
            {
                return new Reading([], 0, Describe(ex));
            }
            finally
            {
                reader.ShowNothing();
            }
        }

        bool IsReadTable(ulong address) => IsTable(address) == true;

        // Null where the address can be a table's and the dump does not have its memory. What follows a list is often no address at all.
        bool? IsTable(ulong address)
        {
            if (address < 0x10000 || address % (ulong)reader.PointerSize != 0 || address >> 48 != 0)
            {
                return false;
            }

            Span<int> marks = stackalloc int[Marks.Length];
            var bytes = MemoryMarshal.AsBytes(marks);
            return runtime.DataTarget.DataReader.Read(address, bytes) == bytes.Length ? marks.SequenceEqual(Marks) : null;
        }

        ulong? Pointer(ulong address) => runtime.DataTarget.DataReader.ReadPointer(address, out var value) ? value : null;

        bool IsObject(ulong address) => address == 0 || runtime.Heap.GetObject(address) is { IsValid: true };
    }

    /// <summary>
    /// The place whose number is the number of tables walked, with the handles of a walk of all of them, or why there is none. No walk is
    /// asked for more tables than were counted.
    /// </summary>
    /// <param name="shown">A walk with a number shown at a place.</param>
    internal static (ulong Place, Sorted? Found, string? Why) Find(IReadOnlyList<ulong> places, Counted tables, Func<ulong, int, Reading> shown, Func<IReadOnlyList<LeftOutHandle>, Sorted> sort)
    {
        var reasons = new List<string>();
        foreach (var place in places)
        {
            if (Refused(place, out var found) is not { } reason)
            {
                return (place, found, null);
            }

            reasons.Add(string.Create(CultureInfo.InvariantCulture, $"0x{place:x} {reason}"));
        }

        var named = string.Join(", ", reasons.Take(MostReasons)) + (reasons.Count > MostReasons ? string.Create(CultureInfo.InvariantCulture, $" and {reasons.Count - MostReasons} more") : string.Empty);
        return (0, null, string.Create(CultureInfo.InvariantCulture, $"none of {places.Count} places is the number of tables walked{(named.Length == 0 ? string.Empty : " (" + named + ")")}"));

        // Shown as none, the number of tables leaves no handle; shown as another, the walk reads that many tables.
        string? Refused(ulong place, out Sorted? found)
        {
            found = null;
            var none = shown(place, 0);
            if (none.Failed is not null || none.Handles.Count > 0)
            {
                return none.Failed is not null ? "shown as 0 failed: " + none.Failed : string.Create(CultureInfo.InvariantCulture, $"shown as 0 left {none.Handles.Count} handles");
            }

            var other = tables.Walked == 1 ? 2 : 1;
            foreach (var count in new[] { other, tables.Count })
            {
                var walk = shown(place, count);
                if (walk.Failed is not null || walk.Tables != count)
                {
                    return string.Create(CultureInfo.InvariantCulture, $"shown as {count} {(walk.Failed is null ? $"read {walk.Tables} tables" : "failed: " + walk.Failed)}");
                }

                if (count == tables.Count)
                {
                    found = sort(walk.Handles);
                }
            }

            return found?.Doubt is { } doubt ? string.Create(CultureInfo.InvariantCulture, $"shown as {tables.Count} gave {doubt}") : null;
        }
    }

    /// <summary>
    /// The number of handle tables: the runtime keeps lists of one pointer per table, all of one length, of which a walk reads the first ones.
    /// </summary>
    /// <param name="read">The pointers to tables a walk read, by where they lie.</param>
    /// <param name="pointer">The pointer at an address, or null where the dump has none.</param>
    /// <param name="isTable">Whether a table lies at an address, or null where one could and the dump does not have it.</param>
    internal static Counted Count(IReadOnlyDictionary<ulong, ulong> read, int pointerSize, Func<ulong, ulong?> pointer, Func<ulong, bool?> isTable)
    {
        var lists = new List<(ulong Start, int Walked)>();
        foreach (var at in read.Keys.Order())
        {
            if (lists.Count > 0 && lists[^1] is var last && at == last.Start + (ulong)(last.Walked * pointerSize))
            {
                lists[^1] = (last.Start, last.Walked + 1);
            }
            else
            {
                lists.Add((at, 1));
            }
        }

        if (lists.Count == 0)
        {
            return new Counted(0, 0, 0, "the walk read no handle table by its marks");
        }

        var (walked, count) = (lists[0].Walked, 0);
        for (var index = 0; index < lists.Count; index++)
        {
            var list = lists[index];
            var tables = new HashSet<ulong>();
            while (tables.Count <= MostTables)
            {
                if (pointer(list.Start + (ulong)(tables.Count * pointerSize)) is not { } table)
                {
                    return new Counted(walked, tables.Count, lists.Count, string.Create(CultureInfo.InvariantCulture, $"the dump does not have the list of handle tables after {tables.Count}"));
                }

                if (isTable(table) is not { } marked)
                {
                    return new Counted(walked, tables.Count, lists.Count, string.Create(CultureInfo.InvariantCulture, $"the dump does not have what can be a handle table after {tables.Count}, at 0x{table:x}"));
                }

                if (!marked || !tables.Add(table))
                {
                    break;
                }
            }

            // A table after a gap: the list did not end there, or the runtime does not fill it as it did.
            var next = index + 1 < lists.Count ? lists[index + 1].Start : ulong.MaxValue;
            for (var past = 1; past <= EntriesPast; past++)
            {
                var slot = list.Start + (ulong)((tables.Count + past) * pointerSize);
                if (slot >= next || pointer(slot) is not { } later)
                {
                    break;
                }

                if (isTable(later) == true && !tables.Contains(later))
                {
                    return new Counted(walked, tables.Count, lists.Count, string.Create(CultureInfo.InvariantCulture, $"a handle table follows {past} entries after the {tables.Count} counted"));
                }
            }

            count = count == 0 ? tables.Count : count;
            if (list.Walked != walked || tables.Count != count || count < walked || count > MostTables)
            {
                return new Counted(walked, count, lists.Count, string.Create(CultureInfo.InvariantCulture, $"a list of {tables.Count} handle tables, {list.Walked} of them walked, beside one of {count}, {walked} walked"));
            }
        }

        return new Counted(walked, count, lists.Count, null);
    }

    /// <summary>The handles of a walk of every table that the runtime's own walk (<paramref name="known"/>, in order) left out.</summary>
    internal static Sorted Sort(IReadOnlyList<LeftOutHandle> walk, ulong[] known, Func<ulong, bool> isObject)
    {
        var leftOut = new List<LeftOutHandle>();
        var (kept, dropped, unnamed) = (0, 0, 0);
        foreach (var handle in walk)
        {
            if (Array.BinarySearch(known, handle.Address) >= 0)
            {
                kept++;
            }
            else if (!Enum.IsDefined(handle.Kind))
            {
                // A kind ClrMD does not name is no root of HeapScope's either (weak interior pointers since .NET 9).
                unnamed++;
            }
            else if (isObject(handle.Object) && isObject(handle.Dependent))
            {
                leftOut.Add(handle);
            }
            else
            {
                dropped++;
            }
        }

        return new Sorted(leftOut, dropped, unnamed, kept < known.Length || (dropped > MostBadHandles && dropped > leftOut.Count)
            ? string.Create(CultureInfo.InvariantCulture, $"{kept} of the runtime's own {known.Length}, {leftOut.Count} more, {dropped} of no object")
            : null);
    }

    /// <summary>What is said of a walk of every table counted: whole unless the process has more heaps, or the dump records more processors.</summary>
    internal static HandleWalkOutcome Judge(int tables, int heaps, int? processors, int added) =>
        tables < heaps || tables < processors ? HandleWalkOutcome.Unknown : added > 0 ? HandleWalkOutcome.Recovered : HandleWalkOutcome.Complete;

    // The handles by kind, for the log.
    private static string Kinds(IReadOnlyList<LeftOutHandle> handles) => handles.Count == 0
        ? "none"
        : string.Join(", ", handles.GroupBy(static h => h.Object == 0 ? "empty" : h.Kind.ToString()).OrderBy(static g => g.Key, StringComparer.Ordinal).Select(static g => string.Create(CultureInfo.InvariantCulture, $"{g.Count()} {g.Key}")));

    // Where an exception came from too: its type alone does not tell an odd dump from a defect of HeapScope's.
    private static string Describe(Exception ex) => $"{ex.GetType().Name} from {ex.TargetSite?.DeclaringType?.Name}.{ex.TargetSite?.Name}: {ex.Message}";

    /// <param name="Walked">The tables of each list the walk read.</param>
    /// <param name="Count">The tables of each list.</param>
    /// <param name="Arrays">The lists.</param>
    /// <param name="Doubt">Why the count cannot be relied on, for the log, or null.</param>
    internal readonly record struct Counted(int Walked, int Count, int Arrays, string? Doubt);

    /// <summary>A walk with a number shown: its handles, the tables of each list it read, and why it failed, or null.</summary>
    internal sealed record Reading(IReadOnlyList<LeftOutHandle> Handles, int Tables, string? Failed = null);

    /// <summary>The handles a walk added, how many of its others had objects that are none of the heap's, and how many a kind without a name.</summary>
    /// <param name="Doubt">Why the walk cannot be relied on, for the log, or null.</param>
    internal sealed record Sorted(IReadOnlyList<LeftOutHandle> LeftOut, int Dropped, int Unnamed, string? Doubt);
}
