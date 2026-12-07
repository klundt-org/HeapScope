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

using HeapScope.Application.Monitoring;
using Microsoft.Extensions.Logging;

namespace HeapScope.Integration.Tests.Infrastructure;

/// <summary>
/// A monitoring run's log, kept for a test's failure message (sprint 5.1): a test that waits for the run's allocation trace says on a
/// timeout what the run logged about it, the steps of its start among them.
/// </summary>
internal sealed class MonitorLogs : IDisposable
{
    private readonly ListLoggerProvider _logs = new();

    /// <summary>The logger to give the monitor service.</summary>
    public ILogger<MonitorService> Logger => new Logger<MonitorService>(_logs);

    /// <summary>The run's lines about its allocation trace, in order, or a note that there were none.</summary>
    public string Trace()
    {
        var lines = _logs.Records.Select(static r => r.Message).Where(static m => m.Contains("allocation trace", StringComparison.Ordinal)).ToList();
        return lines.Count == 0 ? "the run logged nothing about its allocation trace" : "the run logged: " + string.Join(" | ", lines);
    }

    public void Dispose() => _logs.Dispose();
}
