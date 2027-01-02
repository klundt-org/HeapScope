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

namespace HeapScope.Loaders.ClrMd.Tests;

/// <summary>The message about a missing DAC names the release Microsoft lists, not only the file version, which nobody can look up.</summary>
public sealed class RuntimeReleaseTests
{
    // File versions of real runtimes.
    [Theory]
    [InlineData("6.0.3624.51421", "6.0.36")]
    [InlineData("7.0.2024.26716", "7.0.20")]
    [InlineData("9.0.625.26613", "9.0.6")]
    [InlineData("10.0.1626.57010", "10.0.16")]
    [InlineData("11.0.126.57004", "11.0.1")]
    [InlineData("6.0.21.52210", "6.0.0")]
    [InlineData("10.0.16", "10.0.16")]
    [InlineData("6.0.36", "6.0.36")]
    [InlineData("4.700.22.55902", "4.700.22.55902")]
    [InlineData("0.0.0.0", "0.0.0.0")]
    [InlineData("unknown", "unknown")]
    public void A_file_version_names_its_release(string version, string release) => RuntimeRelease.Of(version).ShouldBe(release);

    // Support of .NET 8 and 9 ended on 2026-11-10.
    [Theory]
    [InlineData("5.0.1722.21314", ".NET 5")]
    [InlineData("6.0.3624.51421", ".NET 6")]
    [InlineData("7.0.20", ".NET 7")]
    [InlineData("8.0.3426.52217", ".NET 8")]
    [InlineData("9.0.23", ".NET 9")]
    [InlineData("10.0.1626.57010", null)]
    [InlineData("11.0.1", null)]
    [InlineData("0.0.0.0", null)]
    [InlineData("unknown", null)]
    [InlineData(null, null)]
    public void A_runtime_without_security_updates_is_not_one_to_install(string? version, string? old)
    {
        RuntimeRelease.OutOfSupport(version).ShouldBe(old);

        if (version is not null)
        {
            var message = new RuntimeComponentMissingException(version, "mscordaccore.dll", []).Message;
            message.Contains("so rather than install it, let HeapScope download the file", StringComparison.Ordinal).ShouldBe(old is not null);
            message.Contains(" Install ", StringComparison.Ordinal).ShouldBe(old is null);
        }
    }

    [Fact]
    public void The_message_says_which_runtime_to_look_for()
    {
        var message = new RuntimeComponentMissingException("6.0.3624.51421", "mscordaccore.dll", ["C:/dotnet"]).Message;

        message.ShouldStartWith("This dump was taken from .NET 6.0.36 (6.0.3624.51421), and the matching mscordaccore.dll");
        message.ShouldContain(".NET 6 gets no security updates any more, so rather than install it, let HeapScope download the file (see below), or copy mscordaccore.dll");
        new RuntimeComponentMissingException("10.0.1626.57010", "mscordaccore.dll", []).Message.ShouldContain("Install the .NET 10.0.16 runtime, or copy");
        new UntrustedDacException("C:/dumps/mscordaccore.dll", "abc", "6.0.3624.51421").Message.ShouldStartWith("The .NET 6.0.36 runtime's");
    }

    [Theory]
    [InlineData("8.0.2826.21001", false)]
    [InlineData("10.0.1326.10101", true)]
    public void An_untrusted_DAC_suggests_installing_only_a_runtime_in_support(string runtime, bool suggested)
    {
        var message = new UntrustedDacException("C:/dumps/mscordaccore.dll", "abc", runtime).Message;

        message.Contains("or install that runtime", StringComparison.Ordinal).ShouldBe(suggested);
        message.ShouldContain("put that runtime's DAC in the DAC folder");
    }
}
