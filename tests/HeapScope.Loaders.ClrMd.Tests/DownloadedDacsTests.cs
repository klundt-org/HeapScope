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
using System.Reflection.PortableExecutable;

namespace HeapScope.Loaders.ClrMd.Tests;

/// <summary>
/// A DAC downloaded before, found again in the symbol server's own layout (sprint 5.3): only the one with the dump's identity, never one
/// that merely has the right name.
/// </summary>
public sealed class DownloadedDacsTests : IDisposable
{
    private const string DacName = "mscordaccore.dll";
    private static readonly byte[] s_buildId = [0x0a, 0x1b, 0x2c, 0x3d, 0x4e, 0x5f];

    private readonly string _folder = Directory.CreateTempSubdirectory("heapscope-downloads-").FullName;

    [Fact]
    public void A_DAC_archived_under_the_dumps_build_id_is_found()
    {
        var dac = Put("elf-buildid-coreclr-0A1B2C3D4E5F");

        DacLocator.FindDownloaded(_folder, DacName, s_buildId, 0, 0, out _).ShouldBe(dac);
        DacLocator.FindDownloaded(_folder, "/usr/share/dotnet/" + DacName, s_buildId, 0, 0, out _).ShouldBe(dac, "only the file name of what the dump names is used");
    }

    [Fact]
    public void A_DAC_of_another_build_is_not_used()
    {
        Put("elf-buildid-coreclr-0a1b2c3d4eff");

        DacLocator.FindDownloaded(_folder, DacName, s_buildId, 0, 0, out _).ShouldBeNull();
        DacLocator.FindDownloaded(_folder, DacName, null, 0, 0, out _).ShouldBeNull("a dump that names no identity matches nothing");
        DacLocator.FindDownloaded(Path.Combine(_folder, "missing"), DacName, s_buildId, 0, 0, out _).ShouldBeNull();
    }

    [Fact]
    public void Without_a_build_id_the_files_own_time_stamp_and_size_decide()
    {
        using var stream = File.OpenRead(typeof(object).Assembly.Location);
        using var reader = new PEReader(stream);
        var timeStamp = reader.PEHeaders.CoffHeader.TimeDateStamp;
        var imageSize = reader.PEHeaders.PEHeader!.SizeOfImage;
        var dac = Put("any-folder-name");

        DacLocator.FindDownloaded(_folder, DacName, null, timeStamp, imageSize, out _).ShouldBe(dac);
        DacLocator.FindDownloaded(_folder, DacName, null, timeStamp + 1, imageSize, out _).ShouldBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(40)]
    [InlineData(5000)]
    [InlineData(-1)]
    public void A_download_that_was_cut_short_is_named_as_damaged_and_not_used(int length)
    {
        // ClrMD writes a download straight to its place, so a stopped one stays there under the right name.
        var dac = Put("elf-buildid-coreclr-0a1b2c3d4e5f");
        using (var file = new FileStream(dac, FileMode.Open))
        {
            file.SetLength(length < 0 ? file.Length + length : length);
        }

        DacLocator.FindDownloaded(_folder, DacName, s_buildId, 0, 0, out var damaged).ShouldBeNull();
        damaged.ShouldBe(dac);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(-1, false)]
    public void An_ELF_image_is_whole_when_its_section_headers_are_there(int change, bool whole)
    {
        // Two section headers of 64 bytes at 1,000: the file ends with them.
        var image = new byte[1128 + change];
        "\x7fELF"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt64LittleEndian(image.AsSpan(40), 1000);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(58), 64);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(60), 2);
        var file = Path.Combine(_folder, "libmscordaccore.so");
        File.WriteAllBytes(file, image);

        DacLocator.IsWholeImage(file).ShouldBe(whole);
    }

    [Fact]
    public void A_file_another_HeapScope_is_still_downloading_is_not_called_damaged()
    {
        // Called damaged, it would be deleted, which Linux allows for a file in use.
        var dac = Put("elf-buildid-coreclr-0a1b2c3d4e5f");
        using var writing = new FileStream(dac, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        writing.SetLength(5000);

        DacLocator.FindDownloaded(_folder, DacName, s_buildId, 0, 0, out var damaged).ShouldBeNull();
        damaged.ShouldBeNull();
    }

    [Fact]
    public void Every_answer_of_the_symbol_server_is_told_apart()
    {
        // Lines as ClrMD 4.2 traced them on 2026-12-24.
        SymbolServerLocator.Read("ClrMD symbol request: https://msdl.microsoft.com/download/symbols/a.dll/1/a.dll returned OK").Failure.ShouldBeNull();
        SymbolServerLocator.Read("ClrMD symbol request: https://msdl.microsoft.com/download/symbols/a.dll/1/a.dll returned NotFound").Failure.ShouldBeNull("the server answered: it has none");
        SymbolServerLocator.Read("ClrMD symbol request: https://msdl.microsoft.com/download/symbols/a.dll/1/a.dll returned Forbidden").Failure.ShouldBe("the server answered Forbidden");

        var (outcome, failure) = SymbolServerLocator.Read(
            "ClrMD symbol request for a.dll/1/a.dll failed: System.AggregateException: One or more errors occurred. (No such host is known. (msdl.microsoft.com:443))\r\n"
            + " ---> System.Net.Http.HttpRequestException: No such host is known. (msdl.microsoft.com:443)\r\n"
            + " ---> System.Net.Sockets.SocketException (11001): No such host is known.\r\n   at System.Net.Http.HttpClient.Send()\r\n   --- End of inner exception stack trace ---");
        failure.ShouldBe("No such host is known.", "no exception's name");
        outcome.ShouldStartWith("ClrMD symbol request for a.dll/1/a.dll failed: ");
        outcome.ShouldNotContain("\n", customMessage: "one line of the log");
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Put(string key)
    {
        var file = Path.Combine(_folder, DacName, key, DacName);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.Copy(typeof(object).Assembly.Location, file);
        return file;
    }
}
