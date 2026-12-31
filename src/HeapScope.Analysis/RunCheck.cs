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
using HeapScope.Core.Graph;

namespace HeapScope.Analysis;

/// <summary>
/// Whether two dumps with one process id are of one run of the process, from the baseline's frozen objects: in one run they never
/// move or die, so most must be at their addresses. A process id says nothing of it: a container's main process is always process 1.
/// </summary>
/// <param name="Frozen">Frozen objects of the baseline. A dump of .NET 6 or 7 has none: the runtime makes them from .NET 8 on.</param>
/// <param name="Kept">Those found at their address in the current dump.</param>
public readonly record struct RunCheck(long Frozen, long Kept)
{
    /// <summary>Fewer frozen objects than this decide nothing.</summary>
    private const int MinFrozen = 20;

    /// <summary>Whether a baseline has too few frozen objects for the check, whatever it is compared with.</summary>
    public static bool TooFewFrozen(HeapGraph baseline)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        return new RunCheck(baseline.HeapKinds.Span.Count(HeapKind.Frozen), 0).CannotTell;
    }

    /// <summary>Too few frozen objects to go by, so the dumps may be of one run or of two: say so, never take it for one.</summary>
    public bool CannotTell => Frozen < MinFrozen;

    /// <summary>So few frozen objects are at their addresses that the dumps are of two runs.</summary>
    public bool IsAnotherRun => !CannotTell && Kept * 2 < Frozen;

    /// <summary>The outcome and what it rests on, for the log.</summary>
    public string Basis => string.Create(
        CultureInfo.InvariantCulture,
        $"{(CannotTell ? "cannot tell whether one run" : IsAnotherRun ? "another run" : "one run")} ({Kept} of the baseline's {Frozen} frozen objects at their address)");

    /// <summary>The check from the frozen objects alone: no match of the whole heaps and no memory for one.</summary>
    public static RunCheck Of(HeapGraph baseline, HeapGraph current)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(current);
        var kinds = baseline.HeapKinds.Span;
        var addresses = baseline.Addresses.Span;
        var types = baseline.TypeIndices.Span;
        var currentAddresses = current.Addresses.Span;
        long frozen = 0, kept = 0;
        for (var o = 0; o < kinds.Length; o++)
        {
            if (kinds[o] != HeapKind.Frozen)
            {
                continue;
            }

            frozen++;
            var at = currentAddresses.BinarySearch(addresses[o]);
            if (at >= 0 && current.HeapKinds.Span[at] == HeapKind.Frozen
                && current.Types.MethodTables.Span[current.TypeIndices.Span[at]] == baseline.Types.MethodTables.Span[types[o]]
                && current.GetSize(at) == baseline.GetSize(o))
            {
                kept++;
            }
        }

        return new RunCheck(frozen, kept);
    }
}
