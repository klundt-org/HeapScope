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

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Fixtures.Leaks;

/// <summary>Memory outside the heap in known amounts, for what a whole process used its memory for.</summary>
public static class ProcessMemoryFixtures
{
    /// <summary>What each of <see cref="ParkThreads"/>'s threads used of its stack before it returned most of it.</summary>
    public const int StackBytesPerThread = 256 * 1024;

    private const int FrameBytes = 4096;

    private static readonly List<IntPtr> s_blocks = [];

    /// <summary>Takes <paramref name="megabytes"/> MB from the system without the GC and writes to every page of it.</summary>
    public static void AllocateNative(int megabytes)
    {
        for (var i = 0; i < megabytes; i++)
        {
            var block = Marshal.AllocHGlobal(1 << 20);
            for (var at = 0; at < 1 << 20; at += FrameBytes)
            {
                Marshal.WriteByte(block, at, 1);
            }

            s_blocks.Add(block);
        }
    }

    /// <summary>Starts threads that go <see cref="StackBytesPerThread"/> deep, come back and wait near the top of their stacks.</summary>
    public static void ParkThreads(int threads)
    {
        using var parked = new CountdownEvent(threads);
        for (var i = 0; i < threads; i++)
        {
            new Thread(() =>
            {
                Descend(StackBytesPerThread / FrameBytes);
                parked.Signal();
                Thread.Sleep(Timeout.Infinite);
            })
            { IsBackground = true }.Start();
        }

        parked.Wait();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Descend(int frames)
    {
        Span<byte> frame = stackalloc byte[FrameBytes];
        frame.Fill(1);
        return frames <= 1 ? frame[0] : Descend(frames - 1) + frame[^1];
    }
}
