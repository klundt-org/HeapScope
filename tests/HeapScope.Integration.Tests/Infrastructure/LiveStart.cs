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

using HeapScope.Capture;

namespace HeapScope.Integration.Tests.Infrastructure;

/// <summary>Waits for a live recording's start in a test: the recording's own failure ends the wait at once, with the start's steps.</summary>
internal static class LiveStart
{
    /// <summary>
    /// Longer than the recorder's own worst case before it gives up (the names' 15 s, then the recording's 30 s), so a start that
    /// gives up is reported with its steps rather than as the test's timeout.
    /// </summary>
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(120);

    public static async Task<LiveTraceStart> WaitAsync(Task<LiveTraceStart> started, Task recording, CancellationToken cancellationToken)
    {
        var first = await Task.WhenAny(started, recording, Task.Delay(Wait, cancellationToken));
        cancellationToken.ThrowIfCancellationRequested();
        if (first == started)
        {
            return await started;
        }

        if (first == recording)
        {
            try
            {
                await recording;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("The recording ended before it started; its start: " + (TraceRecorder.StartStepsOf(ex) ?? "no steps"), ex);
            }

            throw new InvalidOperationException("The recording ended before it started.");
        }

        throw new TimeoutException($"The recording did not start in {Wait.TotalSeconds:N0} s.");
    }
}
