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

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Microsoft.Diagnostics.Runtime;

namespace HeapScope.Loaders.ClrMd.Tests;

/// <summary>
/// A real Linux dump read on Windows (sprint 5.3): refused with the setting that opens it, looked up at the symbol server under its Linux
/// runtime, and told apart from a network that is down. Runs on Windows when <c>HEAPSCOPE_LINUX_DUMP</c> names a dump taken on Linux (CI's
/// job for Linux dumps on Windows); skipped otherwise. The download itself is checked by build/check-linux-dump.sh.
/// </summary>
public sealed class CrossSystemDacTests : IDisposable
{
    private readonly string _downloads = Directory.CreateTempSubdirectory("heapscope-cross-system-").FullName;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void It_is_refused_with_the_setting_whether_checked_or_loaded()
    {
        var dump = LinuxDump();
        var told = new List<string>();
        var options = new ClrMdLoaderOptions { DownloadFolder = _downloads, DacFolder = _downloads, DacMissing = told.Add };

        var expected = DacLocator.OtherSystem(OSPlatform.Linux, OSPlatform.Windows);
        ClrMdDumpLoader.CheckDac(dump, options).ShouldBeOfType<RuntimeComponentMissingException>().Message.ShouldBe(expected);
        Should.Throw<RuntimeComponentMissingException>(() => new ClrMdDumpLoader(options).Load(dump, cancellationToken: Ct)).Message.ShouldBe(expected);
        ClrMdDumpLoader.CheckDac(dump, options with { AllowMicrosoftSymbolServer = true }).ShouldBeNull("the symbol server may still give it");

        // What support needs beyond the refusal's own words.
        told.ShouldNotBeEmpty();
        told[0].ShouldContain(dump);
        told[0].ShouldContain("mscordaccore.dll archived under Coreclr build id ");
        told[0].ShouldContain("not among the downloads in " + _downloads);
        told[0].ShouldContain("the DAC folder (" + _downloads + ")");
        told[0].ShouldEndWith("; downloads are off");
    }

    [Fact]
    public void Microsoft_answers_that_it_has_no_file_for_an_unknown_build()
    {
        // Over the network, as the product asks: ClrMD answers the same for a server it cannot reach, which must not read as "no file".
        var dump = LinuxDump();
        var notes = new List<string>();
        var locator = new SymbolServerLocator(dump, _downloads, notes.Add);

        locator.FindPEImage("mscordaccore.dll", SymbolProperties.Coreclr, [.. new byte[20]], OSPlatform.Linux, checkProperties: false).ShouldBeNull();

        locator.Failure.ShouldBeNull();
        notes.ShouldHaveSingleItem().ShouldEndWith("returned NotFound");
    }

    [Fact]
    public void A_folder_that_cannot_be_used_is_named_and_not_the_network()
    {
        var dump = LinuxDump();
        var blocked = Path.Combine(_downloads, "a file");
        File.WriteAllText(blocked, "not a folder");
        var options = new ClrMdLoaderOptions { DownloadFolder = blocked, AllowMicrosoftSymbolServer = true };

        var refused = Should.Throw<RuntimeComponentMissingException>(() => new ClrMdDumpLoader(options).Load(dump, cancellationToken: Ct));
        var message = refused.Message;
        refused.OpenStep.ShouldNotBeNull().ShouldEndWith("Make that folder usable, then close the snapshot and open the dump again.");

        message.ShouldContain("its folder for downloads cannot be used: " + blocked);
        message.ShouldNotContain("network");
    }

    [Fact]
    public void The_server_is_asked_for_the_Windows_DAC_of_the_Linux_runtime_and_nothing_found_says_so()
    {
        var dump = LinuxDump();
        var locator = new Locator(failure: null);
        var options = new ClrMdLoaderOptions { DownloadFolder = _downloads, AllowMicrosoftSymbolServer = true, SymbolServerLocatorForTests = locator };

        Should.Throw<RuntimeComponentMissingException>(() => new ClrMdDumpLoader(options).Load(dump, cancellationToken: Ct))
            .Message.ShouldBe(DacLocator.OtherSystemNotDownloaded(OSPlatform.Linux, OSPlatform.Windows, null));

        locator.Asked.ShouldContain(a => a.Name == "mscordaccore.dll" && a.Platform == OSPlatform.Linux && a.BuildId.Length > 0);
        locator.Asked.ShouldAllBe(a => a.Name == "mscordaccore.dll", "no other module's name leaves this machine");
    }

    [Fact]
    public void A_network_failure_is_named_as_one()
    {
        var dump = LinuxDump();
        var options = new ClrMdLoaderOptions { DownloadFolder = _downloads, AllowMicrosoftSymbolServer = true, SymbolServerLocatorForTests = new Locator("No such host is known.") };

        Should.Throw<RuntimeComponentMissingException>(() => new ClrMdDumpLoader(options).Load(dump, cancellationToken: Ct))
            .Message.ShouldBe(DacLocator.OtherSystemNotDownloaded(OSPlatform.Linux, OSPlatform.Windows, "No such host is known."));
    }

    public void Dispose() => Directory.Delete(_downloads, recursive: true);

    private static string LinuxDump()
    {
        var dump = Environment.GetEnvironmentVariable("HEAPSCOPE_LINUX_DUMP");
        Assert.SkipUnless(OperatingSystem.IsWindows() && !string.IsNullOrEmpty(dump), "Needs Windows and HEAPSCOPE_LINUX_DUMP, a dump taken on Linux (CI makes one).");
        File.Exists(dump).ShouldBeTrue("HEAPSCOPE_LINUX_DUMP names a file that is not there");
        return dump!;
    }

    private sealed class Locator(string? failure) : IFileLocator
    {
        private readonly List<(string Name, ImmutableArray<byte> BuildId, OSPlatform Platform)> _asked = [];

        public IReadOnlyList<(string Name, ImmutableArray<byte> BuildId, OSPlatform Platform)> Asked => _asked;

        public string? FindPEImage(string fileName, int buildTimeStamp, int imageSize, bool checkProperties) => Answer(fileName, [], default);

        public string? FindPEImage(string fileName, SymbolProperties archivedUnder, ImmutableArray<byte> buildIdOrUUID, OSPlatform originalPlatform, bool checkProperties) =>
            Answer(fileName, buildIdOrUUID, originalPlatform);

        private string? Answer(string name, ImmutableArray<byte> buildId, OSPlatform platform)
        {
            _asked.Add((name, buildId, platform));
            return failure is null ? null : throw new HttpRequestException(failure);
        }
    }
}
