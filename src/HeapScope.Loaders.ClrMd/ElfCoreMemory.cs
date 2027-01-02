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

using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using HeapScope.Core;

namespace HeapScope.Loaders.ClrMd;

/// <summary>
/// What a Linux core dump records of its process's memory: the mapped ranges, which of them are files, and each thread's stack
/// pointer. It records no counts of the system's own, and a range it lists need not have been used.
/// </summary>
/// <param name="IsCut">Whether the file ends before the memory it lists, so a page it does not hold may have been in use.</param>
/// <param name="Evidence">What was left out or not found, for the log.</param>
internal sealed record ElfCoreMemory(IReadOnlyList<MemoryRegion> Regions, IReadOnlyList<ThreadStack> Stacks, bool IsCut, string Evidence)
{
    private const uint LoadSegment = 1;
    private const uint NoteSegment = 4;
    private const uint ThreadStatusNote = 1;
    private const uint MappedFilesNote = 0x46494C45;
    private const uint Executable = 1;
    private const uint AnyAccess = 7;
    private const int ProgramHeaderSize = 56;
    private const ulong PageSize = 4096;

    /// <summary>Where elf_prstatus has rsp on x64, the 20th register, and fs_base, the 22nd, which points at the thread's own data.</summary>
    private const int X64StackPointer = 112 + (19 * 8);
    private const int X64ThreadData = 112 + (21 * 8);

    /// <summary>The most a note segment is read: its thread states and file names take a few hundred bytes each.</summary>
    private const ulong MaxNotes = 256UL << 20;

    /// <summary>Reads the file's own tables; null when it is not a 64-bit Linux core dump or lists no memory.</summary>
    /// <param name="stackPointerOffset">Where a thread's saved state holds its stack pointer (<see cref="StackPointerOffset"/>); null reads none.</param>
    public static ElfCoreMemory? Read(string path, int? stackPointerOffset, CancellationToken cancellationToken)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var length = (ulong)stream.Length;
        Span<byte> header = stackalloc byte[64];
        if (stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length
            || BinaryPrimitives.ReadUInt32BigEndian(header) != 0x7F454C46 || header[4] != 2 || header[5] != 1)
        {
            return null;
        }

        var table = BinaryPrimitives.ReadUInt64LittleEndian(header[0x20..]);
        var entrySize = BinaryPrimitives.ReadUInt16LittleEndian(header[0x36..]);
        ulong count = BinaryPrimitives.ReadUInt16LittleEndian(header[0x38..]);
        Span<byte> entry = stackalloc byte[ProgramHeaderSize];
        if (count == 0xFFFF)
        {
            // More program headers than fit: section header 0's sh_info has the count.
            var sections = BinaryPrimitives.ReadUInt64LittleEndian(header[0x28..]);
            if (sections > length - 64)
            {
                return null;
            }

            stream.Position = (long)sections + 44;
            stream.ReadExactly(entry[..4]);
            count = BinaryPrimitives.ReadUInt32LittleEndian(entry);
        }

        if (entrySize < ProgramHeaderSize || table > length)
        {
            return null;
        }

        count = Math.Min(count, (length - table) / entrySize);
        var loads = new List<(ulong Start, ulong Length, bool Executable)>();
        var files = new List<(ulong Start, ulong End, MemoryRegionKind Kind)>();
        int reserved = 0, notes = 0;
        var reservedBytes = 0UL;
        var cut = false;
        var stacks = new List<ThreadStack>();
        for (var i = 0UL; i < count; i++)
        {
            if ((i & 0xFFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            stream.Position = (long)(table + (i * entrySize));
            stream.ReadExactly(entry);
            var kind = BinaryPrimitives.ReadUInt32LittleEndian(entry);
            var offset = BinaryPrimitives.ReadUInt64LittleEndian(entry[8..]);
            var fileSize = BinaryPrimitives.ReadUInt64LittleEndian(entry[32..]);
            if (kind == LoadSegment)
            {
                var memory = BinaryPrimitives.ReadUInt64LittleEndian(entry[40..]);
                var access = BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]);
                cut |= fileSize > 0 && (offset > length || fileSize > length - offset);

                // Addresses nothing may read or write are reserved and hold no memory. A dump the system writes itself lists them,
                // the GC's hundreds of gigabytes among them; the runtime's own dump does not.
                if ((access & AnyAccess) == 0)
                {
                    reserved++;
                    reservedBytes = unchecked(reservedBytes + memory);
                    continue;
                }

                loads.Add((BinaryPrimitives.ReadUInt64LittleEndian(entry[16..]), memory, (access & Executable) != 0));
            }
            else if (kind == NoteSegment && files.Count == 0 && stacks.Count == 0 && offset <= length && fileSize <= Math.Min(length - offset, MaxNotes))
            {
                var content = new byte[fileSize];
                stream.Position = (long)offset;
                stream.ReadExactly(content);
                notes++;
                ReadNotes(content, stackPointerOffset, files, stacks, cancellationToken);
            }
        }

        files.Sort();
        return loads.Count == 0 ? null : new ElfCoreMemory(
            [.. loads.SelectMany(l => Split(files, l.Start, l.Length, l.Executable))],
            stacks,
            cut,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{loads.Count} ranges, {files.Count} mapped files named in {notes} notes, {reserved} reserved ranges of {reservedBytes} bytes left out{(cut ? ", the file is cut short" : string.Empty)}"));
    }

    /// <summary>
    /// One range by what lies behind each piece of it. A dump joins neighbors with the same rights, so a range that starts in a library can run
    /// on into memory of the process's own, and the other way around.
    /// </summary>
    private static IEnumerable<MemoryRegion> Split(List<(ulong Start, ulong End, MemoryRegionKind Kind)> files, ulong start, ulong length, bool executable)
    {
        var end = length > ulong.MaxValue - start ? ulong.MaxValue : start + length;
        var at = files.BinarySearch((start, ulong.MaxValue, default));
        for (at = Math.Max(0, (at < 0 ? ~at : at) - 1); at < files.Count && files[at].Start < end; at++)
        {
            var (from, to) = (Math.Max(files[at].Start, start), Math.Min(files[at].End, end));
            if (to <= from)
            {
                continue;
            }

            if (from > start)
            {
                yield return new MemoryRegion(start, from - start, MemoryRegionKind.Private, executable);
            }

            yield return new MemoryRegion(from, to - from, files[at].Kind);
            start = to;
        }

        if (end > start)
        {
            yield return new MemoryRegion(start, end - start, MemoryRegionKind.Private, executable);
        }
    }

    /// <summary>Where elf_prstatus keeps the stack pointer: its registers start at 112, rsp is the 20th on x64, sp the 32nd on arm64.</summary>
    public static int? StackPointerOffset(Architecture architecture) => architecture switch
    {
        Architecture.X64 => X64StackPointer,
        Architecture.Arm64 => 112 + (31 * 8),
        _ => null,
    };

    private static void ReadNotes(ReadOnlySpan<byte> notes, int? stackPointerOffset, List<(ulong Start, ulong End, MemoryRegionKind Kind)> files, List<ThreadStack> stacks, CancellationToken cancellationToken)
    {
        while (notes.Length >= 12)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var nameSize = Padded(BinaryPrimitives.ReadUInt32LittleEndian(notes));
            var size = BinaryPrimitives.ReadUInt32LittleEndian(notes[4..]);
            var type = BinaryPrimitives.ReadUInt32LittleEndian(notes[8..]);
            if (nameSize + Padded(size) + 12 > notes.Length)
            {
                return;
            }

            var content = notes.Slice(12 + (int)nameSize, (int)size);
            if (type == ThreadStatusNote && stackPointerOffset is { } at && content.Length >= at + 8)
            {
                var pointer = BinaryPrimitives.ReadUInt64LittleEndian(content[at..]);
                stacks.Add(new ThreadStack(pointer, at == X64StackPointer && content.Length >= X64ThreadData + 8 ? Top(BinaryPrimitives.ReadUInt64LittleEndian(content[X64ThreadData..])) : 0));
            }
            else if (type == MappedFilesNote && files.Count == 0)
            {
                ReadFiles(content, files);
            }

            notes = notes[(12 + (int)nameSize + (int)Padded(size))..];
        }

        // A thread's own data lies in the last page of the memory its stack was made from, so its stack ends there, whatever the system
        // placed right above it. A main thread's lies elsewhere.
        static ulong Top(ulong threadData) => threadData == 0 || threadData > ulong.MaxValue - PageSize ? 0 : (threadData + PageSize) & ~(PageSize - 1);

        static long Padded(uint size) => (size + 3L) & ~3L;
    }

    // A count and a page size, then a start, an end and a file offset for each, then their names, each ended by a zero.
    private static void ReadFiles(ReadOnlySpan<byte> note, List<(ulong Start, ulong End, MemoryRegionKind Kind)> files)
    {
        if (note.Length < 16 || BinaryPrimitives.ReadUInt64LittleEndian(note) is var count && count > (ulong)(note.Length - 16) / 24)
        {
            return;
        }

        var names = note[(16 + ((int)count * 24))..];
        for (var i = 0; i < (int)count; i++)
        {
            var end = names.IndexOf((byte)0);
            var name = end < 0 ? names : names[..end];
            names = end < 0 ? [] : names[(end + 1)..];

            // Memory with a name and no file behind it is the process's own: the runtime maps its code pages twice through one.
            if (name.StartsWith("/memfd:doublemapper"u8) || name.StartsWith("/dev/zero"u8))
            {
                continue;
            }

            var at = note[(16 + (i * 24))..];
            var shared = name.StartsWith("/memfd:"u8) || name.StartsWith("/dev/shm/"u8) || name.StartsWith("/SYSV"u8);
            files.Add((BinaryPrimitives.ReadUInt64LittleEndian(at), BinaryPrimitives.ReadUInt64LittleEndian(at[8..]), shared ? MemoryRegionKind.Mapped : MemoryRegionKind.File));
        }
    }
}
