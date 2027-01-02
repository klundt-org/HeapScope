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
using HeapScope.Application.Snapshots;
using HeapScope.Contracts;

namespace HeapScope.UI.ViewModels;

/// <summary>A choice of baseline for what measures growth in one snapshot: another open snapshot, or none.</summary>
public sealed record BaselineChoice(string Text, SnapshotHandle? Snapshot)
{
    public override string ToString() => Text;

    /// <summary>"None", then the snapshots of <paramref name="open"/> other than <paramref name="snapshot"/>, latest first; only "None" for no snapshot.</summary>
    public static IReadOnlyList<BaselineChoice> For(SnapshotHandle? snapshot, IEnumerable<SnapshotHandle> open) =>
    [
        new("None", null),
        .. open.Where(s => snapshot is not null && s != snapshot && !s.IsClosed)
            .OrderByDescending(static s => s.Descriptor.CapturedAtUtc ?? DateTimeOffset.MinValue)
            .Select(static s => new BaselineChoice(
                string.Create(CultureInfo.CurrentCulture, $"{Path.GetFileName(s.Path)}{(s.Descriptor.CapturedAtUtc is { } at ? $" ({at.ToLocalTime():g})" : string.Empty)}"),
                s)),
    ];

    /// <summary>The latest earlier capture of the process of <paramref name="snapshot"/>, else "None".</summary>
    public static BaselineChoice Default(SnapshotHandle? snapshot, IReadOnlyList<BaselineChoice> choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        return (snapshot is null ? null : choices.FirstOrDefault(c => c.Snapshot is { } other && IsEarlierOfSameProcess(other.Descriptor, snapshot.Descriptor))) ?? choices[0];
    }

    /// <summary>
    /// Whether <paramref name="candidate"/> is an earlier capture of the process of <paramref name="mine"/>: the same
    /// process id when both dumps record one, else the same process name (dumps record no start time, and
    /// an earlier capture time rules out most reused ids). A time that is only a file's time (a copied dump) orders
    /// nothing, as on the Compare tab, so no default is chosen then.
    /// </summary>
    internal static bool IsEarlierOfSameProcess(SnapshotDescriptor candidate, SnapshotDescriptor mine) =>
        !candidate.CaptureTimeFromFile && !mine.CaptureTimeFromFile
        && candidate.CapturedAtUtc is { } then && mine.CapturedAtUtc is { } now && then < now
        && (candidate.ProcessId is { } id && mine.ProcessId is { } myId
            ? id == myId && (candidate.ProcessName is null || mine.ProcessName is null || candidate.ProcessName == mine.ProcessName)
            : candidate.ProcessName is not null && candidate.ProcessName == mine.ProcessName);
}
