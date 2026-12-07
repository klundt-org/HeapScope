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
using System.Runtime.InteropServices;

namespace HeapScope.Integration.Tests.Infrastructure;

/// <summary>Freezes a process as a debugger's breakpoint would (Windows, ntdll): it stops answering on its diagnostics port.</summary>
internal static class ProcessSuspension
{
    /// <summary>Suspends <paramref name="process"/> until the result is disposed.</summary>
    public static IDisposable Suspend(Process process)
    {
        NtSuspendProcess(process.Handle).ShouldBe(0);
        return new Resume(process.Handle);
    }

    [DllImport("ntdll.dll")]
    private static extern int NtSuspendProcess(IntPtr process);

    [DllImport("ntdll.dll")]
    private static extern int NtResumeProcess(IntPtr process);

    private sealed class Resume(IntPtr handle) : IDisposable
    {
        public void Dispose() => _ = NtResumeProcess(handle);
    }
}
