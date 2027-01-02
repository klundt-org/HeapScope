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

using System.Runtime.InteropServices;
using HeapScope.Core;

namespace HeapScope.Loaders.ClrMd;

/// <summary>
/// What a Windows minidump records of its process's memory: every region of the address space with its state and type, each thread's
/// stack pointer, and the system's own counts.
/// </summary>
internal sealed record MinidumpMemory(
    IReadOnlyList<MemoryRegion> Regions,
    IReadOnlyList<ThreadStack> Stacks,
    long? WorkingSetBytes,
    long? PeakWorkingSetBytes,
    long? PrivateBytes)
{
    private const uint ThreadListStream = 3;
    private const uint MemoryInfoListStream = 16;
    private const uint ProcessVmCountersStream = 22;

    private const uint Committed = 0x1000;
    private const uint PrivateType = 0x20000;
    private const uint ImageType = 0x1000000;

    /// <summary>PAGE_EXECUTE and its read, write and copy forms.</summary>
    private const uint Executable = 0xF0;

    private const int ThreadSize = 48;
    private const int MemoryInfoHeaderSize = 16;
    private const int MemoryInfoSize = 48;

    /// <summary>MINIDUMP_PROCESS_VM_COUNTERS: PeakWorkingSetSize at 8, WorkingSetSize at 16, PagefileUsage (the private bytes) at 56.</summary>
    private const int CountersSize = 64;

    /// <summary>Reads the file's own tables; null when it has no list of memory regions.</summary>
    public static MinidumpMemory? Read(string path, CancellationToken cancellationToken)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var reader = new BinaryReader(stream);
        if (stream.Length < 32)
        {
            return null;
        }

        stream.Position = 8;
        var streams = reader.ReadUInt32();
        var directory = reader.ReadUInt32();
        List<MemoryRegion>? regions = null;
        var stacks = new List<ThreadStack>();
        long? workingSet = null, peak = null, own = null;
        for (var i = 0u; i < streams && directory + ((i + 1L) * 12) <= stream.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            stream.Position = directory + (i * 12L);
            var type = reader.ReadUInt32();
            long size = reader.ReadUInt32();
            long at = reader.ReadUInt32();
            if (at + size > stream.Length)
            {
                continue;
            }

            stream.Position = at;
            switch (type)
            {
                // Each once: a crafted directory could name one large list many times.
                case MemoryInfoListStream when regions is null && size >= MemoryInfoHeaderSize:
                    regions = ReadRegions(reader, at, size, cancellationToken);
                    break;
                case ThreadListStream when stacks.Count == 0 && size >= 4:
                    var threads = Math.Min(reader.ReadUInt32(), (size - 4) / ThreadSize);
                    var bytes = reader.ReadBytes((int)(threads * ThreadSize));
                    for (var t = 0; t + ThreadSize <= bytes.Length; t += ThreadSize)
                    {
                        // The saved part of a stack starts at the thread's stack pointer.
                        stacks.Add(new ThreadStack(MemoryMarshal.Read<ulong>(bytes.AsSpan(t + 24))));
                    }

                    break;
                case ProcessVmCountersStream when size >= CountersSize:
                    var counters = reader.ReadBytes(CountersSize);
                    (peak, workingSet, own) = (Counter(counters, 8), Counter(counters, 16), Counter(counters, 56));
                    break;
            }
        }

        return regions is null ? null : new MinidumpMemory(regions, stacks, workingSet, peak, own);
    }

    /// <summary>Whether the file lists its process's memory regions, without reading them.</summary>
    public static bool ListsRegions(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var reader = new BinaryReader(stream);
        if (stream.Length < 32)
        {
            return false;
        }

        stream.Position = 8;
        var streams = reader.ReadUInt32();
        var directory = reader.ReadUInt32();
        for (var i = 0u; i < streams && directory + ((i + 1L) * 12) <= stream.Length; i++)
        {
            stream.Position = directory + (i * 12L);
            if (reader.ReadUInt32() == MemoryInfoListStream)
            {
                return true;
            }
        }

        return false;
    }

    private static List<MemoryRegion>? ReadRegions(BinaryReader reader, long at, long size, CancellationToken cancellationToken)
    {
        // The entry size is the file's, so a later Windows can add to it.
        var header = reader.ReadUInt32();
        var entry = reader.ReadUInt32();
        var count = reader.ReadUInt64();
        if (header < MemoryInfoHeaderSize || header > size || entry < MemoryInfoSize)
        {
            return null;
        }

        var regions = new List<MemoryRegion>();
        count = Math.Min(count, (ulong)(size - header) / entry);
        var buffer = new byte[MemoryInfoSize];
        for (var i = 0UL; i < count; i++)
        {
            if ((i & 0xFFFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            reader.BaseStream.Position = at + header + (long)(i * entry);
            reader.BaseStream.ReadExactly(buffer);
            if (MemoryMarshal.Read<uint>(buffer.AsSpan(32)) == Committed)
            {
                var type = MemoryMarshal.Read<uint>(buffer.AsSpan(40));
                regions.Add(new MemoryRegion(
                    MemoryMarshal.Read<ulong>(buffer),
                    MemoryMarshal.Read<ulong>(buffer.AsSpan(24)),
                    type == PrivateType ? MemoryRegionKind.Private : type == ImageType ? MemoryRegionKind.File : MemoryRegionKind.Mapped,
                    type != ImageType && (MemoryMarshal.Read<uint>(buffer.AsSpan(36)) & Executable) != 0));
            }
        }

        return regions;
    }

    // 0 is a counter the writer left out.
    private static long? Counter(byte[] counters, int offset) =>
        MemoryMarshal.Read<ulong>(counters.AsSpan(offset)) is > 0 and <= long.MaxValue and var value ? (long)value : null;
}
