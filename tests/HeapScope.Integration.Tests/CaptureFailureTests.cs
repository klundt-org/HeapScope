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
using HeapScope.Integration.Tests.Infrastructure;
using Microsoft.Diagnostics.NETCore.Client;

namespace HeapScope.Integration.Tests;

/// <summary>What each runtime really answers when it cannot write a dump: .NET 6 sends an error number alone, later ones createdump's text.</summary>
[Trait("Category", "Integration")]
public sealed class CaptureFailureTests
{
    [Fact]
    public async Task A_dump_the_runtime_cannot_write_has_a_reason_on_every_runtime()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The rules are Linux's.");
        using var folder = new TempFolder();
        using var fixture = await FixtureProcess.StartConsoleAsync("--leak", "StaticCache", "--count", "10");

        var failure = Should.Throw<DiagnosticsClientException>(() => new DiagnosticsClient(fixture.ProcessId).WriteDump(DumpType.Full, Path.Combine(folder.File("missing"), "app.dmp")));

        var reason = LinuxCaptureRules.WriteFailure(failure.Message, 1, inContainer: false, "app", "/data", out var rule);
        reason.ShouldNotBeNull($"{failure.Message} ({rule})");
        (rule == LinuxCaptureRules.NoReasonGiven).ShouldBe(TestPaths.FixtureRuntimeMajor == 6, failure.Message);
    }
}
