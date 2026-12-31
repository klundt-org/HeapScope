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

namespace HeapScope.Core;

/// <summary>Descriptive metadata of a snapshot. Never contains snapshot contents.</summary>
/// <param name="Kind">The kind of file the snapshot came from.</param>
/// <param name="SourcePath">Full path of the snapshot file, or a descriptive name for synthetic snapshots.</param>
/// <param name="ProcessName">Name of the captured process, when known.</param>
/// <param name="ProcessId">Id of the captured process, when known.</param>
/// <param name="RuntimeVersion">Version of the .NET runtime in the captured process, when known.</param>
/// <param name="PointerSize">Pointer size of the captured process in bytes.</param>
/// <param name="CapturedAtUtc">When the snapshot was captured, when known.</param>
/// <param name="FreeBytes">
/// Free space (the GC's free objects) per heap kind, indexed by <see cref="Graph.HeapKind"/>, for the fragmentation
/// summary; null when unknown (older index caches, snapshots without segments).
/// </param>
/// <param name="Facts">What the loader recorded beyond the graph; none for older index caches.</param>
public sealed record SnapshotInfo(
    SnapshotKind Kind,
    string SourcePath,
    string? ProcessName = null,
    int? ProcessId = null,
    string? RuntimeVersion = null,
    int PointerSize = 8,
    DateTimeOffset? CapturedAtUtc = null,
    IReadOnlyList<long>? FreeBytes = null,
    SnapshotFacts Facts = SnapshotFacts.None)
{
    /// <summary>True when both snapshots recorded their own time and this one is the later.</summary>
    public bool CapturedAfter(SnapshotInfo other) => IsLater(other) && !TimeFromFile(other);

    /// <summary>
    /// True when this one is the later going by a file's time, which a copy changes (<see cref="SnapshotFacts.CaptureTimeFromFile"/>; a
    /// Linux core dump records none): a reason to warn, never to refuse.
    /// </summary>
    public bool FileIsLater(SnapshotInfo other) => IsLater(other) && TimeFromFile(other);

    private bool IsLater(SnapshotInfo other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return CapturedAtUtc is { } mine && other.CapturedAtUtc is { } theirs && mine > theirs;
    }

    private bool TimeFromFile(SnapshotInfo other) => (Facts | other.Facts).HasFlag(SnapshotFacts.CaptureTimeFromFile);
}

/// <summary>
/// Facts a loader records beyond the graph: an inspection that needs one is unavailable without it (ADR-020),
/// for example on an index cache written before the loader recorded it.
/// </summary>
[Flags]
public enum SnapshotFacts
{
    None = 0,

    /// <summary>Free space per heap kind (<see cref="SnapshotInfo.FreeBytes"/>).</summary>
    FreeSpace = 1 << 0,

    /// <summary>Arrays of references are marked (<see cref="Graph.TypeKind.ReferenceArray"/>).</summary>
    ReferenceArrayMarks = 1 << 1,

    /// <summary>
    /// Objects registered for finalization carry <see cref="Graph.ObjectFlags.HasFinalizer"/>. A
    /// gcdump does not record registrations, so a finalizable count there would silently be zero.
    /// </summary>
    FinalizerRegistrations = 1 << 2,

    /// <summary>
    /// <see cref="SnapshotInfo.CapturedAtUtc"/> is the file's write time, not a time the dump recorded (a Linux or macOS core file records none), so a copy of the file can change it.
    /// </summary>
    CaptureTimeFromFile = 1 << 3,

    /// <summary>
    /// A full dump's GC handles are all there. Without it, as in a cache from before loader version 5, an object held
    /// only by a handle can look unreachable. A gcdump does not need it.
    /// </summary>
    HandlesChecked = 1 << 5,

    /// <summary>
    /// A full dump's static fields could be read: the runtime's own (System.Private.CoreLib's) reference statics are there. Without it,
    /// as in a heap dump of .NET 7 or 8 written on Windows, which leaves out the memory statics are kept in, or a cache from before loader
    /// version 7, an object held only by a static field can look unreachable. A gcdump does not need it.
    /// </summary>
    StaticsChecked = 1 << 6,
}
