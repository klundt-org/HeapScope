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

using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;

namespace HeapScope.Loaders.ClrMd.Tests;

/// <summary>The local-only DAC lookup (ADR-017), with a real PE file standing in for the DAC.</summary>
public sealed class DacLocatorTests : IDisposable
{
    private const string DacName = "mscordaccore.dll";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "HeapScopeTests", Guid.NewGuid().ToString("N"));
    private readonly int _timeStamp;
    private readonly int _imageSize;

    public DacLocatorTests()
    {
        Directory.CreateDirectory(_root);
        using var stream = File.OpenRead(typeof(object).Assembly.Location);
        using var reader = new PEReader(stream);
        _timeStamp = reader.PEHeaders.CoffHeader.TimeDateStamp;
        _imageSize = reader.PEHeaders.PEHeader!.SizeOfImage;
    }

    [Fact]
    public void Candidates_are_runtime_folder_installed_runtimes_user_folder_and_own_runtime_in_order()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The locator's rules are checked with Windows paths (drive letters, UNC shares).");
        var request = Request(runtimeDirectory: @"C:\dotnet\shared\Microsoft.NETCore.App\10.0.13-custom");
        var options = new ClrMdLoaderOptions { InstalledRuntimeRoots = [@"C:\dotnet\shared\Microsoft.NETCore.App"], DacFolder = @"C:\dacs", OwnRuntimeDirectory = @"C:\HeapScope\worker\" };

        var candidates = DacLocator.CandidateDirectories(request, @"C:\dumps\app.dmp", options);

        candidates.ShouldBe([
            @"C:\dotnet\shared\Microsoft.NETCore.App\10.0.13-custom",
            @"C:\dotnet\shared\Microsoft.NETCore.App\10.0.13",
            @"C:\dacs",
            @"C:\HeapScope\worker"]);

        // The dump's own folders come last and apart (peer review P2): a DAC there is loaded only once trusted.
        DacLocator.BesideDumpDirectories(request, @"C:\dumps\app.dmp").ShouldBe([@"C:\dumps", @"C:\dumps\dac\10.0.13"]);
        DacLocator.BesideDumpDirectories(request, @"\\server\share\app.dmp").ShouldBeEmpty("never a network share");
    }

    [Fact]
    public void Every_dac_folder_beside_the_dump_is_searched_after_the_one_named_by_the_version()
    {
        // Sprint 4.1 review H4: a Linux capture names the folder by the runtime library's file version, and ClrMD may name
        // the runtime by its folder instead (10.0.1); the identity checks pick the file, so every dac/ folder is a candidate.
        var dumps = Directory.CreateTempSubdirectory("heapscope-dacfolders-");
        try
        {
            Directory.CreateDirectory(Path.Combine(dumps.FullName, "dac", "10.0.125.57005"));
            Directory.CreateDirectory(Path.Combine(dumps.FullName, "dac", "10.0.1"));
            Directory.CreateDirectory(Path.Combine(dumps.FullName, "dac", "0.0"));
            var request = Request(runtimeDirectory: Path.Combine(dumps.FullName, "Microsoft.NETCore.App", "10.0.1"));

            var folders = DacLocator.BesideDumpDirectories(request, Path.Combine(dumps.FullName, "app.dmp"));

            folders.ShouldBe([
                dumps.FullName,
                Path.Combine(dumps.FullName, "dac", request.RuntimeVersion),
                .. new[] { "0.0", "10.0.1", "10.0.125.57005" }
                    .Select(name => Path.Combine(dumps.FullName, "dac", name))
                    .Where(folder => folder != Path.Combine(dumps.FullName, "dac", request.RuntimeVersion)),
            ]);
        }
        finally
        {
            dumps.Delete(recursive: true);
        }
    }

    [Fact]
    public void The_dumped_runtime_folder_can_be_left_out()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The locator's rules are checked with Windows paths (drive letters, UNC shares).");
        var options = new ClrMdLoaderOptions { InstalledRuntimeRoots = [@"C:\dotnet\shared\Microsoft.NETCore.App"], SearchDumpedRuntimeDirectory = false, OwnRuntimeDirectory = null };

        DacLocator.CandidateDirectories(Request(runtimeDirectory: @"C:\dotnet\shared\Microsoft.NETCore.App\x"), @"C:\dumps\app.dmp", options)
            .ShouldBe([@"C:\dotnet\shared\Microsoft.NETCore.App\10.0.13"]);
    }

    [Theory]
    [InlineData(@"\\attacker\share\runtime")]
    [InlineData(@"\\?\UNC\attacker\share\runtime")]
    [InlineData(@"//attacker/share/runtime")]
    [InlineData(@"C:\elsewhere\runtime")]
    [InlineData(@"C:\dotnet\shared\Microsoft.NETCore.App\..\..\..\elsewhere")]
    public void A_runtime_folder_recorded_in_the_dump_outside_the_installed_runtimes_is_never_searched(string recorded)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The locator's rules are checked with Windows paths (drive letters, UNC shares).");
        var options = new ClrMdLoaderOptions { InstalledRuntimeRoots = [@"C:\dotnet\shared\Microsoft.NETCore.App"], OwnRuntimeDirectory = null };

        DacLocator.CandidateDirectories(Request(runtimeDirectory: recorded), @"C:\dumps\app.dmp", options)
            .ShouldBe([@"C:\dotnet\shared\Microsoft.NETCore.App\10.0.13"]);
    }

    [Theory]
    [InlineData(@"\\server\share\dumps\app.dmp")]
    [InlineData(@"\\?\UNC\server\share\app.dmp")]
    public void Network_dump_and_user_folders_are_not_searched(string dumpPath)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The locator's rules are checked with Windows paths (drive letters, UNC shares).");
        var options = new ClrMdLoaderOptions { InstalledRuntimeRoots = [], DacFolder = @"\\server\dacs", OwnRuntimeDirectory = @"\\server\HeapScope" };

        DacLocator.CandidateDirectories(Request(), dumpPath, options).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(@"C:\Windows", true)]
    [InlineData(@"\\server\share", false)]
    [InlineData(@"\\?\UNC\server\share", false)]
    [InlineData(@"\\.\pipe\x", false)]
    [InlineData(@"relative\path", false)]
    [InlineData(@"", false)]
    public void Local_fixed_paths_are_recognized(string path, bool expected)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The locator's rules are checked with Windows paths (drive letters, UNC shares).");
        DacLocator.IsLocalFixedPath(path).ShouldBe(expected);
    }

    [Fact]
    public void Finds_a_matching_file_in_the_first_folder_that_has_one()
    {
        var empty = Folder("empty");
        var wrong = Folder("wrong");
        var right = Folder("right");
        File.WriteAllText(Path.Combine(wrong, DacName), "not a PE image");
        File.Copy(typeof(object).Assembly.Location, Path.Combine(right, DacName));

        var found = DacLocator.Find(Request(), [empty, wrong, right], out var searched);

        found.ShouldBe(Path.Combine(right, DacName));
        searched.Count.ShouldBe(3);
    }

    [Fact]
    public void A_file_of_another_build_is_rejected()
    {
        var folder = Folder("other-build");
        File.Copy(typeof(object).Assembly.Location, Path.Combine(folder, DacName));

        DacLocator.Find(Request() with { TimeStamp = _timeStamp + 1 }, [folder], out _).ShouldBeNull();
        DacLocator.Find(Request() with { ImageSize = _imageSize + 4096 }, [folder], out _).ShouldBeNull();
    }

    [Fact]
    public void Without_an_index_in_the_dump_only_a_file_of_the_runtime_version_matches()
    {
        var folder = Folder("unknown-index");
        File.Copy(typeof(object).Assembly.Location, Path.Combine(folder, DacName));
        var version = System.Diagnostics.FileVersionInfo.GetVersionInfo(typeof(object).Assembly.Location);
        var fileVersion = $"{version.FileMajorPart}.{version.FileMinorPart}.{version.FileBuildPart}.{version.FilePrivatePart}";

        DacLocator.Find(Request() with { TimeStamp = 0, ImageSize = 0, RuntimeVersion = fileVersion }, [folder], out _).ShouldNotBeNull();
        DacLocator.Find(Request() with { TimeStamp = 0, ImageSize = 0, RuntimeVersion = "8.0.11.0" }, [folder], out _).ShouldBeNull();
    }

    [Fact]
    public void A_framework_dependent_process_runs_on_an_installed_runtime_and_searches_no_folder_of_its_own()
    {
        // The test host runs on a shared runtime: its folder is an installed runtime, so there is no own runtime folder.
        Path.GetFileName(DacLocator.RunningSharedFolder()).ShouldBe("shared", StringCompareShould.IgnoreCase);
        new ClrMdLoaderOptions().OwnRuntimeDirectory.ShouldBeNull();
    }

    [Theory]
    [InlineData(Architecture.X64, Architecture.X64, null)]
    [InlineData(Architecture.Arm64, Architecture.Arm64, null)]
    [InlineData(Architecture.X64, Architecture.Arm64, "This dump comes from an X64 process and HeapScope runs as Arm64: open it on an X64 machine with HeapScope's dotnet tool, or with a build of HeapScope from source for X64.")]
    public void A_dump_of_another_architecture_is_refused_with_what_to_do(Architecture dumpArchitecture, Architecture host, string? expected)
    {
        // Sprint 2.3.6 review: checked before the DAC search, so a DAC of another architecture that is found never gets the
        // generic "wrong runtime version" message. The architecture wins even with the symbol server: no DAC loads across it.
        DacLocator.OtherArchitecture(dumpArchitecture, host).ShouldBe(expected);
    }

    [Fact]
    public void A_Linux_dump_on_Windows_is_refused_with_the_setting_and_the_option_that_open_it()
    {
        // Sprint 5.3: before, only "open it on Linux", though the opt-in opened it.
        var refusal = DacLocator.OtherSystem(OSPlatform.Linux, OSPlatform.Windows);

        refusal.ShouldStartWith("This dump comes from Linux and HeapScope runs on Windows.");
        refusal.ShouldContain("Download missing DACs from Microsoft on the Settings page");
        refusal.ShouldContain("--allow-symbol-server");
        refusal.ShouldContain("the dump's contents are never sent");
        refusal.ShouldEndWith("open it with HeapScope or heapscope-cli on Linux.");
    }

    [Theory]
    [InlineData("OSX", "LINUX", "This dump comes from macOS and HeapScope runs on Linux: open it with HeapScope or heapscope-cli on macOS.")]
    [InlineData("WINDOWS", "LINUX", "This dump comes from Windows and HeapScope runs on Linux: open it with HeapScope or heapscope-cli on Windows.")]
    public void Another_pair_of_systems_is_never_told_that_a_download_helps(string dumpSystem, string system, string expected) =>
        DacLocator.OtherSystem(OSPlatform.Create(dumpSystem), OSPlatform.Create(system)).ShouldBe(expected);

    [Fact]
    public void A_download_that_gave_nothing_is_not_blamed_on_the_network_first()
    {
        var none = DacLocator.OtherSystemNotDownloaded(OSPlatform.Linux, OSPlatform.Windows, null);
        none.ShouldStartWith("Microsoft has no file for reading this Linux dump on Windows.");
        none.ShouldContain("a .NET built by a Linux distribution");
        none.ShouldContain("on Linux. If this computer cannot reach msdl.microsoft.com");

        var failed = DacLocator.OtherSystemNotDownloaded(OSPlatform.Linux, OSPlatform.Windows, "No such host is known.");
        failed.ShouldContain("could not be downloaded from Microsoft: No such host is known. Check the network");
        failed.ShouldNotContain("distribution");
        DacLocator.OtherSystemNotDownloaded(OSPlatform.Windows, OSPlatform.Linux, null).ShouldNotContain("distribution");
    }

    [Fact]
    public void Missing_component_message_names_the_version_the_file_and_the_opt_in()
    {
        var exception = new RuntimeComponentMissingException("8.0.11", DacName, [@"C:\a\mscordaccore.dll"]);

        exception.Message.ShouldContain(".NET 8.0.11");
        exception.Message.ShouldContain(DacName);
        exception.Message.ShouldContain(@"C:\a\mscordaccore.dll");
        exception.RuntimeVersion.ShouldBe("8.0.11");
    }

    // Sprint 4.8 review H2: a DAC folder the search leaves out is named in the refusal, with why.
    [Fact]
    public void A_dac_folder_that_is_not_searched_says_so()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The locator's rules are checked with Windows paths here.");

        DacLocator.DacFolderNotSearched(new ClrMdLoaderOptions { DacFolder = @"\\server\dacs" }).ShouldNotBeNull()
            .ShouldBe(@"\\server\dacs (the DAC folder: not searched, since it is not on a local fixed disk; copy the DAC to a folder on one)");
        DacLocator.DacFolderNotSearched(new ClrMdLoaderOptions { DacFolder = Path.GetTempPath() }).ShouldBeNull();
        DacLocator.DacFolderNotSearched(new ClrMdLoaderOptions()).ShouldBeNull();
    }

    // Sprint 4.8 (H15): the message is shared by the app and the command line, so it names where each front end sets the folder
    // and the opt-in, and no setting the app has no page for.
    [Fact]
    public void Missing_component_message_names_the_settings_page_and_the_command_line_options()
    {
        var message = new RuntimeComponentMissingException("8.0.11", DacName, []).Message;

        message.ShouldContain("the DAC folder (on the Settings page in the app, or --dac-folder on the command line)");
        message.ShouldContain("turn on Download missing DACs from Microsoft on the Settings page, or add --allow-symbol-server on the command line");
        message.ShouldNotContain("Symbols:");
    }

    [Fact]
    public void Missing_component_message_leads_with_the_hint_and_never_names_an_unknown_version()
    {
        // Sprint 2.3.5 review: a dump of another system needs HeapScope there; ClrMD reads some versions as 0.0.
        var exception = new RuntimeComponentMissingException("0.0", "libmscordaccore.so", [], "This dump comes from Linux.");

        exception.Message.ShouldContain("whose version it does not record");
        exception.Message.ShouldNotContain(".NET 0.0");
        exception.Message.ShouldContain("This dump comes from Linux. Install that runtime");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private DacRequest Request(string? runtimeDirectory = null) => new(DacName, _timeStamp, _imageSize, "10.0.13", runtimeDirectory);

    private string Folder(string name)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(path);
        return path;
    }
}
